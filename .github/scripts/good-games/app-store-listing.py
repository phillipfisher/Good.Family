#!/usr/bin/env python3
"""Synchronize only allowlisted App Store Connect listing attributes."""
import argparse
import base64
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import time
from urllib.error import HTTPError, URLError
from urllib.parse import quote, urlencode, urlsplit
from urllib.request import Request, HTTPRedirectHandler, build_opener

ORIGIN = "https://api.appstoreconnect.apple.com"
APP_ID = None
BUNDLE_ID = "com.phillipfisher.goodfamily"
EDITABLE = {"PREPARE_FOR_SUBMISSION", "DEVELOPER_REJECTED", "METADATA_REJECTED", "REJECTED", "INVALID_BINARY"}
VERSION_FIELDS = {"description": 4000, "promotionalText": 170, "keywords": 100,
                  "supportUrl": 2048, "marketingUrl": 2048, "whatsNew": 4000}
APP_FIELDS = {"privacyPolicyUrl": 2048, "name": 30, "subtitle": 30}
META_PATH = Path(__file__).resolve().parents[3] / "appstore/listing.json"


def validate(data):
    required = {"appId", "bundleId", "platform", "version", "locale", "copyright", "versionMetadata", "appMetadata"}
    if not isinstance(data, dict) or set(data) != required:
        raise ValueError("Unexpected or missing listing keys")
    if (data["bundleId"], data["platform"]) != (BUNDLE_ID, "IOS") or (data["appId"] is not None and not re.fullmatch(r"\d+", str(data["appId"]))):
        raise ValueError("Wrong app or platform")
    if not isinstance(data["version"], str) or not re.fullmatch(r"\d+(?:\.\d+){1,2}", data["version"]):
        raise ValueError("Expected an exact marketing version such as 1.0")
    if data["locale"] != "en-US":
        raise ValueError("Only the existing English (US) localization is managed")
    if not isinstance(data["copyright"], str) or not 1 <= len(data["copyright"]) <= 200:
        raise ValueError("Invalid copyright")
    for key, allowed in (("versionMetadata", VERSION_FIELDS), ("appMetadata", APP_FIELDS)):
        attrs = data[key]
        if not isinstance(attrs, dict) or not attrs or set(attrs) - set(allowed):
            raise ValueError(f"Unexpected or missing fields in {key}")
        for name, value in attrs.items():
            if not isinstance(value, str) or not value.strip() or len(value) > allowed[name]:
                raise ValueError(f"Invalid length or type: {name} (max {allowed[name]})")
            if name.endswith("Url"):
                u = urlsplit(value)
                if u.scheme != "https" or not u.hostname or u.username or u.password or any(c.isspace() for c in value):
                    raise ValueError(f"Expected public HTTPS URL: {name}")
    if not {"description", "promotionalText", "keywords", "supportUrl", "marketingUrl"} <= set(data["versionMetadata"]):
        raise ValueError("Missing version listing field")
    if "privacyPolicyUrl" not in data["appMetadata"]:
        raise ValueError("Missing privacy policy URL")
    keywords = data["versionMetadata"]["keywords"]
    if any(not word or word != word.strip() for word in keywords.split(",")):
        raise ValueError("Keywords must be comma-separated without surrounding spaces")
    if len(keywords.encode("utf-8")) > 100:
        raise ValueError("Keywords exceed conservative 100-byte limit")
    return data


def b64(data):
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode("ascii")


def der_to_raw(der):
    # ECDSA P-256: DER SEQUENCE of two INTEGERs; JWT ES256 uses fixed-width r||s.
    if len(der) < 8 or der[0] != 0x30 or der[1] != len(der) - 2:
        raise ValueError("Unexpected P-256 DER signature")
    pos = 2
    parts = []
    for _ in range(2):
        if pos + 2 > len(der) or der[pos] != 2:
            raise ValueError("Malformed ECDSA integer")
        size = der[pos + 1]
        chunk = der[pos + 2:pos + 2 + size]
        if not 1 <= size <= 33 or len(chunk) != size or chunk[0] & 0x80:
            raise ValueError("Malformed ECDSA integer")
        parts.append(int.from_bytes(chunk, "big").to_bytes(32, "big"))
        pos += 2 + size
    if pos != len(der):
        raise ValueError("Trailing ECDSA data")
    return b"".join(parts)


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


class Apple:
    def __init__(self, issuer, key_id, key_path):
        self.issuer, self.key_id, self.key_path = issuer, key_id, key_path
        self.opener = build_opener(NoRedirect())

    def token(self):
        now = int(time.time())
        header = {"alg": "ES256", "kid": self.key_id, "typ": "JWT"}
        claims = {"iss": self.issuer, "iat": now, "exp": now + 600, "aud": "appstoreconnect-v1"}
        signing_input = ".".join(b64(json.dumps(x, separators=(",", ":")).encode()) for x in (header, claims))
        p = subprocess.run(["openssl", "dgst", "-sha256", "-sign", str(self.key_path)],
                           input=signing_input.encode(), capture_output=True, check=False)
        if p.returncode:
            raise ValueError("Could not sign JWT with configured Apple key")
        return signing_input + "." + b64(der_to_raw(p.stdout))

    def request(self, method, path, payload=None):
        url = path if path.startswith(ORIGIN + "/") else ORIGIN + path
        u = urlsplit(url)
        if u.scheme != "https" or u.netloc != "api.appstoreconnect.apple.com" or not (u.path.startswith("/v1/") or (method == "GET" and u.path.startswith("/v2/appAvailabilities/"))):
            raise ValueError("Unexpected Apple API URL")
        req = Request(url, method=method, data=json.dumps(payload).encode() if payload else None,
                      headers={"Authorization": "Bearer " + self.token(),
                               "Accept": "application/json", "Content-Type": "application/json"})
        try:
            with self.opener.open(req, timeout=45) as response:
                if response.status == 204:
                    return {}
                return json.load(response)
        except HTTPError as e:
            # Do not print headers, tokens, raw responses, or credentials.
            try:
                errors = json.load(e).get("errors", [])
                codes = ", ".join(str(x.get("code", ""))[:100] + (":" + x["source"]["pointer"] if re.fullmatch(r"/data/(?:attributes|relationships)/[A-Za-z0-9_/]+", x.get("source", {}).get("pointer", "")) else "") for x in errors)
            except (ValueError, AttributeError):
                codes = ""
            raise RuntimeError(f"Apple {method} {u.path}: HTTP {e.code} {codes}") from None
        except URLError:
            raise RuntimeError(f"Apple {method} {u.path}: network request failed") from None

    def list(self, path, **params):
        path += "?" + urlencode({"limit": 100, **params})
        result = []
        seen = set()
        while path:
            if path in seen or len(seen) >= 30:
                raise ValueError("Unexpected API pagination")
            seen.add(path)
            body = self.request("GET", path)
            result.extend(body["data"])
            path = body.get("links", {}).get("next")
        return result


def exactly_one(items, label):
    if len(items) != 1:
        raise ValueError(f"Expected one {label}; found {len(items)}. No changes made.")
    return items[0]


def resource_path(item):
    return "/v1/" + item["type"] + "/" + quote(item["id"], safe="")


def state(item):
    a = item["attributes"]
    return a.get("appVersionState") or a.get("state") or a.get("appStoreState")


def resolve_app(api, config):
    global APP_ID
    app = exactly_one([a for a in api.list("/v1/apps", **{"filter[bundleId]": BUNDLE_ID})
                       if a["attributes"]["bundleId"] == BUNDLE_ID], "Good Family app")
    if config["appId"] is not None and str(config["appId"]) != app["id"]:
        raise ValueError("Configured App Store ID does not match the registered bundle")
    APP_ID = app["id"]
    print("Verified Good Family app ID:", APP_ID, flush=True)


def ensure_version(api, config, apply):
    root = "/v1/apps/" + APP_ID
    app = api.request("GET", root)["data"]
    if app["id"] != APP_ID or app["attributes"]["bundleId"] != BUNDLE_ID:
        raise ValueError("Apple app identity mismatch")
    versions = api.list(root + "/appStoreVersions", **{"filter[platform]": "IOS"})
    versions = [v for v in versions if v["attributes"]["platform"] == "IOS"]
    target = config["version"]
    if any(v["attributes"]["versionString"] == target for v in versions):
        return True
    def version_key(value):
        parts = tuple(map(int, value.split(".")))
        return parts + (0,) * (3 - len(parts))
    editable = [v for v in versions if state(v) in EDITABLE]
    # For the initial, unpublished listing only, rename Apple's placeholder draft.
    if len(versions) == len(editable) == 1:
        existing = editable[0]
        build = api.request("GET", resource_path(existing) + "/relationships/build").get("data")
        if build is not None:
            raise ValueError("Existing draft has a selected build; inspect in App Store Connect.")
        if not apply:
            print("Preview: would set initial draft version to", target)
            return False
        api.request("PATCH", resource_path(existing), {"data": {"type": "appStoreVersions", "id": existing["id"],
                    "attributes": {"versionString": target, "releaseType": "MANUAL"}}})
        actual = api.request("GET", resource_path(existing))["data"]["attributes"]
        if actual.get("versionString") != target:
            raise RuntimeError("Draft version read-back mismatch")
        return True
    if any(version_key(v["attributes"]["versionString"]) >= version_key(target) for v in versions):
        raise ValueError("Requested missing version is not newer than existing versions")
    if any(state(v) in EDITABLE or state(v) in {"WAITING_FOR_REVIEW", "IN_REVIEW", "PENDING_DEVELOPER_RELEASE", "PENDING_APPLE_RELEASE", "PROCESSING_FOR_APP_STORE", "WAITING_FOR_EXPORT_COMPLIANCE"} for v in versions):
        raise ValueError("Another iOS version is already in progress; no version created")
    if not apply:
        print(f"Preview: would create editable iOS version {target}; no changes made.")
        return False
    api.request("POST", "/v1/appStoreVersions", {"data": {
        "type": "appStoreVersions",
        "attributes": {"platform": "IOS", "versionString": target, "releaseType": "MANUAL"},
        "relationships": {"app": {"data": {"type": "apps", "id": APP_ID}}}
    }})
    print(f"Created iOS version {target} with manual release.")
    return True


def plan(api, config):
    root = "/v1/apps/" + APP_ID
    app = api.request("GET", root)["data"]
    if app["id"] != APP_ID or app["attributes"]["bundleId"] != BUNDLE_ID:
        raise ValueError("Apple app identity mismatch")
    version = exactly_one([v for v in api.list(root + "/appStoreVersions",
                                              **{"filter[platform]": "IOS", "filter[versionString]": config["version"]})
                           if v["attributes"]["platform"] == "IOS" and v["attributes"]["versionString"] == config["version"]],
                          "matching iOS version")
    if state(version) not in EDITABLE:
        raise ValueError(f"Version is not editable ({state(version)}). No changes made.")
    locale = config["locale"]
    loc = exactly_one([x for x in api.list(resource_path(version) + "/appStoreVersionLocalizations")
                       if x["attributes"]["locale"] == locale], "version localization")
    info = exactly_one([x for x in api.list(root + "/appInfos") if state(x) in EDITABLE], "editable app info")
    info_loc = exactly_one([x for x in api.list(resource_path(info) + "/appInfoLocalizations")
                            if x["attributes"]["locale"] == locale], "app info localization")
    result = []
    for item, desired, allowed_type in ((loc, config["versionMetadata"], "appStoreVersionLocalizations"),
                                          (version, {"copyright": config["copyright"], "releaseType": "MANUAL"}, "appStoreVersions"),
                                          (info_loc, config["appMetadata"], "appInfoLocalizations")):
        if item["type"] != allowed_type:
            raise ValueError("Unexpected resource type")
        changed = {k: v for k, v in desired.items() if item["attributes"].get(k) != v}
        if changed:
            result.append((item, changed))
    return result


def sync(api, config, apply=False):
    if not ensure_version(api, config, apply):
        return
    changes = plan(api, config)
    if not changes:
        print("Listing already matches desired metadata.")
        return
    for item, attrs in changes:
        print(f"{item['type']}: {', '.join(sorted(attrs))}")
    if not apply:
        print("Preview only: no requests to modify Apple were made.")
        return
    # Plan all target resources before the first write. Apple does not support a
    # transaction spanning these resources; a failed subsequent run is safe to retry.
    for item, attrs in changes:
        path = resource_path(item)
        api.request("PATCH", path, {"data": {"type": item["type"], "id": item["id"], "attributes": attrs}})
        actual = api.request("GET", path)["data"]["attributes"]
        if any(actual.get(k) != v for k, v in attrs.items()):
            raise RuntimeError(f"Read-back did not match {item['type']}; inspect Apple and rerun.")
        print(f"Verified {item['type']} update.")
    print("Metadata synchronized. No build, review submission or release was performed.")


def prepare_app_info(api):
    root = "/v1/apps/" + APP_ID
    info = exactly_one([x for x in api.list(root + "/appInfos") if state(x) in EDITABLE], "editable app info")
    path = resource_path(info)
    category = api.request("GET", path + "/primaryCategory").get("data")
    if not category or category["id"] != "UTILITIES":
        api.request("PATCH", path, {"data":{"type":"appInfos","id":info["id"],
                    "relationships":{"primaryCategory":{"data":{"type":"appCategories","id":"UTILITIES"}}}}})
    if api.request("GET", path + "/primaryCategory")["data"]["id"] != "UTILITIES":
        raise RuntimeError("Category read-back mismatch")
    print("Verified Utilities category.")
    rating = api.request("GET", path + "/ageRatingDeclaration")["data"]
    desired = {"parentalControls": True}
    for name in ("advertising", "gambling", "lootBox", "messagingAndChat", "ageAssurance",
                 "sharedLocation", "healthOrWellnessTopics", "datingAndRelationships", "socialMedia", "socialMediaAgeRestricted", "unrestrictedWebAccess", "userGeneratedContent"):
        desired[name] = False
    for name in ("alcoholTobaccoOrDrugUseOrReferences", "contests", "gamblingSimulated",
                 "gunsOrOtherWeapons", "medicalOrTreatmentInformation", "profanityOrCrudeHumor",
                 "sexualContentGraphicAndNudity", "sexualContentOrNudity", "horrorOrFearThemes", "matureOrSuggestiveThemes",
                 "violenceCartoonOrFantasy", "violenceRealisticProlongedGraphicOrSadistic", "violenceRealistic"):
        desired[name] = "NONE"
    # Only modify attributes actually exposed by this API schema; no rating overrides.
    desired = {k: v for k, v in desired.items() if k in rating["attributes"]}
    changed = {k: v for k, v in desired.items() if rating["attributes"].get(k) != v}
    if changed:
        api.request("PATCH", resource_path(rating), {"data":{"type":"ageRatingDeclarations",
                    "id":rating["id"],"attributes":changed}})
    actual = api.request("GET", path + "/ageRatingDeclaration")["data"]["attributes"]
    if any(actual.get(k) != v for k, v in desired.items()):
        raise RuntimeError("Age rating read-back mismatch")
    print("Verified supported age-rating content fields; review Apple's resulting rating.")

def prepare_review(api, config):
    """Prepare draft review notes/contact and attach an already processed matching build."""
    root = "/v1/apps/" + APP_ID
    version = exactly_one([v for v in api.list(root + "/appStoreVersions", **{"filter[platform]": "IOS", "filter[versionString]": config["version"]})
                           if v["attributes"]["versionString"] == config["version"]], "review version")
    if state(version) not in EDITABLE:
        raise ValueError("Review version is not editable")
    path = resource_path(version)
    try:
        detail = api.request("GET", path + "/appStoreReviewDetail").get("data")
    except RuntimeError as e:
        if "HTTP 404" not in str(e):
            raise
        detail = None
    attrs = {"notes": META_PATH.with_name("review-notes.md").read_text(encoding="utf-8").strip(),
             "demoAccountRequired": False}
    contact_fields = ("contactFirstName", "contactLastName", "contactPhone", "contactEmail")
    current = detail["attributes"] if detail else {}
    missing = [k for k in contact_fields if not current.get(k)]
    if missing:
        # Reuse the owner's existing Good Pixel review contact rather than publish it in Git.
        try:
            source = exactly_one([a for a in api.list("/v1/apps", **{"filter[bundleId]":"com.phillipfisher.goodpixel"})
                                  if a["attributes"]["bundleId"] == "com.phillipfisher.goodpixel"], "Good Pixel source")
            for v in api.list(resource_path(source) + "/appStoreVersions", **{"filter[platform]": "IOS"}):
                try:
                    old = api.request("GET", resource_path(v) + "/appStoreReviewDetail").get("data")
                except RuntimeError:
                    continue
                if old and all(old["attributes"].get(k) for k in contact_fields):
                    attrs.update({k: old["attributes"][k] for k in missing})
                    break
        except (RuntimeError, ValueError, KeyError):
            print("Review contact must be checked manually; no contact values logged.")
    if detail:
        changed = {k: v for k, v in attrs.items() if current.get(k) != v}
        if changed:
            api.request("PATCH", resource_path(detail), {"data":{"type":"appStoreReviewDetails","id":detail["id"],"attributes":changed}})
    else:
        api.request("POST", "/v1/appStoreReviewDetails", {"data":{"type":"appStoreReviewDetails","attributes":attrs,
                    "relationships":{"appStoreVersion":{"data":{"type":"appStoreVersions","id":version["id"]}}}}})
    actual = api.request("GET", path + "/appStoreReviewDetail")["data"]["attributes"]
    if any(actual.get(k) != v for k, v in attrs.items()):
        raise RuntimeError("Review detail read-back mismatch")
    print("Verified review notes and demo-account setting; contact completeness:",
          all(actual.get(k) for k in contact_fields))
    attach_build(api, config)
    print("Nothing submitted for review or public release.")


def attach_build(api, config):
    """Attach only a processed build from the exact iOS prerelease version."""
    root = "/v1/apps/" + APP_ID
    v = exactly_one([v for v in api.list(root + "/appStoreVersions", **{"filter[platform]":"IOS","filter[versionString]":config["version"]})
                     if v["attributes"]["versionString"] == config["version"]], "editable listing version")
    if state(v) not in EDITABLE:
        raise ValueError("Build cannot be selected on non-editable listing")
    path = resource_path(v)
    selected = api.request("GET", path + "/relationships/build").get("data")
    if selected:
        print("Existing selected build retained:", selected["id"], flush=True)
        return True
    prereleases = api.list("/v1/preReleaseVersions", **{"filter[app]":APP_ID,"filter[platform]":"IOS","filter[version]":config["version"]})
    prereleases = [p for p in prereleases if p["attributes"].get("version") == config["version"] and p["attributes"].get("platform") == "IOS"]
    if not prereleases:
        print("No matching iOS prerelease version yet.", flush=True)
        return False
    prerelease = exactly_one(prereleases, "matching iOS prerelease version")
    builds = api.list("/v1/builds", **{"filter[app]":APP_ID,"filter[preReleaseVersion]":prerelease["id"],
                                       "filter[processingState]":"VALID","filter[expired]":"false","sort":"-uploadedDate"})
    valid = [b for b in builds if b["attributes"].get("processingState") == "VALID" and not b["attributes"].get("expired")
             and b["attributes"].get("buildAudienceType") != "INTERNAL_ONLY"]
    if not valid:
        print("No processed matching build yet.", flush=True)
        return False
    # Recheck immediately before attaching, preserving a manual selection.
    if api.request("GET", path + "/relationships/build").get("data"):
        print("An existing selection appeared; retained.")
        return True
    api.request("PATCH", path + "/relationships/build", {"data":{"type":"builds","id":valid[0]["id"]}})
    if (api.request("GET", path + "/relationships/build").get("data") or {}).get("id") != valid[0]["id"]:
        raise RuntimeError("Selected build read-back mismatch")
    print("Selected processed build:", valid[0]["attributes"].get("version"), flush=True)
    return True



def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("mode", choices=["validate", "preview", "apply", "attach"])
    parser.add_argument("--file", type=Path, default=META_PATH)
    parser.add_argument("--wait-minutes", type=int, default=0)
    args = parser.parse_args()
    config = validate(json.loads(args.file.read_text(encoding="utf-8")))
    if args.mode == "validate":
        print("Listing metadata valid.")
        return
    names = ("APP_STORE_CONNECT_ISSUER_ID", "APP_STORE_CONNECT_KEY_ID", "APP_STORE_CONNECT_PRIVATE_KEY")
    values = [os.environ.get(n, "") for n in names]
    if not all(values):
        raise ValueError("Missing required App Store Connect Actions secrets")
    issuer, key_id, private = values
    if not re.fullmatch(r"[A-Za-z0-9]+", key_id) or not re.fullmatch(r"[0-9a-fA-F-]{36}", issuer):
        raise ValueError("Invalid Apple API credential identifiers")
    with tempfile.TemporaryDirectory() as directory:
        key = Path(directory) / "AuthKey.p8"
        key.write_text(private.replace("\r", "").strip() + "\n", encoding="utf-8")
        key.chmod(0o600)
        api = Apple(issuer, key_id, key)
        resolve_app(api, config)
        if args.mode == "attach":
            if not 0 <= args.wait_minutes <= 60:
                raise ValueError("Wait minutes must be 0–60")
            until = time.monotonic() + args.wait_minutes * 60
            while True:
                if attach_build(api, config):
                    return
                if time.monotonic() >= until:
                    raise RuntimeError("No eligible processed build; rerun metadata after Apple processing.")
                time.sleep(60)
        sync(api, config, apply=args.mode == "apply")
        if args.mode == "apply":
            problems = []
            for action in (lambda: prepare_review(api, config), lambda: prepare_app_info(api)):
                try:
                    action()
                except (RuntimeError, ValueError, KeyError) as e:
                    print("Release preparation needs attention:", e, flush=True)
                    problems.append(str(e))
            if problems:
                raise RuntimeError("Some required listing fields could not be verified; see preceding messages.")


if __name__ == "__main__":
    try:
        main()
    except (ValueError, RuntimeError, OSError, KeyError) as e:
        raise SystemExit(f"Listing sync failed: {e}") from None


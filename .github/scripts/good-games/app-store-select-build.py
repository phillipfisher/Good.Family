#!/usr/bin/env python3
"""Select an operator-verified exact TestFlight build and verify reviewed screenshots.

Only an explicitly requested, valid, unexpired, App Store-eligible build from
the exact app/platform/marketing version can replace an existing draft selection.
Never submit, release, modify credentials, or delete media.
"""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import tempfile


def load_module(name, filename):
    spec = importlib.util.spec_from_file_location(name, Path(__file__).with_name(filename))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


listing = load_module("listing", "app-store-listing.py")
assets = load_module("store_assets", "app-store-assets.py")


def eligible(build):
    a = build["attributes"]
    return a.get("processingState") == "VALID" and a.get("expired") is False and a.get("buildAudienceType") != "INTERNAL_ONLY"


def select_exact(api, config, expected, apply):
    root = "/v1/apps/" + listing.APP_ID
    app = api.request("GET", root)["data"]
    if app["id"] != listing.APP_ID or app["attributes"]["bundleId"] != config["bundleId"]:
        raise ValueError("App identity mismatch")
    version = listing.exactly_one([v for v in api.list(root + "/appStoreVersions", **{"filter[platform]":"IOS","filter[versionString]":config["version"]})
        if v["attributes"].get("platform") == "IOS" and v["attributes"].get("versionString") == config["version"]], "exact iOS listing")
    if listing.state(version) not in listing.EDITABLE:
        raise ValueError("The exact listing is not editable. No selection changed.")
    print(f"Verified editable iOS {config['version']} listing ({listing.state(version)}); ID: {version['id']}", flush=True)
    prerelease = listing.exactly_one([p for p in api.list("/v1/preReleaseVersions", **{"filter[app]":listing.APP_ID,"filter[platform]":"IOS","filter[version]":config["version"]})
        if p["attributes"].get("platform") == "IOS" and p["attributes"].get("version") == config["version"]], "exact iOS prerelease")
    builds = api.list("/v1/builds", **{"filter[app]":listing.APP_ID,"filter[preReleaseVersion]":prerelease["id"],"sort":"-uploadedDate"})
    for b in builds:
        a = b["attributes"]
        print(f"TestFlight {config['version']} ({a.get('version')}): {a.get('processingState')}, expired={a.get('expired')}, audience={a.get('buildAudienceType')}, uploaded={a.get('uploadedDate')}", flush=True)
    target = listing.exactly_one([b for b in builds if b["attributes"].get("version") == expected], "explicitly verified TestFlight build")
    if not eligible(target):
        raise ValueError("Requested TestFlight build is not a valid unexpired App Store-eligible build")
    # Never silently choose an older build when another non-expired candidate was uploaded later.
    newest = next((b for b in builds if b["attributes"].get("expired") is not True and b["attributes"].get("buildAudienceType") != "INTERNAL_ONLY" and b["attributes"].get("processingState") not in ("FAILED","INVALID")), None)
    if newest is None or newest["id"] != target["id"]:
        raise ValueError("A newer TestFlight candidate exists. Check its signed delivery and tests before selecting it.")
    path = listing.resource_path(version) + "/relationships/build"
    prior = api.request("GET", path).get("data")
    if prior:
        old = api.request("GET", "/v1/builds/" + listing.quote(prior["id"], safe=""))["data"]
        print("Previously selected build:", old["attributes"].get("version"), flush=True)
    else:
        print("No previously selected build.", flush=True)
    if not apply:
        print(f"Preview: would select {config['version']} ({expected}); no writes.", flush=True)
        return
    if (prior or {}).get("id") != target["id"]:
        if api.request("GET", path).get("data") != prior:
            raise RuntimeError("Build selection changed during preflight. No overwrite.")
        api.request("PATCH", path, {"data":{"type":"builds","id":target["id"]}})
    actual = api.request("GET", path).get("data") or {}
    if actual.get("id") != target["id"]:
        raise RuntimeError("Build selection read-back mismatch")
    verified = api.request("GET", "/v1/builds/" + listing.quote(actual["id"],safe=""))["data"]
    if verified["attributes"].get("version") != expected or not eligible(verified):
        raise RuntimeError("Selected build read-back is not the requested valid build")
    print(f"Verified selected App Store build: {config['version']} ({expected})", flush=True)
    print("No review submitted or public release performed.", flush=True)


def reviewed_assets(config):
    selected = json.loads((assets.ROOT / "screenshot-selection.json").read_text())
    if selected["version"] != config["version"]:
        raise ValueError("Reviewed screenshot selection has a different listing version")
    images = assets.load_assets()
    expected = {e["path"]:e["sha256"] for e in selected["screenshots"]}
    actual = {str(a["path"].relative_to(assets.ROOT)).replace(os.sep,"/"):hashlib.sha256(a["content"]).hexdigest() for a in images}
    if actual != expected:
        raise ValueError("Reviewed screenshot hashes or filenames do not match checked-in assets")
    print(f"Verified {len(images)} reviewed screenshot hashes; capture source {selected['sourceSha']}.", flush=True)
    return images


def main():
    p=argparse.ArgumentParser()
    p.add_argument("--expected-build", required=True)
    p.add_argument("--apply", action="store_true")
    p.add_argument("--verify-screenshots", action="store_true")
    args=p.parse_args()
    if not re.fullmatch(r"[0-9]+(?:\.[0-9]+){0,2}",args.expected_build):
        raise ValueError("Expected build number must be explicit")
    config=listing.validate(json.loads(listing.META_PATH.read_text()))
    images=reviewed_assets(config) if args.verify_screenshots else []
    with tempfile.TemporaryDirectory() as d:
        key=Path(d)/"AuthKey.p8"
        key.write_text(os.environ["APP_STORE_CONNECT_PRIVATE_KEY"].replace("\r","").strip()+"\n")
        key.chmod(0o600)
        api=listing.Apple(os.environ["APP_STORE_CONNECT_ISSUER_ID"],os.environ["APP_STORE_CONNECT_KEY_ID"],key)
        listing.resolve_app(api,config)
        select_exact(api,config,args.expected_build,args.apply)
        if args.verify_screenshots:
            assets.listing.APP_ID=listing.APP_ID
            assets.sync(api,config,images,args.apply)


if __name__=="__main__":
    try: main()
    except (ValueError,RuntimeError,OSError,KeyError) as e:
        raise SystemExit(f"Release selection failed: {e}") from None

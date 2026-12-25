#!/usr/bin/env python3
"""Verify commerce readiness; initialize a missing price as free on an unpublished app only."""
import json
import os
from pathlib import Path
import importlib.util
import tempfile
from decimal import Decimal

spec = importlib.util.spec_from_file_location("listing", Path(__file__).with_name("app-store-listing.py"))
listing = importlib.util.module_from_spec(spec)
spec.loader.exec_module(listing)


def rel(kind, ident):
    return {"data":{"type":kind,"id":ident}}


def missing_ok(api, path):
    try:
        return api.request("GET", path).get("data")
    except RuntimeError as e:
        if "HTTP 404" not in str(e):
            raise
        return None


def free_price(api, config):
    root = "/v1/apps/" + listing.APP_ID
    schedule = missing_ok(api, root + "/appPriceSchedule")
    # Apple may return a placeholder schedule with no configured base territory
    # and a 404 on manualPrices. Treat only that confirmed empty case as absent.
    if schedule:
        path = listing.resource_path(schedule)
        manual = missing_ok(api, path + "/manualPrices?limit=1")
        if not manual:
            base = missing_ok(api, path + "/baseTerritory")
            if base:
                raise ValueError("Price schedule has a base territory but no readable manual prices; no overwrite")
            schedule = None
    # Never overwrite an existing price schedule. Initial free price only.
    if not schedule:
        versions = api.list(root + "/appStoreVersions", **{"filter[platform]":"IOS"})
        if not versions or any(listing.state(v) not in listing.EDITABLE for v in versions):
            raise ValueError("No schedule, but app is not confirmed unpublished")
        price = listing.exactly_one([p for p in api.list(root + "/appPricePoints", **{"filter[territory]":"USA"})
                                     if Decimal(p["attributes"]["customerPrice"]) == 0], "USA free price point")
        tempid = "${new-free-price}"
        api.request("POST", "/v1/appPriceSchedules", {"data":{"type":"appPriceSchedules","relationships":{
            "app":rel("apps",listing.APP_ID), "baseTerritory":rel("territories","USA"),
            "manualPrices":{"data":[{"type":"appPrices","id":tempid}]}}},
            "included":[{"type":"appPrices","id":tempid,"attributes":{"startDate":None,"endDate":None},
                         "relationships":{"appPricePoint":rel("appPricePoints",price["id"])}}]})
        schedule = api.request("GET", root + "/appPriceSchedule")["data"]
        print("Initialized missing price schedule as free, base territory USA.", flush=True)
    # Request price point details via included relationships; reject incomplete readback.
    url = listing.resource_path(schedule) + "/manualPrices?include=appPricePoint&limit=50"
    seen = set()
    prices = []
    while url:
        if url in seen or len(seen) > 30:
            raise ValueError("Unexpected price pagination")
        seen.add(url)
        body = api.request("GET",url)
        point_by_id = {p["id"]:p["attributes"]["customerPrice"] for p in body.get("included",[]) if p["type"]=="appPricePoints"}
        for p in body["data"]:
            identifier = p.get("relationships",{}).get("appPricePoint",{}).get("data",{}).get("id")
            if identifier not in point_by_id:
                raise ValueError("Cannot verify a manual price point")
            prices.append(Decimal(point_by_id[identifier]))
        url = body.get("links",{}).get("next")
    if not prices or any(p != 0 for p in prices):
        raise ValueError("Existing price schedule is empty or contains a non-free price; inspect manually. No overwrite.")
    print("Verified all configured manual price points are free.", flush=True)


def availability(api):
    root = "/v1/apps/" + listing.APP_ID
    info = missing_ok(api, root + "/appAvailabilityV2")
    if not info:
        raise ValueError("No availability configured; choose territories in App Store Connect")
    territories = api.list("/v2/appAvailabilities/" + listing.quote(info["id"], safe="") + "/territoryAvailabilities")
    count = sum(t["attributes"].get("available") is True for t in territories)
    print(f"Existing availability: {count} of {len(territories)} territories enabled. No changes made.", flush=True)
    if not count:
        raise ValueError("No enabled territories; select intended availability manually.")
    app = api.request("GET", root)["data"]
    print("Content rights declaration present:", bool(app["attributes"].get("contentRightsDeclaration")), flush=True)
    print("App Privacy disclosures, legal declarations and final submission require owner verification.", flush=True)


def main():
    config = listing.validate(json.loads(listing.META_PATH.read_text()))
    with tempfile.TemporaryDirectory() as d:
        key = Path(d) / "AuthKey.p8"
        key.write_text(os.environ["APP_STORE_CONNECT_PRIVATE_KEY"].replace("\r","").strip()+"\n")
        key.chmod(0o600)
        api = listing.Apple(os.environ["APP_STORE_CONNECT_ISSUER_ID"],os.environ["APP_STORE_CONNECT_KEY_ID"],key)
        listing.resolve_app(api,config)
        failures = []
        for action in (lambda: free_price(api,config),lambda: availability(api)):
            try:
                action()
            except (ValueError, RuntimeError, KeyError) as e:
                print("Readiness item:", e, flush=True)
                failures.append(str(e))
        if failures:
            raise RuntimeError("One or more commerce readiness items need attention.")


if __name__ == "__main__":
    try:
        main()
    except (ValueError, RuntimeError, OSError, KeyError) as e:
        raise SystemExit(f"Readiness check: {e}") from None

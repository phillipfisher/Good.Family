#!/usr/bin/env bash
# Installs the simulator build, launches it and checks that it stays alive and created its shared store.
set -euo pipefail
# macOS has no timeout command. A stuck simulator must fail the job, not block it.
limit() { perl -e 'alarm shift; exec @ARGV' "$@"; }
step() { echo "== $(date +%T) $*"; }
cd "$(dirname "$0")/.."
id=com.phillipfisher.goodfamily
group=group.com.phillipfisher.goodgames
app=$(find src/Good.Family.App/bin/Debug -name '*.app' -path '*iossimulator*' -maxdepth 5 | head -1)
mkdir -p artifacts/ios
read -r runtime type < <(xcrun simctl list runtimes ios available -j | SDK=$(xcrun --sdk iphonesimulator --show-sdk-version) python3 -c '
import json, os, re, sys
runtimes = json.load(sys.stdin)["runtimes"]
r = next((r for r in runtimes if r["version"].startswith(os.environ["SDK"])), runtimes[-1])
print(r["identifier"], [d["identifier"] for d in r["supportedDeviceTypes"] if re.fullmatch(r"iPhone \d+( Pro)?", d["name"])][-1])')
step "$runtime $type"
sim=$(xcrun simctl create GoodFamilySmoke "$type" "$runtime")
trap 'xcrun simctl delete "$sim"' EXIT
step boot
limit 420 xcrun simctl bootstatus "$sim" -b
limit 120 xcrun simctl install "$sim" "$app"
limit 120 xcrun simctl launch "$sim" "$id"
sleep 20
limit 120 xcrun simctl io "$sim" screenshot artifacts/ios/home.png
xcrun simctl spawn "$sim" launchctl list | grep "$id" || { echo "::error::The app is not running"; exit 1; }
container=$(xcrun simctl get_app_container "$sim" "$id" "$group")
find "$container" -name 'family.db' | grep . || { echo "::error::No shared store in the App Group"; exit 1; }

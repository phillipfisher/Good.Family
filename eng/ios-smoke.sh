#!/usr/bin/env bash
# Installs the simulator build, launches it and checks that it stays alive and created its shared store.
set -euo pipefail
cd "$(dirname "$0")/.."
id=com.phillipfisher.goodfamily
group=group.com.phillipfisher.goodgames
app=$(find src/Good.Family.App/bin/Debug -name '*.app' -path '*iossimulator*' -maxdepth 5 | head -1)
mkdir -p artifacts/ios
ditto -c -k --keepParent "$app" "artifacts/ios/GoodFamily-simulator.zip"
read -r runtime type < <(xcrun simctl list runtimes ios available -j | python3 -c '
import json, sys
r = json.load(sys.stdin)["runtimes"][-1]
print(r["identifier"], [d["identifier"] for d in r["supportedDeviceTypes"] if d["productFamily"] == "iPhone"][-1])')
sim=$(xcrun simctl create GoodFamilySmoke "$type" "$runtime")
trap 'xcrun simctl delete "$sim"' EXIT
xcrun simctl bootstatus "$sim" -b
xcrun simctl install "$sim" "$app"
xcrun simctl launch "$sim" "$id"
sleep 20
xcrun simctl io "$sim" screenshot artifacts/ios/home.png
xcrun simctl spawn "$sim" launchctl list | grep "$id" || { echo "::error::The app is not running"; exit 1; }
container=$(xcrun simctl get_app_container "$sim" "$id" "$group")
find "$container" -name 'family.db' | grep . || { echo "::error::No shared store in the App Group"; exit 1; }

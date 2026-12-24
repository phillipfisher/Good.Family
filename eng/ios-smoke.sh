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
xcrun simctl list runtimes ios available -j >/dev/null # The first call can answer before every device type is known.
read -r runtime type < <(SDK=$(xcrun --sdk iphonesimulator --show-sdk-version) python3 -c '
import json, os, re, subprocess, sys, time
for attempt in range(12):
    runtimes = json.loads(subprocess.check_output(["xcrun", "simctl", "list", "runtimes", "ios", "available", "-j"]))["runtimes"]
    runtimes.sort(key=lambda r: not r["version"].startswith(os.environ["SDK"]))
    for r in runtimes[:1]:
        phones = [(int(m[1]), d["identifier"]) for d in r["supportedDeviceTypes"] if (m := re.fullmatch(r"iPhone (\d+)e?( Pro| Pro Max| Plus)?", d["name"]))]
        if phones:
            print(r["identifier"], max(phones)[1])
            sys.exit()
        print(r["identifier"], "lists only", [d["name"] for d in r["supportedDeviceTypes"]], file=sys.stderr)
    time.sleep(10)
sys.exit("No regular iPhone simulator is available.")')
step "$runtime $type"
sim=$(xcrun simctl create GoodFamilySmoke "$type" "$runtime")
trap 'xcrun simctl delete "$sim"' EXIT
step boot
limit 420 xcrun simctl bootstatus "$sim" -b
limit 480 xcrun simctl install "$sim" "$app"
limit 480 xcrun simctl launch "$sim" "$id"
sleep 20
limit 480 xcrun simctl io "$sim" screenshot artifacts/ios/home.png
xcrun simctl spawn "$sim" launchctl list | grep "$id" || { echo "::error::The app is not running"; exit 1; }
container=$(xcrun simctl get_app_container "$sim" "$id" "$group")
find "$container" -name 'family.db' | grep . || { echo "::error::No shared store in the App Group"; exit 1; }

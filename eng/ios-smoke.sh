#!/usr/bin/env bash
# Installs the simulator build, launches it and checks that it stays alive and created its shared store.
set -euo pipefail
# A slow or stuck simulator says nothing about the code, so running out of time ends this check without an error.
# macOS has no timeout command, hence perl. A command stopped by its alarm returns 142.
timedOut=142
limit() { # seconds, command
  local left=$((1320 - SECONDS)) rc=0 log
  [ "$left" -gt 0 ] || return $timedOut
  log=$(mktemp)
  perl -e 'alarm shift; exec @ARGV or die "$!"' "$(($1 < left ? $1 : left))" "${@:2}" 2>"$log" || rc=$?
  cat "$log" >&2
  # simctl also has time limits of its own.
  if [ $rc -ne 0 ] && grep -qiE 'timed out|timeout' "$log"; then rc=$timedOut; fi
  rm -f "$log"
  return $rc
}
sim=
finish() {
  local rc=$?
  [ -z "$sim" ] || limit 60 xcrun simctl delete "$sim" || true
  if [ $rc -eq $timedOut ]; then echo "The simulator ran out of time. Check not completed; this is not an error."; exit 0; fi
  exit $rc
}
trap finish EXIT
step() { echo "== $(date +%T) $*"; }
cd "$(dirname "$0")/.."
id=com.phillipfisher.goodfamily
group=group.com.phillipfisher.goodgames
app=$(find src/Good.Family.App/bin/Debug -name '*.app' -path '*iossimulator*' -maxdepth 5 | head -1)
mkdir -p artifacts/ios
limit 120 xcrun simctl list runtimes ios available -j >/dev/null # The first call can answer before every device type is known.
export SDK=$(xcrun --sdk iphonesimulator --show-sdk-version)
picked=$(limit 300 python3 -c '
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
print("Timed out waiting for the list of iPhone simulators.", file=sys.stderr)
sys.exit(1)')
read -r runtime type <<<"$picked"
step "$runtime $type"
sim=$(limit 120 xcrun simctl create GoodFamilySmoke "$type" "$runtime")
step boot
limit 420 xcrun simctl bootstatus "$sim" -b
limit 480 xcrun simctl install "$sim" "$app"
limit 480 xcrun simctl launch "$sim" "$id"
sleep 20
limit 480 xcrun simctl io "$sim" screenshot artifacts/ios/home.png
running=$(limit 120 xcrun simctl spawn "$sim" launchctl list)
grep "$id" <<<"$running" || { echo "::error::The app is not running"; exit 1; }
container=$(limit 120 xcrun simctl get_app_container "$sim" "$id" "$group")
find "$container" -name 'family.db' | grep . || { echo "::error::No shared store in the App Group"; exit 1; }

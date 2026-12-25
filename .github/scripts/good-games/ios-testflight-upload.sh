#!/usr/bin/env bash
set -euo pipefail
export APP_BUNDLE_ID=com.phillipfisher.goodfamily APPLE_TEAM_ID=567HC2Y925 APP_GROUP_ID=group.com.phillipfisher.goodgames
source .github/scripts/good-games/ios-release-setup.sh maui-ios maui-android
envfile=$(mktemp)
trap 'rm -f "$envfile"' EXIT
read_values() {
  while IFS='=' read -r k v; do
    case "$k" in APP_VERSION|APP_BUILD_NUMBER|SIGNING_IDENTITY|PROFILE_UUID) export "$k=$v";; esac
  done < "$envfile"
}
GITHUB_ENV="$envfile" python3 .github/scripts/ios-version.py
read_values
GITHUB_ENV="$envfile" bash .github/scripts/ios-signing.sh
read_values
dotnet publish src/Good.Family.App/Good.Family.App.csproj -f net11.0-ios -c Release \
  -p:RuntimeIdentifier=ios-arm64 -p:ArchiveOnBuild=true -p:BuildIpa=true \
  "-p:ApplicationVersion=$APP_BUILD_NUMBER" "-p:CodesignKey=$SIGNING_IDENTITY" \
  "-p:CodesignProvision=$PROFILE_UUID" "-p:CodesignKeychain=$RUNNER_TEMP/goodfamily-signing/signing.keychain-db"
python3 .github/scripts/ios-verify-ipa.py
bash .github/scripts/ios-upload.sh
python3 - <<'PY'
import json, os, pathlib
data = {"app": "Good Family", "bundleId": os.environ["APP_BUNDLE_ID"], "version": os.environ["APP_VERSION"],
        "build": os.environ["APP_BUILD_NUMBER"], "commit": os.environ["GITHUB_SHA"], "upload": "accepted",
        "reviewSubmitted": False, "releasePerformed": False}
pathlib.Path("artifacts/ios/delivery.json").write_text(json.dumps(data, indent=2) + "\n")
PY
printf 'Uploaded Good Family %s (%s) to TestFlight. Apple processing is separate.\n' "$APP_VERSION" "$APP_BUILD_NUMBER" >> "$GITHUB_STEP_SUMMARY"

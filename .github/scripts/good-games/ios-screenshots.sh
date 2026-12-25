#!/usr/bin/env bash
# Good Family's adapter for the shared Screenshot Maker (Good.Games docs/APPLE-WORKFLOWS.md).
# Needs CAPTURE_DEVICE (iphone or ipad-13) and CAPTURE_DIR. Uses no Apple account, signing or secrets.
set -euo pipefail
: "${CAPTURE_DEVICE:?}" "${CAPTURE_DIR:?}"
here=.github/scripts/good-games
work=${RUNNER_TEMP:-$(mktemp -d)}/goodfamily-capture
mkdir -p "$work" "$CAPTURE_DIR"
export DOTNET_NOLOGO=true DOTNET_CLI_TELEMETRY_OPTOUT=true

echo "::group::.NET SDK, workload and matching Xcode"
export DOTNET_ROOT=$work/dotnet PATH=$work/dotnet:$PATH
curl -fsSL --retry 3 https://dot.net/v1/dotnet-install.sh -o "$work/dotnet-install.sh"
bash "$work/dotnet-install.sh" --jsonfile global.json --install-dir "$DOTNET_ROOT" --no-path
# The Android workload is only there because restore covers every target framework.
dotnet workload install maui-ios maui-android
ios=$(ls -d "$DOTNET_ROOT"/packs/Microsoft.iOS.Sdk.net11.0_* | sed 's/.*_//' | sort -V | tail -n 1)
export DEVELOPER_DIR=/Applications/Xcode_$ios.app/Contents/Developer
[ -d "$DEVELOPER_DIR" ] || { echo "::error::The iOS workload $ios needs Xcode $ios, which this runner does not have"; ls -d /Applications/Xcode*.app; exit 1; }
xcodebuild -version
echo "::endgroup::"

echo "::group::Capture tools"
# The versions that Good Pixel's capture proved on this runner.
node=$(ls -d "${RUNNER_TOOL_CACHE:-/none}"/node/24.*/arm64/bin 2>/dev/null | sort -V | tail -n 1 || true)
[ -z "$node" ] || export PATH=$node:$PATH
[ "$(node -p 'process.versions.node.split(".")[0]')" -ge 24 ] || { echo "::error::Appium needs Node.js 24"; exit 1; }
export APPIUM_HOME=$work/appium APPIUM_BIN=$work/tools/node_modules/.bin/appium
npm install --no-fund --no-audit --prefix "$work/tools" appium@3.9.1
"$APPIUM_BIN" driver install xcuitest@12.22.8
echo "::endgroup::"

echo "::group::Release build for the simulator"
# Release, because debug builds also list the Good.Frame sample games. Ad-hoc signing keeps the App Group.
dotnet build src/Good.Family.App -f net11.0-ios -c Release -p:RuntimeIdentifier=iossimulator-arm64 \
  -p:CodesignKey=- -p:CodesignRequireProvisioningProfile=false
dotnet build tools/StoreScreenshots -c Release -o "$work/store"
echo "::endgroup::"

export APP_PATH=$PWD/src/Good.Family.App/bin/Release/net11.0-ios/iossimulator-arm64/Good.Family.App.app
export STORE_TOOL=$work/store/StoreScreenshots.dll
python3 "$here/capture.py"

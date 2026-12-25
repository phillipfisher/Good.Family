#!/usr/bin/env bash
# Source this file so the SDK and Xcode environment also reach the build.
set -euo pipefail
export DOTNET_NOLOGO=true DOTNET_CLI_TELEMETRY_OPTOUT=true
export DOTNET_ROOT="$RUNNER_TEMP/goodfamily-release-dotnet"
export PATH="$DOTNET_ROOT:$PATH"
mkdir -p "$DOTNET_ROOT"
curl -fsSL --retry 3 https://dot.net/v1/dotnet-install.sh -o "$RUNNER_TEMP/goodfamily-dotnet-install.sh"
bash "$RUNNER_TEMP/goodfamily-dotnet-install.sh" --jsonfile global.json --install-dir "$DOTNET_ROOT" --no-path
dotnet workload install "$@"
if [[ "$(uname -s)" == Darwin ]]; then
  ios=$(ls -d "$DOTNET_ROOT"/packs/Microsoft.iOS.Sdk.net11.0_* | sed 's/.*_//' | sort -V | tail -n 1)
  export DEVELOPER_DIR="/Applications/Xcode_$ios.app/Contents/Developer"
  test -d "$DEVELOPER_DIR"
  xcodebuild -version
fi

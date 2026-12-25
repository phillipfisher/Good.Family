#!/usr/bin/env bash
set -euo pipefail
export APP_BUNDLE_ID=com.phillipfisher.goodfamily
python3 .github/scripts/ios-version.py
source .github/scripts/good-games/ios-release-setup.sh maui-android
for p in tests/*.Tests; do
  dotnet test --project "$p" -c Release
done

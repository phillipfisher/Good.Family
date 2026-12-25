#!/usr/bin/env bash
set -euo pipefail
mode=preview
if [[ "$APPLY_CHANGES" == true ]]; then mode=apply; fi
python3 .github/scripts/good-games/app-store-listing.py "$mode"
if [[ "$UPLOAD_SCREENSHOTS" == true ]]; then
  test "$mode" = apply
  python3 .github/scripts/good-games/app-store-assets.py apply
fi

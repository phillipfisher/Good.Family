#!/usr/bin/env bash
set -euo pipefail
: "${APP_STORE_VERSION:?}"
python3 - <<'PY'
import json, os, xml.etree.ElementTree as ET
from pathlib import Path
v = ET.parse("src/Good.Family.App/Good.Family.App.csproj").findtext("./PropertyGroup/ApplicationDisplayVersion")
assert v == os.environ["APP_STORE_VERSION"] == json.loads(Path("appstore/listing.json").read_text())["version"], "Version mismatch"
assert Path("appstore/review-notes.md").read_text().strip(), "Review notes required"
PY
python3 .github/scripts/good-games/app-store-listing.py validate
if [[ "$UPLOAD_SCREENSHOTS" == true ]]; then
  python3 .github/scripts/good-games/app-store-assets.py validate
fi

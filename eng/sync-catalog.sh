#!/usr/bin/env bash
# The bundled catalog is a copy of Good.Frame's official one at the commit in catalog/good-frame.ref.
# To update it, put the new Good.Frame commit in that file and run this script. Never edit the copy by hand.
#   eng/sync-catalog.sh          copies the catalog and its schema
#   eng/sync-catalog.sh --check  fails if the copies differ from the pinned commit; only mentions a newer official catalog
set -euo pipefail
cd "$(dirname "$0")/.."
ref=$(tr -d '[:space:]' < catalog/good-frame.ref)
[[ "$ref" =~ ^[0-9a-f]{40}$ ]] || { echo "catalog/good-frame.ref must hold a full commit SHA." >&2; exit 1; }
base=https://raw.githubusercontent.com/phillipfisher/Good.Frame
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
get() { curl -fsSL --retry 3 --max-time 30 "$base/$1/catalog/$2" | tr -d '\r' > "$work/$3"; }
get "$ref" games.json bundled-games.json
get "$ref" games.schema.json games.schema.json
if [ "${1:-}" != --check ]; then
  cp "$work/bundled-games.json" "$work/games.schema.json" catalog/
  echo "Catalog copied from Good.Frame $ref."
  exit 0
fi
for file in bundled-games.json games.schema.json; do
  diff <(tr -d '\r' < "catalog/$file") "$work/$file" || { echo "catalog/$file differs from Good.Frame $ref. Run eng/sync-catalog.sh." >&2; exit 1; }
done
echo "The bundled catalog matches Good.Frame $ref."
if get main games.json main.json && ! cmp -s "$work/main.json" "$work/bundled-games.json"; then
  echo "::notice::Good.Frame has a newer catalog. Update catalog/good-frame.ref before the next release."
fi

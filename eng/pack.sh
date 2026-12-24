#!/usr/bin/env bash
# Packs Good.Family.Core, .Storage and .Client into artifacts/packages, the local feed used by Good.Frame.
# Nothing is published. The cached copy of the same version is removed so that consumers see the new build.
set -euo pipefail
cd "$(dirname "$0")/.."
version=$(sed -n 's/.*<Version>\(.*\)<\/Version>.*/\1/p' Directory.Build.props)
rm -f artifacts/packages/Good.Family.*."$version".nupkg
dotnet pack src/Good.Family.Client -c Release -o artifacts/packages -v q "$@"
dotnet pack src/Good.Family.Storage -c Release -o artifacts/packages -v q "$@"
dotnet pack src/Good.Family.Core -c Release -o artifacts/packages -v q "$@"
cache="${NUGET_PACKAGES:-$HOME/.nuget/packages}"
for id in core storage client; do rm -rf "$cache/good.family.$id/$version"; done
ls -l artifacts/packages

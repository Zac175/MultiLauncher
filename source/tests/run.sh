#!/usr/bin/env bash
# Build and run the tests with Mono.   bash tests/run.sh [--engine]
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
REFDIR=/usr/lib/mono/4.8-api
OUT="$(mktemp -d)"
trap 'rm -rf "$OUT"' EXIT
mcs -sdk:4.8 -target:exe -main:Tests -out:"$OUT/Tests.exe" \
  -r:$REFDIR/System.dll -r:$REFDIR/System.Core.dll -r:$REFDIR/System.Windows.Forms.dll \
  -r:$REFDIR/System.Drawing.dll -r:$REFDIR/System.Security.dll -r:$REFDIR/System.Xml.dll \
  -r:$REFDIR/Accessibility.dll \
  "$ROOT"/src/*.cs "$ROOT"/tests/Tests.cs
# A throwaway HOME, so the engine test's data folder and fake Battle.net config
# never touch a real profile.
HOME="$OUT/home" XDG_CONFIG_HOME="$OUT/home/.config" XDG_DATA_HOME="$OUT/home/.local/share" mono "$OUT/Tests.exe" "$@"

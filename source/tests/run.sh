#!/usr/bin/env bash
# Build and run the tests with Mono.   bash tests/run.sh [--engine]
# Run build/build.sh first: the clean-up tests use the built exe.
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

# Two real programs for the clean-up tests: this app as built, and a stand-in for the
# old one (any program whose version details say "Battalion").
FIX="$OUT/fixtures"; mkdir -p "$FIX"
RC=$(command -v llvm-windres-18 || command -v llvm-windres || true)
if [ -f "$ROOT/dist/MultiLauncher.exe" ] && [ -n "$RC" ]; then
  cp "$ROOT/dist/MultiLauncher.exe" "$FIX/MultiLauncher.exe"
  cat > "$FIX/old.rc" <<'RCEOF'
1 VERSIONINFO
FILEVERSION 1,0,0,0
PRODUCTVERSION 1,0,0,0
BEGIN
  BLOCK "StringFileInfo"
  BEGIN
    BLOCK "040904b0"
    BEGIN
      VALUE "FileVersion", "1.0.0.0"
      VALUE "ProductName", "Battalion"
    END
  END
  BLOCK "VarFileInfo"
  BEGIN
    VALUE "Translation", 0x409, 1200
  END
END
RCEOF
  echo 'class P { static void Main() { } }' > "$FIX/old.cs"
  ( cd "$FIX" && "$RC" -O res -i old.rc -o old.res && mcs -out:Battalion.exe -win32res:old.res old.cs )
  # For the update tests: a program that says it is this app, one version on (9.9.0).
  sed -e 's/1,0,0,0/9,9,0,0/g' -e 's/"1.0.0.0"/"9.9.0.0"/' -e 's/"Battalion"/"MultiLauncher"/' "$FIX/old.rc" > "$FIX/newer.rc"
  ( cd "$FIX" && "$RC" -O res -i newer.rc -o newer.res && mcs -out:Newer.exe -win32res:newer.res old.cs )
  # ...padded past the size an exe must have (a real build is far bigger)
  head -c 40000 /dev/zero >> "$FIX/Newer.exe"
fi

# A throwaway HOME, so the engine test's data folder and fake Battle.net config
# never touch a real profile.
ML_FIXTURES="$FIX" HOME="$OUT/home" XDG_CONFIG_HOME="$OUT/home/.config" XDG_DATA_HOME="$OUT/home/.local/share" mono "$OUT/Tests.exe" "$@"

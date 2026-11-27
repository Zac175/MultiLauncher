#!/usr/bin/env bash
# Build the exe (a .NET Framework 4.8 Windows GUI app) with Mono's mcs.
# Embeds icon + application manifest + version info via a windres-compiled .res.
# The app's name is set in one place for the code (src/AppPaths.cs, AppName) and
# one place for the build (NAME below, plus the strings in app.rc).
set -euo pipefail
NAME=MultiLauncher
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
REFDIR=/usr/lib/mono/4.8-api
OUT="$ROOT/dist/$NAME.exe"
mkdir -p "$ROOT/dist"

# 1) Compile the Win32 resource script (icon, RT_MANIFEST, VERSIONINFO) to a .res
#    llvm-windres has a built-in preprocessor (no mingw-gcc needed).
RC=$(command -v llvm-windres-18 || command -v llvm-windres || echo x86_64-w64-mingw32-windres)
( cd "$ROOT/build" && "$RC" -O res -i app.rc -o app.res )

# 2) Compile the C# sources into a single Windows GUI exe
mcs -sdk:4.8 -target:winexe -out:"$OUT" \
  -r:$REFDIR/System.dll \
  -r:$REFDIR/System.Core.dll \
  -r:$REFDIR/System.Windows.Forms.dll \
  -r:$REFDIR/System.Drawing.dll \
  -r:$REFDIR/System.Security.dll \
  -r:$REFDIR/System.Xml.dll \
  -r:$REFDIR/Accessibility.dll \
  -win32res:"$ROOT/build/app.res" \
  -optimize+ \
  "$ROOT"/src/*.cs

cp "$ROOT/build/App.config" "$ROOT/dist/$NAME.exe.config"
echo "Built: $OUT"

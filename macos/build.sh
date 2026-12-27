#!/bin/bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/macos/build"
PACKAGE="$OUT/package"
APP="$PACKAGE/VariSketch.app"
SDK="$(xcrun --sdk macosx --show-sdk-path)"
CORE=("$ROOT/macos/Sources/Model.swift" "$ROOT/macos/Sources/Equations.swift" "$ROOT/macos/Sources/Solver.swift")
mkdir -p "$OUT" "$APP/Contents/MacOS" "$APP/Contents/Resources" "$OUT/verification"

echo 'Compiling and running native Swift solver tests'
xcrun swiftc -swift-version 5 -parse-as-library -O "${CORE[@]}" "$ROOT/macos/Tests/CoreTests.swift" -o "$OUT/CoreTests"
"$OUT/CoreTests" "$ROOT" | tee "$OUT/verification/core-tests.txt"

for ARCH in arm64 x86_64; do
  echo "Compiling native AppKit app for $ARCH"
  xcrun swiftc -swift-version 5 -parse-as-library -O -sdk "$SDK" -target "$ARCH-apple-macos12.0" -framework AppKit -framework UniformTypeIdentifiers \
    "${CORE[@]}" "$ROOT/macos/Sources/SketchCanvas.swift" "$ROOT/macos/Sources/Application.swift" -o "$OUT/VariSketch-$ARCH"
done
xcrun lipo -create "$OUT/VariSketch-arm64" "$OUT/VariSketch-x86_64" -output "$APP/Contents/MacOS/VariSketch"
chmod +x "$APP/Contents/MacOS/VariSketch"
cp "$ROOT/macos/Info.plist" "$APP/Contents/Info.plist"
cp -R "$ROOT/examples" "$APP/Contents/Resources/"
xcrun swift "$ROOT/macos/Tools/MakeIcon.swift" "$OUT/VariSketch.iconset"
iconutil -c icns "$OUT/VariSketch.iconset" -o "$APP/Contents/Resources/AppIcon.icns"
codesign --force --deep --sign - --timestamp=none "$APP"
codesign --verify --deep --strict --verbose=2 "$APP"
xcrun lipo -verify_arch arm64 x86_64 "$APP/Contents/MacOS/VariSketch"
file "$APP/Contents/MacOS/VariSketch" | tee "$OUT/verification/architectures.txt"
plutil -lint "$APP/Contents/Info.plist"

python3 "$ROOT/macos/Tools/run_smoke.py"
cp "$ROOT/macos/README.ru.txt" "$PACKAGE/README.txt"
cp -R "$ROOT/examples" "$PACKAGE/"
ditto -c -k --sequesterRsrc "$PACKAGE" "$OUT/VariSketch-macOS-Universal.zip"
unzip -t "$OUT/VariSketch-macOS-Universal.zip"
echo "Built: $OUT/VariSketch-macOS-Universal.zip"

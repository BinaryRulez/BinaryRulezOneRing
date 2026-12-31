#!/bin/bash
# Builds dist/BinaryRulezOneRing.app (Apple Silicon and Intel) and dist/BinaryRulezOneRing-Mac.zip, on a Mac.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
NAME="BinaryRulezOneRing"
VERSION="$(sed -n 's/.*<Version>\([0-9.]*\)<.*/\1/p' "${ROOT}/Directory.Build.props")"
APP="${ROOT}/dist/${NAME}.app"
RESOURCES="${APP}/Contents/Resources"
[[ "${VERSION}" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "Unexpected version: '${VERSION}'" >&2; exit 1; }

cd "${ROOT}/mac"
swift build -c release --arch arm64 --arch x86_64
BIN="$(swift build -c release --arch arm64 --arch x86_64 --show-bin-path)"

rm -rf "${APP}" "${ROOT}/dist/${NAME}-Mac.zip"
mkdir -p "${APP}/Contents/MacOS" "${RESOURCES}/apps"
cp "${BIN}/${NAME}" "${APP}/Contents/MacOS/"
cp "${ROOT}/apps.json" "${ROOT}/install.sh" "${RESOURCES}/"
cp "${ROOT}/assets/icon.png" "${RESOURCES}/ring.png"
cp "${ROOT}"/assets/apps/*.png "${RESOURCES}/apps/"

ICONSET="$(mktemp -d)/AppIcon.iconset"
mkdir -p "${ICONSET}"
for size in 16 32 128 256; do
  sips -z ${size} ${size} "${ROOT}/assets/icon.png" --out "${ICONSET}/icon_${size}x${size}.png" >/dev/null
  if [ ${size} -lt 256 ]; then sips -z $((size * 2)) $((size * 2)) "${ROOT}/assets/icon.png" --out "${ICONSET}/icon_${size}x${size}@2x.png" >/dev/null; fi
done
iconutil -c icns "${ICONSET}" -o "${RESOURCES}/AppIcon.icns"

cat > "${APP}/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>${NAME}</string>
  <key>CFBundleExecutable</key><string>${NAME}</string>
  <key>CFBundleIdentifier</key><string>com.binaryrulez.onering</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>${VERSION}</string>
  <key>CFBundleVersion</key><string>${VERSION}</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundleDevelopmentRegion</key><string>en</string>
  <key>CFBundleLocalizations</key><array><string>en</string><string>fr</string></array>
  <key>LSApplicationCategoryType</key><string>public.app-category.utilities</string>
  <key>LSMinimumSystemVersion</key><string>13.0</string>
  <key>LSUIElement</key><true/>
  <key>NSHumanReadableCopyright</key><string>Copyright (c) 2026 BinaryRulez. MIT License.</string>
</dict>
</plist>
PLIST

# Not notarised (no Apple developer account): a plain signature, which Apple Silicon needs to run it.
codesign --force --deep --sign - "${APP}"
ditto -c -k --keepParent "${APP}" "${ROOT}/dist/${NAME}-Mac.zip"
lipo -info "${APP}/Contents/MacOS/${NAME}"
echo "✅ dist/${NAME}-Mac.zip (${VERSION})"

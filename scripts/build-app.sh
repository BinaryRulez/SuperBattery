#!/bin/bash
# Builds dist/BatteryTime.app (universal: Apple Silicon + Intel), dist/BatteryTime.zip and
# dist/SHA256SUMS.txt. Runs on macOS (GitHub Actions or a Mac with Xcode / Command Line Tools).
#
#   scripts/build-app.sh                 version from the VERSION file
#   REPOSITORY=owner/name scripts/build-app.sh   repository used for updates
set -euo pipefail

cd "$(dirname "$0")/.."
APP_NAME="BatteryTime"
VERSION="$(tr -d '[:space:]' < VERSION)"
REPOSITORY="${REPOSITORY:-BinaryRulez/BatteryTime}"
BUNDLE_ID="com.binaryrulez.batterytime"
DIST="dist"
APP="${DIST}/${APP_NAME}.app"

if ! [[ "${VERSION}" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  echo "Invalid version in VERSION: '${VERSION}' (expected 1.2.3)" >&2
  exit 1
fi

echo "▶︎ Building ${APP_NAME} ${VERSION} for ${REPOSITORY}"
swift build -c release --arch arm64 --arch x86_64
BIN_DIR="$(swift build -c release --arch arm64 --arch x86_64 --show-bin-path)"

rm -rf "${DIST}"
mkdir -p "${APP}/Contents/MacOS" "${APP}/Contents/Resources"
cp "${BIN_DIR}/${APP_NAME}" "${APP}/Contents/MacOS/${APP_NAME}"

# Icon: PNG → .icns
ICONSET="$(mktemp -d)/AppIcon.iconset"
mkdir -p "${ICONSET}"
for size in 16 32 128 256 512; do
  sips -z ${size} ${size} assets/AppIcon.png --out "${ICONSET}/icon_${size}x${size}.png" >/dev/null
  sips -z $((size * 2)) $((size * 2)) assets/AppIcon.png --out "${ICONSET}/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "${ICONSET}" -o "${APP}/Contents/Resources/AppIcon.icns"

cat > "${APP}/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>${APP_NAME}</string>
  <key>CFBundleDisplayName</key><string>${APP_NAME}</string>
  <key>CFBundleExecutable</key><string>${APP_NAME}</string>
  <key>CFBundleIdentifier</key><string>${BUNDLE_ID}</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>${VERSION}</string>
  <key>CFBundleVersion</key><string>${VERSION}</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundleDevelopmentRegion</key><string>en</string>
  <key>CFBundleLocalizations</key><array><string>en</string><string>fr</string></array>
  <key>LSApplicationCategoryType</key><string>public.app-category.utilities</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>LSUIElement</key><true/>
  <key>NSHumanReadableCopyright</key><string>MIT License</string>
  <key>BTRepository</key><string>${REPOSITORY}</string>
</dict>
</plist>
PLIST

# Ad-hoc signature (no Apple developer account): required to run on Apple Silicon
codesign --force --deep --sign - "${APP}"
codesign --verify --verbose "${APP}"

ditto -c -k --keepParent "${APP}" "${DIST}/${APP_NAME}.zip"
(cd "${DIST}" && shasum -a 256 "${APP_NAME}.zip" > SHA256SUMS.txt)

lipo -info "${APP}/Contents/MacOS/${APP_NAME}"
echo "✅ ${DIST}/${APP_NAME}.zip (${VERSION})"

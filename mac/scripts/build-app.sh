#!/bin/bash
# Builds dist/SuperBattery.app (universal: Apple Silicon + Intel) and dist/SuperBattery.zip, at the
# root of the repository. Runs on macOS (GitHub Actions or a Mac with Xcode / Command Line Tools).
#
#   mac/scripts/build-app.sh                 version from the VERSION file at the root
#   REPOSITORY=owner/name mac/scripts/build-app.sh   repository used for updates
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "${ROOT}/mac"
APP_NAME="SuperBattery"
VERSION="$(tr -d '[:space:]' < "${ROOT}/VERSION")"
REPOSITORY="${REPOSITORY:-BinaryRulez/SuperBattery}"
BUNDLE_ID="com.binaryrulez.superbattery"
DIST="${ROOT}/dist"
APP="${DIST}/${APP_NAME}.app"

if ! [[ "${VERSION}" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  echo "Invalid version in VERSION: '${VERSION}' (expected 1.2.3)" >&2
  exit 1
fi

echo "▶︎ Building ${APP_NAME} ${VERSION} for ${REPOSITORY}"
swift build -c release --arch arm64 --arch x86_64
BIN_DIR="$(swift build -c release --arch arm64 --arch x86_64 --show-bin-path)"

rm -rf "${APP}" "${DIST}/${APP_NAME}.zip"
mkdir -p "${APP}/Contents/MacOS" "${APP}/Contents/Resources"
cp "${BIN_DIR}/${APP_NAME}" "${APP}/Contents/MacOS/${APP_NAME}"

# Icon: PNG → .icns
ICONSET="$(mktemp -d)/AppIcon.iconset"
mkdir -p "${ICONSET}"
for size in 16 32 128 256 512; do
  sips -z ${size} ${size} "${ROOT}/assets/AppIcon.png" --out "${ICONSET}/icon_${size}x${size}.png" >/dev/null
  sips -z $((size * 2)) $((size * 2)) "${ROOT}/assets/AppIcon.png" --out "${ICONSET}/icon_${size}x${size}@2x.png" >/dev/null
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
  <key>SBRepository</key><string>${REPOSITORY}</string>
</dict>
</plist>
PLIST

# Ad-hoc signature (no Apple developer account): required to run on Apple Silicon
codesign --force --deep --sign - "${APP}"
codesign --verify --verbose "${APP}"

ditto -c -k --keepParent "${APP}" "${DIST}/${APP_NAME}.zip"

lipo -info "${APP}/Contents/MacOS/${APP_NAME}"
echo "✅ ${DIST}/${APP_NAME}.zip (${VERSION})"

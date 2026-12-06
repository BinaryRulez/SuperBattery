#!/bin/bash
# Installs or updates SuperBattery (no administrator rights needed):
#   curl -fsSL https://raw.githubusercontent.com/BinaryRulez/SuperBattery/main/install.sh | bash
# Uninstalls:
#   curl -fsSL https://raw.githubusercontent.com/BinaryRulez/SuperBattery/main/install.sh | bash -s -- --uninstall
set -euo pipefail

REPO="BinaryRulez/SuperBattery"
APP_NAME="SuperBattery"
APP_DIR="${HOME}/Applications/${APP_NAME}.app"
# Former versions: "BatteryTime" 1.0 and the "TempsBatterie" script. SuperBattery imports their
# settings and removes them when it starts.
LEGACY_APPS="BatteryTime TempsBatterie"

say() { printf '▶︎ %s\n' "$*"; }
fail() { printf '❌ %s\n' "$*" >&2; exit 1; }

[ "$(uname -s)" = "Darwin" ] || fail "This script installs the Mac version. On Windows, run in PowerShell: irm https://raw.githubusercontent.com/${REPO}/main/install.ps1 | iex"

stop_running() {
  for name in "${APP_NAME}"; do
    if pgrep -x "${name}" >/dev/null 2>&1; then
      pkill -x "${name}" 2>/dev/null || true
      for _ in $(seq 1 20); do pgrep -x "${name}" >/dev/null 2>&1 || break; sleep 0.25; done
      pkill -9 -x "${name}" 2>/dev/null || true
    fi
  done
}

if [ "${1:-}" = "--uninstall" ]; then
  say "Uninstalling ${APP_NAME}…"
  if [ -x "${APP_DIR}/Contents/MacOS/${APP_NAME}" ]; then
    # Lets the app remove its own startup entry and settings
    "${APP_DIR}/Contents/MacOS/${APP_NAME}" --uninstall || true
  fi
  stop_running
  rm -rf "${APP_DIR}"
  rm -f "${HOME}/Library/LaunchAgents/com.binaryrulez.superbattery.plist"
  defaults delete com.binaryrulez.superbattery >/dev/null 2>&1 || true
  for name in ${LEGACY_APPS}; do
    pkill -x "${name}" 2>/dev/null || true
    rm -rf "${HOME}/Applications/${name}.app"
  done
  rm -f "${HOME}/Library/LaunchAgents/com.binaryrulez.batterytime.plist"
  defaults delete com.binaryrulez.batterytime >/dev/null 2>&1 || true
  echo "✅ ${APP_NAME} has been uninstalled."
  exit 0
fi

TMP="$(mktemp -d)"
trap 'rm -rf "${TMP}"' EXIT

if [ -n "${SUPERBATTERY_ZIP:-}" ]; then
  # Local archive instead of the latest release (used by the CI to test this script)
  cp "${SUPERBATTERY_ZIP}" "${TMP}/${APP_NAME}.zip"
else
  say "Looking for the latest version…"
  BASE="https://github.com/${REPO}/releases/latest/download"
  curl -fsSL "${BASE}/${APP_NAME}.zip" -o "${TMP}/${APP_NAME}.zip" || fail "Download failed (${BASE}/${APP_NAME}.zip)."
  if curl -fsSL "${BASE}/SHA256SUMS.txt" -o "${TMP}/SHA256SUMS.txt" 2>/dev/null; then
    # The file also lists the Windows exe: check the Mac archive's line only.
    (cd "${TMP}" && grep " \*\{0,1\}${APP_NAME}.zip\$" SHA256SUMS.txt > zip.sha256 && shasum -a 256 -c zip.sha256 >/dev/null) \
      || fail "Checksum mismatch: the download is damaged."
  fi
fi

ditto -x -k "${TMP}/${APP_NAME}.zip" "${TMP}/unpacked"
[ -d "${TMP}/unpacked/${APP_NAME}.app" ] || fail "The archive does not contain ${APP_NAME}.app."
NEW_VERSION=$(/usr/libexec/PlistBuddy -c "Print :CFBundleShortVersionString" "${TMP}/unpacked/${APP_NAME}.app/Contents/Info.plist")

OLD_VERSION=""
if [ -f "${APP_DIR}/Contents/Info.plist" ]; then
  OLD_VERSION=$(/usr/libexec/PlistBuddy -c "Print :CFBundleShortVersionString" "${APP_DIR}/Contents/Info.plist" 2>/dev/null || echo "?")
fi

stop_running
mkdir -p "${HOME}/Applications"
rm -rf "${APP_DIR}"
mv "${TMP}/unpacked/${APP_NAME}.app" "${APP_DIR}"
xattr -dr com.apple.quarantine "${APP_DIR}" 2>/dev/null || true

say "Starting ${APP_NAME}…"
open "${APP_DIR}"
if [ -n "${OLD_VERSION}" ] && [ "${OLD_VERSION}" != "${NEW_VERSION}" ]; then
  echo "✅ ${APP_NAME} updated: ${OLD_VERSION} → ${NEW_VERSION}. Your settings are kept."
else
  echo "✅ ${APP_NAME} ${NEW_VERSION} is installed. Look at the top right of your screen."
  echo "   It starts automatically with your session; choose Quit in its menu to stop that."
fi

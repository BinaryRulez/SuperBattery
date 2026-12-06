#!/bin/bash
# Installs or updates BatteryTime (no administrator rights needed):
#   curl -fsSL https://raw.githubusercontent.com/BinaryRulez/BatteryTime/main/install.sh | bash
# Uninstalls:
#   curl -fsSL https://raw.githubusercontent.com/BinaryRulez/BatteryTime/main/install.sh | bash -s -- --uninstall
set -euo pipefail

REPO="BinaryRulez/BatteryTime"
APP_NAME="BatteryTime"
APP_DIR="${HOME}/Applications/${APP_NAME}.app"
LEGACY_APP="${HOME}/Applications/TempsBatterie.app"

say() { printf '▶︎ %s\n' "$*"; }
fail() { printf '❌ %s\n' "$*" >&2; exit 1; }

[ "$(uname -s)" = "Darwin" ] || fail "BatteryTime runs on macOS only."

stop_running() {
  for name in "${APP_NAME}" TempsBatterie; do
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
  rm -rf "${APP_DIR}" "${LEGACY_APP}"
  rm -f "${HOME}/Library/LaunchAgents/com.binaryrulez.batterytime.plist"
  defaults delete com.binaryrulez.batterytime >/dev/null 2>&1 || true
  echo "✅ ${APP_NAME} has been uninstalled."
  exit 0
fi

TMP="$(mktemp -d)"
trap 'rm -rf "${TMP}"' EXIT

if [ -n "${BATTERYTIME_ZIP:-}" ]; then
  # Local archive instead of the latest release (used by the CI to test this script)
  cp "${BATTERYTIME_ZIP}" "${TMP}/${APP_NAME}.zip"
else
  say "Looking for the latest version…"
  BASE="https://github.com/${REPO}/releases/latest/download"
  curl -fsSL "${BASE}/${APP_NAME}.zip" -o "${TMP}/${APP_NAME}.zip" || fail "Download failed (${BASE}/${APP_NAME}.zip)."
  if curl -fsSL "${BASE}/SHA256SUMS.txt" -o "${TMP}/SHA256SUMS.txt" 2>/dev/null; then
    (cd "${TMP}" && shasum -a 256 -c SHA256SUMS.txt >/dev/null) || fail "Checksum mismatch: the download is damaged."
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
rm -rf "${APP_DIR}" "${LEGACY_APP}"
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

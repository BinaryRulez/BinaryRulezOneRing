#!/bin/bash
# Installs or updates BinaryRulezOneRing on a Mac (macOS 13 or later, no administrator rights needed):
#   curl -fsSL https://raw.githubusercontent.com/BinaryRulez/BinaryRulezOneRing/main/install.sh | bash
# Uninstalls (the apps it has installed stay):
#   curl -fsSL https://raw.githubusercontent.com/BinaryRulez/BinaryRulezOneRing/main/install.sh | bash -s -- --uninstall
#
# The app also runs this script, to update itself and to move out of the Downloads folder.
# ONERING_ZIP installs this archive, and ONERING_APP this app, instead of the published version.
set -euo pipefail

APP_NAME="BinaryRulezOneRing"
APP_DIR="${HOME}/Applications/${APP_NAME}.app"
BASE="https://github.com/BinaryRulez/${APP_NAME}/releases/latest/download"
ZIP="${APP_NAME}-Mac.zip"
TMP=""

FR=0
case "$(defaults read -g AppleLanguages 2>/dev/null | tr -d ' \n"(' | cut -c1-2)" in fr) FR=1 ;; esac
t() { if [ "${FR}" = "1" ]; then printf '%s' "$2"; else printf '%s' "$1"; fi; }
say() { printf '▶︎ %s\n' "$*"; }
fail() { printf '❌ %s\n' "$*" >&2; exit 1; }

# -a: the running ring may be the one that started this script.
is_running() { pgrep -a -f "${APP_DIR}/Contents/MacOS/" >/dev/null 2>&1; }
close_ring() {
  is_running || return 0
  pkill -a -f "${APP_DIR}/Contents/MacOS/" 2>/dev/null || true
  for _ in $(seq 1 20); do is_running || return 0; sleep 0.25; done
  pkill -9 -a -f "${APP_DIR}/Contents/MacOS/" 2>/dev/null || true
  sleep 0.5
}

uninstall() {
  close_ring
  if [ -x "${APP_DIR}/Contents/MacOS/${APP_NAME}" ]; then "${APP_DIR}/Contents/MacOS/${APP_NAME}" --uninstall || true; fi
  rm -rf "${APP_DIR}"
  echo "✅ $(t "${APP_NAME} has been uninstalled. The apps it has installed stay." "${APP_NAME} a été désinstallé. Les applications qu'il a installées restent.")"
}

main() {
  [ "$(uname -s)" = "Darwin" ] || fail "This script is for macOS. On Windows, in PowerShell: irm https://raw.githubusercontent.com/BinaryRulez/${APP_NAME}/main/install.ps1 | iex"
  if [ "${1:-}" = "--uninstall" ]; then uninstall; return; fi
  [ "$(sw_vers -productVersion | cut -d. -f1)" -ge 13 ] || fail "$(t "macOS 13 or later is needed." "Il faut macOS 13 ou plus récent.")"

  TMP="$(mktemp -d)"
  trap 'rm -rf "${TMP}"' EXIT
  if [ -n "${ONERING_APP:-}" ]; then
    ditto "${ONERING_APP}" "${TMP}/${APP_NAME}.app"
  else
    if [ -n "${ONERING_ZIP:-}" ]; then
      cp "${ONERING_ZIP}" "${TMP}/${ZIP}"
    else
      say "$(t "Downloading…" "Téléchargement…")"
      curl -fsSL "${BASE}/${ZIP}" -o "${TMP}/${ZIP}" && curl -fsSL "${BASE}/SHA256SUMS.txt" -o "${TMP}/SHA256SUMS.txt" ||
        fail "$(t "Download failed. Check your Internet connection." "Le téléchargement a échoué. Vérifie ta connexion Internet.")"
      (cd "${TMP}" && grep "  ${ZIP}\$" SHA256SUMS.txt > expected && shasum -a 256 -c expected >/dev/null 2>&1) ||
        fail "$(t "The download is damaged. Nothing was changed." "Le téléchargement est abîmé. Rien n'a été changé.")"
    fi
    ditto -x -k "${TMP}/${ZIP}" "${TMP}"
  fi
  local app="${TMP}/${APP_NAME}.app" version
  xattr -dr com.apple.quarantine "${app}" 2>/dev/null || true
  codesign --verify --deep --strict "${app}" 2>/dev/null || fail "$(t "The app is damaged. Nothing was changed." "L'appli est abîmée. Rien n'a été changé.")"
  version="$(/usr/libexec/PlistBuddy -c "Print :CFBundleShortVersionString" "${app}/Contents/Info.plist")"

  close_ring
  mkdir -p "${HOME}/Applications"
  rm -rf "${APP_DIR}"
  mv "${app}" "${APP_DIR}"
  open "${APP_DIR}"
  echo "✅ $(t "${APP_NAME} ${version} is installed. The ring is at the top right of your screen." "${APP_NAME} ${version} est installé. L'Anneau est en haut à droite de ton écran.")"
}

# In a function: a download cut half way runs nothing.
main "$@"

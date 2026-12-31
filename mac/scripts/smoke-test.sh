#!/bin/bash
# Installs the ring on this machine, checks that it runs, updates itself, and leaves nothing behind.
#   smoke-test.sh dist/BinaryRulezOneRing-Mac.zip     an archive just built
#   smoke-test.sh                                     the published version
set -euo pipefail
cd "$(dirname "$0")/../.."
APP="${HOME}/Applications/BinaryRulezOneRing.app"
PROGRAM="${APP}/Contents/MacOS/BinaryRulezOneRing"
fail() { echo "::error::$*"; exit 1; }
pid() { pgrep -f "${PROGRAM}" | head -1 || true; }
wait_for() { for _ in $(seq 1 60); do if "$@"; then return 0; fi; sleep 0.5; done; return 1; }
runs() { [ -n "$(pid)" ]; }
gone() { [ -z "$(pid)" ]; }
replaced() { runs && [ "$(pid)" != "${before}" ]; }

if [ -n "${1:-}" ]; then
  export ONERING_ZIP="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
  /bin/bash install.sh
else
  curl -fsSL "https://raw.githubusercontent.com/BinaryRulez/BinaryRulezOneRing/${GITHUB_SHA:-main}/install.sh" | /bin/bash
fi
expected="$(sed -n 's/.*<Version>\([0-9.]*\)<.*/\1/p' Directory.Build.props)"
[ "$(defaults read "${APP}/Contents/Info" CFBundleShortVersionString)" = "${expected}" ] || fail "The installed version is not ${expected}"
wait_for runs || fail "The ring does not run after the installation"
sleep 3; runs || fail "The ring stopped"
echo "Installed and running."

# Started like a user would, it replaces itself with the archive and starts again.
/bin/bash -c "pkill -f '${PROGRAM}'" || true
wait_for gone || fail "The ring does not close"
sleep 1
if [ -n "${1:-}" ]; then
  open --env "ONERING_ZIP=${ONERING_ZIP}" "${APP}" --args --update
  wait_for runs || fail "The ring does not start"
  before="$(pid)"
  wait_for replaced || fail "The ring did not replace itself"
  sleep 3; runs || fail "The ring does not run after its update"
  echo "Updated by itself."
fi

/bin/bash install.sh --uninstall
wait_for gone || fail "The ring still runs after its removal"
[ ! -e "${APP}" ] || fail "The app is still there"

if [ -n "${1:-}" ]; then
  # Opened from another folder, it installs itself.
  elsewhere="$(mktemp -d)"
  ditto -x -k "${ONERING_ZIP}" "${elsewhere}"
  open "${elsewhere}/BinaryRulezOneRing.app"
  wait_for runs || fail "The ring did not install itself from another folder"
  sleep 2
  if pgrep -f "${elsewhere}/" >/dev/null; then fail "The first copy still runs"; fi
  /bin/bash install.sh --uninstall
  [ ! -e "${APP}" ] || fail "The app is still there"
  echo "Installs itself from another folder."
fi
echo "✅ Smoke test passed"

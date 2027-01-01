#!/bin/bash
# Installs the ring on this machine, checks that it runs, updates itself, and leaves nothing behind.
#   smoke-test.sh dist/BinaryRulezOneRing-Mac.zip     an archive just built
#   smoke-test.sh                                     the published version
set -euo pipefail
cd "$(dirname "$0")/../.."
APP="${HOME}/Applications/BinaryRulezOneRing.app"
PROGRAM="${APP}/Contents/MacOS/BinaryRulezOneRing"
fail() {
  echo "::error::$*"
  sleep 5 # macOS writes the report of a crash a little later
  for report in "${HOME}"/Library/Logs/DiagnosticReports/BinaryRulezOneRing*; do
    [ -f "${report}" ] || continue
    # The reason, and the functions of the thread that stopped.
    tail -n +2 "${report}" | python3 -c '
import json, sys
r = json.load(sys.stdin)
print(r.get("exception"), r.get("termination"), r.get("asi"))
for f in r["threads"][r.get("faultingThread", 0)]["frames"][:30]: print("  ", f.get("symbol"), f.get("sourceFile", ""), f.get("sourceLine", ""))'
  done
  exit 1
}
pid() { pgrep -f "${PROGRAM}" | head -1 || true; }
wait_for() { for _ in $(seq 1 60); do if "$@"; then return 0; fi; sleep 0.5; done; return 1; }
runs() { [ -n "$(pid)" ]; }
gone() { [ -z "$(pid)" ]; }
replaced() { runs && [ "$(pid)" != "${before}" ]; }

if [ -n "${1:-}" ]; then
  export ONERING_ZIP="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
  /bin/bash install.sh
else
  curl -fsSL "https://raw.githubusercontent.com/BinaryRulez/BinaryRulezOneRing/main/install.sh" | /bin/bash
fi
expected="$(sed -n 's/.*<Version>\([0-9.]*\)<.*/\1/p' Directory.Build.props)"
if [ -z "${1:-}" ]; then # the published version may be older than these sources
  expected="$(curl -fsSLI -o /dev/null -w '%{url_effective}' https://github.com/BinaryRulez/BinaryRulezOneRing/releases/latest | sed 's/.*\/v//')"
fi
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

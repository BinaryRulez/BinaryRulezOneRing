#!/bin/bash
# Downloads the latest release like its users do, and compares the checksums.
set -euo pipefail
cd "$(mktemp -d)"
for _ in 1 2 3 4 5 6; do
  for file in SHA256SUMS.txt BinaryRulezOneRing.exe BinaryRulezOneRing-Mac.zip; do
    curl -fsSL --retry 3 -O "https://github.com/BinaryRulez/BinaryRulezOneRing/releases/latest/download/${file}"
  done
  if sha256sum --check --ignore-missing --strict SHA256SUMS.txt; then exit 0; fi
  sleep 10 # a file that has just been replaced
done
exit 1

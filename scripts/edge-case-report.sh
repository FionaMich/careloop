#!/usr/bin/env bash
# Turns the console output of `dotnet test --filter Category=EdgeCase` into a table of edge-case IDs.
# Test names carry their ID, for example EC_READ_001_impossible_reading_is_rejected.
set -euo pipefail
log="${1:-artifacts/edge-cases.log}"
[ -f "$log" ] || { echo "no log at $log"; exit 1; }
echo
echo "| Edge case | Result |"
echo "| --- | --- |"
grep -oE '(Passed|Failed) [A-Za-z0-9_.]*EC_[A-Z]+_[0-9]{3}[A-Za-z0-9_]*' "$log" \
  | sed -E 's/^(Passed|Failed) .*(EC_[A-Z]+_[0-9]{3})[A-Za-z0-9_]*/\2 \1/' \
  | sort -u \
  | awk '{ id=$1; gsub(/_/,"-",id); printf "| %s | %s |\n", id, $2 }'
if grep -qE 'Failed [A-Za-z0-9_.]*EC_' "$log"; then exit 1; fi

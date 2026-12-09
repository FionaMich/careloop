#!/usr/bin/env bash
# Turns the console output of `dotnet test --filter-trait Category=EdgeCase --output Detailed` into a table of edge-case IDs.
# Test names carry their ID, for example EC_READ_001_impossible_reading_is_rejected.
set -euo pipefail
log="${1:-artifacts/edge-cases.log}"
[ -f "$log" ] || { echo "no log at $log"; exit 1; }
echo
echo "| Edge case | Result |"
echo "| --- | --- |"
{ grep -ioE '(passed|failed) [A-Za-z0-9_.]*EC_[A-Z]+_[0-9]{3}[A-Za-z0-9_]*' "$log" || true; } \
  | sed -E 's/^([Pp]assed|[Ff]ailed) .*(EC_[A-Z]+_[0-9]{3})[A-Za-z0-9_]*/\2 \1/' \
  | sort -u \
  | awk '{ id=$1; gsub(/_/,"-",id); printf "| %s | %s |\n", id, toupper(substr($2,1,1)) substr($2,2) }'
if grep -iqE '^\s*failed [A-Za-z0-9_.]*EC_' "$log"; then exit 1; fi

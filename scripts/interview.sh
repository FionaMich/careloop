#!/usr/bin/env bash
# Prints the interview questions this repository can answer, with the file that answers each.
set -euo pipefail
cat <<'EOF'
Why microservices, and what does each one own?        services/README.md
How do services talk without sharing a database?       services/README.md (events, outbox, idempotency)
How do you keep patient data out of logs?              services/shared/CareLoop.Platform/Logging (canary scan in tests)
How are edge cases proven, not claimed?                scripts/edge-case-report.sh, make test-edge
How would this scale?                                  README.md "Scaling" (KEDA rules and k6 results arrive on day 3)
EOF

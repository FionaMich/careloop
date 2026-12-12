"""Pushes the care-coordination worklist into Dataverse so the Power Apps worklist shows live cases.

Run: python3 power-platform/scripts/sync_worklist.py [gateway base URL]
Upserts by the CareLoop case and reason ids (alternate keys), so running it twice changes nothing.
Only ids, codes and status cross; no names. Shortcut: a user token and a manual run; the
production path is a service principal in a scheduled flow (see docs/sections/10-power-apps-staff.md).
"""
from __future__ import annotations

import json
import sys
import urllib.request
from datetime import UTC, datetime

from dataverse import call

GATEWAY = (sys.argv[1] if len(sys.argv) > 1 else "http://localhost:8080").rstrip("/")
BASE = 543210000
PRIORITY = {"Low": 0, "Medium": 1, "High": 2, "Urgent": 3}
STATE = {"Open": 0, "InProgress": 1, "Closed": 2}
PROGRAMME = {"Hypertension": 0, "Diabetes": 1, "HeartFailure": 2}
TIER = {"Low": 0, "Medium": 1, "High": 2}
KIND = {"AlertRaised": 0, "MissedCheckIn": 1, "ReferralOverdue": 2}
REASON_TEXT = {"AlertRaised": "Reading outside the clinician's threshold", "MissedCheckIn": "Missed check-in", "ReferralOverdue": "Referral overdue"}


def opt(table: dict, value) -> int | None:
    return None if value is None else BASE + table[value]


def main() -> None:
    with urllib.request.urlopen(f"{GATEWAY}/care-coordination/v1/worklist?state=Open&state=InProgress&state=Closed", timeout=30) as r:
        cases = json.load(r)
    now = datetime.now(UTC).isoformat()
    for c in cases:
        reasons = c["reasons"]
        # A reading's code is its threshold row id (a GUID); the first eight characters are enough to find it.
        summary = "; ".join(f"{REASON_TEXT[r['kind']]} ({r['code'][:8]})" + (" acknowledged" if r["acknowledged"] else "") for r in reasons)
        body, h = call("PATCH", f"cl_cases(cl_externalid='{c['id']}')", {
            "cl_name": f"Case {c['id'][-6:]}",
            "cl_patientid": c["patientId"],
            "cl_programme": opt(PROGRAMME, c["programme"]),
            "cl_tier": opt(TIER, c["tier"]),
            "cl_state": opt(STATE, c["state"]),
            "cl_priority": opt(PRIORITY, c["priority"]),
            "cl_openedat": c["openedAt"], "cl_closedat": c["closedAt"],
            "cl_assignedto": c["assignedTo"], "cl_outcomecode": c["outcomeCode"],
            "cl_reasonsummary": summary, "cl_syncedat": now,
        }, headers={"Prefer": "return=representation"})
        case_id = (body or {}).get("cl_caseid") or h["OData-EntityId"].split("(")[1].rstrip(")")
        for r in reasons:
            call("PATCH", f"cl_casereasons(cl_externalid='{r['id']}')", {
                "cl_name": REASON_TEXT[r["kind"]],
                "cl_kind": opt(KIND, r["kind"]), "cl_code": r["code"], "cl_observedat": r["observedAt"],
                "cl_acknowledged": r["acknowledged"], "cl_alertclosed": r["alertClosed"],
                "cl_Case@odata.bind": f"/cl_cases({case_id})",
            })
    print(f"synced {len(cases)} cases")


if __name__ == "__main__":
    main()

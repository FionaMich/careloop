"""Seeds synthetic referrals for the referral desk, linked to synced cases where one exists. Idempotent by name.

Run: python3 power-platform/scripts/seed_referrals.py
"""
from __future__ import annotations

from datetime import UTC, datetime, timedelta

from dataverse import call

BASE = 543210000
URGENCY = {"Routine": 0, "Soon": 1, "Urgent": 2}
STATUS = {"Sent": 0, "Accepted": 1, "Seen": 2, "Closed": 3}

# (name, patient id from the Synthea-shaped seed, specialty, urgency, status, sent days ago, due in days)
REFERRALS = [
    ("Cardiology review, heart failure weight gain", "0ed38f96-e047-6726-967e-61b07e6ddf50", "Cardiology", "Urgent", "Sent", 1, 2),
    ("Diabetes nurse specialist, glucose above range", "f63f582a-f1b2-3670-9395-3c539ceed4c7", "Diabetes nursing", "Soon", "Accepted", 3, 7),
    ("Hypertension clinic, home readings above threshold", "17a60238-d324-4938-8b0e-e41ad6ae6f3d", "Hypertension clinic", "Soon", "Sent", 2, 10),
    ("Dietitian, new diabetes enrolment", "f63f582a-f1b2-3670-9395-3c539ceed4c7", "Dietetics", "Routine", "Seen", 20, -6),
    ("Ophthalmology, annual retinal screening", "788506af-e67d-d91e-341d-e1d92dd0314b", "Ophthalmology", "Routine", "Closed", 40, -20),
]


def main() -> None:
    now = datetime.now(UTC)
    cases, _ = call("GET", "cl_cases?$select=cl_caseid,cl_patientid")
    case_by_patient = {c["cl_patientid"]: c["cl_caseid"] for c in cases["value"]}
    existing, _ = call("GET", "cl_referrals?$select=cl_name,cl_referralid")
    by_name = {r["cl_name"]: r["cl_referralid"] for r in existing["value"]}
    for name, patient, specialty, urgency, status, sent_ago, due_in in REFERRALS:
        body = {
            "cl_name": name,
            "cl_patientid": patient,
            "cl_specialty": specialty,
            "cl_urgency": BASE + URGENCY[urgency],
            "cl_status": BASE + STATUS[status],
            "cl_sentat": (now - timedelta(days=sent_ago)).isoformat(),
            "cl_dueby": (now + timedelta(days=due_in)).isoformat(),
            "cl_seenat": (now - timedelta(days=1)).isoformat() if status in ("Seen", "Closed") else None,
            "cl_acceptedby": "nurse-02" if status != "Sent" else None,
            "cl_notes": "Synthetic referral for the demo. Clinical detail lives in the chart, not here.",
        }
        if patient in case_by_patient:
            body["cl_Case@odata.bind"] = f"/cl_cases({case_by_patient[patient]})"
        if name in by_name:
            call("PATCH", f"cl_referrals({by_name[name]})", body)
        else:
            call("POST", "cl_referrals", body)
    print(f"seeded {len(REFERRALS)} referrals")


if __name__ == "__main__":
    main()

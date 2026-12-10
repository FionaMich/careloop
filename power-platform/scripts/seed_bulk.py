"""Fills the staff app with a large, deterministic synthetic dataset: 120 cases, their reasons and 60 referrals.

Run: python3 power-platform/scripts/seed_bulk.py
Keyed by cl_externalid (cases, reasons) and cl_name (referrals), so re-running updates in place.
Only ids, codes and status; patient ids are UUIDv5 of a synthetic label, never real people.
"""
from __future__ import annotations

import random
import uuid
from concurrent.futures import ThreadPoolExecutor
from datetime import UTC, datetime, timedelta

from dataverse import call

BASE = 543210000
NS = uuid.UUID("6f1c2b7e-9a3d-4c58-9d2e-1b7a3c4d5e6f")
PROGRAMMES = ["Hypertension", "Diabetes", "HeartFailure"]
REASONS = {
    "Hypertension": [("AlertRaised", "BP-SYS-GT-160"), ("AlertRaised", "BP-DIA-GT-100"), ("MissedCheckIn", "CHECKIN-7D"), ("ReferralOverdue", "REF-HTN-CLINIC")],
    "Diabetes": [("AlertRaised", "GLUCOSE-GT-15"), ("AlertRaised", "GLUCOSE-LT-4"), ("MissedCheckIn", "CHECKIN-7D"), ("ReferralOverdue", "REF-RETINAL")],
    "HeartFailure": [("AlertRaised", "WEIGHT-UP-2KG-3D"), ("AlertRaised", "HR-LT-50"), ("AlertRaised", "SPO2-LT-92"), ("MissedCheckIn", "CHECKIN-3D"), ("ReferralOverdue", "REF-CARDIOLOGY")],
}
REASON_TEXT = {"AlertRaised": "Reading outside the clinician's threshold", "MissedCheckIn": "Missed check-in", "ReferralOverdue": "Referral overdue"}
KIND = {"AlertRaised": 0, "MissedCheckIn": 1, "ReferralOverdue": 2}
SPECIALTIES = {
    "Hypertension": ["Hypertension clinic", "Renal medicine", "Dietetics"],
    "Diabetes": ["Diabetes nursing", "Ophthalmology", "Podiatry", "Dietetics"],
    "HeartFailure": ["Cardiology", "Heart failure nursing", "Cardiac rehabilitation"],
}
NURSES = [f"nurse-{n:02d}" for n in range(1, 7)]
OUTCOMES = ["RESOLVED-CALL", "RESOLVED-VISIT", "ESCALATED-GP", "NO-ACTION-NEEDED"]

rng = random.Random(7)
NOW = datetime.now(UTC)


def iso(dt: datetime) -> str:
    return dt.isoformat()


def patients() -> list[tuple[str, str, int]]:
    """(patient id, programme, tier index) for 60 synthetic patients."""
    out = []
    for i in range(60):
        pid = str(uuid.uuid5(NS, f"careloop-synthetic-patient-{i:03d}"))
        out.append((pid, PROGRAMMES[i % 3], rng.choices([0, 1, 2], weights=[3, 4, 3])[0]))
    return out


def build_cases(pts):
    cases = []
    for n in range(120):
        pid, programme, tier = pts[n % len(pts)]
        state = rng.choices([0, 1, 2], weights=[5, 3, 4])[0]
        opened = NOW - timedelta(days=rng.uniform(0.1, 90), hours=rng.uniform(0, 12))
        # High-tier patients and alert reasons push priority up; closed cases keep their old priority.
        kinds = rng.sample(REASONS[programme], k=rng.choice([1, 1, 2, 3]))
        alerts = sum(1 for k, _ in kinds if k == "AlertRaised")
        priority = min(3, tier + alerts + (1 if programme == "HeartFailure" and alerts else 0) - rng.choice([0, 0, 1]))
        priority = max(0, priority)
        closed = opened + timedelta(days=rng.uniform(0.2, 10)) if state == 2 else None
        reasons = []
        for j, (kind, code) in enumerate(kinds):
            observed = opened + timedelta(hours=rng.uniform(0, 48) if j else 0)
            acknowledged = state != 0 or rng.random() < 0.25
            reasons.append({"ext": f"syn-reason-{n:03d}-{j}", "kind": kind, "code": code, "observed": observed, "ack": acknowledged, "closed": state == 2})
        summary = "; ".join(f"{REASON_TEXT[r['kind']]} ({r['code']})" + (" acknowledged" if r["ack"] else "") for r in reasons)
        cases.append({
            "ext": f"syn-case-{n:03d}", "name": f"Case SYN-{n:03d}", "pid": pid, "programme": PROGRAMMES.index(programme), "tier": tier,
            "state": state, "priority": priority, "opened": opened, "closed": closed,
            "assigned": None if state == 0 and rng.random() < 0.5 else rng.choice(NURSES),
            "outcome": rng.choice(OUTCOMES) if state == 2 else None, "summary": summary, "reasons": reasons,
        })
    return cases


def upsert_case(c) -> tuple[str, str]:
    body, h = call("PATCH", f"cl_cases(cl_externalid='{c['ext']}')", {
        "cl_name": c["name"], "cl_patientid": c["pid"], "cl_programme": BASE + c["programme"], "cl_tier": BASE + c["tier"],
        "cl_state": BASE + c["state"], "cl_priority": BASE + c["priority"], "cl_openedat": iso(c["opened"]),
        "cl_closedat": iso(c["closed"]) if c["closed"] else None, "cl_assignedto": c["assigned"], "cl_outcomecode": c["outcome"],
        "cl_reasonsummary": c["summary"], "cl_syncedat": iso(NOW),
    }, headers={"Prefer": "return=representation"})
    case_id = (body or {}).get("cl_caseid") or h["OData-EntityId"].split("(")[1].rstrip(")")
    for r in c["reasons"]:
        call("PATCH", f"cl_casereasons(cl_externalid='{r['ext']}')", {
            "cl_name": REASON_TEXT[r["kind"]], "cl_kind": BASE + KIND[r["kind"]], "cl_code": r["code"], "cl_observedat": iso(r["observed"]),
            "cl_acknowledged": r["ack"], "cl_alertclosed": r["closed"], "cl_Case@odata.bind": f"/cl_cases({case_id})",
        })
    return c["pid"], case_id


def build_referrals(pts, case_by_patient):
    out = []
    for n in range(60):
        pid, programme, _ = pts[rng.randrange(len(pts))]
        specialty = rng.choice(SPECIALTIES[programme])
        status = rng.choices([0, 1, 2, 3], weights=[4, 3, 2, 3])[0]
        urgency = rng.choices([0, 1, 2], weights=[5, 3, 2])[0]
        sent = NOW - timedelta(days=rng.uniform(0.5, 60))
        due = sent + timedelta(days={0: 42, 1: 14, 2: 3}[urgency])
        body = {
            "cl_name": f"{specialty}, referral SYN-{n:03d}", "cl_patientid": pid, "cl_specialty": specialty,
            "cl_urgency": BASE + urgency, "cl_status": BASE + status, "cl_sentat": iso(sent), "cl_dueby": iso(due),
            "cl_seenat": iso(sent + timedelta(days=rng.uniform(1, 20))) if status >= 2 else None,
            "cl_acceptedby": rng.choice(NURSES) if status >= 1 else None,
            "cl_notes": "Synthetic referral for the demo. Clinical detail lives in the chart, not here.",
        }
        if pid in case_by_patient:
            body["cl_Case@odata.bind"] = f"/cl_cases({case_by_patient[pid]})"
        out.append(body)
    return out


def main() -> None:
    pts = patients()
    cases = build_cases(pts)
    call("GET", "WhoAmI")  # fetch the token once before the threads start
    with ThreadPoolExecutor(8) as ex:
        case_by_patient = dict(ex.map(upsert_case, cases))
    existing, _ = call("GET", "cl_referrals?$select=cl_name,cl_referralid")
    by_name = {r["cl_name"]: r["cl_referralid"] for r in existing["value"]}
    refs = build_referrals(pts, case_by_patient)

    def upsert_ref(body):
        if body["cl_name"] in by_name:
            call("PATCH", f"cl_referrals({by_name[body['cl_name']]})", body)
        else:
            call("POST", "cl_referrals", body)

    with ThreadPoolExecutor(8) as ex:
        list(ex.map(upsert_ref, refs))
    print(f"seeded {len(cases)} cases, {sum(len(c['reasons']) for c in cases)} reasons, {len(refs)} referrals")


if __name__ == "__main__":
    main()

"""One recording in, one triaged assessment out; identity and samples never reach the model or the logs."""
import uuid

import numpy as np
from biosignals_lab import synthetic

from app import triage
from tests.conftest import STAFF

CANARY = "CANARY-SYNTHETIC-PATIENT-0001"


def recording(x, fs=250, patient=None):
    return {"patient_id": str(patient or uuid.uuid4()), "recorded_at": "2026-12-11T08:00:00Z", "sampling_hz": fs, "samples": [round(float(v), 4) for v in x]}


async def test_a_clean_synthetic_ecg_is_scored_triaged_and_stored(client):
    patient = uuid.uuid4()
    r = await client.post("/v1/recordings", json=recording(synthetic.ecg(seconds=30, fs=250, heart_rate=72), patient=patient), headers=STAFF)
    assert r.status_code == 201, r.text
    body = r.json()
    assert body["usable"] and body["beats"] > 20 and 60 < body["heart_rate"] < 85
    assert body["priority"] in {"routine", "soon", "urgent"} and body["reason_source"] == "rules" and body["label"].startswith("Research use")
    listed = (await client.get(f"/v1/patients/{patient}/assessments", headers=STAFF)).json()
    assert [a["id"] for a in listed] == [body["id"]]


async def test_EC_BIO_001_a_noisy_recording_is_refused_with_its_reasons_and_no_scores(client):
    x = synthetic.noisy(synthetic.ecg(seconds=30, fs=250), sd=3.0)
    body = (await client.post("/v1/recordings", json=recording(x), headers=STAFF)).json()
    assert body["usable"] is False and body["priority"] == "repeat" and body["quality_reasons"] and body["beats"] == 0


async def test_a_call_without_clinician_identity_is_refused(client):
    r = await client.post("/v1/recordings", json=recording(synthetic.ecg(seconds=30, fs=250)))
    assert r.status_code == 401


async def test_EC_BIO_007_an_oversized_or_non_finite_recording_is_refused_before_processing(client):
    huge = recording(np.zeros(360 * 600 + 1), fs=360)
    assert (await client.post("/v1/recordings", json=huge, headers=STAFF)).status_code == 422
    bad = recording(synthetic.ecg(seconds=30, fs=250))
    bad["samples"][10] = float("nan")
    assert (await client.post("/v1/recordings", content=str(bad).replace("nan", "NaN").replace("'", '"'), headers=STAFF | {"Content-Type": "application/json"})).status_code == 422


async def test_identity_never_reaches_the_model_and_ai_events_hold_counts_only(client, monkeypatch, caplog):
    from sqlalchemy import select

    from app import db

    prompts = []
    monkeypatch.setattr(triage, "model_call", lambda facts: (prompts.append(facts) or "Heart rate and beat scores sit within the set range.", {"input_tokens": 80, "output_tokens": 12}))
    patient = uuid.uuid4()
    headers = STAFF | {"X-CareLoop-Staff-Id": CANARY}
    body = (await client.post("/v1/recordings", json=recording(synthetic.ecg(seconds=30, fs=250), patient=patient), headers=headers)).json()

    assert body["reason_source"] == "model"
    assert prompts and str(patient) not in str(prompts) and CANARY not in str(prompts)
    async with db.SessionLocal() as s:
        events = (await s.scalars(select(db.AiEvent))).all()
    assert {e.kind for e in events} == {"beat_scoring", "triage_reason"}
    assert all(str(patient) not in str(e.detail) for e in events)
    assert str(patient) not in caplog.text and CANARY not in caplog.text

"""HTTP surface of the biosignals service. Identity arrives in headers set by the gateway from the verified session:
`X-CareLoop-Staff-Id` (the clinician or the device gateway's service identity) and `X-CareLoop-Care-Team` (the team whose
rows this request may see). Results are clinician-only and labelled research use.
"""
from __future__ import annotations

import asyncio
import logging
import uuid
from contextlib import asynccontextmanager
from datetime import datetime
from typing import Annotated

import numpy as np
from fastapi import Depends, FastAPI, Header, HTTPException, Request, status
from fastapi.exceptions import RequestValidationError
from fastapi.responses import JSONResponse
from pydantic import BaseModel, Field, field_validator
from sqlalchemy import select, text

from . import db, triage
from .settings import settings

RESEARCH_LABEL = "Research use only. Synthetic data. Not for clinical decision making."
log = logging.getLogger("biosignals")


@asynccontextmanager
async def lifespan(app: FastAPI):
    from biosignals_lab.scoring import BeatScorer

    from .telemetry import configure

    app.state.scorer = BeatScorer(settings.model_path) if settings.model_path.exists() else None
    if settings.migrate_on_startup:
        from .migrate import upgrade

        await upgrade()
    configure(app, db.engine)
    yield
    await db.engine.dispose()


app = FastAPI(title="CareLoop biosignals", version="0.1.0", lifespan=lifespan, docs_url="/docs" if settings.environment != "Production" else None)


@app.exception_handler(RequestValidationError)
async def _validation_error(_: Request, exc: RequestValidationError) -> JSONResponse:
    # The default body echoes the input: samples (possibly NaN, which cannot be JSON) and the patient ID.
    errors = [{"loc": e["loc"], "msg": e["msg"]} for e in exc.errors()]
    return JSONResponse({"detail": errors}, status_code=status.HTTP_422_UNPROCESSABLE_CONTENT)


class Caller(BaseModel):
    staff_id: str = Field(min_length=1, max_length=64)
    care_team_id: str = Field(min_length=1, max_length=64)


async def caller(x_careloop_staff_id: Annotated[str | None, Header()] = None, x_careloop_care_team: Annotated[str | None, Header()] = None) -> Caller:
    if not x_careloop_staff_id or not x_careloop_care_team:
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, "clinician identity missing")
    return Caller(staff_id=x_careloop_staff_id, care_team_id=x_careloop_care_team)


async def session_for(c: Caller = Depends(caller)):
    s = await db.scoped_session(c.care_team_id)
    try:
        yield s
    finally:
        await s.close()


class RecordingIn(BaseModel):
    patient_id: uuid.UUID
    recorded_at: datetime
    sampling_hz: float = Field(gt=50, le=2000)
    # Millivolts, one lead. The length cap is checked before numpy sees the data (EC-BIO-007).
    samples: list[float] = Field(min_length=1)

    @field_validator("samples")
    @classmethod
    def _bounded(cls, v: list[float]) -> list[float]:
        if len(v) > settings.max_samples:
            raise ValueError(f"at most {settings.max_samples} samples per recording")
        if not all(np.isfinite(v)):
            raise ValueError("samples must be finite numbers")
        return v


class AssessmentOut(BaseModel):
    id: uuid.UUID
    patient_id: str
    recorded_at: datetime
    usable: bool
    quality_reasons: list[str]
    heart_rate: float | None
    hrv: dict | None
    beats: int
    abnormal_beats: int
    abnormal_fraction: float | None
    priority: str
    rules_fired: list[str]
    reason: str
    reason_source: str
    model_sha256: str | None
    created_at: datetime
    label: str = RESEARCH_LABEL

    @classmethod
    def of(cls, a: db.Assessment) -> AssessmentOut:
        return cls(**{k: getattr(a, k) for k in cls.model_fields if k != "label"})


@app.get("/health/live")
async def live() -> dict:
    return {"status": "ok"}


@app.get("/health/ready")
async def ready() -> dict:
    async with db.engine.connect() as conn:
        await conn.execute(text("SELECT 1"))
    if app.state.scorer is None:  # can still gate and measure, but cannot score beats: not ready for traffic
        raise HTTPException(status.HTTP_503_SERVICE_UNAVAILABLE, {"status": "degraded", "model_missing": str(settings.model_path.name)})
    return {"status": "ok"}


@app.post("/v1/recordings", status_code=status.HTTP_201_CREATED, response_model=AssessmentOut)
async def assess_recording(body: RecordingIn, c: Caller = Depends(caller), session=Depends(session_for)) -> AssessmentOut:
    from biosignals_lab.pipeline import assess

    x = np.asarray(body.samples, dtype=np.float64)
    scorer = app.state.scorer
    a = await asyncio.to_thread(assess, x, body.sampling_hz, scorer)
    t = await asyncio.to_thread(triage.triage, a)
    row = db.Assessment(
        patient_id=str(body.patient_id), care_team_id=c.care_team_id, submitted_by=c.staff_id, recorded_at=body.recorded_at,
        sampling_hz=body.sampling_hz, seconds=round(len(x) / body.sampling_hz, 1), usable=a.usable, quality_reasons=list(a.reasons),
        heart_rate=a.heart_rate, hrv=a.hrv, beats=a.beats, abnormal_beats=a.abnormal_beats, abnormal_fraction=a.abnormal_fraction,
        max_score=a.max_score, threshold=a.threshold, model_sha256=(scorer.card.get("sha256") if scorer and a.usable else None),
        priority=t.priority.value, rules_fired=[r.id for r in t.rules], reason=t.reason, reason_source=t.reason_source,
    )
    session.add(row)
    await session.flush()
    if a.usable and scorer is not None:
        session.add(db.AiEvent(assessment_id=row.id, care_team_id=c.care_team_id, actor=c.staff_id, kind="beat_scoring",
                               model="beat_ae", provider="careloop", region=None, outcome="scored",
                               detail={"beats": a.beats, "abnormal_beats": a.abnormal_beats}))
    if t.outcome != "disabled" and t.outcome != "not_needed":
        session.add(db.AiEvent(assessment_id=row.id, care_team_id=c.care_team_id, actor=c.staff_id, kind="triage_reason",
                               model=t.model, provider=triage.PROVIDER, region=triage.REGION, outcome=t.outcome,
                               input_tokens=t.input_tokens, output_tokens=t.output_tokens, latency_ms=t.latency_ms,
                               detail={"rules_fired": len(t.rules), "removed": len(t.removed)}))
    await session.commit()
    log.info("assessment %s priority %s usable %s reason %s", row.id, t.priority.value, a.usable, t.reason_source)
    return AssessmentOut.of(row)


@app.get("/v1/patients/{patient_id}/assessments", response_model=list[AssessmentOut])
async def list_assessments(patient_id: uuid.UUID, session=Depends(session_for)) -> list[AssessmentOut]:
    rows = (await session.scalars(
        select(db.Assessment).where(db.Assessment.patient_id == str(patient_id)).order_by(db.Assessment.recorded_at.desc()).limit(100)
    )).all()
    return [AssessmentOut.of(r) for r in rows]

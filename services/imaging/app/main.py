"""HTTP surface of the imaging service. Identity arrives in headers set by the gateway from the verified session:
`X-CareLoop-Staff-Id` (the clinician) and `X-CareLoop-Care-Team` (the team whose rows this request may see).
Patients never call this service; results are clinician-only and labelled research use.
"""
from __future__ import annotations

import hashlib
import uuid
from contextlib import asynccontextmanager
from datetime import UTC, datetime
from typing import Annotated

from fastapi import Depends, FastAPI, File, Header, HTTPException, Request, Response, UploadFile, status
from pydantic import BaseModel, Field
from sqlalchemy import select, text
from sqlalchemy.exc import IntegrityError

from . import db
from .queue import make_queue
from .settings import settings
from .storage import make_storage

RESEARCH_LABEL = "Research use only. Synthetic data. Not for clinical decision making."


@asynccontextmanager
async def lifespan(app: FastAPI):
    from .models_fetch import ensure_models
    from .telemetry import configure

    await ensure_models()
    app.state.storage = make_storage()
    app.state.queue = make_queue()
    if settings.migrate_on_startup:
        from .migrate import upgrade

        await upgrade()
    configure(app, db.engine)
    yield
    await db.engine.dispose()


app = FastAPI(title="CareLoop imaging", version="0.1.0", lifespan=lifespan, docs_url="/docs" if settings.environment != "Production" else None)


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


class StudyOut(BaseModel):
    id: uuid.UUID
    patient_id: str
    status: db.StudyStatus
    status_reason: str | None
    content_hash: str
    created_at: datetime
    completed_at: datetime | None
    label: str = RESEARCH_LABEL


class ResultOut(BaseModel):
    study_id: uuid.UUID
    status: db.StudyStatus
    status_reason: str | None
    quality: dict
    measures: dict | None
    p_abnormal: float | None
    abnormal_flag: bool | None
    anomaly_score: float | None
    gated: bool
    models: dict
    heat_map_url: str | None
    mask_url: str | None
    latency_ms: int
    report: ReportOut | None
    label: str = RESEARCH_LABEL


class ReportOut(BaseModel):
    draft: str
    draft_model: str
    approved_text: str | None
    approved_by: str | None
    approved_at: datetime | None
    edited: bool


class ApproveIn(BaseModel):
    text: str = Field(min_length=1, max_length=4000)


@app.get("/health/live")
async def live() -> dict:
    return {"status": "ok"}


@app.get("/health/ready")
async def ready(request: Request) -> dict:
    async with db.engine.connect() as conn:
        await conn.execute(text("SELECT 1"))
    from .models_fetch import missing

    absent = missing()
    body = {"status": "ok" if not absent else "degraded", "models_missing": absent, "queue_depth": await request.app.state.queue.depth()}
    if absent:  # not ready to score: the Rollout stays Progressing until the model files are in place
        raise HTTPException(status.HTTP_503_SERVICE_UNAVAILABLE, body)
    return body


@app.post("/v1/studies", status_code=status.HTTP_202_ACCEPTED, response_model=StudyOut)
async def upload(request: Request, patient_id: Annotated[str, Header(alias="X-CareLoop-Patient-Id")], file: UploadFile = File(...),
                 c: Caller = Depends(caller), session=Depends(session_for)):
    data = await file.read()
    if not data or len(data) > settings.max_upload_bytes:
        raise HTTPException(status.HTTP_413_CONTENT_TOO_LARGE if data else status.HTTP_400_BAD_REQUEST, "empty or too large")
    # Hash the pixels, not the bytes, so the same image in two containers is one study (EC-IMG-004).
    from .pipeline import Pipeline

    try:
        study = Pipeline.read(data, file.filename or "study.dcm")
    except Exception as e:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, f"not a readable DICOM, PNG or JPEG ({type(e).__name__})") from e
    existing = (await session.execute(select(db.Study).where(db.Study.content_hash == study.content_hash))).scalar_one_or_none()
    if existing:
        return _study_out(existing)
    row = db.Study(id=uuid.uuid4(), patient_id=patient_id, care_team_id=c.care_team_id, uploaded_by=c.staff_id, content_hash=study.content_hash,
                   source_format=study.source_format, blob_key="")
    row.blob_key = f"{c.care_team_id}/{row.id}/study{_suffix(file.filename, study.source_format)}"
    await request.app.state.storage.put(row.blob_key, data, file.content_type or "application/octet-stream")
    session.add(row)
    try:
        await session.commit()
    except IntegrityError:  # two uploads raced; the first wins
        await session.rollback()
        existing = (await session.execute(select(db.Study).where(db.Study.content_hash == study.content_hash))).scalar_one()
        return _study_out(existing)
    await request.app.state.queue.publish({"study_id": str(row.id), "care_team_id": c.care_team_id})
    return _study_out(row)


@app.get("/v1/studies", response_model=list[StudyOut])
async def list_studies(patient_id: str | None = None, session=Depends(session_for)):
    q = select(db.Study).order_by(db.Study.created_at.desc()).limit(100)
    if patient_id:
        q = q.where(db.Study.patient_id == patient_id)
    return [_study_out(s) for s in (await session.execute(q)).scalars()]


@app.get("/v1/studies/{study_id}", response_model=StudyOut)
async def get_study(study_id: uuid.UUID, session=Depends(session_for)):
    return _study_out(await _load(session, study_id))


@app.get("/v1/studies/{study_id}/result", response_model=ResultOut)
async def get_result(study_id: uuid.UUID, session=Depends(session_for)):
    s = await _load(session, study_id)
    if s.result is None:
        raise HTTPException(status.HTTP_409_CONFLICT, f"study is {s.status.value}")
    r = s.result
    base = f"/v1/studies/{study_id}"
    rep = s.report
    return ResultOut(study_id=s.id, status=s.status, status_reason=s.status_reason, quality=r.quality, measures=r.measures, p_abnormal=r.p_abnormal,
                     abnormal_flag=r.abnormal_flag, anomaly_score=r.anomaly_score, gated=r.gated, models=r.models,
                     heat_map_url=f"{base}/heat.png" if r.heat_map_key else None, mask_url=f"{base}/mask.png" if r.mask_key else None,
                     latency_ms=r.latency_ms, report=_report_out(rep))


@app.get("/v1/studies/{study_id}/heat.png")
async def heat(study_id: uuid.UUID, request: Request, session=Depends(session_for)):
    s = await _load(session, study_id)
    if not s.result or not s.result.heat_map_key:
        raise HTTPException(status.HTTP_404_NOT_FOUND)
    return Response(await request.app.state.storage.get(s.result.heat_map_key), media_type="image/png")


@app.get("/v1/studies/{study_id}/mask.png")
async def mask(study_id: uuid.UUID, request: Request, session=Depends(session_for)):
    s = await _load(session, study_id)
    if not s.result or not s.result.mask_key:
        raise HTTPException(status.HTTP_404_NOT_FOUND)
    return Response(await request.app.state.storage.get(s.result.mask_key), media_type="image/png")


@app.post("/v1/studies/{study_id}/report/draft", response_model=ReportOut)
async def draft_report(study_id: uuid.UUID, c: Caller = Depends(caller), session=Depends(session_for)):
    from .report_agent import draft_for

    s = await _load(session, study_id)
    if s.status != db.StudyStatus.complete or s.result is None:
        raise HTTPException(status.HTTP_409_CONFLICT, "a draft needs a complete result")
    if s.report and s.report.approved_at:
        raise HTTPException(status.HTTP_409_CONFLICT, "report already approved")
    outcome = await draft_for(s.result, s.id, c)
    session.add(db.AiEvent(study_id=s.id, care_team_id=c.care_team_id, actor=c.staff_id, kind="report_draft" if outcome.ok else "report_refused",
                           model=outcome.model, provider=outcome.provider, region="us", outcome=outcome.outcome, input_tokens=outcome.input_tokens,
                           output_tokens=outcome.output_tokens, latency_ms=outcome.latency_ms, detail={"findings": outcome.findings_checked, "removed": outcome.removed}))
    if not outcome.ok:
        await session.commit()
        raise HTTPException(status.HTTP_503_SERVICE_UNAVAILABLE if outcome.outcome == "unavailable" else status.HTTP_422_UNPROCESSABLE_CONTENT,
                            "no draft; the clinician writes the report")
    if s.report:
        s.report.draft, s.report.draft_model = outcome.text, outcome.model or ""
    else:
        session.add(db.Report(study_id=s.id, care_team_id=c.care_team_id, draft=outcome.text, draft_model=outcome.model or ""))
    await session.commit()
    s = await _load(session, study_id)
    return _report_out(s.report)


@app.post("/v1/studies/{study_id}/report/approve", response_model=ReportOut)
async def approve_report(study_id: uuid.UUID, body: ApproveIn, c: Caller = Depends(caller), session=Depends(session_for)):
    """The clinician's text is what is stored; whether it differs from the draft is recorded (EC-IMG-007)."""
    s = await _load(session, study_id)
    if s.report is None:
        raise HTTPException(status.HTTP_409_CONFLICT, "draft first")
    r = s.report
    r.approved_text, r.approved_by, r.approved_at = body.text, c.staff_id, datetime.now(UTC)
    r.edited = body.text.strip() != r.draft.strip()
    session.add(db.AiEvent(study_id=s.id, care_team_id=c.care_team_id, actor=c.staff_id, kind="report_approve", outcome="approved",
                           detail={"edited": r.edited, "draft_sha256": hashlib.sha256(r.draft.encode()).hexdigest()[:16],
                                   "approved_sha256": hashlib.sha256(body.text.encode()).hexdigest()[:16]}))
    await session.commit()
    return _report_out(r)


@app.delete("/v1/studies/{study_id}", status_code=status.HTTP_204_NO_CONTENT)
async def delete_study(study_id: uuid.UUID, request: Request, c: Caller = Depends(caller), session=Depends(session_for)):
    s = await _load(session, study_id)
    await request.app.state.storage.delete_prefix(f"{c.care_team_id}/{study_id}")
    await session.delete(s)
    await session.commit()
    return Response(status_code=status.HTTP_204_NO_CONTENT)


async def _load(session, study_id: uuid.UUID) -> db.Study:
    s = (await session.execute(select(db.Study).where(db.Study.id == study_id))).scalar_one_or_none()
    if s is None:  # includes rows another team owns: the policy hides them, so this is a 404 not a 403
        raise HTTPException(status.HTTP_404_NOT_FOUND, "study not found")
    return s


def _study_out(s: db.Study) -> StudyOut:
    return StudyOut(id=s.id, patient_id=s.patient_id, status=s.status, status_reason=s.status_reason, content_hash=s.content_hash,
                    created_at=s.created_at, completed_at=s.completed_at)


def _report_out(r: db.Report | None) -> ReportOut | None:
    return None if r is None else ReportOut(draft=r.draft, draft_model=r.draft_model, approved_text=r.approved_text, approved_by=r.approved_by,
                                            approved_at=r.approved_at, edited=r.edited)


def _suffix(filename: str | None, fmt: str) -> str:
    from pathlib import Path

    return Path(filename).suffix.lower() if filename and Path(filename).suffix else {"dicom": ".dcm", "jpeg": ".jpg"}.get(fmt, ".png")

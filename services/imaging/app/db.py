"""Tables, sessions and row level security.

`studies` is scoped by `care_team_id`; every request sets `app.care_team` on its connection and Postgres
filters rows (EC-IMG-009). The service role is not the table owner, so the policies apply to it.
"""
from __future__ import annotations

import enum
import uuid
from datetime import UTC, datetime

from sqlalchemy import JSON, Boolean, DateTime, Enum, Float, ForeignKey, String, Text, UniqueConstraint, text
from sqlalchemy.ext.asyncio import AsyncSession, async_sessionmaker, create_async_engine
from sqlalchemy.orm import DeclarativeBase, Mapped, mapped_column, relationship

from .settings import settings


class Base(DeclarativeBase):
    pass


class StudyStatus(str, enum.Enum):
    pending = "pending"
    unsuitable = "unsuitable"
    complete = "complete"
    failed = "failed"


def _now() -> datetime:
    return datetime.now(UTC)


class Study(Base):
    __tablename__ = "studies"
    __table_args__ = (UniqueConstraint("care_team_id", "content_hash", name="uq_studies_team_hash"),)

    id: Mapped[uuid.UUID] = mapped_column(primary_key=True, default=uuid.uuid4)
    patient_id: Mapped[str] = mapped_column(String(64), index=True)
    care_team_id: Mapped[str] = mapped_column(String(64), index=True)
    uploaded_by: Mapped[str] = mapped_column(String(64))
    content_hash: Mapped[str] = mapped_column(String(64), index=True)
    source_format: Mapped[str] = mapped_column(String(16))
    blob_key: Mapped[str] = mapped_column(String(256))
    status: Mapped[StudyStatus] = mapped_column(Enum(StudyStatus, name="study_status"), default=StudyStatus.pending, index=True)
    status_reason: Mapped[str | None] = mapped_column(Text, nullable=True)
    created_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=_now)
    completed_at: Mapped[datetime | None] = mapped_column(DateTime(timezone=True), nullable=True)
    result: Mapped[Result | None] = relationship(back_populates="study", uselist=False, lazy="selectin")
    report: Mapped[Report | None] = relationship(back_populates="study", uselist=False, lazy="selectin")


class Result(Base):
    __tablename__ = "results"

    study_id: Mapped[uuid.UUID] = mapped_column(ForeignKey("studies.id", ondelete="CASCADE"), primary_key=True)
    care_team_id: Mapped[str] = mapped_column(String(64), index=True)
    quality: Mapped[dict] = mapped_column(JSON)
    measures: Mapped[dict | None] = mapped_column(JSON, nullable=True)
    p_abnormal: Mapped[float | None] = mapped_column(Float, nullable=True)
    abnormal_flag: Mapped[bool | None] = mapped_column(Boolean, nullable=True)
    anomaly_score: Mapped[float | None] = mapped_column(Float, nullable=True)
    gated: Mapped[bool] = mapped_column(Boolean, default=False)
    models: Mapped[dict] = mapped_column(JSON)  # name, version, weights hash, threshold per model (EC-IMG-006)
    heat_map_key: Mapped[str | None] = mapped_column(String(256), nullable=True)
    mask_key: Mapped[str | None] = mapped_column(String(256), nullable=True)
    latency_ms: Mapped[int] = mapped_column()
    created_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=_now)
    study: Mapped[Study] = relationship(back_populates="result")


class Report(Base):
    __tablename__ = "reports"

    study_id: Mapped[uuid.UUID] = mapped_column(ForeignKey("studies.id", ondelete="CASCADE"), primary_key=True)
    care_team_id: Mapped[str] = mapped_column(String(64), index=True)
    draft: Mapped[str] = mapped_column(Text)
    draft_model: Mapped[str] = mapped_column(String(64))
    approved_text: Mapped[str | None] = mapped_column(Text, nullable=True)
    approved_by: Mapped[str | None] = mapped_column(String(64), nullable=True)
    approved_at: Mapped[datetime | None] = mapped_column(DateTime(timezone=True), nullable=True)
    edited: Mapped[bool] = mapped_column(Boolean, default=False)
    created_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=_now)
    study: Mapped[Study] = relationship(back_populates="report")


class AiEvent(Base):
    """One row per model call or agent step; ids, counts and outcomes only, never text (AGENTS.md section 9)."""

    __tablename__ = "ai_events"

    id: Mapped[uuid.UUID] = mapped_column(primary_key=True, default=uuid.uuid4)
    study_id: Mapped[uuid.UUID | None] = mapped_column(nullable=True, index=True)
    care_team_id: Mapped[str] = mapped_column(String(64))
    actor: Mapped[str] = mapped_column(String(64))  # staff id or "worker"
    kind: Mapped[str] = mapped_column(String(32))  # inference | report_draft | report_approve | report_refused
    model: Mapped[str | None] = mapped_column(String(64), nullable=True)
    provider: Mapped[str | None] = mapped_column(String(32), nullable=True)
    region: Mapped[str | None] = mapped_column(String(16), nullable=True)
    outcome: Mapped[str] = mapped_column(String(32))
    input_tokens: Mapped[int | None] = mapped_column(nullable=True)
    output_tokens: Mapped[int | None] = mapped_column(nullable=True)
    latency_ms: Mapped[int | None] = mapped_column(nullable=True)
    detail: Mapped[dict | None] = mapped_column(JSON, nullable=True)  # counts and flags only
    created_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=_now)


RLS_SQL = """
ALTER TABLE studies ENABLE ROW LEVEL SECURITY;
ALTER TABLE studies FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS studies_by_care_team ON studies;
CREATE POLICY studies_by_care_team ON studies
  USING (care_team_id = current_setting('app.care_team', true))
  WITH CHECK (care_team_id = current_setting('app.care_team', true));
ALTER TABLE results ENABLE ROW LEVEL SECURITY;
ALTER TABLE results FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS results_by_care_team ON results;
CREATE POLICY results_by_care_team ON results
  USING (care_team_id = current_setting('app.care_team', true))
  WITH CHECK (care_team_id = current_setting('app.care_team', true));
ALTER TABLE reports ENABLE ROW LEVEL SECURITY;
ALTER TABLE reports FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS reports_by_care_team ON reports;
CREATE POLICY reports_by_care_team ON reports
  USING (care_team_id = current_setting('app.care_team', true))
  WITH CHECK (care_team_id = current_setting('app.care_team', true));
"""

# The worker reads any team's pending study: it runs as the same login but sets the team per message.
WORKER_TEAM = "__worker__"


def make_engine(url: str | None = None):
    url = url or settings.database_url
    kwargs = {"pool_pre_ping": True}
    if url.startswith("sqlite+aiosqlite://") and ":memory:" in (url + ":memory:" if url.endswith("//") else url):
        from sqlalchemy.pool import StaticPool  # one shared in-memory database for the tests, no file, no fsync

        kwargs = {"poolclass": StaticPool, "connect_args": {"check_same_thread": False}}
    if settings.database_entra_auth and url.startswith("postgresql+asyncpg"):
        from azure.identity import DefaultAzureCredential

        cred = DefaultAzureCredential()
        kwargs["connect_args"] = {"password": lambda: cred.get_token("https://ossrdbms-aad.database.windows.net/.default").token}
    return create_async_engine(url, **kwargs)


engine = make_engine()
SessionLocal = async_sessionmaker(engine, expire_on_commit=False)


async def scoped_session(care_team_id: str) -> AsyncSession:
    """A session whose connection carries the caller's care team for the row level policies."""
    session = SessionLocal()
    if session.bind.dialect.name == "postgresql":  # SQLite in unit tests has no policies; the Postgres test covers them
        await session.execute(text("SELECT set_config('app.care_team', :t, false)"), {"t": care_team_id})
    return session

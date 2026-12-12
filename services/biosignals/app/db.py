"""Tables, sessions and row level security.

`assessments` is scoped by `care_team_id`; every request sets `app.care_team` on its connection and Postgres filters
rows. The service role is not the table owner, so the policies apply to it. Samples are never stored: only the numbers
the pipeline derived from them.
"""
from __future__ import annotations

import uuid
from datetime import UTC, datetime

from sqlalchemy import JSON, Boolean, DateTime, Float, String, Text, text
from sqlalchemy.ext.asyncio import AsyncSession, async_sessionmaker, create_async_engine
from sqlalchemy.orm import DeclarativeBase, Mapped, mapped_column

from .settings import settings


class Base(DeclarativeBase):
    pass


def _now() -> datetime:
    return datetime.now(UTC)


class Assessment(Base):
    __tablename__ = "assessments"

    id: Mapped[uuid.UUID] = mapped_column(primary_key=True, default=uuid.uuid4)
    patient_id: Mapped[str] = mapped_column(String(64), index=True)
    care_team_id: Mapped[str] = mapped_column(String(64), index=True)
    submitted_by: Mapped[str] = mapped_column(String(64))
    recorded_at: Mapped[datetime] = mapped_column(DateTime(timezone=True))
    sampling_hz: Mapped[float] = mapped_column(Float)
    seconds: Mapped[float] = mapped_column(Float)
    usable: Mapped[bool] = mapped_column(Boolean)
    quality_reasons: Mapped[list] = mapped_column(JSON)
    heart_rate: Mapped[float | None] = mapped_column(Float, nullable=True)
    hrv: Mapped[dict | None] = mapped_column(JSON, nullable=True)
    beats: Mapped[int] = mapped_column()
    abnormal_beats: Mapped[int] = mapped_column()
    abnormal_fraction: Mapped[float | None] = mapped_column(Float, nullable=True)
    max_score: Mapped[float | None] = mapped_column(Float, nullable=True)
    threshold: Mapped[float | None] = mapped_column(Float, nullable=True)
    model_sha256: Mapped[str | None] = mapped_column(String(64), nullable=True)
    priority: Mapped[str] = mapped_column(String(16), index=True)
    rules_fired: Mapped[list] = mapped_column(JSON)
    reason: Mapped[str] = mapped_column(Text)
    reason_source: Mapped[str] = mapped_column(String(16))
    created_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), default=_now)


class AiEvent(Base):
    """One row per model call or agent run; ids, counts and outcomes only, never text (AGENTS.md section 9)."""

    __tablename__ = "ai_events"

    id: Mapped[uuid.UUID] = mapped_column(primary_key=True, default=uuid.uuid4)
    assessment_id: Mapped[uuid.UUID | None] = mapped_column(nullable=True, index=True)
    care_team_id: Mapped[str] = mapped_column(String(64))
    actor: Mapped[str] = mapped_column(String(64))
    kind: Mapped[str] = mapped_column(String(32))  # beat_scoring | triage_reason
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
ALTER TABLE assessments ENABLE ROW LEVEL SECURITY;
ALTER TABLE assessments FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS assessments_by_care_team ON assessments;
CREATE POLICY assessments_by_care_team ON assessments
  USING (care_team_id = current_setting('app.care_team', true))
  WITH CHECK (care_team_id = current_setting('app.care_team', true));
"""


def make_engine(url: str | None = None):
    url = url or settings.database_url
    kwargs = {"pool_pre_ping": True}
    if url.startswith("sqlite+aiosqlite://") and ":memory:" in url:
        from sqlalchemy.pool import StaticPool  # one shared in-memory database for the tests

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
    if session.bind.dialect.name == "postgresql":  # SQLite in unit tests has no policies
        await session.execute(text("SELECT set_config('app.care_team', :t, false)"), {"t": care_team_id})
    return session

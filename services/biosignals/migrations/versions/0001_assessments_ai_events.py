"""assessments and ai_events with row level security by care team

Revision ID: 0001
Revises: None
"""
import sqlalchemy as sa
from alembic import op

from app.db import RLS_SQL

revision = "0001"
down_revision = None
branch_labels = None
depends_on = None


def upgrade() -> None:
    op.create_table(
        "assessments",
        sa.Column("id", sa.Uuid(), primary_key=True),
        sa.Column("patient_id", sa.String(64), nullable=False, index=True),
        sa.Column("care_team_id", sa.String(64), nullable=False, index=True),
        sa.Column("submitted_by", sa.String(64), nullable=False),
        sa.Column("recorded_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("sampling_hz", sa.Float(), nullable=False),
        sa.Column("seconds", sa.Float(), nullable=False),
        sa.Column("usable", sa.Boolean(), nullable=False),
        sa.Column("quality_reasons", sa.JSON(), nullable=False),
        sa.Column("heart_rate", sa.Float()),
        sa.Column("hrv", sa.JSON()),
        sa.Column("beats", sa.Integer(), nullable=False),
        sa.Column("abnormal_beats", sa.Integer(), nullable=False),
        sa.Column("abnormal_fraction", sa.Float()),
        sa.Column("max_score", sa.Float()),
        sa.Column("threshold", sa.Float()),
        sa.Column("model_sha256", sa.String(64)),
        sa.Column("priority", sa.String(16), nullable=False, index=True),
        sa.Column("rules_fired", sa.JSON(), nullable=False),
        sa.Column("reason", sa.Text(), nullable=False),
        sa.Column("reason_source", sa.String(16), nullable=False),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
    )
    op.create_table(
        "ai_events",
        sa.Column("id", sa.Uuid(), primary_key=True),
        sa.Column("assessment_id", sa.Uuid(), index=True),
        sa.Column("care_team_id", sa.String(64), nullable=False),
        sa.Column("actor", sa.String(64), nullable=False),
        sa.Column("kind", sa.String(32), nullable=False),
        sa.Column("model", sa.String(64)),
        sa.Column("provider", sa.String(32)),
        sa.Column("region", sa.String(16)),
        sa.Column("outcome", sa.String(32), nullable=False),
        sa.Column("input_tokens", sa.Integer()),
        sa.Column("output_tokens", sa.Integer()),
        sa.Column("latency_ms", sa.Integer()),
        sa.Column("detail", sa.JSON()),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
    )
    if op.get_bind().dialect.name == "postgresql":
        for stmt in RLS_SQL.strip().split(";"):
            if stmt.strip():
                op.execute(stmt)


def downgrade() -> None:
    op.drop_table("ai_events")
    op.drop_table("assessments")

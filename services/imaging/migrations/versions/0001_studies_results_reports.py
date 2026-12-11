"""studies, results, reports, ai_events with row level security by care team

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
    status = sa.Enum("pending", "unsuitable", "complete", "failed", name="study_status")
    op.create_table(
        "studies",
        sa.Column("id", sa.Uuid(), primary_key=True),
        sa.Column("patient_id", sa.String(64), nullable=False, index=True),
        sa.Column("care_team_id", sa.String(64), nullable=False, index=True),
        sa.Column("uploaded_by", sa.String(64), nullable=False),
        sa.Column("content_hash", sa.String(64), nullable=False, index=True),
        sa.Column("source_format", sa.String(16), nullable=False),
        sa.Column("blob_key", sa.String(256), nullable=False),
        sa.Column("status", status, nullable=False, index=True),
        sa.Column("status_reason", sa.Text()),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
        sa.Column("completed_at", sa.DateTime(timezone=True)),
        sa.UniqueConstraint("care_team_id", "content_hash", name="uq_studies_team_hash"),
    )
    op.create_table(
        "results",
        sa.Column("study_id", sa.Uuid(), sa.ForeignKey("studies.id", ondelete="CASCADE"), primary_key=True),
        sa.Column("care_team_id", sa.String(64), nullable=False, index=True),
        sa.Column("quality", sa.JSON(), nullable=False),
        sa.Column("measures", sa.JSON()),
        sa.Column("p_abnormal", sa.Float()),
        sa.Column("abnormal_flag", sa.Boolean()),
        sa.Column("anomaly_score", sa.Float()),
        sa.Column("gated", sa.Boolean(), nullable=False),
        sa.Column("models", sa.JSON(), nullable=False),
        sa.Column("heat_map_key", sa.String(256)),
        sa.Column("mask_key", sa.String(256)),
        sa.Column("latency_ms", sa.Integer(), nullable=False),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
    )
    op.create_table(
        "reports",
        sa.Column("study_id", sa.Uuid(), sa.ForeignKey("studies.id", ondelete="CASCADE"), primary_key=True),
        sa.Column("care_team_id", sa.String(64), nullable=False, index=True),
        sa.Column("draft", sa.Text(), nullable=False),
        sa.Column("draft_model", sa.String(64), nullable=False),
        sa.Column("approved_text", sa.Text()),
        sa.Column("approved_by", sa.String(64)),
        sa.Column("approved_at", sa.DateTime(timezone=True)),
        sa.Column("edited", sa.Boolean(), nullable=False),
        sa.Column("created_at", sa.DateTime(timezone=True), nullable=False),
    )
    op.create_table(
        "ai_events",
        sa.Column("id", sa.Uuid(), primary_key=True),
        sa.Column("study_id", sa.Uuid(), index=True),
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
    for t in ("ai_events", "reports", "results", "studies"):
        op.drop_table(t)
    sa.Enum(name="study_status").drop(op.get_bind(), checkfirst=True)

"""Schema migrations with Alembic, run on startup in dev and by the pipeline elsewhere."""
from __future__ import annotations

import asyncio
from pathlib import Path

from alembic import command
from alembic.config import Config

from .settings import settings


def _config() -> Config:
    cfg = Config()
    cfg.set_main_option("script_location", str(Path(__file__).resolve().parents[1] / "migrations"))
    cfg.set_main_option("sqlalchemy.url", settings.database_url)
    return cfg


async def upgrade() -> None:
    await asyncio.to_thread(command.upgrade, _config(), "head")

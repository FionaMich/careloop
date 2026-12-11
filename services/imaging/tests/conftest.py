"""Service tests run on SQLite with the tiny fixture models in tests/models; the one Postgres test uses testcontainers."""
import os
from pathlib import Path

HERE = Path(__file__).resolve().parent
os.environ.setdefault("IMAGING_DATABASE_URL", "sqlite+aiosqlite:///:memory:")
os.environ.setdefault("IMAGING_STORAGE", f"local:{HERE.parent / '.test-studies'}")
os.environ.setdefault("IMAGING_QUEUE", "memory:")
os.environ.setdefault("IMAGING_MODELS_DIR", str(HERE / "models"))
os.environ.setdefault("IMAGING_MIGRATE_ON_STARTUP", "false")
os.environ.pop("ANTHROPIC_API_KEY", None)

import pytest
from httpx import ASGITransport, AsyncClient

from app import db
from app.main import app
from app.pipeline import Pipeline
from app.worker import Worker


@pytest.fixture(autouse=True)
async def fresh_schema():
    async with db.engine.begin() as conn:
        await conn.run_sync(db.Base.metadata.drop_all)
        await conn.run_sync(db.Base.metadata.create_all)
    yield


@pytest.fixture
async def client():
    async with app.router.lifespan_context(app), AsyncClient(transport=ASGITransport(app=app), base_url="http://imaging") as c:
        c.worker = Worker(Pipeline(os.environ["IMAGING_MODELS_DIR"]), app.state.storage)
        c.drain = lambda: app.state.queue.drain(c.worker.handle)
        yield c

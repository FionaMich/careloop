"""Service tests run on SQLite with the lab's own ONNX model; no model provider is ever called."""
import os

os.environ.setdefault("BIOSIGNALS_DATABASE_URL", "sqlite+aiosqlite:///:memory:")
os.environ.setdefault("BIOSIGNALS_MIGRATE_ON_STARTUP", "false")
os.environ.pop("ANTHROPIC_API_KEY", None)
os.environ.pop("LANGSMITH_API_KEY", None)

import pytest
from httpx import ASGITransport, AsyncClient

from app import db, triage
from app.main import app

STAFF = {"X-CareLoop-Staff-Id": "staff-synthetic-1", "X-CareLoop-Care-Team": "team-a"}


@pytest.fixture(autouse=True)
async def fresh_schema():
    async with db.engine.begin() as conn:
        await conn.run_sync(db.Base.metadata.drop_all)
        await conn.run_sync(db.Base.metadata.create_all)
    yield


@pytest.fixture(autouse=True)
def no_model(monkeypatch):
    """Every test starts with the real (unreachable) model function; tests that want a model install a fake."""
    monkeypatch.setattr(triage, "model_call", triage._call_model)
    monkeypatch.setattr(triage, "_graph", None)


@pytest.fixture
async def client():
    async with app.router.lifespan_context(app), AsyncClient(transport=ASGITransport(app=app), base_url="http://biosignals") as c:
        yield c

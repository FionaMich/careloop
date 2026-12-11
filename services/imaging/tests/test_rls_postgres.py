"""EC-IMG-009: the row level policy, on a real Postgres, hides another care team's studies even from a query with no filter."""
import os
import shutil
import uuid

import pytest
from sqlalchemy import select, text
from sqlalchemy.ext.asyncio import async_sessionmaker, create_async_engine

from app import db

pytestmark = pytest.mark.skipif(not shutil.which("docker") or os.environ.get("CI_NO_DOCKER"), reason="needs Docker for Postgres")


@pytest.fixture(scope="module")
def pg_url():
    from testcontainers.postgres import PostgresContainer

    with PostgresContainer("postgres:17", driver="asyncpg") as pg:
        yield pg.get_connection_url()


async def test_EC_IMG_009_a_study_outside_the_callers_care_team_is_invisible(pg_url):
    engine = create_async_engine(pg_url)
    async with engine.begin() as conn:
        await conn.run_sync(db.Base.metadata.create_all)
        for stmt in db.RLS_SQL.strip().split(";"):
            if stmt.strip():
                await conn.execute(text(stmt))
        # The service role must not be the owner (owners bypass policies unless FORCE applies; we force it anyway).
        await conn.execute(text("CREATE ROLE imaging_app_rw LOGIN NOBYPASSRLS PASSWORD 'x'"))
        await conn.execute(text("GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO imaging_app_rw"))
    app_engine = create_async_engine(pg_url.replace("test:test@", "imaging_app_rw:x@"))
    Session = async_sessionmaker(app_engine, expire_on_commit=False)

    async def scoped(team):
        s = Session()
        await s.execute(text("SELECT set_config('app.care_team', :t, false)"), {"t": team})
        return s

    sid_a = uuid.uuid4()
    async with await scoped("team-a") as s:
        s.add(db.Study(id=sid_a, patient_id="p1", care_team_id="team-a", uploaded_by="dr-ada", content_hash="h1", source_format="png", blob_key="k"))
        await s.commit()
    async with await scoped("team-b") as s:
        assert (await s.execute(select(db.Study))).scalars().all() == []  # no filter, still nothing
        assert (await s.execute(select(db.Study).where(db.Study.id == sid_a))).scalar_one_or_none() is None
        s.add(db.Study(id=uuid.uuid4(), patient_id="p2", care_team_id="team-a", uploaded_by="dr-bola", content_hash="h2", source_format="png", blob_key="k"))
        with pytest.raises(Exception, match="row-level security|policy"):
            await s.commit()
    await app_engine.dispose()
    await engine.dispose()

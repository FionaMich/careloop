"""Consumes study ids from the queue and writes results. Idempotent: a message for a study that already has a
result is acknowledged and ignored, so a redelivery never produces a second inference (EC-IMG-004, EC-IMG-005)."""
from __future__ import annotations

import asyncio
import logging
import signal
import uuid
from datetime import UTC, datetime

from sqlalchemy import select, text

from . import db
from .pipeline import Pipeline
from .queue import make_queue
from .settings import settings
from .storage import make_storage

log = logging.getLogger("imaging.worker")


class Worker:
    def __init__(self, pipeline: Pipeline, storage, session_factory=None):
        self.pipeline = pipeline
        self.storage = storage
        self.session_factory = session_factory or db.scoped_session

    async def handle(self, message: dict) -> None:
        study_id, team = uuid.UUID(message["study_id"]), message["care_team_id"]
        async with await self.session_factory(team) as session:
            study = (await session.execute(select(db.Study).where(db.Study.id == study_id))).scalar_one_or_none()
            if study is None or study.status != db.StudyStatus.pending:
                log.info("study %s skipped: %s", study_id, "missing" if study is None else study.status.value)
                return
            try:
                data = await self.storage.get(study.blob_key)
                parsed = await asyncio.to_thread(self.pipeline.read, data, study.blob_key)
                outcome = await asyncio.to_thread(self.pipeline.run, parsed)
            except Exception as e:
                log.exception("inference failed for study %s (%s)", study_id, type(e).__name__)
                study.status, study.status_reason = db.StudyStatus.failed, type(e).__name__
                await session.commit()
                return
            prefix = f"{team}/{study_id}"
            heat_key = mask_key = None
            if outcome.heat_map_png:
                heat_key = f"{prefix}/heat.png"
                await self.storage.put(heat_key, outcome.heat_map_png, "image/png")
            if outcome.mask_png:
                mask_key = f"{prefix}/mask.png"
                await self.storage.put(mask_key, outcome.mask_png, "image/png")
            session.add(db.Result(study_id=study_id, care_team_id=team, quality=outcome.quality, measures=outcome.measures,
                                  p_abnormal=outcome.p_abnormal, abnormal_flag=outcome.abnormal_flag, anomaly_score=outcome.anomaly_score,
                                  gated=outcome.gated, models=outcome.models, heat_map_key=heat_key, mask_key=mask_key, latency_ms=outcome.latency_ms))
            session.add(db.AiEvent(study_id=study_id, care_team_id=team, actor="worker", kind="inference", model="onnx:" + outcome.models["classifier"]["version"],
                                   provider="local", region="in-cluster", outcome=outcome.status, latency_ms=outcome.latency_ms,
                                   detail={"gated": outcome.gated, "rules_rejected": not outcome.quality["accepted"]}))
            study.status = db.StudyStatus(outcome.status)
            study.status_reason = outcome.reason
            study.completed_at = datetime.now(UTC)
            await session.commit()
            log.info("study %s %s in %d ms", study_id, outcome.status, outcome.latency_ms)


async def main() -> None:
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(name)s %(levelname)s %(message)s")
    from .models_fetch import ensure_models
    from .telemetry import configure

    configure(engine=db.engine)
    await ensure_models()
    async with db.engine.connect() as conn:
        await conn.execute(text("SELECT 1"))
    worker = Worker(Pipeline(settings.models_dir), make_storage())
    stop = asyncio.Event()
    loop = asyncio.get_running_loop()
    for sig in (signal.SIGINT, signal.SIGTERM):
        loop.add_signal_handler(sig, stop.set)
    log.info("imaging worker ready, models from %s", settings.models_dir)
    await make_queue().consume(worker.handle, stop)


if __name__ == "__main__":
    asyncio.run(main())

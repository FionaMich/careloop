import uuid

import pytest

from app import db
from app.main import RESEARCH_LABEL
from tests.helpers import TEAM_A, png_bytes


async def upload(client, data: bytes, headers=TEAM_A, patient="pat-1", name="chest.png"):
    return await client.post("/v1/studies", files={"file": (name, data, "image/png")}, headers={**headers, "X-CareLoop-Patient-Id": patient})


async def test_upload_is_accepted_queued_and_completed_by_the_worker_with_a_research_label(client):
    r = await upload(client, png_bytes())
    assert r.status_code == 202 and r.json()["status"] == "pending" and r.json()["label"] == RESEARCH_LABEL
    sid = r.json()["id"]
    assert (await client.get(f"/v1/studies/{sid}/result", headers=TEAM_A)).status_code == 409  # EC-IMG-005: no partial result
    await client.drain()
    res = (await client.get(f"/v1/studies/{sid}/result", headers=TEAM_A)).json()
    assert res["status"] in ("complete", "unsuitable") and set(res["models"]) == {"classifier", "lung_unet", "patchcore"}
    if res["status"] == "complete":
        assert 0 <= res["p_abnormal"] <= 1 and res["heat_map_url"] and res["mask_url"]
        heat = await client.get(res["heat_map_url"], headers=TEAM_A)
        assert heat.status_code == 200 and heat.headers["content-type"] == "image/png"


async def test_EC_IMG_004_the_same_pixels_uploaded_twice_are_one_study(client):
    first = (await upload(client, png_bytes(seed=3))).json()
    again = (await upload(client, png_bytes(seed=3), name="copy.png")).json()
    assert again["id"] == first["id"]
    assert len((await client.get("/v1/studies", headers=TEAM_A)).json()) == 1


async def test_EC_IMG_006_result_names_every_model_and_its_weights_hash(client):
    sid = (await upload(client, png_bytes(seed=5))).json()["id"]
    await client.drain()
    models = (await client.get(f"/v1/studies/{sid}/result", headers=TEAM_A)).json()["models"]
    assert models["classifier"]["version"] == "fixture" and len(models["classifier"]["weights_sha256"]) >= 16
    assert "threshold" in models["classifier"]


async def test_EC_IMG_002_a_blank_image_is_unsuitable_with_a_readable_reason(client):
    import io

    import numpy as np
    from PIL import Image

    buf = io.BytesIO()
    Image.fromarray(np.full((512, 512), 250, dtype=np.uint8)).save(buf, format="PNG")
    sid = (await upload(client, buf.getvalue())).json()["id"]
    await client.drain()
    s = (await client.get(f"/v1/studies/{sid}", headers=TEAM_A)).json()
    assert s["status"] == "unsuitable" and s["status_reason"]


async def test_unreadable_upload_is_a_400_and_identity_is_required(client):
    assert (await upload(client, b"not an image")).status_code == 400
    r = await client.post("/v1/studies", files={"file": ("x.png", png_bytes(), "image/png")}, headers={"X-CareLoop-Patient-Id": "p"})
    assert r.status_code == 401


async def test_EC_IMG_007_approval_stores_the_clinicians_text_and_records_the_edit(client):
    sid = (await upload(client, png_bytes(seed=7))).json()["id"]
    await client.drain()
    # Drafting is off without a key: the service says so and the clinician writes the report themselves.
    r = await client.post(f"/v1/studies/{sid}/report/draft", headers=TEAM_A)
    assert r.status_code in (422, 503)
    async with await db.scoped_session("team-a") as s:
        s.add(db.Report(study_id=uuid.UUID(sid), care_team_id="team-a", draft="Model draft.", draft_model="test"))
        await s.commit()
    r = await client.post(f"/v1/studies/{sid}/report/approve", json={"text": "Clinician's own wording."}, headers=TEAM_A)
    assert r.status_code == 200 and r.json()["edited"] is True and r.json()["approved_by"] == "dr-ada"
    async with await db.scoped_session("team-a") as s:
        from sqlalchemy import select

        kinds = {e.kind for e in (await s.execute(select(db.AiEvent))).scalars()}
    assert {"inference", "report_approve"} <= kinds


async def test_worker_marks_a_study_failed_when_inference_raises_and_skips_a_redelivered_message(client, monkeypatch):
    sid = (await upload(client, png_bytes(seed=9))).json()["id"]

    def boom(*_a, **_k):
        raise RuntimeError("model exploded")

    monkeypatch.setattr(client.worker.pipeline, "run", boom)
    await client.drain()
    s = (await client.get(f"/v1/studies/{sid}", headers=TEAM_A)).json()
    assert s["status"] == "failed" and s["status_reason"] == "RuntimeError"
    await client.worker.handle({"study_id": sid, "care_team_id": "team-a"})  # duplicate delivery changes nothing
    assert (await client.get(f"/v1/studies/{sid}", headers=TEAM_A)).json()["status"] == "failed"


@pytest.mark.parametrize("path", ["/health/live", "/health/ready"])
async def test_health(client, path):
    r = await client.get(path)
    assert r.status_code == 200 and r.json()["status"] == "ok"

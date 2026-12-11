"""Model files are versioned artefacts, not code: they live in the `models` Blob container (written by the lab's
training run, registered in Azure Machine Learning) and are pulled into the pod's empty volume at startup."""
from __future__ import annotations

import asyncio
import logging
from pathlib import Path

from .settings import settings

log = logging.getLogger("imaging.models")
REQUIRED = ("abnormality-densenet121.onnx", "abnormality-densenet121.json", "patch-features.onnx", "lung-unet.onnx", "lung-unet.json", "patchcore-bank.npz")


def missing(models_dir: Path = settings.models_dir) -> list[str]:
    return [n for n in REQUIRED if not (models_dir / n).exists()]


async def ensure_models(models_dir: Path = settings.models_dir) -> None:
    if not missing(models_dir):
        return
    if not settings.models_source:
        log.warning("models missing in %s and IMAGING_MODELS_SOURCE unset: %s", models_dir, missing(models_dir))
        return
    kind, target = settings.models_source.split(":", 1)
    if kind != "blob":
        raise ValueError(f"unsupported models source {kind}")
    await asyncio.to_thread(_download_blobs, target, models_dir)
    still = missing(models_dir)
    if still:
        raise RuntimeError(f"model download incomplete: {still}")
    log.info("models ready in %s", models_dir)


def _download_blobs(container_url: str, models_dir: Path) -> None:
    from azure.identity import DefaultAzureCredential
    from azure.storage.blob import ContainerClient

    models_dir.mkdir(parents=True, exist_ok=True)
    client = ContainerClient.from_container_url(container_url, credential=DefaultAzureCredential())
    for blob in client.list_blobs():
        dest = models_dir / Path(blob.name).name
        if dest.exists() and dest.stat().st_size == blob.size:
            continue
        with dest.open("wb") as f:
            client.download_blob(blob.name).readinto(f)
        log.info("downloaded %s (%d bytes)", dest.name, blob.size)

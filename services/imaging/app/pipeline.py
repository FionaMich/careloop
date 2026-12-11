"""One study in, one result out: de-identify, rules, gate, networks, measures, pictures.

Order matters (ADR 0009): the free, readable rules first; then the anomaly gate; only then the classifier
and the U-Net. A gated study carries no probability at all.
"""
from __future__ import annotations

import io
import time
from dataclasses import asdict, dataclass
from pathlib import Path

import numpy as np
from imaging_lab import classical, quality
from imaging_lab.dicom import Study, read_study
from imaging_lab.scoring import Scorer
from PIL import Image


@dataclass(frozen=True)
class Outcome:
    status: str  # unsuitable | complete
    reason: str | None
    quality: dict
    measures: dict | None
    p_abnormal: float | None
    abnormal_flag: bool | None
    anomaly_score: float | None
    gated: bool
    models: dict
    heat_map_png: bytes | None
    mask_png: bytes | None
    latency_ms: int


def _png(arr: np.ndarray, cmap: bool = False) -> bytes:
    """A small PNG: grey for masks, a warm ramp for heat maps. No identifiers anywhere near it."""
    a = np.clip(arr, 0, 1)
    if cmap:
        r = np.clip(1.5 * a, 0, 1)
        g = np.clip(1.5 * a - 0.5, 0, 1)
        b = np.clip(3 * a - 2.0, 0, 1)
        rgba = np.stack([r, g, b, np.clip(a * 1.6, 0, 1)], -1)
        img = Image.fromarray((rgba * 255).astype(np.uint8), "RGBA")
    else:
        img = Image.fromarray((a * 255).astype(np.uint8), "L")
    buf = io.BytesIO()
    img.save(buf, format="PNG", optimize=True)
    return buf.getvalue()


def _resized_mask(mask: np.ndarray, shape: tuple[int, int]) -> np.ndarray:
    import cv2

    return cv2.resize(mask.astype(np.uint8), (shape[1], shape[0]), interpolation=cv2.INTER_NEAREST) > 0


class Pipeline:
    def __init__(self, models_dir: Path | str):
        self.scorer = Scorer(models_dir)

    @staticmethod
    def read(data: bytes, filename: str) -> Study:
        """Bytes to a de-identified `Study`; works without models so the upload path can hash and validate."""
        suffix = Path(filename).suffix.lower() or ".dcm"
        import tempfile

        with tempfile.NamedTemporaryFile(suffix=suffix, delete=True) as f:
            f.write(data)
            f.flush()
            return read_study(f.name)

    def run(self, study: Study) -> Outcome:
        t0 = time.perf_counter()
        q = quality.check(study.pixels, body_part=study.body_part, view=study.view)
        models = self.scorer.model_versions()
        if not q.accepted:
            return Outcome("unsuitable", "; ".join(q.rejects), asdict(q), None, None, None, None, False, models, None, None, _ms(t0))
        s = self.scorer.score(study.pixels)
        if s.gated:
            return Outcome("unsuitable", f"unlike the normal films the gate was set on (score {s.anomaly_score:.2f})", asdict(q), None, None, None,
                           s.anomaly_score, True, models, _png(_norm(_up(s.patch_map, (224, 224))), cmap=True), None, _ms(t0))
        mask = _resized_mask(s.lung_mask, study.pixels.shape)
        measures = asdict(classical.measure(study.pixels, mask))
        measures["lung_mask_source"] = "unet"
        return Outcome("complete", None, asdict(q), measures, s.p_abnormal, s.p_abnormal >= self.scorer.threshold, s.anomaly_score, False, models,
                       _png(s.heat_map, cmap=True), _png(mask.astype(np.float32)), _ms(t0))


def _ms(t0: float) -> int:
    return int((time.perf_counter() - t0) * 1000)


def _up(a: np.ndarray, shape: tuple[int, int]) -> np.ndarray:
    import cv2

    return cv2.resize(a.astype(np.float32), (shape[1], shape[0]), interpolation=cv2.INTER_CUBIC)


def _norm(a: np.ndarray) -> np.ndarray:
    return (a - a.min()) / (a.max() - a.min()) if a.max() > a.min() else np.zeros_like(a)

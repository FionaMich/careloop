"""Run-time beat scoring with ONNX Runtime (no PyTorch), used by the biosignals service."""

from __future__ import annotations

import json
from dataclasses import dataclass
from pathlib import Path

import numpy as np


@dataclass(frozen=True)
class BeatScores:
    scores: np.ndarray
    abnormal: np.ndarray  # bool per beat
    threshold: float

    @property
    def abnormal_fraction(self) -> float:
        return float(self.abnormal.mean()) if len(self.abnormal) else 0.0


class BeatScorer:
    """Loads `<name>.onnx` and its sidecar `<name>.json` (threshold, model hash, training set)."""

    def __init__(self, model_path: Path):
        import onnxruntime as ort

        self.session = ort.InferenceSession(str(model_path), providers=["CPUExecutionProvider"])
        self.card = json.loads(model_path.with_suffix(".json").read_text())
        self.threshold = float(self.card["threshold"])

    def score(self, beats: np.ndarray) -> BeatScores:
        if len(beats) == 0:
            return BeatScores(np.empty(0), np.empty(0, dtype=bool), self.threshold)
        recon = self.session.run(None, {"beats": beats.astype(np.float32)})[0]
        s = ((recon - beats) ** 2).mean(axis=1)
        return BeatScores(s, s > self.threshold, self.threshold)

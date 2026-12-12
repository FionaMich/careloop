"""One ECG recording in, one assessment out: the gate decides whether anything is scored at all."""

from __future__ import annotations

from dataclasses import dataclass

import numpy as np

from . import beats as beats_mod
from . import ecg
from .scoring import BeatScorer


@dataclass(frozen=True)
class Assessment:
    usable: bool
    reasons: tuple[str, ...]
    heart_rate: float | None
    hrv: dict[str, float] | None
    beats: int
    abnormal_beats: int
    abnormal_fraction: float | None
    max_score: float | None
    threshold: float | None


def assess(x: np.ndarray, fs: float, scorer: BeatScorer | None) -> Assessment:
    """An unusable recording returns its reasons and no scores (EC-BIO-001 to EC-BIO-006)."""
    r = ecg.analyse(x, fs)
    if not r.usable:
        return Assessment(False, r.reasons, None, None, 0, 0, None, None, None)
    hrv = ecg.hrv(r.rpeaks, fs)
    if scorer is None:
        return Assessment(True, (), r.heart_rate, hrv, 0, 0, None, None, None)
    b, _ = beats_mod.segment(x, fs, r.rpeaks)
    s = scorer.score(b)
    return Assessment(
        True, (), r.heart_rate, hrv, len(b), int(s.abnormal.sum()), s.abnormal_fraction,
        float(s.scores.max()) if len(s.scores) else None, s.threshold,
    )  # fmt: skip

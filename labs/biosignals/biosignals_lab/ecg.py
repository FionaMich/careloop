"""ECG: quality gate first, then R-peaks, heart rate and heart rate variability.

A recording that fails the gate is never scored: the caller gets the reasons and a person decides
(edge cases EC-BIO-001 to EC-BIO-005).
"""

from __future__ import annotations

import warnings
from dataclasses import dataclass, field

import neurokit2 as nk
import numpy as np
from scipy import signal, stats

MIN_SECONDS = 10.0
MIN_FS = 100
# Plausible resting and ambulatory adult range; outside it the reading is treated as a measurement problem.
HR_RANGE = (25.0, 250.0)
# Kurtosis of a clean, baseline-free ECG is above 5 (Li, Mark and Clifford 2008); muscle and white noise pull it to 3.
MIN_KURTOSIS = 5.0
CLIP_FRACTION = 0.01


@dataclass(frozen=True)
class EcgResult:
    usable: bool
    reasons: tuple[str, ...]
    heart_rate: float | None = None
    rpeaks: np.ndarray = field(default_factory=lambda: np.empty(0, dtype=int), repr=False)
    kurtosis: float | None = None
    clipped_fraction: float = 0.0


def _highpass(x: np.ndarray, fs: float) -> np.ndarray:
    b, a = signal.butter(2, 0.5, btype="highpass", fs=fs)
    return signal.filtfilt(b, a, x)


def clipped_fraction(x: np.ndarray) -> float:
    """Share of samples sitting on the top or bottom rail, the sign of an amplifier or ADC at its limit."""
    lo, hi = float(np.min(x)), float(np.max(x))
    tol = (hi - lo) * 0.001
    return float(np.mean((x >= hi - tol) | (x <= lo + tol)))


def analyse(x: np.ndarray, fs: float) -> EcgResult:
    x = np.asarray(x, dtype=float)
    if fs < MIN_FS:
        return EcgResult(False, ("sampling-rate-too-low",))
    if len(x) < MIN_SECONDS * fs:
        return EcgResult(False, ("too-short",))
    if not np.all(np.isfinite(x)):
        return EcgResult(False, ("missing-samples",))
    if np.std(x) < 1e-6:
        return EcgResult(False, ("flat-line",))

    reasons: list[str] = []
    clip = clipped_fraction(x)
    if clip >= CLIP_FRACTION:
        reasons.append("clipped")
    k = float(stats.kurtosis(_highpass(x, fs), fisher=False))
    if k < MIN_KURTOSIS:
        reasons.append("noisy")

    peaks = rpeaks(x, fs)
    hr = None
    if len(peaks) >= 3:
        hr = float(60.0 * fs / np.median(np.diff(peaks)))
        if not HR_RANGE[0] <= hr <= HR_RANGE[1]:
            reasons.append("implausible-heart-rate")
    else:
        reasons.append("no-beats-found")
    return EcgResult(not reasons, tuple(reasons), hr, peaks, k, clip)


def rpeaks(x: np.ndarray, fs: float) -> np.ndarray:
    with warnings.catch_warnings():
        warnings.simplefilter("ignore")
        clean = nk.ecg_clean(x, sampling_rate=fs)
        _, info = nk.ecg_peaks(clean, sampling_rate=fs)
    return np.asarray(info["ECG_R_Peaks"], dtype=int)


def hrv(peaks: np.ndarray, fs: float) -> dict[str, float]:
    """Time-domain heart rate variability from R-peak positions: SDNN, RMSSD (ms) and pNN50 (%)."""
    rr = np.diff(peaks) / fs * 1000.0
    rr = rr[(rr > 60_000 / HR_RANGE[1]) & (rr < 60_000 / HR_RANGE[0])]
    if len(rr) < 3:
        return {"sdnn_ms": float("nan"), "rmssd_ms": float("nan"), "pnn50_pct": float("nan")}
    d = np.diff(rr)
    return {
        "sdnn_ms": float(np.std(rr, ddof=1)),
        "rmssd_ms": float(np.sqrt(np.mean(d**2))),
        "pnn50_pct": float(100.0 * np.mean(np.abs(d) > 50.0)),
    }

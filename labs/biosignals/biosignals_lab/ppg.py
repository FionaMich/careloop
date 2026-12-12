"""PPG (the optical pulse signal from a watch or finger clip): pulse peaks and heart rate per window."""

from __future__ import annotations

import warnings

import neurokit2 as nk
import numpy as np

from .ecg import CLIP_FRACTION, HR_RANGE, clipped_fraction

WINDOW_SECONDS = 30.0


def peaks(x: np.ndarray, fs: float) -> np.ndarray:
    with warnings.catch_warnings():
        warnings.simplefilter("ignore")
        clean = nk.ppg_clean(np.asarray(x, dtype=float), sampling_rate=fs)
        _, info = nk.ppg_peaks(clean, sampling_rate=fs)
    return np.asarray(info["PPG_Peaks"], dtype=int)


def heart_rate(x: np.ndarray, fs: float) -> float | None:
    """Median pulse rate, or None when the window is clipped, flat or gives an implausible rate."""
    x = np.asarray(x, dtype=float)
    if len(x) < 10 * fs or np.std(x) < 1e-6 or clipped_fraction(x) >= CLIP_FRACTION:
        return None
    p = peaks(x, fs)
    if len(p) < 3:
        return None
    hr = float(60.0 * fs / np.median(np.diff(p)))
    return hr if HR_RANGE[0] <= hr <= HR_RANGE[1] else None


def windowed_heart_rate(x: np.ndarray, fs: float, seconds: float = WINDOW_SECONDS) -> list[float | None]:
    n = int(seconds * fs)
    return [heart_rate(x[i : i + n], fs) for i in range(0, len(x) - n + 1, n)]

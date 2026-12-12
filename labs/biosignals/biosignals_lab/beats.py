"""Single heartbeats cut around each R-peak, resampled to MIT-BIH's 360 Hz, plus their timing.

Each beat keeps its real size relative to the rest of the recording: the beat's own baseline is
removed and the result is divided by the recording's median beat height. Scaling every beat to the
same height on its own hides exactly what makes a ventricular beat abnormal (it is bigger and wider).
Two timing features follow the waveform: the gap before and after the beat, each as a ratio to the
running median gap, so a premature beat stands out even when its shape is normal.
"""

from __future__ import annotations

import numpy as np
from scipy import signal

FS = 360
BEFORE = 90  # 0.25 s before the R-peak
AFTER = 162  # 0.45 s after
LENGTH = BEFORE + AFTER
FEATURES = LENGTH + 2  # waveform, then the gap before and the gap after
RR_WINDOW = 16  # beats in the running median
RR_WEIGHT = 3.0  # puts a 30% early beat on the same scale as a clear change of shape


def segment(x: np.ndarray, fs: float, peaks: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Return (features, kept_peak_indices). Beats too close to either end of the recording are dropped."""
    x = np.asarray(x, dtype=float)
    peaks = np.asarray(peaks)
    if fs != FS:
        x = signal.resample_poly(x, FS, int(fs))
        peaks = np.round(peaks * FS / fs).astype(int)
    keep = (peaks - BEFORE >= 0) & (peaks + AFTER <= len(x))
    idx = np.flatnonzero(keep)
    if len(idx) == 0:
        return np.empty((0, FEATURES), dtype=np.float32), idx
    waves = np.stack([x[p - BEFORE : p + AFTER] for p in peaks[keep]])
    waves = waves - np.median(waves, axis=1, keepdims=True)
    height = float(np.median(np.ptp(waves, axis=1)))
    waves = waves / (height if height > 1e-6 else 1.0)
    before, after = rhythm(peaks)
    timing = RR_WEIGHT * (np.c_[before[idx], after[idx]] - 1.0)
    return np.c_[waves, timing].astype(np.float32), idx


def rhythm(peaks: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Gap before and after each beat as a ratio to the median of the previous RR_WINDOW gaps (1.0 = on time)."""
    if len(peaks) < 3:
        return np.ones(len(peaks)), np.ones(len(peaks))
    rr = np.diff(peaks).astype(float)
    before = np.r_[rr[0], rr]  # the first beat has no gap before it; borrow the next one
    after = np.r_[rr, rr[-1]]
    ref = np.array([np.median(before[max(0, i - RR_WINDOW) : i + 1]) for i in range(len(before))])
    ref = np.where(ref > 0, ref, 1.0)
    return before / ref, after / ref

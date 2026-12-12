"""Single heartbeats cut around each R-peak, resampled to MIT-BIH's 360 Hz and normalised.

The autoencoder only ever sees these fixed-length windows, so a beat from a 250 Hz patch and one
from the 360 Hz database look the same to it.
"""

from __future__ import annotations

import numpy as np
from scipy import signal

FS = 360
BEFORE = 90  # 0.25 s before the R-peak
AFTER = 162  # 0.45 s after
LENGTH = BEFORE + AFTER


def segment(x: np.ndarray, fs: float, peaks: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Return (beats, kept_peak_indices). Beats too close to either end of the recording are dropped."""
    x = np.asarray(x, dtype=float)
    if fs != FS:
        x = signal.resample_poly(x, FS, int(fs))
        peaks = np.round(np.asarray(peaks) * FS / fs).astype(int)
    keep = (peaks - BEFORE >= 0) & (peaks + AFTER <= len(x))
    idx = np.flatnonzero(keep)
    if len(idx) == 0:
        return np.empty((0, LENGTH), dtype=np.float32), idx
    beats = np.stack([x[p - BEFORE : p + AFTER] for p in peaks[keep]])
    return normalise(beats), idx


def normalise(beats: np.ndarray) -> np.ndarray:
    mu = beats.mean(axis=1, keepdims=True)
    sd = beats.std(axis=1, keepdims=True)
    return ((beats - mu) / np.where(sd < 1e-6, 1.0, sd)).astype(np.float32)

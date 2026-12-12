"""Deterministic synthetic signals for tests and demos (labelled synthetic; no dataset download needed)."""

from __future__ import annotations

import warnings

import neurokit2 as nk
import numpy as np


def ecg(seconds: float = 30, fs: int = 250, heart_rate: float = 72, seed: int = 1) -> np.ndarray:
    with warnings.catch_warnings():
        warnings.simplefilter("ignore")
        return nk.ecg_simulate(duration=seconds, sampling_rate=fs, heart_rate=heart_rate, noise=0.01, random_state=seed)


def ppg(seconds: float = 60, fs: int = 125, heart_rate: float = 72, seed: int = 1) -> np.ndarray:
    with warnings.catch_warnings():
        warnings.simplefilter("ignore")
        return nk.ppg_simulate(duration=seconds, sampling_rate=fs, heart_rate=heart_rate, random_state=seed,
                               motion_amplitude=0.05, powerline_amplitude=0.0, burst_number=0)  # fmt: skip


def noisy(x: np.ndarray, sd: float = 0.5, seed: int = 2) -> np.ndarray:
    return x + np.random.default_rng(seed).normal(0, sd, len(x))


def clipped(x: np.ndarray, fraction_of_range: float = 0.35) -> np.ndarray:
    """Flatten the top of every R wave, as an amplifier at its limit does."""
    lo, hi = float(np.min(x)), float(np.max(x))
    return np.clip(x, lo, hi - (hi - lo) * fraction_of_range)


def ectopic(x: np.ndarray, fs: int, peaks: np.ndarray, every: int = 5) -> np.ndarray:
    """Replace every n-th beat with a wide, inverted complex, a rough stand-in for a ventricular ectopic beat."""
    y = x.copy()
    half = int(0.12 * fs)
    t = np.linspace(-3, 3, 2 * half)
    wide = -1.4 * np.exp(-(t**2) / 2.5) + 0.4 * np.exp(-((t - 2) ** 2))
    scale = float(np.ptp(x))
    for p in peaks[2::every]:
        if p - half >= 0 and p + half <= len(y):
            y[p - half : p + half] = np.median(x) + scale * wide
    return y

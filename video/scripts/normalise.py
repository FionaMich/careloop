"""Normalise every scene WAV in <dir>/audio to -14 LUFS, peaks at or below -1 dBFS.

usage: .venv/bin/python scripts/normalise.py <dir containing audio/>
Speech from Kokoro is peaky, so gain alone would clip: a look-ahead peak limiter holds
the brief peaks down while the overall level reaches the target.
shortcut: sample peak, not oversampled true peak; switch to a 4x oversampled check if a platform flags clipping.
"""
import sys
import warnings
from pathlib import Path

import numpy as np
import pyloudnorm as pyln
import soundfile as sf

warnings.filterwarnings("ignore", module="pyloudnorm")
TARGET, CEILING = -14.0, 10 ** (-1.2 / 20)


def limit(x, rate, ceiling=CEILING, look_ms=5, release_ms=80):
    need = np.minimum(1.0, ceiling / np.maximum(np.abs(x), 1e-9))
    w = max(1, int(rate * look_ms / 1000))
    # Look-ahead: each sample already ducks for any peak in the next few ms.
    padded = np.concatenate([need, np.ones(w)])
    ahead = np.min(np.lib.stride_tricks.sliding_window_view(padded, w + 1), axis=1)[: len(x)]
    rel = np.exp(-1.0 / (rate * release_ms / 1000))
    gain = np.empty_like(ahead)
    g = 1.0
    for i, a in enumerate(ahead):
        g = a if a < g else a + (g - a) * rel
        gain[i] = g
    return np.clip(x * gain, -ceiling, ceiling)


def check(audio, rate):
    assert np.max(np.abs(audio)) <= CEILING + 1e-6


for wav in sorted((Path(sys.argv[1]) / "audio").glob("*.wav")):
    audio, rate = sf.read(wav, dtype="float64")
    meter = pyln.Meter(rate)
    before = meter.integrated_loudness(audio)
    out = audio
    for _ in range(3):  # limiting lowers loudness a little, so re-aim a few times
        out = limit(out * 10 ** ((TARGET - meter.integrated_loudness(out)) / 20), rate)
    check(out, rate)
    sf.write(wav, out.astype(np.float32), rate)
    print(f"{wav.stem}: {before:.1f} -> {meter.integrated_loudness(out):.1f} LUFS, peak {20 * np.log10(np.max(np.abs(out))):.1f} dB")

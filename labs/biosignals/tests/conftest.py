"""Synthetic signals and a small trained autoencoder, shared by the tests (no dataset download)."""

from __future__ import annotations

import json

import numpy as np
import pytest

from biosignals_lab import autoencoder, beats, ecg, synthetic
from biosignals_lab.evaluate import threshold_for_specificity

FS = 250


@pytest.fixture(scope="session")
def clean_ecg() -> np.ndarray:
    return synthetic.ecg(seconds=30, fs=FS, heart_rate=72)


@pytest.fixture(scope="session")
def normal_beats() -> np.ndarray:
    out = []
    for seed, hr in [(1, 60), (2, 70), (3, 80), (4, 90), (5, 65), (6, 75)]:
        x = synthetic.ecg(seconds=60, fs=FS, heart_rate=hr, seed=seed)
        b, _ = beats.segment(x, FS, ecg.rpeaks(x, FS))
        out.append(b)
    return np.concatenate(out)


@pytest.fixture(scope="session")
def trained(normal_beats):
    model, hist = autoencoder.train(normal_beats, epochs=40, patience=6)
    return model, hist


@pytest.fixture(scope="session")
def onnx_model(tmp_path_factory, trained, normal_beats):
    model, _ = trained
    path = tmp_path_factory.mktemp("models") / "beat_ae.onnx"
    autoencoder.export_onnx(model, path)
    thr = threshold_for_specificity(autoencoder.score(model, normal_beats), 0.99)
    path.with_suffix(".json").write_text(json.dumps({"threshold": thr, "synthetic": True}))
    return path

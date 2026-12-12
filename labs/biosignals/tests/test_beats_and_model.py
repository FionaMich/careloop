import numpy as np
import pytest

from biosignals_lab import autoencoder, beats, ecg, synthetic
from biosignals_lab.evaluate import auroc
from biosignals_lab.pipeline import assess
from biosignals_lab.scoring import BeatScorer

FS = 250


def test_beats_are_resampled_to_360_hz_and_keep_their_relative_size(clean_ecg):
    b, idx = beats.segment(clean_ecg, FS, ecg.rpeaks(clean_ecg, FS))
    assert b.shape[1] == beats.FEATURES and len(b) == len(idx) > 20
    waves = b[:, : beats.LENGTH]
    assert np.median(np.ptp(waves, axis=1)) == pytest.approx(1.0, abs=1e-3)
    bigger, _ = beats.segment(clean_ecg * 5, FS, ecg.rpeaks(clean_ecg, FS))
    assert np.allclose(bigger, b, atol=1e-4)  # a louder device gives the same features


def test_a_premature_beat_shows_in_the_timing_features():
    peaks = np.arange(10) * 360 + 200
    peaks[6] -= 120  # one beat a third early
    before, after = beats.rhythm(peaks)
    assert before[6] == pytest.approx(2 / 3, abs=0.01) and after[6] == pytest.approx(4 / 3, abs=0.01)
    assert np.allclose(np.delete(before, [6, 7]), 1.0)


def test_beats_too_close_to_the_ends_are_dropped():
    x = np.sin(np.linspace(0, 20, 3600))
    _b, idx = beats.segment(x, 360, np.array([10, 1800, 3590]))
    assert idx.tolist() == [1]


def test_training_stops_early_and_keeps_the_best_epoch(trained):
    _, hist = trained
    assert hist.val[hist.best_epoch] == min(hist.val)


def test_ectopic_beats_score_higher_than_normal_beats(trained, clean_ecg):
    model, _ = trained
    peaks = ecg.rpeaks(clean_ecg, FS)
    odd = synthetic.ectopic(clean_ecg, FS, peaks, every=5)
    b, idx = beats.segment(odd, FS, peaks)
    is_ectopic = np.isin(idx, np.arange(2, len(peaks), 5))
    assert auroc(is_ectopic, autoencoder.score(model, b)) > 0.95


def test_onnx_scores_match_pytorch(trained, onnx_model, normal_beats):
    model, _ = trained
    torch_scores = autoencoder.score(model, normal_beats[:50])
    onnx_scores = BeatScorer(onnx_model).score(normal_beats[:50]).scores
    assert np.allclose(torch_scores, onnx_scores, rtol=1e-4, atol=1e-6)


def test_pipeline_flags_a_recording_with_ectopic_beats(clean_ecg, onnx_model):
    peaks = ecg.rpeaks(clean_ecg, FS)
    a = assess(synthetic.ectopic(clean_ecg, FS, peaks, every=4), FS, BeatScorer(onnx_model))
    assert a.usable and a.abnormal_beats >= 4
    calm = assess(clean_ecg, FS, BeatScorer(onnx_model))
    assert calm.abnormal_fraction < a.abnormal_fraction


def test_empty_beat_set_scores_nothing(onnx_model):
    s = BeatScorer(onnx_model).score(np.empty((0, beats.FEATURES), dtype=np.float32))
    assert s.abnormal_fraction == 0.0 and len(s.scores) == 0


@pytest.mark.parametrize("hr", [45, 120])
def test_pipeline_reports_rate_without_a_model(hr):
    x = synthetic.ecg(seconds=30, fs=FS, heart_rate=hr)
    a = assess(x, FS, None)
    assert a.usable and a.heart_rate == pytest.approx(hr, abs=3) and a.abnormal_fraction is None

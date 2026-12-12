import numpy as np
import pytest

from biosignals_lab import ecg, ppg, synthetic
from biosignals_lab.pipeline import assess
from biosignals_lab.scoring import BeatScorer

FS = 250


def test_heart_rate_of_a_clean_recording_is_within_two_bpm(clean_ecg):
    r = ecg.analyse(clean_ecg, FS)
    assert r.usable, r.reasons
    assert r.heart_rate == pytest.approx(72, abs=2)


def test_hrv_is_reported_in_milliseconds_and_percent(clean_ecg):
    h = ecg.hrv(ecg.rpeaks(clean_ecg, FS), FS)
    assert set(h) == {"sdnn_ms", "rmssd_ms", "pnn50_pct"}
    assert 0 <= h["sdnn_ms"] < 200 and 0 <= h["pnn50_pct"] <= 100


def test_hrv_ignores_impossible_intervals():
    peaks = np.array([0, 250, 500, 505, 755, 1005, 1255])  # a 20 ms "interval" from a double detection
    assert ecg.hrv(peaks, FS)["rmssd_ms"] == pytest.approx(0.0, abs=1e-9)


@pytest.mark.edge
def test_EC_BIO_001_noisy_ecg_is_refused_and_never_scored(clean_ecg, onnx_model):
    a = assess(synthetic.noisy(clean_ecg, sd=0.5), FS, BeatScorer(onnx_model))
    assert not a.usable and "noisy" in a.reasons
    assert a.abnormal_fraction is None and a.max_score is None


@pytest.mark.edge
def test_EC_BIO_002_clipped_ecg_is_refused(clean_ecg):
    r = ecg.analyse(synthetic.clipped(clean_ecg), FS)
    assert not r.usable and "clipped" in r.reasons


@pytest.mark.edge
def test_EC_BIO_003_implausible_heart_rate_is_treated_as_a_measurement_problem():
    # A 72 bpm recording read with the wrong sampling rate (a device bug) would give about 18 bpm,
    # and one sped up four times about 290 bpm; neither may reach a clinician as a heart rate.
    slow = ecg.analyse(synthetic.ecg(seconds=60, fs=FS), FS * 4)
    fast = ecg.analyse(synthetic.ecg(seconds=160, fs=FS)[::4], FS)
    for r in (slow, fast):
        assert not r.usable and {"implausible-heart-rate", "no-beats-found"} & set(r.reasons)
        assert r.heart_rate is None or not ecg.HR_RANGE[0] <= r.heart_rate <= ecg.HR_RANGE[1]


@pytest.mark.edge
def test_EC_BIO_004_recording_shorter_than_ten_seconds_is_refused(clean_ecg):
    assert ecg.analyse(clean_ecg[: 8 * FS], FS).reasons == ("too-short",)


@pytest.mark.edge
def test_EC_BIO_005_flat_line_lead_off_is_refused():
    assert ecg.analyse(np.zeros(30 * FS), FS).reasons == ("flat-line",)


@pytest.mark.edge
def test_EC_BIO_006_dropped_samples_are_refused_not_interpolated(clean_ecg):
    gappy = clean_ecg.copy()
    gappy[1000:1100] = np.nan
    assert ecg.analyse(gappy, FS).reasons == ("missing-samples",)


def test_sampling_rate_below_100_hz_is_refused(clean_ecg):
    assert ecg.analyse(clean_ecg, 50).reasons == ("sampling-rate-too-low",)


def test_ppg_heart_rate_is_within_three_bpm():
    x = synthetic.ppg(seconds=60, fs=125, heart_rate=66)
    assert ppg.heart_rate(x, 125) == pytest.approx(66, abs=3)
    assert len(ppg.windowed_heart_rate(x, 125)) == 2


@pytest.mark.edge
def test_EC_BIO_002_clipped_ppg_gives_no_heart_rate():
    x = synthetic.ppg(seconds=60, fs=125)
    assert ppg.heart_rate(synthetic.clipped(x, 0.3), 125) is None

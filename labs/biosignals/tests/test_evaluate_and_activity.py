import numpy as np
import pandas as pd
import pytest
from hypothesis import given
from hypothesis import strategies as st
from sklearn.metrics import roc_auc_score

from biosignals_lab import activity
from biosignals_lab.evaluate import (
    age_band,
    auroc,
    bootstrap,
    by_subgroup,
    regression_errors,
    sens_spec,
    threshold_for_specificity,
)  # fmt: skip


def test_auroc_matches_scikit_learn():
    rng = np.random.default_rng(0)
    y = rng.integers(0, 2, 400).astype(bool)
    s = rng.normal(size=400) + y
    assert auroc(y, s) == pytest.approx(roc_auc_score(y, s))


@given(st.lists(st.floats(-100, 100, allow_nan=False), min_size=4, max_size=60, unique=True))
def test_auroc_flips_when_scores_flip(scores):
    s = np.array(scores)
    y = np.arange(len(s)) % 2 == 0
    assert auroc(y, -s) == pytest.approx(1 - auroc(y, s))
    assert 0 <= auroc(y, s) <= 1


def test_auroc_is_undefined_with_one_class():
    assert np.isnan(auroc(np.zeros(5, bool), np.arange(5)))


def test_threshold_sets_the_false_alarm_rate_on_normal_beats():
    normal = np.random.default_rng(1).normal(size=10_000)
    thr = threshold_for_specificity(normal, 0.95)
    _, spec = sens_spec(np.zeros(10_000, bool), normal, thr)
    assert spec == pytest.approx(0.95, abs=0.002)


def test_bootstrap_resamples_whole_records():
    rng = np.random.default_rng(2)
    y = rng.integers(0, 2, 300).astype(bool)
    s = rng.normal(size=300) + 2 * y
    ci = bootstrap(y, s, 1.0, groups=np.repeat(np.arange(10), 30), n=100)
    lo, hi = ci["auroc"]
    assert lo < auroc(y, s) < hi


def test_subgroup_table_has_one_row_per_group():
    df = pd.DataFrame({"y": [1, 0, 1, 0], "score": [0.9, 0.1, 0.8, 0.2], "sex": ["F", "F", "M", "M"]})
    t = by_subgroup(df, 0.5, "sex")
    assert t["sex"].tolist() == ["F", "M"] and t["sensitivity"].tolist() == [1.0, 1.0]


def test_age_bands():
    assert [age_band(a) for a in (30, 50, 80, None)] == ["under 45", "45 to 64", "65 and over", "unknown"]


def test_regression_errors_mse_rmse_mae():
    e = regression_errors(np.array([60, 70, 80]), np.array([62, 70, 74]))
    assert e == {
        "mse": pytest.approx(40 / 3),
        "rmse": pytest.approx(np.sqrt(40 / 3)),
        "mae": pytest.approx(8 / 3),
        "n": 3,
    }


def test_activity_model_reports_per_class_recall():
    rng = np.random.default_rng(3)
    y = np.repeat(np.arange(6), 40)
    x = rng.normal(size=(240, 8)) + 2 * y[:, None]
    r = activity.report(activity.fit(x, y), x, y)
    assert r["accuracy"] > 0.9 and set(r["recall_by_class"]) == set(activity.LABELS)
    assert np.array(r["confusion"]).sum() == 240

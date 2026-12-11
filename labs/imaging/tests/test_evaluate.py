import numpy as np
import pandas as pd

from imaging_lab.evaluate import choose_threshold, evaluate, expected_calibration_error, worst_subgroup_gap


def _scores(n=400, seed=1):
    rng = np.random.default_rng(seed)
    y = (rng.random(n) < 0.4).astype(int)
    p = np.clip(rng.normal(0.3 + 0.4 * y, 0.15), 0, 1)
    return p, y


def test_threshold_is_the_highest_that_keeps_the_target_sensitivity_on_validation():
    p, y = _scores()
    t = choose_threshold(p, y, 0.9)
    assert ((p >= t) & (y == 1)).sum() / (y == 1).sum() >= 0.9
    assert t > choose_threshold(p, y, 0.99) - 1e-9


def test_perfectly_calibrated_scores_have_near_zero_ece():
    rng = np.random.default_rng(0)
    p = rng.random(20000)
    y = (rng.random(20000) < p).astype(int)
    assert expected_calibration_error(p, y) < 0.02


def test_evaluate_reports_subgroups_only_when_they_are_large_enough():
    p, y = _scores()
    groups = pd.DataFrame(
        {"sex": np.where(np.arange(len(y)) % 2 == 0, "M", "F"), "age_band": ["60+"] * 390 + ["0-5"] * 10}
    )
    m = evaluate(p, y, choose_threshold(p, y), groups, bootstrap=50)
    assert set(m.subgroups) == {"sex=M", "sex=F", "age_band=60+"}
    assert m.auroc_ci[0] <= m.auroc <= m.auroc_ci[1]
    assert 0 <= worst_subgroup_gap(m) < 0.2

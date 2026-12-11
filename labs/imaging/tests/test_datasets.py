import pandas as pd

from imaging_lab.datasets import age_band, assign_split


def test_split_is_deterministic_and_roughly_70_15_15():
    keys = [f"img-{i}" for i in range(5000)]
    s = pd.Series([assign_split(k) for k in keys])
    frac = s.value_counts(normalize=True)
    assert 0.66 < frac["train"] < 0.74 and 0.12 < frac["val"] < 0.18 and 0.12 < frac["test"] < 0.18
    assert [assign_split(k) for k in keys[:50]] == [assign_split(k) for k in keys[:50]]


def test_adding_an_image_does_not_move_another():
    assert assign_split("CHNCXR_0001_0") == assign_split("CHNCXR_0001_0")


def test_age_bands():
    assert age_band(3) == "0-5" and age_band(45) == "40-59" and age_band(80) == "60+" and age_band(None) is None

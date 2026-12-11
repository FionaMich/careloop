import numpy as np

from imaging_lab.classical import enhance, lung_mask, measure


def test_enhance_keeps_range_and_raises_local_contrast(chest):
    e = enhance(chest)
    assert e.dtype == np.float32 and 0 <= e.min() and e.max() <= 1
    assert e.std() >= chest.std() * 0.9


def test_lung_mask_finds_two_fields_inside_the_body(chest):
    m = lung_mask(chest)
    assert 0.08 < m.mean() < 0.4
    assert not m[0].any() and not m[-1].any() and not m[:, 0].any()  # nothing touching the border


def test_cardiothoracic_ratio_is_measured_on_a_two_field_mask(chest):
    t = measure(chest)
    assert t.lung_fields == 2
    assert t.cardiothoracic_ratio is not None and 0.2 < t.cardiothoracic_ratio < 0.7
    assert t.left_right_balance is not None and 0.5 < t.left_right_balance < 2.0


def test_measure_degrades_honestly_when_no_fields_are_found():
    t = measure(np.zeros((600, 600), dtype=np.float32))
    assert t.lung_fields == 0 and t.cardiothoracic_ratio is None

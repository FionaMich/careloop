import numpy as np
import pytest
from hypothesis import given, settings
from hypothesis import strategies as st

from imaging_lab.quality import check
from tests.conftest import synthetic_chest


def test_a_good_chest_film_is_accepted(chest):
    r = check(chest, body_part="CHEST", view="PA")
    assert r.accepted, r.rejects
    assert 0.08 < r.measures["lung_fraction"] < 0.6


def test_EC_IMG_001_a_hand_study_is_rejected_before_any_model_runs(chest):
    r = check(chest, body_part="HAND")
    assert not r.accepted and any("body part hand" in x for x in r.rejects)


def test_EC_IMG_001_a_long_strip_is_not_a_chest(chest):
    assert not check(chest[:, :300]).accepted


@pytest.mark.parametrize(
    "name,image",
    [
        ("under-exposed", np.clip(synthetic_chest() * 0.1, 0, 1)),
        ("over-exposed", np.clip(synthetic_chest() + 0.6, 0, 1)),
        ("flat", np.full((768, 768), 0.5, dtype=np.float32)),
        ("thumbnail", synthetic_chest(size=256)),
        ("defocused", __import__("cv2").GaussianBlur(synthetic_chest(), (0, 0), 12)),
    ],
)
def test_EC_IMG_002_poor_quality_images_are_rejected_with_a_readable_reason(name, image):
    r = check(image)
    assert not r.accepted, name
    assert all(reason[0].islower() and len(reason) < 80 for reason in r.rejects)


def test_a_rotated_film_is_flagged_and_left_to_the_learned_gate():
    # The mask-based rotation estimate is too noisy on real films to reject on its own (see quality.py).
    r = check(synthetic_chest(tilt_deg=25))
    assert r.accepted and any("rotation" in f for f in r.flags)


@settings(max_examples=25, deadline=None)
@given(scale=st.floats(0.0, 1.0), offset=st.floats(-1.0, 1.0))
def test_exposure_rules_never_crash_and_always_explain_a_rejection(scale, offset):
    img = np.clip(synthetic_chest(size=512) * scale + offset, 0, 1).astype(np.float32)
    r = check(img)
    assert r.accepted or r.rejects
    assert set(r.measures) >= {"dark_fraction", "bright_fraction", "contrast"}

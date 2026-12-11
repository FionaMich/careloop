"""Synthetic test images: a plausible chest film drawn from shapes, so no dataset download is needed."""

from __future__ import annotations

import numpy as np
import pytest
from PIL import Image

from imaging_lab.synthetic import synthetic_chest


@pytest.fixture
def chest() -> np.ndarray:
    return synthetic_chest()


@pytest.fixture
def chest_png(tmp_path, chest):
    p = tmp_path / "chest.png"
    Image.fromarray((chest * 255).astype(np.uint8)).save(p)
    return p

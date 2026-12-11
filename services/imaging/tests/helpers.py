"""Shared test data: identity headers and the lab's synthetic chest film."""
import io

import numpy as np
from imaging_lab.synthetic import synthetic_chest
from PIL import Image

TEAM_A = {"X-CareLoop-Staff-Id": "dr-ada", "X-CareLoop-Care-Team": "team-a"}
TEAM_B = {"X-CareLoop-Staff-Id": "dr-bola", "X-CareLoop-Care-Team": "team-b"}


def png_bytes(seed: int = 0, size: int = 512) -> bytes:
    buf = io.BytesIO()
    Image.fromarray((synthetic_chest(size=size, seed=seed) * 255).astype(np.uint8)).save(buf, format="PNG")
    return buf.getvalue()

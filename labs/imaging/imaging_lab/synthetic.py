"""A synthetic chest film drawn from shapes: bright soft tissue, two dark lungs, a heart shadow, mild noise. No dataset needed."""
from __future__ import annotations

import numpy as np


def synthetic_chest(size: int = 768, tilt_deg: float = 0.0, seed: int = 0) -> np.ndarray:
    """Bright soft tissue, two dark elliptical lung fields, a brighter heart shadow between them, mild noise."""
    rng = np.random.default_rng(seed)
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32) / size
    img = np.full((size, size), 0.62, dtype=np.float32)
    body = ((xx - 0.5) / 0.42) ** 2 + ((yy - 0.52) / 0.5) ** 2 < 1
    img[~body] = 0.03  # air outside the body
    for cx in (0.33, 0.67):
        lung = ((xx - cx) / 0.14) ** 2 + ((yy - 0.47) / 0.27) ** 2 < 1
        img[lung] = 0.16
    heart = ((xx - 0.54) / 0.11) ** 2 + ((yy - 0.6) / 0.14) ** 2 < 1
    img[heart] = 0.7
    img += rng.normal(0, 0.02, img.shape).astype(np.float32)
    img = np.clip(img, 0, 1)
    if tilt_deg:
        import cv2

        m = cv2.getRotationMatrix2D((size / 2, size / 2), tilt_deg, 1.0)
        img = cv2.warpAffine(img, m, (size, size), borderValue=0.03)
    return img

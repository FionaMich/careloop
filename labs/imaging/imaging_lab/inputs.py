"""Input preparation shared by training and the torch-free scorer. No torch import here: the service installs only the core."""
from __future__ import annotations

import cv2
import numpy as np

INPUT_SIZE = 224  # TorchXRayVision DenseNet-121 input
SEG_SIZE = 256  # lung U-Net input


def preprocess(pixels: np.ndarray, size: int = INPUT_SIZE) -> np.ndarray:
    """0..1 float image to the TorchXRayVision input: centre crop to square, resize, scale to -1024..1024."""
    h, w = pixels.shape
    s = min(h, w)
    y0, x0 = (h - s) // 2, (w - s) // 2
    sq = pixels[y0 : y0 + s, x0 : x0 + s]
    out = cv2.resize(sq, (size, size), interpolation=cv2.INTER_AREA).astype(np.float32)
    return (out * 2048.0 - 1024.0)[None, :, :]  # (1, size, size)


def prepare(pixels: np.ndarray, size: int = SEG_SIZE) -> np.ndarray:
    """Resize (no crop, the mask must map back) and standardise. Returns (1, size, size)."""
    img = cv2.resize(pixels.astype(np.float32), (size, size), interpolation=cv2.INTER_AREA)
    img = (img - img.mean()) / (img.std() + 1e-6)
    return img[None]

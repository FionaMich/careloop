"""Classical processing with OpenCV: contrast, lung fields and the cardiothoracic ratio.

These run before any neural network and on every study. They give the clinician two measured
numbers (lung area and the cardiothoracic ratio) that do not depend on a learned model, and they
give the quality checks something to measure.
"""

from __future__ import annotations

from dataclasses import dataclass

import cv2
import numpy as np


def to_uint8(pixels: np.ndarray) -> np.ndarray:
    return np.clip(pixels * 255.0 + 0.5, 0, 255).astype(np.uint8)


def enhance(pixels: np.ndarray, clip_limit: float = 2.0, tile: int = 8) -> np.ndarray:
    """Contrast-limited adaptive histogram equalisation; returns float32 0..1."""
    clahe = cv2.createCLAHE(clipLimit=clip_limit, tileGridSize=(tile, tile))
    return clahe.apply(to_uint8(pixels)).astype(np.float32) / 255.0


def lung_mask(pixels: np.ndarray) -> np.ndarray:
    """A rough lung-field mask: Otsu on the enhanced image, morphology, the two largest dark regions
    that sit inside the thorax. Good enough for area and width measurements and for the quality checks;
    the U-Net in section 14 replaces it where precision matters.
    """
    img = to_uint8(enhance(pixels))
    blurred = cv2.GaussianBlur(img, (0, 0), sigmaX=max(1.0, img.shape[1] / 256))
    _, dark = cv2.threshold(blurred, 0, 255, cv2.THRESH_BINARY_INV + cv2.THRESH_OTSU)
    k = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (max(3, img.shape[1] // 64),) * 2)
    dark = cv2.morphologyEx(dark, cv2.MORPH_OPEN, k)
    dark = cv2.morphologyEx(dark, cv2.MORPH_CLOSE, k)
    # Drop regions touching the border (air around the body, collimation) and keep the two biggest.
    h, w = dark.shape
    n, labels, stats, cents = cv2.connectedComponentsWithStats(dark, connectivity=8)
    keep = []
    for i in range(1, n):
        x, y, bw, bh, area = stats[i]
        touches = x == 0 or y == 0 or x + bw == w or y + bh == h
        inside = 0.05 * w < cents[i][0] < 0.95 * w and 0.05 * h < cents[i][1] < 0.9 * h
        if not touches and inside and area > 0.005 * h * w:
            keep.append((area, i))
    keep.sort(reverse=True)
    mask = np.zeros_like(dark)
    for _, i in keep[:2]:
        mask[labels == i] = 255
    return mask > 0


@dataclass(frozen=True)
class ThoraxMeasures:
    lung_area_fraction: float  # lung pixels over image pixels
    lung_fields: int  # 0, 1 or 2 regions found
    cardiothoracic_ratio: float | None  # heart width over thorax width at the widest level, None if not measurable
    left_right_balance: float | None  # left field area over right field area, 1.0 is symmetric


def measure(pixels: np.ndarray, mask: np.ndarray | None = None) -> ThoraxMeasures:
    mask = lung_mask(pixels) if mask is None else mask
    _h, _w = mask.shape
    n, _labels, stats, cents = cv2.connectedComponentsWithStats(mask.astype(np.uint8), connectivity=8)
    fields = [(stats[i][cv2.CC_STAT_AREA], cents[i][0], i) for i in range(1, n)]
    area_fraction = float(mask.mean())
    if len(fields) < 2:
        return ThoraxMeasures(area_fraction, len(fields), None, None)
    fields.sort(key=lambda f: f[1])  # by x: image left is the patient's right
    right_area, left_area = fields[0][0], fields[-1][0]
    # Standard definition: the widest heart shadow over the widest thorax, each at its own level. The heart
    # shows as the largest gap between the two fields over the lower half of the mask.
    rows = np.where(mask.any(axis=1))[0]
    thorax = 0.0
    heart = 0.0
    for r in rows:
        xs = np.where(mask[r])[0]
        thorax = max(thorax, float(xs[-1] - xs[0]))
        if r >= rows[len(rows) // 2] and xs.size > 1:
            heart = max(heart, float(np.diff(xs).max()))
    best = (heart, thorax) if heart > 2 and thorax > 0 else None
    ctr = round(best[0] / best[1], 3) if best else None
    return ThoraxMeasures(area_fraction, 2, ctr, round(float(left_area) / float(right_area), 3) if right_area else None)

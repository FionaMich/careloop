"""Quality checks that run before any model sees an image (EC-IMG-001, EC-IMG-002).

Each check is a plain rule with a threshold a clinician can read. A study that fails any `reject`
rule never reaches the classifier; a `flag` goes with the result. The learned anomaly gate in
section 15 sits after these and catches what rules cannot.
"""

from __future__ import annotations

from dataclasses import dataclass, field

import numpy as np

from .classical import lung_mask

MIN_SIDE = 512  # pixels; below this the networks are working from an upscaled thumbnail
MAX_ASPECT = 2.2  # real paediatric pneumonia films reach 2.18 (99th percentile, validation split); a limb strip is longer
DARK_FRACTION_LIMIT = 0.60  # share of pixels under 0.08: under-exposed or mostly collimator
BRIGHT_FRACTION_LIMIT = 0.35  # share of pixels over 0.92: a normal film has a few percent (spine, mediastinum)
MIN_CONTRAST = 0.12  # standard deviation of the intensities
# Lung fraction and rotation come from the Otsu lung mask, which fails on many real films (validation split: lung
# fraction 0.00 at the first percentile, rotation estimate 47 degrees at the 95th on straight films), so they flag
# rather than reject; the PatchCore gate catches rotated and cropped films (results/anomaly.json, gate.by_kind).
MIN_LUNG_FRACTION = 0.08  # two lung fields cover at least this share of a chest film
MAX_LUNG_FRACTION = 0.60
MAX_ROTATION_DEG = 12.0  # beyond this the heart and lung measurements are unreliable
MIN_SHARPNESS = 8.0  # Laplacian variance at 512 px; real films measure above 11 (hazy pneumonia included), a defocused film under 4


@dataclass(frozen=True)
class QualityReport:
    accepted: bool
    rejects: tuple[str, ...] = field(default=())
    flags: tuple[str, ...] = field(default=())
    measures: dict[str, float] = field(default_factory=dict)


def laplacian_variance(pixels: np.ndarray) -> float:
    """Sharpness: variance of the Laplacian on a 512 px copy, so the number does not depend on the film's resolution."""
    import cv2

    g = cv2.resize(pixels, (512, 512), interpolation=cv2.INTER_AREA)
    return float(cv2.Laplacian((np.clip(g, 0, 1) * 255).astype(np.uint8), cv2.CV_64F).var())


def rotation_degrees(mask: np.ndarray) -> float | None:
    """Tilt of the lung fields from vertical, from the line through the two field centroids."""
    import cv2

    n, _, stats, cents = cv2.connectedComponentsWithStats(mask.astype(np.uint8), connectivity=8)
    if n < 3:
        return None
    big = sorted(range(1, n), key=lambda i: -stats[i][cv2.CC_STAT_AREA])[:2]
    (x1, y1), (x2, y2) = cents[big[0]], cents[big[1]]
    if x1 > x2:
        (x1, y1), (x2, y2) = (x2, y2), (x1, y1)
    return float(np.degrees(np.arctan2(y2 - y1, x2 - x1)))


def check(pixels: np.ndarray, *, body_part: str | None = None, view: str | None = None) -> QualityReport:
    rejects: list[str] = []
    flags: list[str] = []
    h, w = pixels.shape
    aspect = max(h, w) / max(1, min(h, w))
    dark = float((pixels < 0.08).mean())
    bright = float((pixels > 0.92).mean())
    contrast = float(pixels.std())
    sharpness = laplacian_variance(pixels)
    measures = {
        "rows": float(h),
        "cols": float(w),
        "aspect": round(aspect, 3),
        "dark_fraction": round(dark, 3),
        "bright_fraction": round(bright, 3),
        "contrast": round(contrast, 3),
        "sharpness": round(sharpness, 1),
    }

    if body_part and body_part not in {"CHEST", "THORAX"}:
        rejects.append(f"body part {body_part.lower()} is not a chest")
    if view and view not in {"PA", "AP"}:
        flags.append(f"view {view.lower()} is not frontal")
    if min(h, w) < MIN_SIDE:
        rejects.append(f"image too small ({w}x{h}, needs {MIN_SIDE} on the short side)")
    if aspect > MAX_ASPECT:
        rejects.append(f"aspect ratio {aspect:.2f} is not a chest film")
    if dark > DARK_FRACTION_LIMIT:
        rejects.append(f"under-exposed or collimated ({dark:.0%} dark)")
    if bright > BRIGHT_FRACTION_LIMIT:
        rejects.append(f"over-exposed ({bright:.0%} bright)")
    if contrast < MIN_CONTRAST:
        rejects.append(f"too little contrast ({contrast:.2f})")
    if sharpness < MIN_SHARPNESS:
        rejects.append(f"out of focus or heavily smoothed (sharpness {sharpness:.1f})")

    if not rejects:
        mask = lung_mask(pixels)
        lung = float(mask.mean())
        measures["lung_fraction"] = round(lung, 3)
        if lung < MIN_LUNG_FRACTION:
            flags.append(f"lung fields not found by the mask ({lung:.0%} of the image)")
        elif lung > MAX_LUNG_FRACTION:
            flags.append(f"dark area larger than lungs ({lung:.0%})")
        tilt = rotation_degrees(mask)
        if tilt is not None:
            measures["rotation_deg"] = round(tilt, 1)
            if abs(tilt) > MAX_ROTATION_DEG:
                flags.append(f"mask suggests rotation of {tilt:.0f} degrees")
    return QualityReport(accepted=not rejects, rejects=tuple(rejects), flags=tuple(flags), measures=measures)

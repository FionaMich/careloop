"""Manifests for the public sets: one row per image with source, label, sex, age band and a fixed split.

The manifest is the only thing later stages read, so splits are made once, with a seed, and tracked
by DVC. Splitting is by image because none of these sets has more than one image per person
in the public release.
"""

from __future__ import annotations

import hashlib
import io
import re
from pathlib import Path

import numpy as np
import pandas as pd

SEED = 20261211
AGE_BANDS = [(0, 5, "0-5"), (6, 17, "6-17"), (18, 39, "18-39"), (40, 59, "40-59"), (60, 200, "60+")]
RAW = Path(__file__).resolve().parents[1] / "data" / "raw"
WORK = Path(__file__).resolve().parents[1] / "data" / "work"


def age_band(age: float | None) -> str | None:
    if age is None or (isinstance(age, float) and np.isnan(age)):
        return None
    for lo, hi, name in AGE_BANDS:
        if lo <= int(age) <= hi:
            return name
    return None


def assign_split(key: str, train: float = 0.7, val: float = 0.15) -> str:
    """Deterministic split from a hash of the image key, so adding images never reshuffles the rest."""
    u = int(hashlib.sha256(f"{SEED}:{key}".encode()).hexdigest()[:8], 16) / 0xFFFFFFFF
    return "train" if u < train else "val" if u < train + val else "test"


def kermany_manifest(root: Path = RAW / "kermany", out_dir: Path = WORK / "kermany") -> pd.DataFrame:
    """Unpack the parquet shards to PNG files and build the manifest. Paediatric set: age band 0-5, sex unknown."""
    out_dir.mkdir(parents=True, exist_ok=True)
    rows = []
    for shard in sorted((root / "data").glob("*.parquet")):
        original_split = shard.name.split("-")[0]
        df = pd.read_parquet(shard)
        for i, r in enumerate(df.itertuples(index=False)):
            image = r.image["bytes"] if isinstance(r.image, dict) else r.image
            key = hashlib.sha256(image).hexdigest()[:16]
            path = out_dir / f"{key}.png"
            if not path.exists():
                from PIL import Image

                Image.open(io.BytesIO(image)).convert("L").save(path)
            rows.append(
                {
                    "image_id": f"kermany-{key}",
                    "source": "kermany",
                    "path": str(path),
                    "label": "pneumonia" if r.label == 1 else "normal",
                    "abnormal": int(r.label == 1),
                    "sex": None,
                    "age_years": None,
                    "age_band": "0-5",
                    "original_split": original_split,
                    "split": assign_split(key),
                }
            )
    return pd.DataFrame(rows).drop_duplicates("image_id").reset_index(drop=True)


_NLM_NAME = re.compile(r"(MCUCXR|CHNCXR)_(\d{4})_([01])\.png$")


def _nlm_reading(path: Path) -> tuple[str | None, int | None]:
    """Clinical readings are small text files; the first line holds sex and age in the two sets' own formats."""
    try:
        text = path.read_text(errors="ignore")
    except FileNotFoundError:
        return None, None
    sex = (
        "M"
        if re.search(r"\b(male|M)\b", text, re.IGNORECASE) and not re.search(r"\bfemale\b", text, re.IGNORECASE)
        else "F"
        if re.search(r"\bfemale|F\b", text, re.IGNORECASE)
        else None
    )
    m = re.search(r"(\d{1,3})\s*(yrs|yr|years|Y)\b", text, re.IGNORECASE) or re.search(r"\b(\d{1,3})\b", text)
    age = int(m.group(1)) if m else None
    return sex, age if age is not None and 0 <= age <= 110 else None


def nlm_manifest(root: Path = RAW / "nlm") -> pd.DataFrame:
    rows = []
    for folder, source in (("MontgomerySet", "montgomery"), ("ChinaSet_AllFiles", "shenzhen")):
        base = root / folder
        for png in sorted((base / "CXR_png").glob("*.png")):
            m = _NLM_NAME.search(png.name)
            if not m:
                continue
            sex, age = _nlm_reading(base / "ClinicalReadings" / (png.stem + ".txt"))
            masks = {}
            if source == "montgomery":
                for side in ("left", "right"):
                    mp = base / "ManualMask" / f"{side}Mask" / png.name
                    if mp.exists():
                        masks[f"mask_{side}"] = str(mp)
            rows.append(
                {
                    "image_id": f"{source}-{m.group(2)}",
                    "source": source,
                    "path": str(png),
                    "label": "tuberculosis" if m.group(3) == "1" else "normal",
                    "abnormal": int(m.group(3)),
                    "sex": sex,
                    "age_years": age,
                    "age_band": age_band(age),
                    "original_split": None,
                    "split": assign_split(png.stem),
                    **masks,
                }
            )
    return pd.DataFrame(rows)


def build_manifest(out: Path = WORK / "manifest.parquet") -> pd.DataFrame:
    parts = []
    if (RAW / "kermany" / "data").exists():
        parts.append(kermany_manifest())
    if (RAW / "nlm").exists():
        parts.append(nlm_manifest())
    if not parts:
        raise FileNotFoundError(f"no raw data under {RAW}; run `imaging-lab download` first")
    df = pd.concat(parts, ignore_index=True)
    out.parent.mkdir(parents=True, exist_ok=True)
    df.to_parquet(out, index=False)
    return df

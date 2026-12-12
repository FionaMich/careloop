"""Public datasets: MIT-BIH Arrhythmia (beats), BIDMC (PPG heart rate) and UCI HAR (activity).
Licences and citations are in data/LICENCES.md. Needs the `train` extra (wfdb)."""

from __future__ import annotations

import io
import re
import urllib.request
import zipfile
from dataclasses import dataclass
from pathlib import Path

import numpy as np
import pandas as pd

ROOT = Path(__file__).resolve().parents[1] / "data"
RAW = ROOT / "raw"
HAR_URL = "https://archive.ics.uci.edu/static/public/240/human+activity+recognition+using+smartphones.zip"

# Inter-patient split of de Chazal et al. (2004); the four paced records are left out, as is usual.
DS1 = [101, 106, 108, 109, 112, 114, 115, 116, 118, 119, 122, 124, 201, 203, 205, 207, 208, 209, 215, 220, 223, 230]
DS2 = [100, 103, 105, 111, 113, 117, 121, 123, 200, 202, 210, 212, 213, 214, 219, 221, 222, 228, 231, 232, 233, 234]
# AAMI classes: everything outside N counts as abnormal for the autoencoder.
AAMI = {**dict.fromkeys("NLRej", "N"), **dict.fromkeys("AaJS", "S"), **dict.fromkeys("VE", "V"), "F": "F", **dict.fromkeys("/fQ", "Q")}  # fmt: skip


def download() -> None:
    import wfdb

    RAW.mkdir(parents=True, exist_ok=True)
    if not (RAW / "mitdb" / "100.dat").exists():
        wfdb.dl_database("mitdb", str(RAW / "mitdb"), records=[str(r) for r in DS1 + DS2])
    if not (RAW / "bidmc" / "bidmc53.dat").exists():
        wfdb.dl_database("bidmc", str(RAW / "bidmc"))
    if not (RAW / "bidmc" / "bidmc53n.dat").exists():
        # The RECORDS list names only the waveforms; the monitor numerics (the heart-rate reference) are separate files.
        names = [f"bidmc{n:02d}n.{ext}" for n in range(1, 54) for ext in ("hea", "dat")]
        wfdb.dl_files("bidmc", str(RAW / "bidmc"), names)
    if not (RAW / "har" / "UCI HAR Dataset").exists():
        with urllib.request.urlopen(HAR_URL, timeout=120) as r:
            outer = zipfile.ZipFile(io.BytesIO(r.read()))
        inner = outer.read("UCI HAR Dataset.zip")
        zipfile.ZipFile(io.BytesIO(inner)).extractall(RAW / "har")


@dataclass(frozen=True)
class Record:
    name: str
    signal: np.ndarray
    fs: float
    age: float | None
    sex: str | None


def _age_sex(comments: list[str]) -> tuple[float | None, str | None]:
    text = " ".join(comments)
    tagged = re.search(r"<age>:\s*(\d+)\D+<sex>:\s*([MF])", text)
    plain = re.match(r"\s*(\d+)\s+([MF])\b", text)
    m = tagged or plain
    return (float(m.group(1)), m.group(2)) if m else (None, None)


def mitdb(record: int) -> tuple[Record, np.ndarray, np.ndarray]:
    """(record with the MLII lead, annotated beat positions, AAMI class per beat)."""
    import wfdb

    path = str(RAW / "mitdb" / str(record))
    rec = wfdb.rdrecord(path)
    lead = rec.sig_name.index("MLII")
    ann = wfdb.rdann(path, "atr")
    keep = np.array([s in AAMI for s in ann.symbol])
    classes = np.array([AAMI[s] for s in np.array(ann.symbol)[keep]])
    age, sex = _age_sex(rec.comments)
    return Record(str(record), rec.p_signal[:, lead], float(rec.fs), age, sex), np.asarray(ann.sample)[keep], classes


def bidmc(n: int) -> tuple[Record, pd.Series]:
    """(record holding the PPG, monitor heart rate per second from the numerics file)."""
    import wfdb

    name = f"bidmc{n:02d}"
    rec = wfdb.rdrecord(str(RAW / "bidmc" / name))
    num = wfdb.rdrecord(str(RAW / "bidmc" / f"{name}n"))
    hr = pd.Series(num.p_signal[:, _channel(num.sig_name, "HR")])
    age, sex = _age_sex(rec.comments)
    return Record(name, rec.p_signal[:, _channel(rec.sig_name, "PLETH")], float(rec.fs), age, sex), hr


def _channel(names: list[str], wanted: str) -> int:
    return [n.strip(", ").upper() for n in names].index(wanted)


def har_root() -> Path:
    return RAW / "har" / "UCI HAR Dataset"

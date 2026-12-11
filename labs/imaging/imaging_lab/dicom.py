"""Read a chest study and remove everything that could identify a person.

Files arrive either as DICOM (what a hospital sends) or as PNG and JPEG (how the public research sets
ship). Both become a `Study`: a float32 image in the range 0 to 1 plus the few acquisition facts the
pipeline needs. Nothing about the person survives this step, so later stages, logs and traces cannot
leak it (EC-IMG-003).
"""

from __future__ import annotations

import hashlib
from dataclasses import dataclass, field
from pathlib import Path

import numpy as np
import pydicom
from PIL import Image
from pydicom.dataset import Dataset, FileMetaDataset
from pydicom.uid import ExplicitVRLittleEndian, SecondaryCaptureImageStorage, generate_uid

# DICOM PS3.15 basic application level confidentiality profile, the attributes a chest X-ray carries.
# Everything else that names a person, place or device is dropped by `KEEP_TAGS` being an allow-list.
KEEP_TAGS = {
    "Modality",
    "BodyPartExamined",
    "ViewPosition",
    "PatientSex",
    "PatientAge",
    "PhotometricInterpretation",
    "Rows",
    "Columns",
    "BitsAllocated",
    "BitsStored",
    "HighBit",
    "PixelRepresentation",
    "SamplesPerPixel",
    "PixelSpacing",
    "ImagerPixelSpacing",
    "WindowCenter",
    "WindowWidth",
    "RescaleIntercept",
    "RescaleSlope",
    "PixelData",
    "SOPClassUID",
    "TransferSyntaxUID",
}
IDENTIFYING_TAGS = (
    "PatientName",
    "PatientID",
    "PatientBirthDate",
    "OtherPatientIDs",
    "PatientAddress",
    "PatientTelephoneNumbers",
    "InstitutionName",
    "InstitutionAddress",
    "ReferringPhysicianName",
    "PerformingPhysicianName",
    "OperatorsName",
    "AccessionNumber",
    "StudyID",
    "StudyDate",
    "StudyTime",
    "SeriesDate",
    "AcquisitionDate",
    "ContentDate",
    "DeviceSerialNumber",
    "StationName",
    "StudyInstanceUID",
    "SeriesInstanceUID",
    "SOPInstanceUID",
)


@dataclass(frozen=True)
class Study:
    """One de-identified image and the acquisition facts that are safe to keep."""

    pixels: np.ndarray  # float32, 0..1, shape (rows, cols)
    content_hash: str  # sha256 of the pixel bytes: the same image uploaded twice has the same hash (EC-IMG-004)
    source_format: str  # "dicom" | "png" | "jpeg"
    body_part: str | None = None
    view: str | None = None
    sex: str | None = None  # "M" | "F" | None, used only for subgroup results
    age_years: int | None = None  # banded later; never stored with an identifier
    pixel_spacing_mm: float | None = None
    dropped_tags: tuple[str, ...] = field(default=())

    @property
    def shape(self) -> tuple[int, int]:
        return self.pixels.shape  # type: ignore[return-value]


def _to_unit(arr: np.ndarray, photometric: str = "MONOCHROME2") -> np.ndarray:
    arr = arr.astype(np.float32)
    if arr.ndim == 3:  # colour PNG or JPEG: luminance
        arr = arr[..., :3] @ np.array([0.299, 0.587, 0.114], dtype=np.float32)
    lo, hi = float(arr.min()), float(arr.max())
    arr = (arr - lo) / (hi - lo) if hi > lo else np.zeros_like(arr)
    if photometric == "MONOCHROME1":  # inverted scale: high values are dark
        arr = 1.0 - arr
    return arr


def _hash(pixels: np.ndarray) -> str:
    return hashlib.sha256(np.ascontiguousarray((pixels * 65535).astype(np.uint16)).tobytes()).hexdigest()


def _age_years(value: str | None) -> int | None:
    # DICOM age strings look like "045Y", "006M", "002W", "020D".
    if not value or len(value) < 2 or not value[:-1].isdigit():
        return None
    n, unit = int(value[:-1]), value[-1]
    return {"Y": n, "M": n // 12, "W": n // 52, "D": n // 365}.get(unit)


def read_study(path: Path | str) -> Study:
    """Read a DICOM, PNG or JPEG file into a de-identified `Study`."""
    path = Path(path)
    if path.suffix.lower() in {".dcm", ".dicom", ""} or pydicom.misc.is_dicom(path):
        return _read_dicom(pydicom.dcmread(path))
    with Image.open(path) as im:
        pixels = _to_unit(np.asarray(im))
    return Study(pixels=pixels, content_hash=_hash(pixels), source_format=im.format.lower() if im.format else "png")


def _read_dicom(ds: Dataset) -> Study:
    pixels = ds.pixel_array.astype(np.float32)
    slope, intercept = float(getattr(ds, "RescaleSlope", 1) or 1), float(getattr(ds, "RescaleIntercept", 0) or 0)
    pixels = _to_unit(pixels * slope + intercept, str(getattr(ds, "PhotometricInterpretation", "MONOCHROME2")))
    spacing = getattr(ds, "ImagerPixelSpacing", None) or getattr(ds, "PixelSpacing", None)
    dropped = tuple(sorted(e.keyword for e in ds if e.keyword and e.keyword not in KEEP_TAGS))
    return Study(
        pixels=pixels,
        content_hash=_hash(pixels),
        source_format="dicom",
        body_part=(str(ds.BodyPartExamined).upper() or None) if "BodyPartExamined" in ds else None,
        view=(str(ds.ViewPosition).upper() or None) if "ViewPosition" in ds else None,
        sex=str(ds.PatientSex) if "PatientSex" in ds and str(ds.PatientSex) in {"M", "F"} else None,
        age_years=_age_years(str(ds.PatientAge)) if "PatientAge" in ds else None,
        pixel_spacing_mm=float(spacing[0]) if spacing else None,
        dropped_tags=dropped,
    )


def wrap_png_as_dicom(
    png: Path | str,
    out: Path | str,
    *,
    body_part: str = "CHEST",
    view: str = "PA",
    sex: str | None = None,
    age_years: int | None = None,
    identifying: dict[str, str] | None = None,
) -> Path:
    """Write a PNG as a Secondary Capture DICOM, so the DICOM path is exercised with research images.

    `identifying` lets a test plant canary values (a name, an ID) that must never survive `read_study`.
    """
    with Image.open(png) as im:
        arr = np.asarray(im.convert("L"), dtype=np.uint8)
    meta = FileMetaDataset()
    meta.MediaStorageSOPClassUID = SecondaryCaptureImageStorage
    meta.MediaStorageSOPInstanceUID = generate_uid()
    meta.TransferSyntaxUID = ExplicitVRLittleEndian
    ds = Dataset()
    ds.file_meta = meta
    ds.SOPClassUID, ds.SOPInstanceUID = SecondaryCaptureImageStorage, meta.MediaStorageSOPInstanceUID
    ds.Modality, ds.BodyPartExamined, ds.ViewPosition = "CR", body_part, view
    ds.PhotometricInterpretation, ds.SamplesPerPixel = "MONOCHROME2", 1
    ds.Rows, ds.Columns = arr.shape
    ds.BitsAllocated = ds.BitsStored = 8
    ds.HighBit, ds.PixelRepresentation = 7, 0
    ds.PixelData = arr.tobytes()
    if sex:
        ds.PatientSex = sex
    if age_years is not None:
        ds.PatientAge = f"{age_years:03d}Y"
    for key, value in (identifying or {}).items():
        setattr(ds, key, value)
    out = Path(out)
    ds.save_as(out, enforce_file_format=True, little_endian=True, implicit_vr=False)
    return out

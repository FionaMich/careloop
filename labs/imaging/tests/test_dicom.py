import numpy as np
import pydicom

from imaging_lab.dicom import IDENTIFYING_TAGS, read_study, wrap_png_as_dicom

CANARY = {
    "PatientName": "Canary^Zed",
    "PatientID": "CANARY-0001",
    "PatientBirthDate": "19700101",
    "InstitutionName": "Canary General",
    "AccessionNumber": "ACC-CANARY",
}


def test_png_becomes_a_unit_range_float_study_with_a_content_hash(chest_png):
    s = read_study(chest_png)
    assert s.pixels.dtype == np.float32 and s.pixels.min() >= 0 and s.pixels.max() <= 1
    assert len(s.content_hash) == 64 and s.source_format == "png"


def test_EC_IMG_003_identifying_tags_never_survive_reading(tmp_path, chest_png):
    dcm = wrap_png_as_dicom(chest_png, tmp_path / "study.dcm", sex="F", age_years=67, identifying=CANARY)
    assert "Canary" in str(pydicom.dcmread(dcm).PatientName), "the fixture must plant the canary"
    s = read_study(dcm)
    dumped = repr(s)
    for value in CANARY.values():
        assert value not in dumped and value.split("^")[0] not in dumped
    assert set(CANARY) <= set(s.dropped_tags)
    assert s.sex == "F" and s.age_years == 67 and s.body_part == "CHEST" and s.view == "PA"


def test_EC_IMG_004_the_same_image_in_two_formats_has_the_same_hash(tmp_path, chest_png):
    dcm = wrap_png_as_dicom(chest_png, tmp_path / "study.dcm")
    assert read_study(chest_png).content_hash == read_study(dcm).content_hash


def test_monochrome1_is_inverted_so_air_is_dark(tmp_path, chest_png):
    dcm = wrap_png_as_dicom(chest_png, tmp_path / "study.dcm")
    ds = pydicom.dcmread(dcm)
    ds.PhotometricInterpretation = "MONOCHROME1"
    ds.save_as(dcm)
    inverted = read_study(dcm)
    assert inverted.pixels[5, 5] > 0.9  # the air corner, dark in the PNG, is bright once inverted


def test_identifying_tag_list_covers_the_dicom_basic_profile_names():
    assert {"PatientName", "PatientID", "PatientBirthDate", "InstitutionName", "StudyInstanceUID"} <= set(
        IDENTIFYING_TAGS
    )

"""EC-IMG-008: the drafting agent is confined to findings; claims it cannot support are removed, not rewritten."""
from types import SimpleNamespace

from app.report_agent import findings_from, verify

FACTS = "cardiothoracic_ratio: 0.52\nabnormality_probability: 0.81\nabnormality_flag: True\nanomaly_score: 1.4\ngated_as_unusual: False"


def test_sentences_with_unsupported_numbers_are_removed():
    text, removed = verify("The cardiothoracic ratio is 0.52. The model gave 0.81 (81%). Heart size is 14 cm.", FACTS)
    assert "0.52" in text and "81%" in text and "14 cm" not in text and len(removed) == 1


def test_EC_IMG_008_diagnoses_treatment_and_patient_pronouns_are_refused():
    draft = "The model flagged the film at 0.81. This is pneumonia and he should start antibiotics. Research use only."
    text, removed = verify(draft, FACTS)
    assert "pneumonia" not in text and "antibiotics" not in text and len(removed) == 1 and "0.81" in text


def test_findings_allow_list_never_carries_identifiers():
    result = SimpleNamespace(quality={"passed": True, "reasons": [], "canary": "SHOULD-NOT-LEAK"}, measures={"cardiothoracic_ratio": 0.5213, "lung_area_fraction": 0.31},
                             p_abnormal=0.8123, abnormal_flag=True, anomaly_score=1.41, gated=False, models={"classifier": {"version": "v"}})
    f = findings_from(result)
    assert "SHOULD-NOT-LEAK" not in str(f) and f["cardiothoracic_ratio"] == 0.521 and set(f) >= {"abnormality_probability", "models"}

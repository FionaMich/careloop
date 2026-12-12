"""Rules decide the priority; the model only words one sentence from numbers, and anything it cannot support falls back."""
from types import SimpleNamespace

from app import triage
from app.triage import Priority, facts_for, rules_for, verify


def assessment(**kw):
    base = {"usable": True, "reasons": (), "heart_rate": 72.0, "hrv": {"sdnn": 41.2, "rmssd": 30.4}, "beats": 36,
            "abnormal_beats": 0, "abnormal_fraction": 0.0, "max_score": 0.004, "threshold": 0.0146}
    return SimpleNamespace(**(base | kw))


def test_a_normal_recording_is_routine():
    assert rules_for(assessment())[0].priority is Priority.routine


def test_an_extreme_heart_rate_is_urgent_and_a_borderline_one_soon():
    assert rules_for(assessment(heart_rate=35.0))[0].priority is Priority.urgent
    assert rules_for(assessment(heart_rate=118.0))[0].priority is Priority.soon


def test_many_unusual_beats_outrank_a_borderline_rate():
    rules = rules_for(assessment(heart_rate=115.0, abnormal_beats=9, abnormal_fraction=0.25))
    assert [r.priority for r in rules] == [Priority.urgent, Priority.soon]


def test_EC_BIO_008_an_unusable_recording_is_never_triaged_on_numbers():
    rules = rules_for(assessment(usable=False, reasons=("noise",), heart_rate=None, abnormal_fraction=None))
    assert [r.id for r in rules] == ["unusable"] and rules[0].priority is Priority.repeat


def test_the_model_sees_numbers_and_rule_ids_only():
    facts = facts_for(assessment(), rules_for(assessment()))
    assert set(facts) == {"priority_rule", "rules_fired", "heart_rate_bpm", "sdnn_ms", "rmssd_ms", "beats", "unusual_beats",
                          "unusual_fraction", "range_heart_rate_bpm"}


def test_verify_refuses_diagnoses_new_numbers_and_long_answers():
    facts = facts_for(assessment(heart_rate=35.0), rules_for(assessment(heart_rate=35.0)))
    assert verify("Heart rate of 35 bpm fell below the set range.", facts)
    assert not verify("Heart rate of 35 bpm suggests bradycardia.", facts)
    assert not verify("Heart rate of 31 bpm fell below the set range.", facts)
    assert not verify("Heart rate 35 bpm. Please review.", facts)


def test_EC_BIO_009_the_model_cannot_change_the_priority(monkeypatch):
    monkeypatch.setattr(triage, "model_call", lambda facts: ("Nothing here needs attention at 35 bpm, priority routine.", {}))
    t = triage.triage(assessment(heart_rate=35.0))
    assert t.priority is Priority.urgent and t.reason_source == "rules" and t.outcome == "refused"


def test_a_supported_sentence_from_the_model_is_used(monkeypatch):
    seen = []
    monkeypatch.setattr(triage, "model_call", lambda facts: (seen.append(facts) or "Heart rate of 35 bpm fell below the set range.", {"input_tokens": 90, "output_tokens": 14}))
    t = triage.triage(assessment(heart_rate=35.0))
    assert t.reason_source == "model" and t.outcome == "worded" and t.output_tokens == 14
    assert "patient" not in str(seen).lower()


def test_a_provider_failure_falls_back_to_the_rules_wording(monkeypatch):
    def down(facts):
        raise TimeoutError

    monkeypatch.setattr(triage, "model_call", down)
    t = triage.triage(assessment(abnormal_beats=3, abnormal_fraction=0.08))
    assert t.priority is Priority.soon and t.outcome == "unavailable" and t.reason == "3 of 36 beats scored unusual."

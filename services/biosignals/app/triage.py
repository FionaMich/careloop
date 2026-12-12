"""Biosignals triage agent (ADR 0017). Pattern: workflow orchestrator; rules decide, the model only words the reason.

A small LangGraph graph: rules -> facts -> reason (Claude) -> verify -> finish, falling back to the rules' own wording when
the model is off, unavailable, or writes something the facts cannot support. The priority is set by the rules node and
no later node can change it. The model sees numbers only (heart rate, HRV, beat counts, scores, the rule that fired),
never samples, never an identifier (call card biosignals-triage-reason).
"""
from __future__ import annotations

import enum
import os
import re
import time
from dataclasses import dataclass, field
from typing import TypedDict

from langgraph.graph import END, StateGraph

from .settings import settings

PROVIDER = "anthropic"
REGION = "us"
MAX_TOKENS = 120
MAX_REASON_CHARS = 220

SYSTEM = (
    "You write one sentence for a clinician explaining why a home ECG recording was given its triage priority. "
    "Use only the numbers and rule names given. Never name a diagnosis or rhythm, never recommend treatment or "
    "medicines, never mention a person, age, sex or name, and never change or question the priority. "
    "At most 30 words. Output the sentence only."
)

NUMBER = re.compile(r"\d+(?:\.\d+)?")
BANNED = re.compile(
    r"\b(atrial|fibrillation|flutter|tachycardia|bradycardia|arrhythmia|infarct\w*|ischaemi\w*|ischemi\w*|diagnos\w*|"
    r"treat\w*|prescrib\w*|medic\w*|dose|he|she|his|her|patient'?s? (?:age|name)|urgent|routine|soon)\b",
    re.IGNORECASE,
)


class Priority(str, enum.Enum):
    urgent = "urgent"  # same day: a clinician looks today
    soon = "soon"  # within two working days
    routine = "routine"  # next scheduled review
    repeat = "repeat"  # recording unusable: ask for a new one, nothing was scored


# Thresholds are the clinical lead's choice, research use only, changed by a reviewed pull request (ADR 0017).
HR_URGENT_LOW, HR_URGENT_HIGH = 40.0, 130.0
HR_SOON_LOW, HR_SOON_HIGH = 50.0, 110.0
ABNORMAL_URGENT, ABNORMAL_SOON = 0.20, 0.05


@dataclass(frozen=True)
class Rule:
    id: str
    priority: Priority
    text: str


def rules_for(a) -> list[Rule]:
    """Every rule that fires for an assessment, most severe first. An unusable recording fires only `unusable`."""
    if not a.usable:
        return [Rule("unusable", Priority.repeat, "Recording not scored: " + ", ".join(a.reasons) + ".")]
    fired: list[Rule] = []
    hr, frac = a.heart_rate, a.abnormal_fraction
    if hr is not None and (hr < HR_URGENT_LOW or hr > HR_URGENT_HIGH):
        fired.append(Rule("hr-extreme", Priority.urgent, f"Heart rate {hr:.0f} bpm is outside {HR_URGENT_LOW:.0f} to {HR_URGENT_HIGH:.0f}."))
    elif hr is not None and (hr < HR_SOON_LOW or hr > HR_SOON_HIGH):
        fired.append(Rule("hr-outside-range", Priority.soon, f"Heart rate {hr:.0f} bpm is outside {HR_SOON_LOW:.0f} to {HR_SOON_HIGH:.0f}."))
    if frac is not None and frac >= ABNORMAL_URGENT:
        fired.append(Rule("abnormal-beats-high", Priority.urgent, f"{a.abnormal_beats} of {a.beats} beats scored unusual."))
    elif frac is not None and frac >= ABNORMAL_SOON:
        fired.append(Rule("abnormal-beats", Priority.soon, f"{a.abnormal_beats} of {a.beats} beats scored unusual."))
    if not fired:
        fired.append(Rule("within-range", Priority.routine, "Heart rate and beat scores are within the set ranges."))
    order = [Priority.urgent, Priority.soon, Priority.routine]
    return sorted(fired, key=lambda r: order.index(r.priority))


def facts_for(a, rules: list[Rule]) -> dict:
    """The allow-list: exactly what may reach the model. Numbers and rule ids, nothing else."""
    hrv = a.hrv or {}
    return {
        "priority_rule": rules[0].id,
        "rules_fired": [r.id for r in rules],
        "heart_rate_bpm": _r(a.heart_rate, 0),
        "sdnn_ms": _r(hrv.get("sdnn"), 0),
        "rmssd_ms": _r(hrv.get("rmssd"), 0),
        "beats": a.beats,
        "unusual_beats": a.abnormal_beats,
        "unusual_fraction": _r(a.abnormal_fraction, 2),
        "range_heart_rate_bpm": f"{HR_SOON_LOW:.0f} to {HR_SOON_HIGH:.0f}",
    }


def _r(x, digits):
    return None if x is None else round(float(x), digits)


@dataclass(frozen=True)
class Triage:
    priority: Priority
    rules: list[Rule]
    reason: str
    reason_source: str  # model | rules
    outcome: str  # worded | refused | unavailable | disabled | not_needed
    model: str | None = None
    input_tokens: int | None = None
    output_tokens: int | None = None
    latency_ms: int = 0
    removed: list[str] = field(default_factory=list)


class State(TypedDict, total=False):
    assessment: object
    rules: list[Rule]
    facts: dict
    draft: str
    reason: str
    outcome: str
    usage: dict


def _rules(state: State) -> State:
    return {"rules": rules_for(state["assessment"])}


def _facts(state: State) -> State:
    return {"facts": facts_for(state["assessment"], state["rules"])}


def _call_model(facts: dict) -> tuple[str, dict]:
    import anthropic

    client = anthropic.Anthropic()  # ANTHROPIC_API_KEY from the environment (user-secrets locally, Key Vault CSI in AKS)
    msg = client.messages.create(
        model=settings.anthropic_model,
        max_tokens=MAX_TOKENS,
        system=SYSTEM,
        messages=[{"role": "user", "content": "\n".join(f"{k}: {v}" for k, v in facts.items())}],
        extra_body={"inference_geo": REGION},
    )
    text = "".join(b.text for b in msg.content if getattr(b, "type", "") == "text").strip()
    return text, {"input_tokens": msg.usage.input_tokens, "output_tokens": msg.usage.output_tokens}


# Replaced in tests; the only function that reaches a model provider.
model_call = _call_model


def _reason(state: State) -> State:
    t0 = time.perf_counter()
    try:
        text, usage = model_call(state["facts"])
    except Exception as e:  # noqa: BLE001 - any provider failure falls back to the rules' wording; the priority is already set
        return {"outcome": "unavailable", "usage": {"latency_ms": int((time.perf_counter() - t0) * 1000), "error": type(e).__name__}}
    return {"draft": text, "usage": {**usage, "latency_ms": int((time.perf_counter() - t0) * 1000)}}


def verify(draft: str, facts: dict) -> bool:
    """One sentence, short, no banned word, and every number it states appears in the facts."""
    allowed = {float(n) for n in NUMBER.findall(" ".join(str(v) for v in facts.values()))}
    sentences = [s for s in re.split(r"(?<=[.!?])\s+", draft.strip()) if s]
    return (
        len(sentences) == 1
        and len(draft) <= MAX_REASON_CHARS
        and not BANNED.search(draft)
        and all(float(n) in allowed for n in NUMBER.findall(draft))
    )


def _verify(state: State) -> State:
    if verify(state.get("draft", ""), state["facts"]):
        return {"reason": state["draft"], "outcome": "worded"}
    return {"outcome": "refused"}


def _route_after_rules(state: State) -> str:
    # Nothing to explain about an unusable recording beyond its reasons, so no model call is made.
    return "finish" if state["rules"][0].priority is Priority.repeat else "facts"


def _route_after_reason(state: State) -> str:
    return "finish" if state.get("outcome") == "unavailable" else "verify"


def build_graph():
    g = StateGraph(State)
    g.add_node("rules", _rules)
    g.add_node("facts", _facts)
    g.add_node("reason", _reason)
    g.add_node("verify", _verify)
    g.add_node("finish", lambda s: s)
    g.set_entry_point("rules")
    g.add_conditional_edges("rules", _route_after_rules, {"facts": "facts", "finish": "finish"})
    g.add_edge("facts", "reason")
    g.add_conditional_edges("reason", _route_after_reason, {"verify": "verify", "finish": "finish"})
    g.add_edge("verify", "finish")
    g.add_edge("finish", END)
    return g.compile()


_graph = None


def _model_enabled() -> bool:
    return settings.triage_reason_enabled and (bool(os.environ.get("ANTHROPIC_API_KEY")) or model_call is not _call_model)


def triage(assessment) -> Triage:
    """Runs the graph. Identity never enters the state; the caller writes the ai_events row."""
    global _graph
    if not _model_enabled():
        rules = rules_for(assessment)
        return Triage(rules[0].priority, rules, " ".join(r.text for r in rules), "rules", "disabled")
    if _graph is None:
        _graph = build_graph()
    out = _graph.invoke({"assessment": assessment}, _langsmith_config())
    rules = out["rules"]
    usage = out.get("usage", {})
    fallback = " ".join(r.text for r in rules)
    if rules[0].priority is Priority.repeat:
        return Triage(rules[0].priority, rules, fallback, "rules", "not_needed")
    worded = out.get("outcome") == "worded"
    return Triage(
        rules[0].priority, rules, out["reason"] if worded else fallback, "model" if worded else "rules", out.get("outcome", "refused"),
        model=settings.anthropic_model, input_tokens=usage.get("input_tokens"), output_tokens=usage.get("output_tokens"),
        latency_ms=usage.get("latency_ms", 0), removed=[out["draft"]] if not worded and out.get("draft") else [],
    )


def _langsmith_config() -> dict:
    """Trace to LangSmith when a key is present; the trace carries numbers and the reason, never identifiers (not in state)."""
    if not os.environ.get("LANGSMITH_API_KEY"):
        return {}
    return {"run_name": "biosignals-triage", "tags": ["careloop", "biosignals", "synthetic"], "metadata": {"model": settings.anthropic_model}}

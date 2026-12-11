"""Report-drafting agent (section 16). Pattern: workflow orchestrator with a human approval boundary.

A small LangGraph graph: build findings -> draft -> verify claim by claim -> finish or refuse. The model sees only
structured findings (numbers, flags, model versions), never pixels, never any identifier. The draft is a suggestion;
the clinician's approval in `main.approve_report` is the only thing that becomes a report (ADR 0010, call card
imaging-report-draft). The pipeline here sends a batch of structured facts, not a conversation, so the request is a single,
non-streamed Messages call with adaptive thinking off: the task is template-like prose over a dozen numbers.
"""
from __future__ import annotations

import os
import re
import time
from dataclasses import dataclass, field
from typing import TypedDict

from langgraph.graph import END, StateGraph

from .settings import settings

PROVIDER = "anthropic"
MAX_TOKENS = 600

SYSTEM = (
    "You draft a short chest radiograph research note for a clinician from structured findings only. Rules: "
    "write at most six sentences; use only the numbers and flags given; never name a diagnosis, never recommend "
    "treatment, never mention a patient, age, sex or name; say 'the model' not 'I'; end with the sentence "
    "'Research use only; the clinician's reading is the report.' Output plain text."
)

NUMBER = re.compile(r"\d+(?:\.\d+)?")
BANNED = re.compile(r"\b(pneumonia|tuberculosis|cancer|carcinoma|diagnos\w*|treat\w*|prescrib\w*|antibiotic\w*|he|she|his|her|patient'?s? (?:age|name))\b", re.IGNORECASE)


@dataclass(frozen=True)
class DraftOutcome:
    ok: bool
    outcome: str  # drafted | refused | unavailable | disabled
    text: str = ""
    model: str | None = None
    provider: str | None = None
    input_tokens: int | None = None
    output_tokens: int | None = None
    latency_ms: int = 0
    findings_checked: int = 0
    removed: list[str] = field(default_factory=list)


class State(TypedDict, total=False):
    findings: dict
    facts: str
    draft: str
    verified: str
    removed: list[str]
    usage: dict
    error: str


def findings_from(result) -> dict:
    """The allow-list: exactly what may leave the service. Everything else stays in the database."""
    m = result.measures or {}
    return {
        "image_quality": {k: result.quality.get(k) for k in ("passed", "reasons") if k in result.quality},
        "cardiothoracic_ratio": _r(m.get("cardiothoracic_ratio")),
        "lung_area_fraction": _r(m.get("lung_area_fraction")),
        "abnormality_probability": _r(result.p_abnormal),
        "abnormality_flag": result.abnormal_flag,
        "anomaly_score": _r(result.anomaly_score),
        "gated_as_unusual": result.gated,
        "models": result.models,
    }


def _r(x):
    return None if x is None else round(float(x), 3)


def _facts(state: State) -> State:
    f = state["findings"]
    lines = [f"{k}: {v}" for k, v in f.items() if k != "models"]
    lines.append("models: " + ", ".join(f"{k} {v}" for k, v in (f.get("models") or {}).items()))
    return {"facts": "\n".join(lines)}


def _draft(state: State) -> State:
    import anthropic

    client = anthropic.Anthropic()  # ANTHROPIC_API_KEY from the environment (user-secrets locally, Key Vault CSI in AKS)
    t0 = time.perf_counter()
    try:
        msg = client.messages.create(
            model=settings.anthropic_model,
            max_tokens=MAX_TOKENS,
            system=SYSTEM,
            messages=[{"role": "user", "content": "Findings:\n" + state["facts"]}],
            extra_body={"inference_geo": "us"},
        )
    except anthropic.APIError as e:
        return {"error": f"unavailable:{type(e).__name__}", "usage": {"latency_ms": int((time.perf_counter() - t0) * 1000)}}
    text = "".join(b.text for b in msg.content if getattr(b, "type", "") == "text")
    return {"draft": text, "usage": {"input_tokens": msg.usage.input_tokens, "output_tokens": msg.usage.output_tokens,
                                     "latency_ms": int((time.perf_counter() - t0) * 1000)}}


def verify(draft: str, facts: str) -> tuple[str, list[str]]:
    """Claim-by-claim check: every number in a sentence must appear in the facts, and no banned word survives.
    A sentence that fails is removed, not rewritten, so the clinician sees exactly what the model could support."""
    allowed = set(NUMBER.findall(facts))
    kept, removed = [], []
    for s in re.split(r"(?<=[.!?])\s+", draft.strip()):
        if not s:
            continue
        nums = NUMBER.findall(s)
        if BANNED.search(s) or any(n not in allowed and _rounded_in(n, allowed) is False for n in nums):
            removed.append(s)
        else:
            kept.append(s)
    return " ".join(kept), removed


def _rounded_in(n: str, allowed: set[str]) -> bool:
    try:
        v = float(n)
    except ValueError:
        return False
    return any(abs(float(a) - v) < 0.0051 or (abs(float(a) * 100 - v) < 0.51) for a in allowed)


def _verify(state: State) -> State:
    text, removed = verify(state["draft"], state["facts"])
    if "Research use only" not in text:
        text = (text + " Research use only; the clinician's reading is the report.").strip()
    return {"verified": text, "removed": removed}


def _route(state: State) -> str:
    return "refuse" if state.get("error") else "verify"


def build_graph():
    g = StateGraph(State)
    g.add_node("facts", _facts)
    g.add_node("draft", _draft)
    g.add_node("verify", _verify)
    g.add_node("refuse", lambda s: s)
    g.set_entry_point("facts")
    g.add_edge("facts", "draft")
    g.add_conditional_edges("draft", _route, {"verify": "verify", "refuse": "refuse"})
    g.add_edge("verify", END)
    g.add_edge("refuse", END)
    return g.compile()


_graph = None


async def draft_for(result, study_id, caller) -> DraftOutcome:
    """Runs the graph; identity (study id, caller) is used only for the ai_events row written by the caller, never sent."""
    global _graph
    if not settings.report_drafting_enabled or not os.environ.get("ANTHROPIC_API_KEY"):
        return DraftOutcome(ok=False, outcome="disabled")
    if _graph is None:
        _graph = build_graph()
    import asyncio

    findings = findings_from(result)
    out = await asyncio.to_thread(_graph.invoke, {"findings": findings}, _langsmith_config())
    usage = out.get("usage", {})
    base = {"model": settings.anthropic_model, "provider": PROVIDER, "input_tokens": usage.get("input_tokens"),
            "output_tokens": usage.get("output_tokens"), "latency_ms": usage.get("latency_ms", 0), "findings_checked": len(findings)}
    if out.get("error"):
        return DraftOutcome(ok=False, outcome="unavailable", **base)
    text, removed = out.get("verified", ""), out.get("removed", [])
    # If verification stripped more than half the sentences the draft is not trustworthy: refuse rather than send a stub.
    if not text or len(removed) > max(1, len(removed) + text.count(". ")) // 2:
        return DraftOutcome(ok=False, outcome="refused", removed=removed, **base)
    return DraftOutcome(ok=True, outcome="drafted", text=text, removed=removed, **base)


def _langsmith_config() -> dict:
    """Trace to LangSmith when a key is present; the trace carries findings and the draft, never identifiers (they are not in state)."""
    if not os.environ.get("LANGSMITH_API_KEY"):
        return {}
    return {"run_name": "imaging-report-draft", "tags": ["careloop", "imaging", "synthetic"], "metadata": {"model": settings.anthropic_model}}

"""Metrics the model cards report: AUROC with bootstrap intervals, the operating point chosen on validation,
sensitivity and specificity, expected calibration error, and all of it again per subgroup.
"""

from __future__ import annotations

import itertools
from dataclasses import dataclass, field

import numpy as np
import pandas as pd
from sklearn.metrics import roc_auc_score

SEED = 20261211


def choose_threshold(p_val: np.ndarray, y_val: np.ndarray, min_sensitivity: float = 0.90) -> float:
    """The highest threshold that still reaches the target sensitivity on validation (never on test)."""
    order = np.sort(np.unique(p_val))[::-1]
    best = float(order[-1]) if order.size else 0.5
    for t in order:
        pred = p_val >= t
        tp = int((pred & (y_val == 1)).sum())
        fn = int((~pred & (y_val == 1)).sum())
        if tp + fn and tp / (tp + fn) >= min_sensitivity:
            best = float(t)
            break
    return best


def expected_calibration_error(p: np.ndarray, y: np.ndarray, bins: int = 10) -> float:
    edges = np.linspace(0, 1, bins + 1)
    ece = 0.0
    for lo, hi in itertools.pairwise(edges):
        m = (p >= lo) & (p < hi) if hi < 1 else (p >= lo) & (p <= hi)
        if m.any():
            ece += m.mean() * abs(p[m].mean() - y[m].mean())
    return float(ece)


def bootstrap_auroc(p: np.ndarray, y: np.ndarray, n: int = 1000, seed: int = SEED) -> tuple[float, float, float]:
    rng = np.random.default_rng(seed)
    point = float(roc_auc_score(y, p))
    vals = []
    for _ in range(n):
        idx = rng.integers(0, len(y), len(y))
        if len(np.unique(y[idx])) == 2:
            vals.append(roc_auc_score(y[idx], p[idx]))
    lo, hi = np.percentile(vals, [2.5, 97.5]) if vals else (point, point)
    return point, float(lo), float(hi)


@dataclass(frozen=True)
class Metrics:
    n: int
    prevalence: float
    auroc: float
    auroc_ci: tuple[float, float]
    threshold: float
    sensitivity: float
    specificity: float
    ece: float
    subgroups: dict[str, dict[str, float]] = field(default_factory=dict)


def evaluate(
    p: np.ndarray, y: np.ndarray, threshold: float, groups: pd.DataFrame | None = None, bootstrap: int = 1000
) -> Metrics:
    pred = p >= threshold
    tp, fn = int((pred & (y == 1)).sum()), int((~pred & (y == 1)).sum())
    tn, fp = int((~pred & (y == 0)).sum()), int((pred & (y == 0)).sum())
    auroc, lo, hi = bootstrap_auroc(p, y, bootstrap)
    subgroups: dict[str, dict[str, float]] = {}
    if groups is not None:
        for col in groups.columns:
            for value, idx in groups.groupby(col, dropna=True).groups.items():
                i = np.asarray(idx)
                if len(i) >= 20 and len(np.unique(y[i])) == 2:
                    sg_pred = p[i] >= threshold
                    sens = float((sg_pred & (y[i] == 1)).sum() / max(1, (y[i] == 1).sum()))
                    subgroups[f"{col}={value}"] = {
                        "n": len(i),
                        "auroc": float(roc_auc_score(y[i], p[i])),
                        "sensitivity": sens,
                    }
    return Metrics(
        n=len(y),
        prevalence=float(y.mean()),
        auroc=auroc,
        auroc_ci=(lo, hi),
        threshold=threshold,
        sensitivity=tp / max(1, tp + fn),
        specificity=tn / max(1, tn + fp),
        ece=expected_calibration_error(p, y),
        subgroups=subgroups,
    )


def worst_subgroup_gap(m: Metrics) -> float:
    """Largest drop from the overall AUROC to any subgroup's AUROC; promotion is blocked above the threshold."""
    return max((m.auroc - s["auroc"] for s in m.subgroups.values()), default=0.0)

"""Measures for the model card: AUROC, sensitivity and specificity with bootstrap intervals,
results by sex and age band, and heart-rate error as MSE, RMSE and MAE."""

from __future__ import annotations

import numpy as np
import pandas as pd


def auroc(y: np.ndarray, s: np.ndarray) -> float:
    """Rank form of the AUROC (probability a random abnormal beat outscores a random normal one)."""
    from scipy.stats import rankdata

    y = np.asarray(y, dtype=bool)
    n_pos, n_neg = int(y.sum()), int((~y).sum())
    if n_pos == 0 or n_neg == 0:
        return float("nan")
    r = rankdata(s)
    return float((r[y].sum() - n_pos * (n_pos + 1) / 2) / (n_pos * n_neg))


def threshold_for_specificity(normal_scores: np.ndarray, specificity: float = 0.95) -> float:
    """Chosen on normal beats only (validation records), so the false alarm rate is set, not discovered."""
    return float(np.quantile(normal_scores, specificity))


def sens_spec(y: np.ndarray, s: np.ndarray, threshold: float) -> tuple[float, float]:
    y = np.asarray(y, dtype=bool)
    pred = s > threshold
    sens = float(pred[y].mean()) if y.any() else float("nan")
    spec = float((~pred[~y]).mean()) if (~y).any() else float("nan")
    return sens, spec


def bootstrap(y, s, threshold, *, groups=None, n: int = 500, seed: int = 11) -> dict[str, tuple[float, float]]:
    """95% intervals, resampling whole records (groups) when given, so beats from one person stay together."""
    rng = np.random.default_rng(seed)
    y, s = np.asarray(y, dtype=bool), np.asarray(s)
    units = np.unique(groups) if groups is not None else None
    stats: dict[str, list[float]] = {"auroc": [], "sensitivity": [], "specificity": []}
    for _ in range(n):
        if units is not None:
            pick = rng.choice(units, size=len(units), replace=True)
            idx = np.concatenate([np.flatnonzero(groups == u) for u in pick])
        else:
            idx = rng.integers(0, len(y), len(y))
        stats["auroc"].append(auroc(y[idx], s[idx]))
        se, sp = sens_spec(y[idx], s[idx], threshold)
        stats["sensitivity"].append(se)
        stats["specificity"].append(sp)
    return {k: (float(np.nanpercentile(v, 2.5)), float(np.nanpercentile(v, 97.5))) for k, v in stats.items()}


def by_subgroup(df: pd.DataFrame, threshold: float, column: str) -> pd.DataFrame:
    """`df` has columns y (abnormal), score and the subgroup column; one row per subgroup."""
    rows = []
    for g, d in df.groupby(column, observed=True):
        se, sp = sens_spec(d["y"].to_numpy(), d["score"].to_numpy(), threshold)
        rows.append({column: g, "beats": len(d), "abnormal": int(d["y"].sum()),
                     "auroc": auroc(d["y"].to_numpy(), d["score"].to_numpy()), "sensitivity": se, "specificity": sp})  # fmt: skip
    return pd.DataFrame(rows)


def age_band(age: float | None) -> str:
    if age is None or not np.isfinite(age):
        return "unknown"
    return "under 45" if age < 45 else "45 to 64" if age < 65 else "65 and over"


def regression_errors(reference: np.ndarray, estimate: np.ndarray) -> dict[str, float]:
    """MSE is in bpm squared and punishes big misses; RMSE is back in bpm; MAE is the typical miss."""
    e = np.asarray(estimate, dtype=float) - np.asarray(reference, dtype=float)
    mse = float(np.mean(e**2))
    return {"mse": mse, "rmse": float(np.sqrt(mse)), "mae": float(np.mean(np.abs(e))), "n": len(e)}

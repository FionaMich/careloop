"""`biosignals-lab` command line: download, train-beats, eval-hr, train-activity."""

from __future__ import annotations

import hashlib
import json
import os
from datetime import UTC, datetime
from pathlib import Path

import numpy as np
import pandas as pd
import typer
from rich import print as rprint

from . import activity, autoencoder, beats, datasets, ecg, ppg
from . import evaluate as ev

app = typer.Typer(no_args_is_help=True, help="CareLoop Biosignals Lab (research use, public data only)")
HERE = Path(__file__).resolve().parents[1]
RESULTS, MODELS = HERE / "results", HERE / "models"
SEED = 7


def _write(name: str, payload: dict) -> None:
    RESULTS.mkdir(exist_ok=True)
    (RESULTS / name).write_text(json.dumps(payload, indent=2, default=float) + "\n")
    rprint(f"[green]wrote[/] results/{name}")


def _mlflow(run: str, params: dict, metrics: dict) -> None:
    import mlflow

    # Plain files rather than SQLite: SQLite's many small synced writes stall on a spinning disk.
    os.environ.setdefault("MLFLOW_ALLOW_FILE_STORE", "true")
    mlflow.set_tracking_uri(os.environ.get("MLFLOW_TRACKING_URI", (HERE / "mlruns").as_uri()))
    mlflow.set_experiment("careloop-biosignals")
    with mlflow.start_run(run_name=run):
        mlflow.log_params(params)
        mlflow.log_metrics({k: float(v) for k, v in metrics.items() if np.isfinite(v)})


@app.command()
def download() -> None:
    """MIT-BIH and BIDMC from PhysioNet, UCI HAR from the UCI repository (licences in data/LICENCES.md)."""
    datasets.download()


def _beats_for(records: list[int]):
    rows, all_beats = [], []
    for r in records:
        rec, positions, classes = datasets.mitdb(r)
        b, idx = beats.segment(rec.signal, rec.fs, positions)
        all_beats.append(b)
        rows.append(pd.DataFrame({"record": rec.name, "cls": classes[idx], "age": rec.age, "sex": rec.sex}))
    return np.concatenate(all_beats), pd.concat(rows, ignore_index=True)


@app.command("train-beats")
def train_beats(specificity: float = 0.95, epochs: int = 60) -> None:
    """Train on normal DS1 beats, set the threshold on held-out DS1 records, evaluate on the unseen DS2 people."""
    rng = np.random.default_rng(SEED)
    ds1 = list(rng.permutation(datasets.DS1))
    fit_records, calib_records = ds1[:17], ds1[17:]
    xf, mf = _beats_for(fit_records)
    xc, mc = _beats_for(calib_records)
    xt, mt = _beats_for(datasets.DS2)

    model, hist = autoencoder.train(xf[mf["cls"].to_numpy() == "N"], epochs=epochs, seed=SEED)
    threshold = ev.threshold_for_specificity(autoencoder.score(model, xc[mc["cls"].to_numpy() == "N"]), specificity)

    mt["score"] = autoencoder.score(model, xt)
    mt["y"] = mt["cls"] != "N"
    mt["age_band"] = mt["age"].map(ev.age_band)
    y, s = mt["y"].to_numpy(), mt["score"].to_numpy()
    sens, spec = ev.sens_spec(y, s, threshold)
    metrics = {"auroc": ev.auroc(y, s), "sensitivity": sens, "specificity": spec}
    ci = ev.bootstrap(y, s, threshold, groups=mt["record"].to_numpy())
    by_class = {c: float((d["score"] > threshold).mean()) for c, d in mt.groupby("cls")}

    MODELS.mkdir(exist_ok=True)
    onnx_path = MODELS / "beat_ae.onnx"
    autoencoder.export_onnx(model, onnx_path)
    card = {
        "threshold": threshold,
        "threshold_rule": f"{specificity:.0%} specificity on normal beats of held-out DS1 records",
        "sha256": hashlib.sha256(onnx_path.read_bytes()).hexdigest(),
        "trained": datetime.now(UTC).isoformat(timespec="seconds"),
        "training_records": [str(r) for r in fit_records],
        "calibration_records": [str(r) for r in calib_records],
        "dataset": "MIT-BIH Arrhythmia Database v1.0.0 (PhysioNet, ODC-By 1.0)",
        "intended_use": "Research use; flags beats for a clinician to review. Never a diagnosis.",
    }
    onnx_path.with_suffix(".json").write_text(json.dumps(card, indent=2) + "\n")

    payload = {
        "test_set": "DS2 (22 records, people never seen in training)",
        "beats": len(mt), "abnormal": int(y.sum()), "threshold": threshold,
        "metrics": metrics, "ci95": ci, "detection_rate_by_class": by_class,
        "by_sex": ev.by_subgroup(mt, threshold, "sex").to_dict("records"),
        "by_age_band": ev.by_subgroup(mt, threshold, "age_band").to_dict("records"),
        "training": {"epochs_run": len(hist.val), "best_epoch": hist.best_epoch + 1,
                     "train_loss": hist.train, "val_loss": hist.val, "normal_beats": int((mf["cls"] == "N").sum())},
        "model": {"file": "models/beat_ae.onnx", "sha256": card["sha256"]},
    }  # fmt: skip
    _write("beats.json", payload)
    _mlflow("beat-autoencoder", {"epochs": epochs, "specificity_target": specificity, "seed": SEED}, metrics)
    _gate_check()
    _plot_beats(mt, threshold, hist)
    rprint(metrics, ci)


def _gate_check() -> None:
    """How often the quality gate refuses 30-second windows of real clinical recordings (false refusals)."""
    counts: dict[str, int] = {}
    total = 0
    for r in datasets.DS2:
        rec, _, _ = datasets.mitdb(r)
        n = int(30 * rec.fs)
        for i in range(0, len(rec.signal) - n + 1, n):
            total += 1
            for reason in ecg.analyse(rec.signal[i : i + n], rec.fs).reasons or ("accepted",):
                counts[reason] = counts.get(reason, 0) + 1
    _write("gate.json", {"windows": total, "counts": counts, "accepted_share": counts.get("accepted", 0) / total})


def _plot_beats(mt: pd.DataFrame, threshold: float, hist) -> None:
    import matplotlib

    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    fig, (a, b) = plt.subplots(1, 2, figsize=(10, 3.6), dpi=150)
    bins = np.logspace(np.log10(mt["score"].min() + 1e-6), np.log10(mt["score"].max()), 60)
    a.hist(mt.loc[~mt["y"], "score"], bins=bins, color="#9aa3b5", label="normal beats")
    a.hist(mt.loc[mt["y"], "score"], bins=bins, color="#e8664f", alpha=0.85, label="abnormal beats")
    a.axvline(threshold, color="#1b1f3b", lw=1, ls="--", label="threshold")
    a.set(xscale="log", xlabel="reconstruction error", ylabel="beats", title="Unseen people (DS2)")
    a.legend(frameon=False, fontsize=8)
    b.plot(hist.train, color="#9aa3b5", label="training")
    b.plot(hist.val, color="#e8664f", label="validation")
    b.axvline(hist.best_epoch, color="#1b1f3b", lw=1, ls="--", label="kept")
    b.set(xlabel="epoch", ylabel="mean squared error", title="Training curve")
    b.legend(frameon=False, fontsize=8)
    for ax in (a, b):
        ax.spines[["top", "right"]].set_visible(False)
    fig.tight_layout()
    fig.savefig(RESULTS / "beats.png")


@app.command("eval-hr")
def eval_hr() -> None:
    """PPG heart rate per 30-second window against the bedside monitor's heart rate (BIDMC, 53 adults)."""
    rows = []
    for n in range(1, 54):
        rec, monitor = datasets.bidmc(n)
        w = int(ppg.WINDOW_SECONDS)
        for k, est in enumerate(ppg.windowed_heart_rate(rec.signal, rec.fs)):
            ref = float(monitor.iloc[k * w : (k + 1) * w].mean())
            rows.append({"record": rec.name, "estimate": est, "reference": ref, "sex": rec.sex,
                         "age_band": ev.age_band(rec.age)})  # fmt: skip
    df = pd.DataFrame(rows)
    answered = df.dropna(subset=["estimate", "reference"])
    by = {
        col: {str(g): ev.regression_errors(d["reference"], d["estimate"]) for g, d in answered.groupby(col)}
        for col in ("sex", "age_band")
    }
    payload = {
        "windows": len(df),
        "answered_share": len(answered) / len(df),
        "errors_bpm": ev.regression_errors(answered["reference"], answered["estimate"]),
        "by": by,
    }
    _write("heart_rate.json", payload)
    _mlflow("ppg-heart-rate", {"window_seconds": ppg.WINDOW_SECONDS}, payload["errors_bpm"])


@app.command("train-activity")
def train_activity() -> None:
    """Six activities from phone motion sensors; tested on 9 people the model never saw."""
    root = datasets.har_root()
    x, y, _ = activity.load(root, "train")
    xt, yt, _ = activity.load(root, "test")
    report = activity.report(activity.fit(x, y, SEED), xt, yt)
    _write("activity.json", report)
    _mlflow("activity", {"model": "logistic regression", "features": x.shape[1]},
            {"accuracy": report["accuracy"], "macro_f1": report["macro_f1"]})  # fmt: skip


if __name__ == "__main__":
    app()

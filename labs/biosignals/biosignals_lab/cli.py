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
    _plot_beats(mt, threshold, payload["training"])
    _plot_strips()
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


@app.command("plot-figures")
def plot_figures() -> None:
    """Redraw results/beats.png and results/ecg-strips.png from the committed model and results, without retraining."""
    from .scoring import BeatScorer

    payload = json.loads((RESULTS / "beats.json").read_text())
    xt, mt = _beats_for(datasets.DS2)
    mt["score"] = BeatScorer(MODELS / "beat_ae.onnx").score(xt).scores
    mt["y"] = mt["cls"] != "N"
    _plot_beats(mt, payload["threshold"], payload["training"])
    _plot_strips()


def _pyplot():
    import matplotlib

    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    return plt


def _plot_beats(mt: pd.DataFrame, threshold: float, training: dict) -> None:
    plt = _pyplot()

    fig, (a, b) = plt.subplots(1, 2, figsize=(10, 3.6), dpi=150)
    bins = np.logspace(np.log10(mt["score"].min() + 1e-6), np.log10(mt["score"].max()), 60)
    a.hist(mt.loc[~mt["y"], "score"], bins=bins, color="#9aa3b5", label="normal beats")
    a.hist(mt.loc[mt["y"], "score"], bins=bins, color="#e8664f", alpha=0.85, label="abnormal beats")
    a.axvline(threshold, color="#1b1f3b", lw=1, ls="--", label="threshold")
    a.set(xscale="log", xlabel="reconstruction error", ylabel="beats", title="Unseen people (DS2)")
    a.legend(frameon=False, fontsize=8)
    epochs = range(1, len(training["val_loss"]) + 1)  # counted from 1, as best_epoch is in beats.json
    b.plot(epochs, training["train_loss"], color="#9aa3b5", label="training")
    b.plot(epochs, training["val_loss"], color="#e8664f", label="validation")
    b.axvline(training["best_epoch"], color="#1b1f3b", lw=1, ls="--", label="kept")
    b.set(xlabel="epoch", ylabel="mean squared error", title="Training curve")
    b.legend(frameon=False, fontsize=8)
    for ax in (a, b):
        ax.spines[["top", "right"]].set_visible(False)
    fig.tight_layout()
    fig.savefig(RESULTS / "beats.png")


# Two 10 s strips from people the model never saw: one where it works (ventricular) and one where it does not (supraventricular).
STRIPS = [(119, 20, "Record 119: ventricular beats (V)"), (232, 30, "Record 232: supraventricular beats (S)")]


def _plot_strips() -> None:
    from .scoring import BeatScorer

    plt = _pyplot()
    scorer = BeatScorer(MODELS / "beat_ae.onnx")
    fig, axes = plt.subplots(2, 1, figsize=(11.7, 5.6), dpi=150)
    for ax, (record, start, title) in zip(axes, STRIPS, strict=True):
        rec, peaks, classes = datasets.mitdb(record)
        feats, kept = beats.segment(rec.signal, rec.fs, peaks)  # whole record: beats are scaled by its own typical beat
        flagged = scorer.score(feats).abnormal
        pk, cl, fs = peaks[kept], np.asarray(classes)[kept], rec.fs
        a, b = int(start * fs), int((start + 10) * fs)
        x = rec.signal[a:b]
        lo, hi = np.percentile(x, 0.5), np.percentile(x, 99.5)
        pad = 0.25 * (hi - lo)
        m = (pk >= a) & (pk < b)
        for p, c, flag in zip(pk[m], cl[m], flagged[m], strict=True):
            t = p / fs - start
            if flag:
                ax.axvspan(t - 0.25, t + 0.45, color="#e8664f", alpha=0.22, lw=0)
            ax.text(t, hi + pad * 0.55, c, ha="center", va="center", fontsize=9,
                    color="#7a8199" if c == "N" else "#e8664f", fontweight="normal" if c == "N" else "bold")  # fmt: skip
        ax.plot(np.arange(a, b) / fs - start, x, color="#1b1f3b", lw=0.9)
        ax.set_xlim(0, 10)
        ax.set_ylim(lo - pad * 0.4, hi + pad)
        caught = int(((cl[m] != "N") & flagged[m]).sum())
        ax.set_title(
            f"{title}: {caught} of {int((cl[m] != 'N').sum())} flagged", loc="left", fontsize=11, color="#1b1f3b"
        )
        ax.set_yticks([])
        ax.spines[["top", "right", "left"]].set_visible(False)
    axes[1].set_xlabel("seconds")
    fig.text(0.99, 0.005, "MIT-BIH Arrhythmia Database (PhysioNet, ODC-By 1.0), people the model never saw. "
             "Shaded: flagged by the model. Letters: cardiologists' labels.", ha="right", fontsize=7.5, color="#7a8199")  # fmt: skip
    fig.tight_layout(rect=(0, 0.02, 1, 1))
    fig.savefig(RESULTS / "ecg-strips.png")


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

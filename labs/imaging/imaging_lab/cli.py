"""`imaging-lab` command line: download, manifest, check, measure."""

from __future__ import annotations

import json
from pathlib import Path

import typer
from rich import print as rprint

from . import datasets
from .classical import measure
from .dicom import read_study
from .quality import check

app = typer.Typer(no_args_is_help=True, help="CareLoop Imaging Lab (research use, public data only)")


@app.command()
def download() -> None:
    """Fetch the public sets from their Hugging Face mirrors (licences in data/LICENCES.md)."""
    from huggingface_hub import snapshot_download

    snapshot_download(
        "hf-vision/chest-xray-pneumonia",
        repo_type="dataset",
        local_dir=str(datasets.RAW / "kermany"),
        allow_patterns=["data/*.parquet", "README.md"],
    )
    snapshot_download(
        "Famatsu123/montgomery-shenzhen-tuberculosis-cxr",
        repo_type="dataset",
        local_dir=str(datasets.RAW / "nlm"),
        ignore_patterns=["*.zip"],
    )


@app.command()
def manifest() -> None:
    """Build data/work/manifest.parquet with labels, sex, age band and the fixed split."""
    df = datasets.build_manifest()
    rprint(df.groupby(["source", "split", "label"]).size().unstack(fill_value=0))


@app.command()
def inspect(path: Path) -> None:
    """De-identify one file, run the quality checks and the classical measurements, print JSON."""
    study = read_study(path)
    q = check(study.pixels, body_part=study.body_part, view=study.view)
    m = measure(study.pixels) if q.accepted else None
    rprint(
        json.dumps(
            {
                "content_hash": study.content_hash,
                "format": study.source_format,
                "shape": study.shape,
                "dropped_tags": len(study.dropped_tags),
                "quality": q.__dict__,
                "measures": m.__dict__ if m else None,
            },
            indent=2,
            default=str,
        )
    )


@app.command("train-classifier")
def train_classifier() -> None:
    """Fit the abnormality head on frozen DenseNet-121 features, evaluate, export ONNX, write results/."""
    from .train import train_classifier as run

    r = run()
    rprint({k: (v["auroc"] if isinstance(v, dict) and "auroc" in v else v) for k, v in r.items() if k != "model"})


@app.command("train-unet")
def train_unet(epochs: int = 40) -> None:
    """Fine-tune the lung U-Net on the Montgomery masks and export ONNX."""
    from .train import train_unet as run

    rprint(run(epochs=epochs))


@app.command("train-anomaly")
def train_anomaly() -> None:
    """Fit PatchCore and the autoencoder on normal films, set the gate, measure it on the unsuitable set."""
    from .train import train_anomaly as run

    rprint(run())


@app.command("sample-png")
def sample_png(path: Path, size: int = 768, seed: int = 0) -> None:
    """Write a synthetic chest film (shapes and noise, no dataset) for load tests and demos."""
    import numpy as np
    from PIL import Image

    from .synthetic import synthetic_chest

    path.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray((synthetic_chest(size=size, seed=seed) * 255).astype(np.uint8)).save(path)
    rprint(f"wrote {path}")


@app.command("gate-eval")
def gate_eval(manifest: Path = Path(".work/manifest.parquet"), results: Path = Path("results")) -> None:
    """Measure the safety gate as the service runs it: quality rules first, then PatchCore through ONNX.

    Writes a `gate` block into results/anomaly.json (catch rate on the generated unsuitable set, by kind, and the
    false alarm rate on test normals) and exports models/patch-features.onnx when it is missing."""
    import numpy as np
    import pandas as pd

    from . import models, quality, train
    from .inputs import preprocess
    from .scoring import nearest_distances, patch_vectors

    feat_path = models.MODELS / "patch-features.onnx"
    if not feat_path.exists():
        models.export_patch_features_onnx(models.load_backbone(), feat_path)
        rprint(f"exported {feat_path}")
    import onnxruntime as ort

    feat = ort.InferenceSession(str(feat_path), providers=["CPUExecutionProvider"])
    bank_file = np.load(models.MODELS / "patchcore-bank.npz")
    bank, thr = bank_file["bank"].astype(np.float32), float(bank_file["threshold"])

    def gated(img: np.ndarray) -> tuple[bool, bool]:
        rules = not quality.check(img).accepted
        maps = feat.run(None, {"image": preprocess(img)[None]})
        return rules, bool(nearest_distances(patch_vectors([m[0] for m in maps]), bank).max() > thr)

    df = pd.read_parquet(manifest)
    k = df[df.source == "kermany"]
    normals_te = k[(k.split == "test") & (k.abnormal == 0)]
    unsuitable = train.unsuitable_set(normals_te)
    uns = [(kind.split(":")[0], *gated(img)) for kind, img in unsuitable]
    norm = [gated(train._load(p)) for p in normals_te.path]
    by_kind = {}
    for kind in sorted({u[0] for u in uns}):
        rows = [u for u in uns if u[0] == kind]
        by_kind[kind] = {
            "n": len(rows),
            "rules_catch": float(np.mean([r for _, r, _ in rows])),
            "patchcore_catch": float(np.mean([p for _, _, p in rows])),
            "combined_catch": float(np.mean([r or p for _, r, p in rows])),
        }
    gate = {
        "order": "quality rules, then PatchCore; either one routes the film to a person",
        "catch_rate_unsuitable": float(np.mean([r or p for _, r, p in uns])),
        "rules_catch_rate_unsuitable": float(np.mean([r for _, r, _ in uns])),
        "patchcore_catch_rate_unsuitable": float(np.mean([p for _, _, p in uns])),
        "false_alarm_rate_test_normals": float(np.mean([r or p for r, p in norm])),
        "rules_false_alarm_rate_test_normals": float(np.mean([r for r, _ in norm])),
        "n_unsuitable": len(uns),
        "n_normal": len(norm),
        "by_kind": by_kind,
    }
    f = results / "anomaly.json"
    report = json.loads(f.read_text())
    report["gate"] = gate
    f.write_text(json.dumps(report, indent=2))
    rprint(json.dumps(gate, indent=2))


@app.command("check-thresholds")
def check_thresholds(results: Path = Path("results"), thresholds: Path = Path("../../evals/thresholds.yaml")) -> None:
    """Compare results/*.json with the imaging block of evals/thresholds.yaml; exit 1 below any threshold."""
    import yaml

    want = yaml.safe_load(thresholds.read_text())["imaging"]
    got = {}
    for name in ("classifier", "unet", "anomaly"):
        f = results / f"{name}.json"
        if f.exists():
            got[name] = json.loads(f.read_text())
    clf = got.get("classifier", {}).get("internal_test", {})
    subs = [v["auroc"] for v in clf.get("subgroups", {}).values()] if clf else []
    gap = max(abs(a - clf["auroc"]) for a in subs) if len(subs) > 1 else (0.0 if clf else None)
    pc = got.get("anomaly", {}).get("patchcore", {})
    gate = got.get("anomaly", {}).get("gate", {})  # rules plus PatchCore, as the service runs them (imaging-lab gate-eval)
    checks = [
        ("classifier_auroc", clf.get("auroc"), ">="),
        ("classifier_sensitivity", clf.get("sensitivity"), ">="),
        ("classifier_ece", clf.get("ece"), "<="),
        ("subgroup_auroc_gap", gap, "<="),
        ("lung_dice", got.get("unet", {}).get("dice_mean"), ">="),
        ("anomaly_auroc", pc.get("finding_auroc"), ">="),
        ("gate_catch_rate", gate.get("catch_rate_unsuitable"), ">="),
        ("gate_false_alarm_rate", gate.get("false_alarm_rate_test_normals"), "<="),
    ]
    failed = 0
    for key, value, op in checks:
        if value is None:
            rprint(f"[yellow]{key}[/yellow]: no result yet (threshold {want[key]})")
            continue
        ok = value >= want[key] if op == ">=" else value <= want[key]
        failed += not ok
        rprint(f"[{'green' if ok else 'red'}]{key}[/]: {value:.3f} {op} {want[key]}")
    raise typer.Exit(1 if failed else 0)


if __name__ == "__main__":
    app()

"""Training and evaluation runs for the model cards. Everything is seeded and logged to MLflow; the numbers
land in results/ as JSON and the pictures in results/figures/, which the README step copies.

Classifier: frozen chest-pretrained DenseNet-121 features (cached once) plus a logistic head.
U-Net: MONAI U-Net on the Montgomery masks.
Anomaly: autoencoder and PatchCore on normal training films; gate threshold at 5% false alarms on
validation normals; measured on pneumonia and tuberculosis films and on a generated unsuitable set.
"""

from __future__ import annotations

import json
import time
from dataclasses import asdict
from pathlib import Path

import numpy as np
import pandas as pd
from PIL import Image

from . import anomaly, evaluate, models, segmentation
from .datasets import WORK

RESULTS = Path(__file__).resolve().parents[1] / "results"
FIG = RESULTS / "figures"
VERSION = time.strftime("%Y.%m.%d")


def _load(path: str) -> np.ndarray:
    with Image.open(path) as im:
        return np.asarray(im.convert("L"), dtype=np.float32) / 255.0


def _batches(paths: list[str], prep, batch: int = 32):
    for i in range(0, len(paths), batch):
        yield np.stack([prep(_load(p)) for p in paths[i : i + batch]]).astype(np.float32)


def cached_features(df: pd.DataFrame, backbone, name: str) -> np.ndarray:
    cache = WORK / f"features-{name}.npy"
    if cache.exists() and len(np.load(cache, mmap_mode="r")) == len(df):
        return np.load(cache)
    feats = models.extract_features(backbone, _batches(df["path"].tolist(), models.preprocess))
    np.save(cache, feats)
    return feats


def unsuitable_set(df_normals: pd.DataFrame, n: int = 60, seed: int = 20261211) -> list[tuple[str, np.ndarray]]:
    """Generated out-of-distribution films from held-out normals: rotated, inverted, cropped, over-exposed, plus
    a few public-domain non-medical photographs from scikit-image."""
    import cv2
    from skimage import data as skdata

    rng = np.random.default_rng(seed)
    rows = df_normals.sample(min(n, len(df_normals)), random_state=seed)
    out = []
    for i, p in enumerate(rows["path"]):
        img = _load(p)
        kind = ["rotated90", "inverted", "cropped", "overexposed", "blurred"][i % 5]
        if kind == "rotated90":
            img = np.rot90(img).copy()
        elif kind == "inverted":
            img = 1 - img
        elif kind == "cropped":
            h, w = img.shape
            img = img[: h // 3, : w // 3]
        elif kind == "overexposed":
            img = np.clip(img * 0.5 + 0.55, 0, 1)
        else:
            img = cv2.GaussianBlur(img, (0, 0), 12)
        out.append((kind, img.astype(np.float32)))
    for name in ("astronaut", "coffee", "chelsea", "camera", "coins", "moon"):
        arr = getattr(skdata, name)()
        if arr.ndim == 3:
            arr = arr[..., :3] @ np.array([0.299, 0.587, 0.114])
        out.append((f"photo:{name}", (arr / arr.max()).astype(np.float32)))
    rng.shuffle(out)
    return out


def _mlflow_log(run_name: str, params: dict, metrics: dict, artifacts: list[Path]):
    try:
        import mlflow

        mlflow.set_experiment("careloop-imaging")
        with mlflow.start_run(run_name=run_name):
            mlflow.log_params(params)
            mlflow.log_metrics({k: v for k, v in metrics.items() if isinstance(v, (int, float))})
            for a in artifacts:
                if a.exists():
                    mlflow.log_artifact(str(a))
    except Exception as e:  # noqa: BLE001  MLflow is a convenience; the JSON in results/ is the record
        print("mlflow skipped:", e)


def train_classifier(manifest: Path = WORK / "manifest.parquet") -> dict:
    import matplotlib

    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    from sklearn.metrics import roc_curve

    RESULTS.mkdir(exist_ok=True)
    FIG.mkdir(exist_ok=True)
    df = pd.read_parquet(manifest)
    backbone = models.load_backbone()
    sets = {s: df[df.source == s].reset_index(drop=True) for s in df.source.unique()}
    feats = {s: cached_features(d, backbone, s) for s, d in sets.items()}

    k = sets["kermany"]
    fk = feats["kermany"]
    tr, va, te = (k.split == "train").values, (k.split == "val").values, (k.split == "test").values
    head = models.fit_head(fk[tr], k.abnormal.values[tr])
    p_val = models.predict_from_features(head, fk[va])
    threshold = evaluate.choose_threshold(p_val, k.abnormal.values[va], 0.90)
    p_test = models.predict_from_features(head, fk[te])
    report = {
        "version": VERSION,
        "threshold": threshold,
        "train_n": int(tr.sum()),
        "val_n": int(va.sum()),
        "internal_test": asdict(
            evaluate.evaluate(p_test, k.abnormal.values[te], threshold, k.loc[te, ["age_band"]].reset_index(drop=True))
        ),
    }
    plt.figure(figsize=(5, 5))
    fpr, tpr, _ = roc_curve(k.abnormal.values[te], p_test)
    plt.plot(fpr, tpr, color="#F0795F", label=f"Kermany test AUROC {report['internal_test']['auroc']:.3f}")
    for s in ("montgomery", "shenzhen"):
        if s in sets:
            d, f = sets[s], feats[s]
            p = models.predict_from_features(head, f)
            report[f"external_{s}"] = asdict(evaluate.evaluate(p, d.abnormal.values, threshold, d[["sex", "age_band"]]))
            fpr, tpr, _ = roc_curve(d.abnormal.values, p)
            plt.plot(fpr, tpr, label=f"{s} (external) AUROC {report[f'external_{s}']['auroc']:.3f}")
    plt.plot([0, 1], [0, 1], "k:", lw=0.8)
    plt.xlabel("false positive rate")
    plt.ylabel("sensitivity")
    plt.title("Abnormal versus normal: DenseNet-121 features + logistic head")
    plt.legend(loc="lower right", fontsize=8)
    plt.tight_layout()
    plt.savefig(FIG / "classifier-roc.png", dpi=160)
    plt.close()
    # Reliability diagram on the internal test split
    bins = np.linspace(0, 1, 11)
    idx = np.digitize(p_test, bins) - 1
    xs, ys, ns = [], [], []
    for b in range(10):
        m = idx == b
        if m.any():
            xs.append(p_test[m].mean())
            ys.append(k.abnormal.values[te][m].mean())
            ns.append(m.sum())
    plt.figure(figsize=(5, 5))
    plt.plot([0, 1], [0, 1], "k:", lw=0.8)
    plt.scatter(xs, ys, s=np.array(ns) / max(ns) * 300 + 10, color="#0F1324", alpha=0.8)
    plt.plot(xs, ys, color="#F0795F")
    plt.xlabel("predicted probability")
    plt.ylabel("observed abnormal fraction")
    plt.title(f"Calibration, ECE {report['internal_test']['ece']:.3f}")
    plt.tight_layout()
    plt.savefig(FIG / "classifier-reliability.png", dpi=160)
    plt.close()
    # Export and a few Grad-CAM examples
    net = models.AbnormalityNet(backbone, head)
    info = models.export_onnx(net, models.MODELS / "abnormality-densenet121.onnx", threshold=threshold, version=VERSION)
    report["model"] = asdict(info)
    ex = k[te].sample(4, random_state=1)
    fig, axes = plt.subplots(1, 4, figsize=(12, 3.4))
    for ax, (_, r) in zip(axes, ex.iterrows()):
        x = models.preprocess(_load(r.path))
        cam = models.grad_cam(net, x)
        base = (x[0] + 1024) / 2048
        ax.imshow(base, cmap="gray")
        ax.imshow(cam, cmap="inferno", alpha=0.45)
        p = float(net(__import__("torch").from_numpy(x[None])).item())
        ax.set_title(f"{r.label}, p={p:.2f}", fontsize=9)
        ax.axis("off")
    fig.suptitle("Grad-CAM: where the head looked (Kermany test films, research use)", fontsize=10)
    plt.tight_layout()
    plt.savefig(FIG / "classifier-gradcam.png", dpi=160)
    plt.close()
    (RESULTS / "classifier.json").write_text(json.dumps(report, indent=2, default=float))
    _mlflow_log(
        "classifier",
        {"backbone": models.BACKBONE_WEIGHTS, "head": "logistic", "threshold": threshold},
        {
            "auroc_internal": report["internal_test"]["auroc"],
            "ece": report["internal_test"]["ece"],
            **{
                f"auroc_{s}": report[f"external_{s}"]["auroc"]
                for s in ("montgomery", "shenzhen")
                if f"external_{s}" in report
            },
        },
        [RESULTS / "classifier.json", FIG / "classifier-roc.png", FIG / "classifier-reliability.png"],
    )
    return report


def train_unet(manifest: Path = WORK / "manifest.parquet", epochs: int = 40) -> dict:
    import matplotlib

    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    df = pd.read_parquet(manifest)
    m = df[(df.source == "montgomery") & df.get("mask_left").notna()].reset_index(drop=True)
    imgs = np.stack([segmentation.prepare(_load(p)) for p in m.path])
    masks = np.stack(
        [segmentation.prepare_mask((_load(a) > 0.5) | (_load(b) > 0.5)) for a, b in zip(m.mask_left, m.mask_right)]
    )
    tr = (m.split != "test").values
    te = ~tr
    losses = []
    net = segmentation.train(imgs[tr], masks[tr], epochs=epochs, log=lambda e, loss: losses.append(loss))
    dices = [segmentation.dice(segmentation.predict(net, imgs[i]), masks[i][0]) for i in np.where(te)[0]]
    report = {
        "version": VERSION,
        "train_n": int(tr.sum()),
        "test_n": int(te.sum()),
        "dice_mean": float(np.mean(dices)),
        "dice_min": float(np.min(dices)),
        "dice_p05": float(np.percentile(dices, 5)),
        "epochs": epochs,
        "final_loss": losses[-1],
    }
    report["model"] = segmentation.export_onnx(net, models.MODELS / "lung-unet.onnx", version=VERSION)
    fig, axes = plt.subplots(1, 4, figsize=(12, 3.4))
    for ax, i in zip(axes, np.where(te)[0][:4]):
        ax.imshow(imgs[i][0], cmap="gray")
        ax.contour(masks[i][0], colors="#AEB3C7", linewidths=0.8)
        ax.contour(segmentation.predict(net, imgs[i]), colors="#F0795F", linewidths=0.8)
        ax.set_title(f"Dice {segmentation.dice(segmentation.predict(net, imgs[i]), masks[i][0]):.3f}", fontsize=9)
        ax.axis("off")
    fig.suptitle("Lung U-Net on Montgomery test films: grey is the manual mask, coral is the prediction", fontsize=10)
    plt.tight_layout()
    FIG.mkdir(parents=True, exist_ok=True)
    plt.savefig(FIG / "unet-montgomery.png", dpi=160)
    plt.close()
    (RESULTS / "unet.json").write_text(json.dumps(report, indent=2, default=float))
    _mlflow_log(
        "lung-unet",
        {"epochs": epochs, "size": segmentation.SEG_SIZE},
        {"dice_mean": report["dice_mean"]},
        [RESULTS / "unet.json"],
    )
    return report


def train_anomaly(manifest: Path = WORK / "manifest.parquet", ae_epochs: int = 15) -> dict:
    import matplotlib

    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    import torch

    df = pd.read_parquet(manifest)
    k = df[df.source == "kermany"].reset_index(drop=True)
    normals_tr = k[(k.split == "train") & (k.abnormal == 0)]
    normals_va = k[(k.split == "val") & (k.abnormal == 0)]
    normals_te = k[(k.split == "test") & (k.abnormal == 0)]
    abnormal_te = k[(k.split == "test") & (k.abnormal == 1)]
    unsuitable = unsuitable_set(normals_te)
    backbone = models.load_backbone()

    def xrv(paths):
        return [b for b in _batches(list(paths), models.preprocess, 32)]

    def unit(paths, size=128):
        import cv2

        return np.stack([cv2.resize(_load(p), (size, size), interpolation=cv2.INTER_AREA)[None] for p in paths]).astype(
            np.float32
        )

    # PatchCore on a capped number of normals keeps the bank small enough for CPU scoring
    pc_train = normals_tr.sample(min(400, len(normals_tr)), random_state=1)
    pc = anomaly.PatchCore(backbone, coreset_ratio=0.1).fit(xrv(pc_train.path))
    s_val = np.concatenate([pc.score(b)[0] for b in xrv(normals_va.path)])
    gate = anomaly.gate_threshold(s_val, 0.05)
    s_norm = np.concatenate([pc.score(b)[0] for b in xrv(normals_te.path)])
    s_abn = np.concatenate(
        [pc.score(b)[0] for b in xrv(abnormal_te.sample(min(300, len(abnormal_te)), random_state=1).path)]
    )
    s_uns = np.concatenate(
        [
            pc.score(np.stack([models.preprocess(img) for _, img in unsuitable[i : i + 16]]))[0]
            for i in range(0, len(unsuitable), 16)
        ]
    )

    ae = anomaly.train_autoencoder(
        unit(normals_tr.sample(min(1000, len(normals_tr)), random_state=1).path), epochs=ae_epochs
    )
    a_val = anomaly.reconstruction_error(ae, unit(normals_va.path))
    a_gate = anomaly.gate_threshold(a_val, 0.05)
    a_norm = anomaly.reconstruction_error(ae, unit(normals_te.path))
    a_abn = anomaly.reconstruction_error(ae, unit(abnormal_te.sample(min(300, len(abnormal_te)), random_state=1).path))
    import cv2

    a_uns = anomaly.reconstruction_error(
        ae,
        np.stack([cv2.resize(img, (128, 128), interpolation=cv2.INTER_AREA)[None] for _, img in unsuitable]).astype(
            np.float32
        ),
    )

    def summarise(norm, abn, uns, thr):
        y = np.r_[np.zeros(len(norm)), np.ones(len(abn))]
        auroc, lo, hi = evaluate.bootstrap_auroc(np.r_[norm, abn], y.astype(int), 500)
        y2 = np.r_[np.zeros(len(norm)), np.ones(len(uns))]
        gate_auroc = evaluate.bootstrap_auroc(np.r_[norm, uns], y2.astype(int), 500)[0]
        return {
            "finding_auroc": auroc,
            "finding_auroc_ci": [lo, hi],
            "threshold": float(thr),
            "false_alarm_rate_test_normals": float((norm > thr).mean()),
            "gate_catch_rate_unsuitable": float((uns > thr).mean()),
            "gate_auroc_unsuitable": gate_auroc,
            "abnormal_flag_rate": float((abn > thr).mean()),
            "n_normal": len(norm),
            "n_abnormal": len(abn),
            "n_unsuitable": len(uns),
        }

    report = {
        "version": VERSION,
        "patchcore": summarise(s_norm, s_abn, s_uns, gate),
        "autoencoder": summarise(a_norm, a_abn, a_uns, a_gate),
        "unsuitable_by_kind": {},
    }
    kinds = [kname.split(":")[0] for kname, _ in unsuitable]
    for kind in sorted(set(kinds)):
        sel = np.array([kk == kind for kk in kinds])
        report["unsuitable_by_kind"][kind] = {
            "n": int(sel.sum()),
            "patchcore_catch": float((s_uns[sel] > gate).mean()),
            "autoencoder_catch": float((a_uns[sel] > a_gate).mean()),
        }
    np.savez(
        models.MODELS / "patchcore-bank.npz",
        bank=pc.bank,
        grid=np.array(pc.grid),
        threshold=gate,
        layers=np.array(pc.layers),
    )
    torch.save(ae.state_dict(), models.MODELS / "autoencoder.pt")
    (models.MODELS / "autoencoder.json").write_text(json.dumps({"threshold": float(a_gate), "size": 128}))
    # Figures: score distributions and PatchCore maps
    fig, axes = plt.subplots(1, 2, figsize=(11, 3.8))
    for ax, (name, trip, thr) in zip(
        axes, [("PatchCore", (s_norm, s_abn, s_uns), gate), ("Autoencoder", (a_norm, a_abn, a_uns), a_gate)]
    ):
        for arr, label, color in zip(
            trip, ("normal (test)", "pneumonia (test)", "unsuitable (generated)"), ("#AEB3C7", "#F0795F", "#0F1324")
        ):
            ax.hist(arr, bins=40, alpha=0.6, label=label, color=color, density=True)
        ax.axvline(thr, color="k", ls=":", label="gate threshold")
        ax.set_title(name, fontsize=10)
        ax.legend(fontsize=7)
    fig.suptitle(
        "Anomaly scores: trained on normal films only; the gate is set at 5% false alarms on validation normals",
        fontsize=10,
    )
    plt.tight_layout()
    plt.savefig(FIG / "anomaly-scores.png", dpi=160)
    plt.close()
    ex = [
        ("normal", _load(normals_te.path.iloc[0])),
        ("pneumonia", _load(abnormal_te.path.iloc[0])),
        unsuitable[0],
        unsuitable[1],
    ]
    fig, axes = plt.subplots(1, 4, figsize=(12, 3.4))
    for ax, (name, img) in zip(axes, ex):
        x = models.preprocess(img)[None]
        s, m = pc.score(x)
        ax.imshow((x[0, 0] + 1024) / 2048, cmap="gray")
        ax.imshow(cv2.resize(m[0], (224, 224), interpolation=cv2.INTER_CUBIC), cmap="inferno", alpha=0.45)
        ax.set_title(f"{name}: score {s[0]:.2f} ({'to a person' if s[0] > gate else 'passes gate'})", fontsize=8)
        ax.axis("off")
    fig.suptitle("PatchCore patch maps: distance of each patch from the nearest normal patch", fontsize=10)
    plt.tight_layout()
    plt.savefig(FIG / "anomaly-maps.png", dpi=160)
    plt.close()
    (RESULTS / "anomaly.json").write_text(json.dumps(report, indent=2, default=float))
    _mlflow_log(
        "anomaly",
        {"coreset_ratio": 0.1, "ae_epochs": ae_epochs},
        {"patchcore_auroc": report["patchcore"]["finding_auroc"], "ae_auroc": report["autoencoder"]["finding_auroc"]},
        [RESULTS / "anomaly.json"],
    )
    return report

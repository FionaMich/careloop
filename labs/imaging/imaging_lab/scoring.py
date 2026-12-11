"""Torch-free scoring used by the imaging service: ONNX Runtime for the networks, NumPy for PatchCore.

The lab trains with PyTorch; the service only needs this module plus `dicom`, `quality` and
`classical`. Every artefact is loaded from a directory holding:
  abnormality-densenet121.onnx (+ .json)   p_abnormal from a 1x1x224x224 input
  patch-features.onnx                       denseblock2 and denseblock3 maps from the same input
  lung-unet.onnx (+ .json)                  logit mask from a 1x1x256x256 input
  patchcore-bank.npz                        bank (K, C), grid (2,), threshold
"""

from __future__ import annotations

import json
from dataclasses import dataclass
from pathlib import Path

import cv2
import numpy as np


def _avg_pool3(x: np.ndarray) -> np.ndarray:
    """3x3 average pool, stride 1, same padding, on (C, H, W)."""
    _, h, w = x.shape
    pad = np.pad(x, ((0, 0), (1, 1), (1, 1)))  # zeros, as torch avg_pool2d with padding=1 counts them
    out = np.zeros_like(x)
    for dy in range(3):
        for dx in range(3):
            out += pad[:, dy : dy + h, dx : dx + w]
    return out / 9.0


def _resize_maps(x: np.ndarray, hw: tuple[int, int]) -> np.ndarray:
    if x.shape[1:] == hw:
        return x
    return np.stack([cv2.resize(m, (hw[1], hw[0]), interpolation=cv2.INTER_LINEAR) for m in x])


def patch_vectors(maps: list[np.ndarray]) -> np.ndarray:
    """Feature maps (each (C_i, H_i, W_i)) -> (H*W, sum C_i) at the first map's grid; mirrors `anomaly.PatchCore`."""
    hw = maps[0].shape[1:]
    pooled = [_resize_maps(_avg_pool3(m), hw) for m in maps]
    cat = np.concatenate(pooled, axis=0)
    return cat.reshape(cat.shape[0], -1).T.astype(np.float32)


def nearest_distances(vectors: np.ndarray, bank: np.ndarray, chunk: int = 512) -> np.ndarray:
    """Euclidean distance from each vector to its nearest bank entry, computed in chunks to bound memory."""
    bank_sq = (bank**2).sum(1)
    out = np.empty(len(vectors), dtype=np.float32)
    for i in range(0, len(vectors), chunk):
        v = vectors[i : i + chunk]
        d2 = (v**2).sum(1)[:, None] + bank_sq[None, :] - 2.0 * v @ bank.T
        out[i : i + chunk] = np.sqrt(np.maximum(d2.min(1), 0.0))
    return out


@dataclass(frozen=True)
class Scores:
    p_abnormal: float | None
    anomaly_score: float
    gated: bool
    patch_map: np.ndarray  # (H, W) distances
    heat_map: np.ndarray | None  # (224, 224) Grad-CAM-like saliency, None when gated
    lung_mask: np.ndarray | None  # (256, 256) bool, None when gated


class Scorer:
    def __init__(self, models_dir: Path | str):
        import onnxruntime as ort

        d = Path(models_dir)
        opts = ort.SessionOptions()
        opts.intra_op_num_threads = 2
        self.cls = ort.InferenceSession(
            str(d / "abnormality-densenet121.onnx"), opts, providers=["CPUExecutionProvider"]
        )
        self.feat = ort.InferenceSession(str(d / "patch-features.onnx"), opts, providers=["CPUExecutionProvider"])
        self.unet = ort.InferenceSession(str(d / "lung-unet.onnx"), opts, providers=["CPUExecutionProvider"])
        bank = np.load(d / "patchcore-bank.npz")
        self.bank = bank["bank"].astype(np.float32)
        self.grid = tuple(int(v) for v in bank["grid"])
        self.gate_threshold = float(bank["threshold"])
        self.classifier_info = json.loads((d / "abnormality-densenet121.json").read_text())
        self.unet_info = json.loads((d / "lung-unet.json").read_text())
        self.threshold = float(self.classifier_info["threshold"])

    def model_versions(self) -> dict:
        return {
            "classifier": self.classifier_info,
            "lung_unet": self.unet_info,
            "patchcore": {
                "name": "patchcore-densenet121",
                "bank_size": len(self.bank),
                "gate_threshold": self.gate_threshold,
            },
        }

    def score(self, pixels: np.ndarray) -> Scores:
        """`pixels` float32 0..1 (rows, cols). Rules have already passed; this is gate, classifier, segmentation."""
        from .inputs import prepare, preprocess

        x = preprocess(pixels)[None]
        maps = self.feat.run(None, {"image": x})
        vectors = patch_vectors([m[0] for m in maps])
        dist = nearest_distances(vectors, self.bank)
        patch_map = dist.reshape(self.grid)
        anomaly_score = float(dist.max())
        if anomaly_score > self.gate_threshold:
            return Scores(None, anomaly_score, True, patch_map, None, None)
        p = float(self.cls.run(None, {"image": x})[0][0])
        logit = self.unet.run(None, {"image": prepare(pixels)[None]})[0][0, 0]
        mask = logit > 0
        heat = cv2.resize(patch_map, (224, 224), interpolation=cv2.INTER_CUBIC)
        heat = (heat - heat.min()) / (heat.max() - heat.min()) if heat.max() > heat.min() else np.zeros_like(heat)
        return Scores(p, anomaly_score, False, patch_map, heat, mask)

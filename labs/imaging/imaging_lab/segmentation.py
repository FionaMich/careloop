"""Lung segmentation: a small MONAI U-Net fine-tuned on the Montgomery manual masks.

It replaces the Otsu mask from `classical.py` where precision matters (lung area, cardiothoracic
ratio) and gives the clinician an outline they can check. Trained at 256 pixels on CPU in minutes
because the set is small (138 films) and the task is easy for a U-Net; the model card reports Dice
on the held-out split and on Shenzhen films scored by eye in the notebook.
"""

from __future__ import annotations

import hashlib
import json
from pathlib import Path

import cv2
import numpy as np
import torch
from monai.losses import DiceCELoss
from monai.networks.nets import UNet

from .inputs import SEG_SIZE, prepare  # noqa: F401  re-exported


def build_unet() -> UNet:
    return UNet(
        spatial_dims=2, in_channels=1, out_channels=1, channels=(16, 32, 64, 128), strides=(2, 2, 2), num_res_units=1
    )




def prepare_mask(mask: np.ndarray, size: int = SEG_SIZE) -> np.ndarray:
    m = cv2.resize(mask.astype(np.uint8), (size, size), interpolation=cv2.INTER_NEAREST)
    return (m > 0).astype(np.float32)[None]


def dice(pred: np.ndarray, truth: np.ndarray) -> float:
    p, t = pred.astype(bool), truth.astype(bool)
    return float(2 * (p & t).sum() / max(1, p.sum() + t.sum()))


def train(
    images: np.ndarray,
    masks: np.ndarray,
    *,
    epochs: int = 30,
    lr: float = 1e-3,
    batch: int = 8,
    seed: int = 20261211,
    log=None,
) -> UNet:
    """`images` (N,1,S,S) standardised, `masks` (N,1,S,S) in {0,1}. Flips are the only augmentation."""
    torch.manual_seed(seed)
    rng = np.random.default_rng(seed)
    net = build_unet()
    opt = torch.optim.Adam(net.parameters(), lr=lr)
    loss_fn = DiceCELoss(sigmoid=True)
    x_all, y_all = torch.from_numpy(images), torch.from_numpy(masks)
    for epoch in range(epochs):
        net.train()
        order = rng.permutation(len(x_all))
        total = 0.0
        for i in range(0, len(order), batch):
            idx = order[i : i + batch]
            x, y = x_all[idx], y_all[idx]
            if rng.random() < 0.5:
                x, y = x.flip(-1), y.flip(-1)
            opt.zero_grad()
            loss = loss_fn(net(x), y)
            loss.backward()
            opt.step()
            total += loss.item() * len(idx)
        if log:
            log(epoch, total / len(x_all))
    return net.eval()


@torch.no_grad()
def predict(net: UNet, image: np.ndarray, out_shape: tuple[int, int] | None = None) -> np.ndarray:
    """Boolean lung mask at `out_shape` (defaults to the network size)."""
    net.eval()
    prob = torch.sigmoid(net(torch.from_numpy(image[None]))).numpy()[0, 0]
    mask = prob > 0.5
    if out_shape and out_shape != mask.shape:
        mask = cv2.resize(mask.astype(np.uint8), (out_shape[1], out_shape[0]), interpolation=cv2.INTER_NEAREST) > 0
    return mask


def export_onnx(net: UNet, path: Path, *, version: str) -> dict:
    net.eval()
    path.parent.mkdir(parents=True, exist_ok=True)
    torch.onnx.export(
        net,
        (torch.zeros(1, 1, SEG_SIZE, SEG_SIZE),),
        str(path),
        input_names=["image"],
        output_names=["logit"],
        dynamic_axes={"image": {0: "n"}, "logit": {0: "n"}},
        opset_version=17,
        dynamo=False,
    )
    info = {
        "name": "lung-unet",
        "version": version,
        "weights_sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
        "input_size": SEG_SIZE,
    }
    path.with_suffix(".json").write_text(json.dumps(info, sort_keys=True))
    return info


def smooth_logit_to_mask(logit: np.ndarray) -> np.ndarray:
    return (1 / (1 + np.exp(-logit))) > 0.5

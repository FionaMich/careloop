"""Classifier: a chest X-ray pretrained DenseNet-121 (TorchXRayVision) with a light fine-tune.

Design (ADR 0008): the backbone was trained on hundreds of thousands of chest films, so we keep it and
fit only a small head for "abnormal versus normal" on our sets. On a laptop without a GPU this is
done in two passes: extract the 1024-dimensional pooled features once, then fit the head in seconds.
The same module exports an ONNX graph (backbone plus head) that the imaging service runs on CPU.
"""

from __future__ import annotations

import hashlib
import json
from dataclasses import asdict, dataclass
from pathlib import Path

import cv2
import numpy as np
import torch
import torch.nn.functional as F
from torch import nn

from .inputs import INPUT_SIZE, preprocess  # noqa: F401  re-exported: training code imports them from here

MODELS = Path(__file__).resolve().parents[1] / "models"
BACKBONE_WEIGHTS = "densenet121-res224-all"
FEATURE_DIM = 1024




class AbnormalityNet(nn.Module):
    """Frozen (or lightly tuned) DenseNet-121 features, global pooling, one linear logit."""

    def __init__(self, backbone: nn.Module, head: nn.Linear | None = None):
        super().__init__()
        self.features = backbone
        self.head = head or nn.Linear(FEATURE_DIM, 1)

    def pooled(self, x: torch.Tensor) -> torch.Tensor:
        f = F.relu(self.features(x), inplace=False)
        return F.adaptive_avg_pool2d(f, 1).flatten(1)

    def forward(self, x: torch.Tensor) -> torch.Tensor:
        return torch.sigmoid(self.head(self.pooled(x))).squeeze(1)


def load_backbone() -> nn.Module:
    import torchxrayvision as xrv

    return xrv.models.DenseNet(weights=BACKBONE_WEIGHTS).features


@torch.no_grad()
def extract_features(backbone: nn.Module, batches) -> np.ndarray:
    """`batches` yields float32 arrays of shape (n, 1, 224, 224). Returns (N, 1024)."""
    backbone.eval()
    net = AbnormalityNet(backbone)
    out = [net.pooled(torch.from_numpy(b)).numpy() for b in batches]
    return np.concatenate(out) if out else np.zeros((0, FEATURE_DIM), np.float32)


def fit_head(
    features: np.ndarray,
    labels: np.ndarray,
    *,
    epochs: int = 300,
    lr: float = 0.05,
    weight_decay: float = 1e-3,
    seed: int = 20261211,
) -> nn.Linear:
    """Logistic regression on frozen features with class-balanced loss, so the minority class is not ignored."""
    torch.manual_seed(seed)
    x = torch.from_numpy(features.astype(np.float32))
    y = torch.from_numpy(labels.astype(np.float32))
    head = nn.Linear(FEATURE_DIM, 1)
    pos = float(y.mean().clamp(1e-3, 1 - 1e-3))
    pos_weight = torch.tensor([(1 - pos) / pos])
    opt = torch.optim.Adam(head.parameters(), lr=lr, weight_decay=weight_decay)
    for _ in range(epochs):
        opt.zero_grad()
        loss = F.binary_cross_entropy_with_logits(head(x).squeeze(1), y, pos_weight=pos_weight)
        loss.backward()
        opt.step()
    return head.eval()


def predict_from_features(head: nn.Linear, features: np.ndarray) -> np.ndarray:
    with torch.no_grad():
        return torch.sigmoid(head(torch.from_numpy(features.astype(np.float32))).squeeze(1)).numpy()


@dataclass(frozen=True)
class ModelInfo:
    """Travels with every result so a clinician can see which model produced it (EC-IMG-006)."""

    name: str
    version: str
    weights_sha256: str
    threshold: float
    input_size: int = INPUT_SIZE
    backbone: str = BACKBONE_WEIGHTS

    def to_json(self) -> str:
        return json.dumps(asdict(self), sort_keys=True)


def export_onnx(net: AbnormalityNet, path: Path, *, threshold: float, version: str) -> ModelInfo:
    """Write the full graph (features, pooling, head, sigmoid) and a sidecar info file."""
    net.eval()
    path.parent.mkdir(parents=True, exist_ok=True)
    dummy = torch.zeros(1, 1, INPUT_SIZE, INPUT_SIZE)
    torch.onnx.export(
        net,
        (dummy,),
        str(path),
        input_names=["image"],
        output_names=["p_abnormal"],
        dynamic_axes={"image": {0: "n"}, "p_abnormal": {0: "n"}},
        opset_version=17,
        dynamo=False,
    )
    digest = hashlib.sha256(path.read_bytes()).hexdigest()
    info = ModelInfo(name="abnormality-densenet121", version=version, weights_sha256=digest, threshold=threshold)
    path.with_suffix(".json").write_text(info.to_json())
    return info


def grad_cam(net: AbnormalityNet, x: np.ndarray) -> np.ndarray:
    """Grad-CAM on the last dense block: where the head looked. Returns a 0..1 heat map at input size."""
    net.eval()
    t = torch.from_numpy(x[None] if x.ndim == 3 else x).requires_grad_(True)
    acts: list[torch.Tensor] = []
    grads: list[torch.Tensor] = []
    h1 = net.features.register_forward_hook(lambda m, i, o: acts.append(o))
    h2 = net.features.register_full_backward_hook(lambda m, gi, go: grads.append(go[0]))
    try:
        p = net(t)
        p.sum().backward()
    finally:
        h1.remove()
        h2.remove()
    a, g = acts[0][0], grads[0][0]
    cam = F.relu((g.mean(dim=(1, 2), keepdim=True) * a).sum(0)).detach().numpy()
    cam = cv2.resize(cam, (x.shape[-1], x.shape[-2]), interpolation=cv2.INTER_CUBIC)
    return (cam - cam.min()) / (cam.max() - cam.min()) if cam.max() > cam.min() else np.zeros_like(cam)


class PatchFeatures(nn.Module):
    """The two dense-block maps PatchCore scores on, as one graph for ONNX (see `scoring.py`)."""

    def __init__(self, backbone: nn.Module, layers: tuple[str, ...] = ("denseblock2", "denseblock3")):
        super().__init__()
        self.backbone = backbone
        self.layers = layers

    def forward(self, x: torch.Tensor) -> tuple[torch.Tensor, ...]:
        outs = []
        for name, module in self.backbone.named_children():
            x = module(x)
            if name in self.layers:
                outs.append(x)
            if name == self.layers[-1]:
                break
        return tuple(outs)


def export_patch_features_onnx(
    backbone: nn.Module, path: Path, layers: tuple[str, ...] = ("denseblock2", "denseblock3")
) -> Path:
    net = PatchFeatures(backbone, layers).eval()
    path.parent.mkdir(parents=True, exist_ok=True)
    torch.onnx.export(
        net,
        (torch.zeros(1, 1, INPUT_SIZE, INPUT_SIZE),),
        str(path),
        input_names=["image"],
        output_names=list(layers),
        dynamic_axes={"image": {0: "n"}, **{n: {0: "n"} for n in layers}},
        opset_version=17,
        dynamo=False,
    )
    return path

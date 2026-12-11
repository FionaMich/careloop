"""Anomaly detection as a finding detector and a safety gate (section 15, ADR 0009).

Two detectors, both trained on normal films only, so anything unusual scores high: a disease the
classifier was never taught, a hand instead of a chest, a photograph of a screen.

1. `Autoencoder`: a small convolutional autoencoder; the score is the reconstruction error. The
   baseline from the anomaly detection reading.
2. `PatchCore`: the memory-bank method. Mid-level patch features from the chest-pretrained
   DenseNet-121 are collected from normal films, reduced to a coreset by greedy farthest-point
   selection, and a new film is scored by the distance of its most unusual patch to its nearest
   neighbour in the bank. Implemented directly (about sixty lines) on the backbone we already ship,
   rather than through anomalib, so the service needs no Lightning or timm at run time.

The gate threshold is chosen on validation normals (a fixed false alarm rate), never on test.
"""

from __future__ import annotations

import numpy as np
import torch
import torch.nn.functional as F
from torch import nn


class Autoencoder(nn.Module):
    def __init__(self, width: int = 16):
        super().__init__()
        w = width
        self.enc = nn.Sequential(
            nn.Conv2d(1, w, 4, 2, 1),
            nn.ReLU(),
            nn.Conv2d(w, 2 * w, 4, 2, 1),
            nn.ReLU(),
            nn.Conv2d(2 * w, 4 * w, 4, 2, 1),
            nn.ReLU(),
            nn.Conv2d(4 * w, 8 * w, 4, 2, 1),
            nn.ReLU(),
        )
        self.dec = nn.Sequential(
            nn.ConvTranspose2d(8 * w, 4 * w, 4, 2, 1),
            nn.ReLU(),
            nn.ConvTranspose2d(4 * w, 2 * w, 4, 2, 1),
            nn.ReLU(),
            nn.ConvTranspose2d(2 * w, w, 4, 2, 1),
            nn.ReLU(),
            nn.ConvTranspose2d(w, 1, 4, 2, 1),
            nn.Sigmoid(),
        )

    def forward(self, x: torch.Tensor) -> torch.Tensor:
        return self.dec(self.enc(x))


def train_autoencoder(
    normals: np.ndarray, *, epochs: int = 20, lr: float = 1e-3, batch: int = 32, seed: int = 20261211, log=None
) -> Autoencoder:
    """`normals`: (N, 1, S, S) in 0..1, normal films only."""
    torch.manual_seed(seed)
    rng = np.random.default_rng(seed)
    net = Autoencoder()
    opt = torch.optim.Adam(net.parameters(), lr=lr)
    x_all = torch.from_numpy(normals.astype(np.float32))
    for epoch in range(epochs):
        net.train()
        total = 0.0
        order = rng.permutation(len(x_all))
        for i in range(0, len(x_all), batch):
            x = x_all[order[i : i + batch]]
            opt.zero_grad()
            loss = F.mse_loss(net(x), x)
            loss.backward()
            opt.step()
            total += loss.item() * len(x)
        if log:
            log(epoch, total / len(x_all))
    return net.eval()


@torch.no_grad()
def reconstruction_error(net: Autoencoder, images: np.ndarray) -> np.ndarray:
    net.eval()
    x = torch.from_numpy(images.astype(np.float32))
    return ((net(x) - x) ** 2).mean(dim=(1, 2, 3)).numpy()


class PatchCore:
    """Memory bank of normal patch features with greedy coreset selection and nearest-neighbour scoring."""

    def __init__(
        self,
        backbone: nn.Module,
        layers: tuple[str, ...] = ("denseblock2", "denseblock3"),
        coreset_ratio: float = 0.1,
        seed: int = 20261211,
    ):
        self.backbone = backbone.eval()
        self.layers = layers
        self.coreset_ratio = coreset_ratio
        self.seed = seed
        self.bank: np.ndarray | None = None
        self.grid: tuple[int, int] | None = None

    @torch.no_grad()
    def patch_features(self, x: np.ndarray) -> np.ndarray:
        """(n, 1, 224, 224) -> (n, H*W, C): features from the chosen dense blocks, pooled to one grid."""
        feats: dict[str, torch.Tensor] = {}
        hooks = [
            getattr(self.backbone, name).register_forward_hook(lambda m, i, o, name=name: feats.__setitem__(name, o))
            for name in self.layers
        ]
        try:
            self.backbone(torch.from_numpy(x.astype(np.float32)))
        finally:
            for h in hooks:
                h.remove()
        target = feats[self.layers[0]].shape[-2:]
        maps = [F.avg_pool2d(feats[n], 3, 1, 1) for n in self.layers]  # local neighbourhood aggregation
        maps = [
            F.interpolate(m, size=target, mode="bilinear", align_corners=False) if m.shape[-2:] != target else m
            for m in maps
        ]
        cat = torch.cat(maps, dim=1)  # (n, C, H, W)
        self.grid = (int(target[0]), int(target[1]))
        return cat.permute(0, 2, 3, 1).reshape(cat.shape[0], -1, cat.shape[1]).numpy()

    def fit(self, batches) -> PatchCore:
        feats = [self.patch_features(b) for b in batches]
        self.bank = self._coreset(np.concatenate([f.reshape(-1, f.shape[-1]) for f in feats]))
        return self

    def _coreset(self, patches: np.ndarray) -> np.ndarray:
        """Greedy farthest-point selection in a random projection (the PatchCore paper's approximation)."""
        n = len(patches)
        k = max(1, int(n * self.coreset_ratio))
        if k >= n:
            return patches.astype(np.float32)
        rng = np.random.default_rng(self.seed)
        proj = rng.normal(size=(patches.shape[1], min(128, patches.shape[1]))).astype(np.float32)
        z = patches.astype(np.float32) @ proj
        chosen = [int(rng.integers(n))]
        dist = np.linalg.norm(z - z[chosen[0]], axis=1)
        for _ in range(k - 1):
            nxt = int(dist.argmax())
            chosen.append(nxt)
            dist = np.minimum(dist, np.linalg.norm(z - z[nxt], axis=1))
        return patches[chosen].astype(np.float32)

    def score(self, x: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
        """Image scores (n,) and patch maps (n, H, W): distance from each patch to its nearest normal patch."""
        assert self.bank is not None, "fit first"
        feats = self.patch_features(x)
        bank = torch.from_numpy(self.bank)
        maps = []
        for f in feats:
            d = torch.cdist(torch.from_numpy(f), bank).min(dim=1).values
            maps.append(d.reshape(self.grid).numpy())
        maps = np.stack(maps)
        return maps.reshape(len(maps), -1).max(axis=1), maps


def gate_threshold(normal_scores: np.ndarray, false_alarm_rate: float = 0.05) -> float:
    """Score above which a film is sent to a person; set on validation normals at the agreed false alarm rate."""
    return float(np.quantile(normal_scores, 1 - false_alarm_rate))

"""Abnormal-beat autoencoder: trained on normal beats only, so a high reconstruction error means
"this beat does not look like the normal beats it learned". Training needs the `train` extra (PyTorch).
"""

from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path

import numpy as np

from .beats import FEATURES


def build(latent: int = 8):
    from torch import nn

    return nn.Sequential(
        nn.Linear(FEATURES, 128), nn.ReLU(),
        nn.Linear(128, 64), nn.ReLU(),
        nn.Linear(64, latent), nn.ReLU(),
        nn.Linear(latent, 64), nn.ReLU(),
        nn.Linear(64, 128), nn.ReLU(),
        nn.Linear(128, FEATURES),
    )  # fmt: skip


@dataclass
class History:
    train: list[float]
    val: list[float]
    best_epoch: int


def train(normal: np.ndarray, *, epochs: int = 60, patience: int = 5, seed: int = 7, latent: int = 8):
    """Fit on normal beats with a 10% hold-out for early stopping. Returns (model, History)."""
    import torch

    torch.manual_seed(seed)
    rng = np.random.default_rng(seed)
    order = rng.permutation(len(normal))
    cut = max(1, len(normal) // 10)
    val, fit = torch.from_numpy(normal[order[:cut]]), torch.from_numpy(normal[order[cut:]])
    model = build(latent)
    opt = torch.optim.Adam(model.parameters(), lr=1e-3, weight_decay=1e-5)
    loss_fn = torch.nn.MSELoss()
    hist, best, best_state, wait = History([], [], 0), float("inf"), None, 0
    for epoch in range(epochs):
        model.train()
        perm = torch.randperm(len(fit))
        total = 0.0
        for i in range(0, len(fit), 256):
            batch = fit[perm[i : i + 256]]
            opt.zero_grad()
            loss = loss_fn(model(batch), batch)
            loss.backward()
            opt.step()
            total += loss.item() * len(batch)
        model.eval()
        with torch.no_grad():
            v = loss_fn(model(val), val).item()
        hist.train.append(total / len(fit))
        hist.val.append(v)
        if v < best - 1e-5:
            best, best_state, wait, hist.best_epoch = v, {k: t.clone() for k, t in model.state_dict().items()}, 0, epoch
        else:
            wait += 1
            if wait >= patience:
                break
    model.load_state_dict(best_state)
    model.eval()
    return model, hist


def score(model, beats: np.ndarray) -> np.ndarray:
    """Mean squared reconstruction error per beat."""
    import torch

    with torch.no_grad():
        x = torch.from_numpy(beats)
        return ((model(x) - x) ** 2).mean(dim=1).numpy()


def export_onnx(model, path: Path) -> None:
    import torch

    path.parent.mkdir(parents=True, exist_ok=True)
    torch.onnx.export(
        model, torch.zeros(1, FEATURES), str(path), input_names=["beats"], output_names=["reconstruction"],
        dynamic_axes={"beats": {0: "n"}, "reconstruction": {0: "n"}}, dynamo=False,  # the TorchScript exporter is enough for a plain MLP and needs no onnxscript at run time
    )  # fmt: skip

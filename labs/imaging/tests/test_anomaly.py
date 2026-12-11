import numpy as np
import torch
from torch import nn

from imaging_lab.anomaly import PatchCore, gate_threshold, reconstruction_error, train_autoencoder
from tests.conftest import synthetic_chest


class TinyDenseLike(nn.Module):
    """Two named blocks so PatchCore's hooks have something to grab."""

    def __init__(self):
        super().__init__()
        torch.manual_seed(0)
        self.denseblock2 = nn.Sequential(nn.Conv2d(1, 8, 7, 8, 3), nn.ReLU())
        self.denseblock3 = nn.Sequential(nn.Conv2d(8, 16, 3, 2, 1), nn.ReLU())

    def forward(self, x):
        return self.denseblock3(self.denseblock2(x))


def _small(n, size=64, seed0=0, tilt=0.0):
    return np.stack([synthetic_chest(size=size, seed=seed0 + i, tilt_deg=tilt)[None] for i in range(n)]).astype(
        np.float32
    )


def test_autoencoder_scores_a_hand_like_image_above_normal_films():
    normals = _small(12)
    net = train_autoencoder(normals, epochs=25, batch=6)
    held = _small(3, seed0=50)
    odd = np.clip(
        np.transpose(_small(3, seed0=60), (0, 1, 3, 2)) * 0.3 + 0.6, 0, 1
    )  # bright, rotated: not a chest film
    assert reconstruction_error(net, odd).mean() > reconstruction_error(net, held).mean()


def test_patchcore_bank_is_a_coreset_and_unusual_images_score_higher():
    normals = _small(10)
    pc = PatchCore(TinyDenseLike(), coreset_ratio=0.2).fit([normals])
    n_patches = 10 * (64 // 8) ** 2
    assert len(pc.bank) == int(n_patches * 0.2)
    s_norm, maps = pc.score(_small(3, seed0=70))
    s_odd, _ = pc.score(np.clip(_small(3, seed0=80, tilt=40) * 0.2 + 0.7, 0, 1))
    assert maps.shape == (3, 8, 8)
    assert s_odd.mean() > s_norm.mean()


def test_gate_threshold_fixes_the_false_alarm_rate_on_validation_normals():
    scores = np.linspace(0, 1, 1000)
    t = gate_threshold(scores, 0.05)
    assert (scores > t).mean() <= 0.05 + 1e-9 and (scores > t).mean() > 0.04

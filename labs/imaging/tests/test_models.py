import numpy as np
import pytest
import torch
from torch import nn

from imaging_lab.models import (
    FEATURE_DIM,
    AbnormalityNet,
    export_onnx,
    fit_head,
    grad_cam,
    predict_from_features,
    preprocess,
)


class TinyBackbone(nn.Module):
    """Stands in for DenseNet-121 features: same output channels, no download."""

    def __init__(self):
        super().__init__()
        self.conv = nn.Conv2d(1, FEATURE_DIM, 7, stride=32, padding=3)

    def forward(self, x):
        return self.conv(x)


def test_preprocess_centre_crops_and_scales_to_the_xrv_range(chest):
    x = preprocess(np.pad(chest, ((0, 0), (0, 200)), constant_values=0.03))
    assert x.shape == (1, 224, 224) and -1024 <= x.min() and x.max() <= 1024


def test_fit_head_separates_linearly_separable_features():
    rng = np.random.default_rng(0)
    f = rng.normal(size=(300, FEATURE_DIM)).astype(np.float32)
    y = (f[:, 0] > 0).astype(int)
    head = fit_head(f, y, epochs=200)
    p = predict_from_features(head, f)
    assert ((p >= 0.5) == y).mean() > 0.95


def test_onnx_export_carries_a_weights_hash_and_matches_torch(tmp_path, chest):
    torch.manual_seed(0)
    net = AbnormalityNet(TinyBackbone())
    info = export_onnx(net, tmp_path / "m.onnx", threshold=0.42, version="test")
    assert len(info.weights_sha256) == 64 and info.threshold == 0.42
    import onnxruntime as ort

    x = preprocess(chest)[None]
    sess = ort.InferenceSession(str(tmp_path / "m.onnx"), providers=["CPUExecutionProvider"])
    p_onnx = sess.run(None, {"image": x})[0]
    with torch.no_grad():
        p_torch = net(torch.from_numpy(x)).numpy()
    assert p_onnx == pytest.approx(p_torch, abs=1e-4)


def test_grad_cam_is_a_unit_heat_map_at_input_size(chest):
    net = AbnormalityNet(TinyBackbone())
    cam = grad_cam(net, preprocess(chest))
    assert cam.shape == (224, 224) and cam.min() >= 0 and cam.max() <= 1

"""The service's torch-free path agrees with the lab's PyTorch PatchCore and runs end to end on tiny models."""

import json

import numpy as np
import torch

from imaging_lab import anomaly, models, scoring, segmentation
from tests.conftest import synthetic_chest
from tests.test_anomaly import TinyDenseLike
from tests.test_models import TinyBackbone


def test_numpy_patch_scoring_matches_torch_patchcore():
    backbone = TinyDenseLike()
    normals = np.stack([models.preprocess(synthetic_chest(size=256, seed=i)) for i in range(6)])
    pc = anomaly.PatchCore(backbone, coreset_ratio=0.3).fit([normals])
    x = models.preprocess(synthetic_chest(size=256, seed=42))[None]
    s_torch, map_torch = pc.score(x)
    with torch.no_grad():
        maps = [backbone.denseblock2(torch.from_numpy(x))]
        maps.append(backbone.denseblock3(maps[0]))
    vectors = scoring.patch_vectors([m[0].numpy() for m in maps])
    dist = scoring.nearest_distances(vectors, pc.bank)
    assert np.allclose(dist.reshape(pc.grid), map_torch[0], rtol=3e-3, atol=5e-2)  # torch.cdist also uses the float32 expansion
    assert abs(dist.max() - s_torch[0]) < 1e-2 + 1e-3 * s_torch[0]


def test_scorer_runs_the_gate_then_the_networks_from_a_models_directory(tmp_path, chest):
    torch.manual_seed(0)
    backbone = TinyDenseLike()
    net = models.AbnormalityNet(TinyBackbone())
    models.export_onnx(net, tmp_path / "abnormality-densenet121.onnx", threshold=0.5, version="t")
    models.export_patch_features_onnx(backbone, tmp_path / "patch-features.onnx")
    segmentation.export_onnx(segmentation.build_unet(), tmp_path / "lung-unet.onnx", version="t")
    normals = np.stack([models.preprocess(synthetic_chest(seed=i)) for i in range(4)])
    pc = anomaly.PatchCore(backbone, coreset_ratio=0.5).fit([normals])
    s_val = pc.score(np.stack([models.preprocess(synthetic_chest(seed=i)) for i in range(10, 14)]))[0]
    np.savez(
        tmp_path / "patchcore-bank.npz",
        bank=pc.bank,
        grid=np.array(pc.grid),
        threshold=anomaly.gate_threshold(s_val, 0.05) * 1.5,
    )
    scorer = scoring.Scorer(tmp_path)
    ok = scorer.score(chest)
    assert (
        not ok.gated
        and 0 <= ok.p_abnormal <= 1
        and ok.lung_mask.shape == (256, 256)
        and ok.heat_map.shape == (224, 224)
    )
    odd = scorer.score(np.clip(np.rot90(chest) * 0.2 + 0.75, 0, 1).astype(np.float32))
    assert odd.gated and odd.p_abnormal is None
    assert set(json.loads(json.dumps(scorer.model_versions()))) == {"classifier", "lung_unet", "patchcore"}

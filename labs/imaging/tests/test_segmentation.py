import numpy as np

from imaging_lab.classical import lung_mask
from imaging_lab.segmentation import SEG_SIZE, dice, predict, prepare, prepare_mask, train
from tests.conftest import synthetic_chest


def test_a_tiny_unet_learns_the_synthetic_lung_fields_in_a_few_epochs():
    imgs, masks = [], []
    for seed in range(6):
        c = synthetic_chest(size=384, seed=seed)
        imgs.append(prepare(c))
        masks.append(prepare_mask(lung_mask(c)))
    net = train(np.stack(imgs), np.stack(masks), epochs=40, lr=3e-3, batch=3)
    held = synthetic_chest(size=384, seed=99)
    pred = predict(net, prepare(held), out_shape=held.shape)
    assert pred.shape == held.shape
    assert dice(pred, lung_mask(held)) > 0.7


def test_prepare_shapes_and_dice_bounds():
    c = synthetic_chest(size=300)
    assert prepare(c).shape == (1, SEG_SIZE, SEG_SIZE)
    m = prepare_mask(lung_mask(c))
    assert m.shape == (1, SEG_SIZE, SEG_SIZE) and set(np.unique(m)) <= {0.0, 1.0}
    assert dice(m, m) == 1.0 and dice(m, np.zeros_like(m)) == 0.0

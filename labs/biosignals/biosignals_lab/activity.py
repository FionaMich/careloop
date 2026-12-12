"""Activity recognition from a waist-worn phone's accelerometer and gyroscope (UCI HAR features).

The dataset ships a split by person (21 people train, 9 test), so the test score is on people the
model never saw. Needs the `train` extra (scikit-learn).
"""

from __future__ import annotations

from pathlib import Path

import numpy as np
import pandas as pd

LABELS = ["walking", "walking upstairs", "walking downstairs", "sitting", "standing", "lying"]


def load(root: Path, split: str) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """(features, label index 0 to 5, subject) for 'train' or 'test' from the extracted UCI HAR folder."""
    d = root / split
    x = pd.read_csv(d / f"X_{split}.txt", sep=r"\s+", header=None).to_numpy(np.float32)
    y = pd.read_csv(d / f"y_{split}.txt", header=None)[0].to_numpy() - 1
    s = pd.read_csv(d / f"subject_{split}.txt", header=None)[0].to_numpy()
    return x, y, s


def fit(x: np.ndarray, y: np.ndarray, seed: int = 7):
    from sklearn.linear_model import LogisticRegression
    from sklearn.pipeline import make_pipeline
    from sklearn.preprocessing import StandardScaler

    return make_pipeline(StandardScaler(), LogisticRegression(max_iter=2000, C=0.5, random_state=seed)).fit(x, y)


def report(model, x: np.ndarray, y: np.ndarray) -> dict:
    from sklearn.metrics import accuracy_score, confusion_matrix, f1_score, recall_score

    p = model.predict(x)
    recall = recall_score(y, p, average=None, labels=range(len(LABELS)))
    return {
        "accuracy": float(accuracy_score(y, p)),
        "macro_f1": float(f1_score(y, p, average="macro")),
        "recall_by_class": {LABELS[i]: float(r) for i, r in enumerate(recall)},
        "confusion": confusion_matrix(y, p, labels=range(len(LABELS))).tolist(),
    }

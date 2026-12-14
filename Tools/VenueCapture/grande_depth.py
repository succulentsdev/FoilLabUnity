import sys
from pathlib import Path

import cv2 as c
import numpy as np

p = Path(sys.argv[1])
d = np.load(p / "cameras.npz")
A = d["views"]
C = d["K"]
I = d["rgb"]


def sample(depth):
    z, y = np.mgrid[27:-27:-0.4, 6:-6:-0.4]
    pts = np.stack([np.full_like(z, depth), y, z, np.ones_like(z)], axis=-1)
    q = pts.reshape(-1, 4) @ np.transpose(C @ A[:, :3], (0, 2, 1))
    uv = (q[:, :, :2] / q[:, :, 2:]).reshape(len(I), *z.shape, 2).astype("f") - 0.5
    return np.stack([c.remap(im, u, None, c.INTER_LINEAR) for im, u in zip(I, uv)])


scores = []
for depth in range(-20, 65):
    a = sample(depth)[:27].astype(float)
    # Median absolute deviation from the per-pixel training median.
    scores.append((np.abs(a - np.median(a, axis=0)).mean(), depth))
print(sorted(scores)[:4], scores[20])
depth = min(scores)[1]
(p / "depth.txt").write_text(str(depth))
arr = sample(depth)
c.imwrite(str(p / "rectified.png"), np.hstack(arr[::2])[:, :, ::-1])

"""Aerial-only screening: estimate ENU axes from Grande crowns and their vertical edges."""

import json
import sys
from pathlib import Path

import colmap_io as io
import cv2
import numpy as np

root = Path(sys.argv[1])
m = io.read_text_model(root / "text/0")
ims = sorted(m["images"].values(), key=lambda i: i["name"])
assert len(ims) == 27 and ims[0]["name"] == "air/f_0175.png"
f, x, y, k = next(iter(m["cameras"].values()))["params"]
K = np.array([[f, 0, x], [0, f, y], [0, 0, 1.0]])
D = np.array([k, 0, 0, 0.0])
R = np.array([io.quat_to_rotmat(i["qvec"]) for i in ims])
T = np.array([i["tvec"] for i in ims])
P = np.concatenate((R, T[:, :, None]), axis=2)


def point(picks, crop=True):
    pix = (
        np.array(picks, float) / 0.6 + [480, 220]
        if crop
        else np.array(picks, float) * 4
    )
    uv = cv2.undistortPoints(pix, K, D).reshape(-1, 2)
    ps = P[::6]
    A = (ps[:, :2] - uv[:, :, None] * ps[:, 2:]).reshape(-1, 4)
    X = np.linalg.svd(A, full_matrices=False)[2][-1]
    X /= X[3]
    q = ps @ X
    error = np.linalg.norm(q[:, :2] / q[:, 2:] - uv, axis=1) * f
    return X[:3], round(float(np.median(error)), 2)


picks = [
    [(329, 46), (347, 44), (416, 47), (534, 51), (558, 54)],
    [(454, 48), (474, 45), (542, 47), (661, 50), (682, 52)],
    [(553, 42), (599, 38), (694, 39), (854, 40), (907, 41)],
    [(150, 56), (170, 55), (247, 59), (372, 65), (398, 69)],
    [(753, 36), (786, 30), (869, 30), (1008, 27), (1042, 27)],
    [
        (469, 205),
        (394, 454 - 245),
        (334, 704 - 490),
        (250, 950 - 735),
        (176, 1192 - 980),
    ],
    [
        (524, 203),
        (460, 450 - 245),
        (405, 701 - 490),
        (316, 953 - 735),
        (232, 1200 - 980),
    ],
]
# Pier west roof corners from 640-wide full-width previews.
results = [point(t, i < 5) for i, t in enumerate(picks)]
xyz = np.array([r[0] for r in results])


def normalize(a):
    return a / np.linalg.norm(a)


N = normalize(xyz[0] - xyz[1])
E = normalize(np.cross(N, -np.mean(R[:, 1], axis=0)))
U = np.cross(E, N)
Q = np.vstack([E, N, U])
scale = 85 / np.linalg.norm(xyz[0] - xyz[1])
v = scale * Q @ (xyz[5] - xyz[1])
theta = np.arctan2(4 - 128, 523 - 1070) - np.arctan2(v[2], v[0])
a, b = np.cos(theta), np.sin(theta)
Q = np.array([[a, 0, -b], [0, 1, 0], [b, 0, a]]) @ Q
t = np.array([1070, 930, 128]) - scale * Q @ xyz[1]
reference = np.array(
    [
        [1070, 1015, 128],
        [1070, 930, 128],
        [1247, 792, 152],
        [1073, 1124, 121],
        [1075, 693, 140],
        [523, 983, 4],
        [523, 943, 4],
    ]
)
enu = xyz @ Q.T * scale + t
print("Scale", scale, "ENU approximations, deltas and median pick residuals")
print(np.column_stack((enu, enu - reference, [p[1] for p in results])).round(1))
(root / "aerial_screen.json").write_text(
    json.dumps(
        dict(
            status="local_diagnostic_only",
            scale=scale,
            Q=Q.tolist(),
            t=t.tolist(),
            enu=enu.tolist(),
            reference=reference.tolist(),
            errors=[p[1] for p in results],
        ),
        indent=2,
    )
)

pts = np.array([p["xyz"] for p in m["points3d"].values()]) @ Q.T * scale + t
sel = pts[
    (np.abs(pts[:, 1] - 930) < 27) & (np.abs(pts[:, 0] - 1070) < 40) & (pts[:, 2] > 25)
]
print("Tower", len(sel), np.percentile(sel, [5, 50, 95], axis=0))
print(
    "Cameras", (-R.transpose(0, 2, 1) @ T[:, :, None])[:, :, 0][::6] @ Q.T * scale + t
)
for i in range(0, 27, 6):
    q = R[i] @ Q.T @ (np.array([1053, 931, 80]) - t) / scale + T[i]
    print(i, f * q[:2] / q[2] + [x, y])

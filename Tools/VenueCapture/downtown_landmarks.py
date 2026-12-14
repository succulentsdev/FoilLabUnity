"""Coarse roof-track falsification test, never a production world transform."""

import json
import sys
from pathlib import Path

import colmap_io as io
import cv2 as cv
import numpy as np
import register as reg

root = Path(sys.argv[1])
folder = root / sys.argv[2]
m = io.read_text_model(folder)
ims = sorted(m["images"].values(), key=lambda i: i["name"])
f, x, y, k = next(iter(m["cameras"].values()))["params"]
K = np.array([[f, 0, x], [0, f, y], [0, 0, 1.0]])
D = np.array([k, 0.0, 0.0, 0.0])
points = np.array(
    [
        [1355, 475],
        [1417, 454],
        [1526, 394],
        [1668, 413],
        [1726, 370],
        [1889, 363],
        [2041, 422],
        [2198, 354],
        [2400, 328],
    ],
    np.float32,
)
if ims[0]["name"] != "f_0000.png" or len(ims) != 31:
    raise ValueError("Requires full 31-image Midway downtown model")
tracks = [[] for _ in points]
ok = np.ones(len(points), bool)
prev = None
for j, im in enumerate(ims[:18]):
    gray = cv.imread(str(root / "frames" / im["name"]), 0)
    if j:
        nxt, st, err = cv.calcOpticalFlowPyrLK(
            prev, gray, points, None, winSize=(41, 41), maxLevel=3
        )
        ok &= (
            (st[:, 0] > 0)
            & (nxt[:, 0] < 2520)
            & (err[:, 0] < 24)
            & (np.linalg.norm(nxt - points, axis=1) < 115)
        )
        points = nxt
    prev = gray
    R = io.quat_to_rotmat(im["qvec"])
    P = np.column_stack((R, im["tvec"]))
    for i, uv in enumerate(cv.undistortPoints(points, K, D).reshape(-1, 2)):
        if ok[i]:
            tracks[i].append((P, uv, points[i].copy()))
XYZ = []
for i, t in enumerate(tracks):
    if len(t) < 2:
        raise ValueError("Insufficient roof track")
    A = np.vstack([P[:2] - uv[:, None] * P[2] for P, uv, _ in t])
    X = np.linalg.svd(A)[2][-1]
    X = X / X[3]
    XYZ.append(X[:3])
    err = [np.linalg.norm((P @ X)[:2] / (P @ X)[2] - uv) * f for P, uv, _ in t]
    print(i, len(t), X[:3].round(3), round(np.mean(err), 2))


# Approximate roof centers from cached OpenFreeMap building bounding boxes.
# Venue origin 32.709,-117.182. Nominal heights above ground, no datum correction.
# Rows after the first six are excluded from the similarity fit.
controls = [
    (0, "north roof A", 1168, 1291, 82),
    (1, "north roof B", 1227, 1274, 87),
    (2, "Bayside", 1073, 1124, 121),
    (3, "inland dark tower", 1392, 1147, 136),
    (4, "Grande North", 1070, 1015, 128),
    (5, "Grande South", 1070, 930, 128),
    (6, "inland flat roof", 1489, 907, 119),
    (7, "One America Plaza", 1247, 792, 152),
    (8, "Pacific Gate", 1075, 693, 140),
]
src = np.array([XYZ[a[0]] for a in controls])
dst = np.array([a[2:] for a in controls], float)
try:
    s, r, t, mask = reg.robust_fit(src[:6], dst[:6], 30, min_inliers=4)
    method = "30m RANSAC"
except reg.RegistrationError as exc:
    method = "failed consensus, diagnostic all-six least squares: " + str(exc)
    s, r, t = reg.umeyama(src[:6], dst[:6])
res = reg.apply_sim(s, r, t, src) - dst
print(method, s)
out = dict(
    status="diagnostic_only",
    method=method,
    scale=s,
    rotation=r.tolist(),
    translation=t.tolist(),
    controls=[],
)
for i, (idx, name, *target) in enumerate(controls):
    P, uv, px = tracks[idx][0]
    q = P @ np.r_[r.T @ (dst[i] - t) / s, 1]
    a = q[:2] / q[2]
    err = np.linalg.norm(f * a * (1 + k * a @ a) + [x, y] - px) * 0.75
    print(name, len(tracks[idx]), round(np.linalg.norm(res[i]), 1), round(err, 1))
    out["controls"].append(
        dict(
            name=name,
            holdout=i >= 6,
            observations=len(tracks[idx]),
            point=src[i].tolist(),
            target=target,
            error_m=float(np.linalg.norm(res[i])),
            error_px1080=float(err),
        )
    )
# Signed depth relative to the twin towers in the first camera's horizontal plane.
# Positive = farther from the camera than the line through both crowns.
R0 = io.quat_to_rotmat(ims[0]["qvec"])
cam = (src - src[4]) @ R0.T
normal = np.cross(cam[5], [0, 1, 0])
normal *= np.sign(normal[2]) / np.linalg.norm(normal)
scale = np.linalg.norm(dst[5] - dst[4]) / np.linalg.norm(cam[5])
print(
    "Twin baseline scale", scale, "relative depths", np.round(cam @ normal * scale, 1)
)
out["twin_scale"] = float(scale)
out["relative_depth_m"] = (cam @ normal * scale).tolist()
(folder / "landmark_diagnostic.json").write_text(json.dumps(out, indent=2))


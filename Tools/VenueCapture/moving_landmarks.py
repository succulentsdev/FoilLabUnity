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
# Seed at 2.30 seconds. Align each feature to the original patch to limit drift.
points = np.array(
    [
        [68, 513],
        [136, 493],
        [226, 430],
        [382, 444],
        [422, 407],
        [571, 402],
        [746, 456],
        [870, 388],
        [1030, 367],
        [827, 650],
    ],
    np.float64,
)
late = len(ims) == 15 and ims[0]["name"] == "f_0152.png"
if late:
    points = np.array(
        [
            [652, 494],
            [718, 474],
            [806, 415],
            [965, 430],
            [1002, 391],
            [1156, 384],
            [1320, 437],
            [1459, 373],
            [1620, 350],
            [1436, 656],
        ]
    )
elif len(ims) != 27 or ims[6]["name"] != "f_0069.png":
    raise ValueError("Full moving01 model required")
tracks = [[] for _ in points]
ref = cv.imread(str(root / "frames" / ims[0 if late else 6]["name"]), 0)
offsets = [
    -465,
    -340,
    -274,
    -222,
    -156,
    -73,
    0,
    64,
    106,
    213,
    234,
    303,
    586,
    643,
    758,
    787,
    870,
    920,
    1020,
    1075,
    1140,
    1195,
    1235,
    1300,
    1350,
    1420,
    1510,
]
if late:
    offsets = [i - 586 for i in offsets[12:]]
for j, im in enumerate(ims):
    gray = cv.imread(str(root / "frames" / im["name"]), 0)
    R = io.quat_to_rotmat(im["qvec"])
    P = np.column_stack((R, im["tvec"]))
    for i, pt in enumerate(points):
        u, v = pt.astype(int)
        a = int(u + offsets[j] * (1.14 if late and i == 9 else 1))
        if a < 30 or a > 2520 or j > 19:
            continue
        left = max(0, a - 58)
        patch = ref[v - 20 : v + 25, u - 25 : u + 25]
        window = gray[v - 56 : v + 56, left : a + 58]
        _, score, _, (cx, cy) = cv.minMaxLoc(
            cv.matchTemplate(window, patch, cv.TM_CCOEFF_NORMED)
        )
        if score < (0.70 if i == 9 else 0.85):
            continue
        px = np.array([left + cx + 25, v - 56 + cy + 20], float)
        uv = cv.undistortPoints(px.reshape(1, 2), K, D).reshape(2)
        tracks[i].append((P, uv, px))

XYZ = []
for i, t in enumerate(tracks):
    if len(t) < 2:
        raise ValueError("Insufficient roof track")

    # Reject incorrect patch matches using two-view hypotheses and pixel consensus.
    def solve_track(ts):
        A = np.vstack([P[:2] - uv[:, None] * P[2] for P, uv, _ in ts])
        X = np.linalg.svd(A, full_matrices=False)[2][-1]
        return X / X[3]

    def residuals(X):
        q = np.array([P @ X for P, uv, px in t])
        return (
            np.linalg.norm(
                q[:, :2] / q[:, 2:] - np.array([uv for P, uv, px in t]), axis=1
            )
            * f
        )

    from itertools import combinations

    hypotheses = [residuals(solve_track(pair)) for pair in combinations(t, 2)]
    best = min(hypotheses, key=lambda e: np.minimum(e, 4).sum())
    t = [item for item, e in zip(t, best) if e < 4]
    tracks[i] = t
    if len(t) < 3:
        raise ValueError(f"weak track {i}")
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
cam = (np.array(XYZ) - src[4]) @ R0.T
normal = np.cross(cam[5], [0, 1, 0])
normal *= np.sign(normal[2]) / np.linalg.norm(normal)
scale = np.linalg.norm(dst[5] - dst[4]) / np.linalg.norm(cam[5])
print(
    "Twin baseline scale", scale, "relative depths", np.round(cam @ normal * scale, 1)
)
out["pavilion"] = {
    "point": XYZ[9].tolist(),
    "observations": len(tracks[9]),
    "depth_index": 9,
}
out["twin_scale"] = float(scale)
out["relative_depth_m"] = (cam @ normal * scale).tolist()
(folder / "landmark_diagnostic.json").write_text(json.dumps(out, indent=2))

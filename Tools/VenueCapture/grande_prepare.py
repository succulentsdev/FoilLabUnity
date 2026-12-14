"""Local OSM-backed Grande South pilot. Prepare calibrated native-resolution crops and unseen test poses."""

import json
import sys
from pathlib import Path

import colmap_io as io
import cv2 as cv
import numpy as np

p, src, out = map(Path, sys.argv[1:])
out.mkdir(exist_ok=False)
m = io.read_text_model(p / "text/0")
geo = json.loads((p / "aerial_screen.json").read_text())
Q, t, s = np.array(geo["Q"]), np.array(geo["t"]), geo["scale"]
f, x, y, k = next(iter(m["cameras"].values()))["params"]
K = np.array([[f, 0, x], [0, f, y], [0, 0, 1.0]])
D = np.array([k, 0.0, 0.0, 0.0])
ims = sorted(m["images"].values(), key=lambda a: a["name"])
v = cv.VideoCapture(str(src))
held = {}
for j in range(622):
    if not v.grab():
        raise IOError(j)
    if j in [548, 582, 616]:
        held[j] = v.retrieve()[1]
v.release()


def freeze_pose(img, im):
    prev = cv.imread(str(p / "images" / im["name"]), 0)
    # Use existing static skyline points, exclude the crop from pose estimation.
    coords = []
    xyz = []
    for uv, pid in zip(im["xys"], im["point3d_ids"]):
        if pid < 0 or pid not in m["points3d"] or uv[1] > 570 or 1200 < uv[0] < 1650:
            continue
        xyz.append(m["points3d"][pid]["xyz"])
        coords.append(uv)
    pts = np.array(coords, np.float32) - 0.5
    nxt, ok, err = cv.calcOpticalFlowPyrLK(
        prev,
        cv.cvtColor(img, cv.COLOR_BGR2GRAY),
        pts,
        None,
        winSize=(31, 31),
        maxLevel=4,
    )
    keep = (ok[:, 0] > 0) & (err[:, 0] < 18) & ((nxt[:, 0] < 1200) | (nxt[:, 0] > 1650))
    a, b = np.asarray(xyz)[keep], nxt[keep] + 0.5
    ok, r, tr, idx = cv.solvePnPRansac(
        a, b, K, D, iterationsCount=1000, reprojectionError=2.0, confidence=0.999
    )
    if not ok or len(idx) < 30:
        raise ValueError("held-out pose unreliable")
    idx = idx.ravel()
    r, tr = cv.solvePnPRefineLM(a[idx], b[idx], K, D, r, tr)
    res = np.linalg.norm(
        cv.projectPoints(a[idx], r, tr, K, D)[0].reshape(-1, 2) - b[idx], axis=1
    )
    print("PnP", len(idx), np.median(res))
    return cv.Rodrigues(r)[0], tr.ravel(), [len(idx), float(np.median(res))]


origin = np.array([1053.0, 930.5, 73.0])
W, H = 144, 216
records = []


def add(img, R, T, name, quality=None):
    B = R @ Q.T
    b = (origin - t) @ B.T + s * T
    A = np.eye(4)
    A[:3, :3] = B
    A[:3, 3] = b
    C = K.copy()
    C[:2, 2] -= np.round((K @ b)[:2] / b[2] - [W / 2, H / 2])
    # COLMAP corner origin to OpenCV center origin for sampling.
    old = K.copy()
    old[:2, 2] -= 0.5
    new = C.copy()
    new[:2, 2] -= 0.5
    mx, my = cv.initUndistortRectifyMap(old, D, None, new, (W, H), cv.CV_32FC1)
    crop = cv.remap(img, mx, my, cv.INTER_LINEAR)
    records.append((A, C, crop[:, :, ::-1], name, quality))


for im in ims:
    img = cv.imread(str(p / "images" / im["name"]))
    add(img, io.quat_to_rotmat(im["qvec"]), np.asarray(im["tvec"]), im["name"])
for j, img in held.items():
    R, T, quality = freeze_pose(img, ims[12 if j < 590 else 13])
    add(img, R, T, str(j), quality)
grid = np.vstack(
    [np.hstack([r[2] for r in records[i : i + 6]]) for i in range(0, 30, 6)]
)
cv.imwrite(str(out / "crops.png"), grid[:, :, ::-1])
A, C, I, names, test = zip(*records)
np.savez(out / "cameras.npz", views=A, K=C, rgb=I, origin=origin)
(out / "frames.json").write_text(
    json.dumps(dict(names=names, test=test[-3:], train_count=27), indent=2)
)

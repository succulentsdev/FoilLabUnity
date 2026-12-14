"""Independent coarse similarity test for the unconnected downtown models.
Coordinates in 1280-wide strips cropped at source y=240. Each row is one roof.
Never use these approximate observations for training or production alignment.
"""

import json
import sys
from pathlib import Path

import colmap_io as io
import cv2
import numpy as np
import register as reg

names = [
    "Bayside",
    "Grande North",
    "Grande South",
    "Pacific Gate tip",
    "Red crown",
    "One America Plaza",
    "Hyatt pitched roof",
    "Hyatt flat roof",
]
# (First observed strip index, subsequent pixel picks)
sun = [
    (
        0,
        [
            (346, 80),
            (309, 78),
            (271, 77),
            (240, 76),
            (175, 77),
            (140, 78),
            (113, 79),
            (91, 80),
        ],
    ),
    (
        0,
        [
            (414, 69),
            (376, 67),
            (332, 65),
            (297, 65),
            (224, 65),
            (185, 63),
            (155, 66),
            (130, 69),
        ],
    ),
    (
        0,
        [
            (467, 65),
            (425, 64),
            (381, 63),
            (344, 62),
            (263, 62),
            (222, 62),
            (189, 63),
            (162, 66),
        ],
    ),
    (
        0,
        [
            (644, 37),
            (592, 36),
            (540, 35),
            (494, 34),
            (398, 34),
            (345, 35),
            (304, 36),
            (269, 38),
        ],
    ),
    (
        0,
        [
            (1193, 85),
            (1140, 85),
            (1086, 84),
            (1036, 82),
            (924, 80),
            (858, 77),
            (804, 76),
            (757, 75),
        ],
    ),
    (1, [(666, 44), (622, 44), (584, 43), (500, 43)]),
    (3, [(1276, 34), (1180, 30), (1120, 25), (1068, 21), (1025, 18)]),
    (5, [(1270, 24), (1236, 17), (1196, 14)]),
]
move = [
    (2, [(112, 95), (217, 92), (403, 87), (503, 81), (632, 81), (734, 77)]),
    (1, [(98, 87), (211, 84), (315, 80), (502, 75), (603, 69), (735, 69), (840, 65)]),
    (
        0,
        [
            (52, 89),
            (174, 84),
            (286, 80),
            (390, 77),
            (578, 72),
            (681, 66),
            (814, 66),
            (920, 62),
        ],
    ),
    (
        0,
        [
            (265, 69),
            (385, 65),
            (498, 61),
            (603, 58),
            (797, 52),
            (903, 47),
            (1042, 45),
            (1155, 42),
        ],
    ),
    (0, [(587, 110), (710, 107), (825, 104), (935, 102), (1138, 100), (1253, 97)]),
    (
        0,
        [
            (202, 82),
            (323, 78),
            (435, 74),
            (540, 71),
            (729, 68),
            (833, 62),
            (968, 61),
            (1077, 58),
        ],
    ),
    (0, [(675, 91), (797, 88), (917, 85), (1027, 82), (1233, 80)]),
    (0, [(711, 90), (835, 86), (953, 83), (1065, 81)]),
]


def triangulate(path, obs, stride):
    m = io.read_text_model(path)
    images = sorted(m["images"].values(), key=lambda im: im["name"])[::stride]
    f, x, y, k = next(iter(m["cameras"].values()))["params"]
    K = np.array([[f, 0, x], [0, f, y], [0, 0, 1.0]])
    P = np.array(
        [np.column_stack((io.quat_to_rotmat(i["qvec"]), i["tvec"])) for i in images]
    )
    pts = []
    for start, picks in obs:
        uv = cv2.undistortPoints(
            np.array(picks, float) * 2 + [0, 240], K, np.array([k, 0.0, 0.0, 0.0])
        ).reshape(-1, 2)
        ps = P[start : start + len(uv)]
        A = (ps[:, :2] - uv[:, :, None] * ps[:, 2:]).reshape(-1, 4)
        X = np.linalg.svd(A)[2][-1]
        X /= X[-1]
        q = ps @ X
        assert np.all(q[:, 2] > 0)
        err = np.linalg.norm(q[:, :2] / q[:, 2:] - uv, axis=1) * f
        pts.append(X[:3])
        print(names[len(pts) - 1], len(ps), round(float(np.median(err)), 2))
    return np.array(pts)


root = Path(sys.argv[1])
S = triangulate(root / "text/1", sun, 4)
M = triangulate(root / "text/2", move, 3)


# Compare in units of the twin-tower spacing. No scale claim.
def spacing(p):
    return np.linalg.norm(p[1] - p[2])


s_unscaled = spacing(S)
m_unscaled = spacing(M)
S /= spacing(S)
M /= spacing(M)
s, r, t = reg.umeyama(M[:5], S[:5])
error = np.linalg.norm(reg.apply_sim(s, r, t, M) - S, axis=1)
print("scale ratio", s, "residuals", error.round(3))
result = {
    "units": "Grande separation",
    "status": "diagnostic_only",
    "scale_ratio": s,
    "landmarks": [],
}
for i, n in enumerate(names):
    result["landmarks"].append(
        dict(
            name=n,
            holdout=i >= 5,
            sun=S[i].tolist(),
            move=M[i].tolist(),
            error=error[i],
        )
    )
for i in [3, 5, 6, 7]:
    print(names[i], *[round(float(np.linalg.norm(p[i] - p[2])), 2) for p in [S, M]])

# Directional test. The side of the Grande line away from a camera is inland.
for group, points, mid in [("sun", S, "1"), ("move", M, "2")]:
    model = io.read_text_model(root / "text" / mid)
    R = io.quat_to_rotmat(
        min(model["images"].values(), key=lambda i: i["name"])["qvec"]
    )
    Q = (points - points[1]) @ R.T
    n = np.cross(Q[2], [0, 1, 0])
    n *= np.sign(n[2]) / np.linalg.norm(n)
    print(group, "inland in twin spacings", np.round(Q @ n, 2))
    result[group + "_inland"] = (Q @ n).tolist()


# Project transferred 3D landmarks into the other pass, without refitting to test roofs.
def transfer(mid, xyz, obs, stride):
    model = io.read_text_model(root / "text" / mid)
    images = sorted(model["images"].values(), key=lambda i: i["name"])[::stride]
    f, x, y, k = next(iter(model["cameras"].values()))["params"]
    med = []
    for pt, (start, picks) in zip(xyz, obs):
        errors = []
        for im, uv in zip(images[start:], picks):
            q = io.quat_to_rotmat(im["qvec"]) @ pt + im["tvec"]
            if q[2] <= 0:
                raise ValueError("point falls behind camera")
            a = q[:2] / q[2]
            pred = a * f * (1 + k * (a @ a)) + [x, y]
            errors.append(0.75 * np.linalg.norm(pred - (np.array(uv) * 2 + [0, 240])))
        med.append(float(np.median(errors)))
    return med


result["move_to_sun_px1080"] = transfer(
    "1", reg.apply_sim(s, r, t, M) * s_unscaled, sun, 4
)
result["sun_to_move_px1080"] = transfer("2", (S - t) @ r / s * m_unscaled, move, 3)
print(
    "Held out medians (px at 1080p)",
    result["move_to_sun_px1080"][5:],
    result["sun_to_move_px1080"][5:],
)
result["forward_normalized"] = {
    "scale": s,
    "rotation": r.tolist(),
    "translation": t.tolist(),
}
result["inverse_normalized"] = {
    "scale": 1 / s,
    "rotation": r.T.tolist(),
    "translation": (-r.T @ t / s).tolist(),
}
result["spacing_raw"] = {"move": m_unscaled, "sun": s_unscaled}
# Map values from the project OpenFreeMap cache in local approximate ENU metres.
# Roof-level heights are nominal and no geodetic height datum has been resolved.
reference = np.array(
    [
        [1073, 1124, 121],
        [1070, 1015, 128],
        [1070, 930, 128],
        [1075, 693, 140],
        [1170, 316, 88],
        [1247, 792, 152],
        [1240, 159, 136],
        [1318, 70, 152],
    ]
)
for group, points in [("sun", S), ("move", M)]:
    sim = reg.umeyama(points[:5], reference[:5])
    result[group + "_map_error_m"] = np.linalg.norm(
        reg.apply_sim(*sim, points) - reference, axis=1
    ).tolist()
(root / "similarity.json").write_text(json.dumps(result, indent=2))

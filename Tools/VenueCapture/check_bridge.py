"""Cross-project independent crown picks if the learned matcher connects both passes.
Manual picks only support coarse rejection. Differences in roof outlines limit precision.
"""

import json
import sys
from pathlib import Path

import colmap_io as io
import cv2
import numpy as np

# Pixel picks on 1280-wide strips cropped at original row 240. None are used for matching.
sun = {
    "f_0001.jpg": [(346, 80), (414, 69), (467, 65), (644, 37), (1193, 85), None],
    "f_0009.jpg": [(321, 78), (386, 67), (437, 64), (609, 36), (1155, 85), (679, 45)],
    "f_0019.jpg": [(289, 77), (350, 66), (400, 63), (565, 35), (1110, 84), (641, 44)],
    "f_0028.jpg": [(263, 76), (321, 65), (370, 62), (528, 34), (1072, 83), (611, 44)],
}
move = {
    "f_0000.png": [None, None, (52, 89), (265, 69), (587, 110), (202, 82)],
    "f_0036.png": [None, (98, 87), (174, 84), (385, 65), (710, 107), (323, 78)],
    "f_0069.png": [(112, 95), (211, 84), (286, 80), (498, 61), (825, 104), (435, 74)],
    "f_0099.png": [(217, 92), (315, 80), (390, 77), (603, 58), (935, 102), (540, 71)],
}
labels = [
    "Bayside",
    "Grande North",
    "Grande South",
    "Pacific Gate",
    "Red crown",
    "One America Plaza",
]


def assess(folder):
    m = io.read_text_model(folder)
    images = {i["name"]: i for i in m["images"].values()}
    samples = {}
    for group, obs in [("sun", sun), ("move", move)]:
        rows = []
        for name, row in obs.items():
            im = images.get(group + "/" + name)
            if im is None:
                continue
            cam = m["cameras"][im["camera_id"]]
            f, x, y, k = cam["params"]
            P = np.column_stack((io.quat_to_rotmat(im["qvec"]), im["tvec"]))
            rows.append(
                (
                    P,
                    np.array([[f, 0, x], [0, f, y], [0, 0, 1.0]]),
                    np.array([k, 0.0, 0.0, 0.0]),
                    row,
                )
            )
        samples[group] = rows
    report = {}
    for a, b in [("sun", "move"), ("move", "sun")]:
        report[a + "_to_" + b] = {}
        for i, label in enumerate(labels):
            A = []
            for P, K, D, row in samples[a]:
                if row[i] is None:
                    continue
                uv = cv2.undistortPoints(
                    (np.array(row[i], float) * 2 + [0, 240]).reshape(1, 2), K, D
                ).reshape(2)
                A.extend(P[:2] - uv[:, None] * P[2])
            if len(A) < 4:
                continue
            X = np.linalg.svd(A)[2][-1]
            X /= X[-1]
            errors = []
            for P, K, D, row in samples[b]:
                if row[i] is None:
                    continue
                q = P @ X
                if q[2] <= 0:
                    errors.append(None)
                    continue
                v = q[:2] / q[2]
                pix = K[0, 0] * v * (1 + D[0] * (v @ v)) + K[:2, 2]
                errors.append(
                    round(
                        float(
                            0.75
                            * np.linalg.norm(pix - (np.array(row[i]) * 2 + [0, 240]))
                        ),
                        1,
                    )
                )
            if errors:
                report[a + "_to_" + b][label] = errors
    print(folder, report)
    (folder / "transfer.json").write_text(json.dumps(report, indent=2))


for folder in Path(sys.argv[1]).glob("text/*"):
    assess(folder)

"""Evaluate actual PNG textures on unseen native-resolution rays with and without local correction."""

import json
import sys
from pathlib import Path

import cv2 as cv
import matplotlib
import numpy as np

matplotlib.use("Agg")
import matplotlib.pyplot as plt

p = Path(sys.argv[1])
o = p / "pilot1"
data = np.load(p / "cameras.npz")
I = data["rgb"][27:]
depth = float((p / "depth.txt").read_text())


def uv_map(k, v, dep):
    y, x = np.mgrid[:216, :144]
    q = (
        np.stack([x + 0.5, y + 0.5, np.ones_like(x)], -1)
        @ np.linalg.inv(k).T
        @ v[:3, :3]
    )
    eye = -v[:3, :3].T @ v[:3, 3]
    pos = eye + q * ((dep - eye[0]) / q[:, :, 0, None])
    return np.stack([0.5 - pos[:, :, 1] / 12, (25 - pos[:, :, 2]) / 39], -1)


def render(tex, uv):
    h, w = tex.shape[:2]
    return cv.remap(
        tex,
        (uv * [w, h] - 0.5).astype("f"),
        None,
        cv.INTER_LINEAR,
        borderMode=cv.BORDER_REPLICATE,
    )


def read(name):
    return cv.imread(str(o / (name + ".png")))[:, :, ::-1]


direct = read("direct")
baked = read("gaussian")
assert direct.shape == baked.shape == (117, 36, 3)
for n in ("direct", "gaussian"):
    assert ("map_Kd " + n + ".png") in (o / (n + ".mtl")).read_text()
    assert ("mtllib " + n + ".mtl") in (o / (n + ".obj")).read_text()
errors = {k: [] for k in ["direct", "baked", "uncorrected_direct"]}
for i, (k, v) in enumerate(zip(data["K"][27:], data["views"][27:])):
    uv = uv_map(k, v, depth)
    raw = uv_map(k, v, 0)
    mask = (np.abs(uv - 0.5) < [0.44, 0.48]).all(-1)
    direct_render = render(direct, uv)
    baked_render = render(baked, uv)
    original = render(direct, raw)
    common = mask & (np.abs(raw - 0.5) < [0.44, 0.48]).all(-1)
    for name, a in zip(errors, [direct_render, baked_render, original]):
        errors[name].append((a.astype(float) - I[i])[common])
    if i == 1:
        ys, xs = np.where(mask)
        rect = np.s_[ys.min() : ys.max() + 1, xs.min() : xs.max() + 1]
        fig, axes = plt.subplots(1, 4, figsize=(7, 4))
        fig.suptitle(
            "Grande South   /   Unseen aerial frame 582", fontweight="bold", fontsize=14
        )
        for ax, img, title in zip(
            axes,
            [I[i], direct_render, read("test_rgb"), baked_render],
            ["Source", "Direct bake", "Live splat", "Splat bake"],
        ):
            ax.imshow(img[rect], interpolation="nearest")
            ax.set_title(title, fontsize=11)
            ax.axis("off")
        fig.text(
            0.5,
            0.025,
            "Same camera and lighting   •   enlarged native pixels   •   local test only",
            ha="center",
            fontsize=9,
        )
        fig.subplots_adjust(top=0.81, bottom=0.1, left=0.04, right=0.96)
        fig.savefig(o / "comparison.png", dpi=135)
report = {
    n: float(10 * np.log10(255**2 / (np.concatenate(e) ** 2).mean()))
    for n, e in errors.items()
}
report["common_pixels"] = sum(map(len, errors["direct"]))
print(report)
(o / "export_check.json").write_text(json.dumps(report, indent=2))

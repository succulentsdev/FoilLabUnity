"""Stage 3b: pack the six-way-lit renders into the two 2048 atlases + .meta + preview contact sheet.
System python (numpy, scipy, PIL).  python pack_atlas.py"""
import os, uuid, numpy as np
from PIL import Image
from scipy import ndimage

OUT = r"D:\FoilLabHullRollBake"
RES_DIR = r"C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp\Assets\FoilLab\Resources"
NFR, CELL, GUT = 64, 256, 3
LIGHTS = ["right", "left", "top", "bottom", "back", "front"]

def load(f, n):
    p = f"{OUT}/render/f{f:02d}_{n}.npy"
    if not os.path.exists(p): return np.zeros((512, 512, 4), np.float32)
    return np.load(p)
def down2(x):
    k = x.shape[0] // 256
    return x.reshape(256, k, 256, k, -1).mean((1, 3))

cells = {}
for f in range(NFR):
    d = {n: down2(load(f, n)) for n in LIGHTS}
    a = np.mean([d[n][..., 3] for n in LIGHTS], 0)
    tp = f"{OUT}/thick/f{f:02d}.npy"
    th = np.load(tp).T[::-1] if os.path.exists(tp) else np.zeros((256, 256), np.float32)
    cells[f] = (d, a, th.astype(np.float32))

vals = []
for f, (d, a, th) in cells.items():
    for n in LIGHTS:
        m = d[n][..., 3] > 0.5
        if m.any(): vals.append((d[n][..., :3].mean(-1) / d[n][..., 3].clip(1e-4))[m])
scale = 1.0 / np.percentile(np.concatenate(vals), 99.5)
tmax = max(c[2].max() for c in cells.values())
print("light scale", scale, "thickness max (m)", tmax)

border = np.ones((CELL, CELL), bool); border[GUT:-GUT, GUT:-GUT] = False
def prep_light(px, a):
    al = np.where(border, 0, a)
    rgb = np.clip(px[..., :3] / np.maximum(px[..., 3:4], 1e-4) * scale, 0, 1)
    hole = al < 0.02
    if hole.any() and (~hole).any():   # bleed colour into transparent surround
        dist, idx = ndimage.distance_transform_edt(hole, return_indices=True)
        rgb = rgb[idx[0], idx[1]]
        rgb = np.where((dist < 10)[..., None], rgb, 0)
    return rgb, al

A1 = np.zeros((2048, 2048, 4), np.uint8); A2 = np.zeros((2048, 2048, 4), np.uint8)
for f in range(NFR):
    d, a, th = cells[f]
    ch = {n: prep_light(d[n], a)[0].mean(-1) for n in LIGHTS}
    al = np.where(border, 0, a)
    thk = np.where(border, 0, np.clip(th / tmax, 0, 1))
    c1 = np.stack([ch["right"], ch["left"], ch["top"], al], -1)
    c2 = np.stack([ch["bottom"], ch["back"], ch["front"], thk], -1)
    r, c = divmod(f, 8)
    A1[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL] = (np.clip(c1, 0, 1) * 255 + 0.5).astype(np.uint8)
    A2[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL] = (np.clip(c2, 0, 1) * 255 + 0.5).astype(np.uint8)
os.makedirs(RES_DIR, exist_ok=True)
p1 = os.path.join(RES_DIR, "FoilLabHullRoll_RLT.png"); p2 = os.path.join(RES_DIR, "FoilLabHullRoll_BBF.png")
Image.fromarray(A1, "RGBA").save(p1); Image.fromarray(A2, "RGBA").save(p2)

import re
for p, src in ((p1, "FoilLabSprayClumps_RLT.png.meta"), (p2, "FoilLabSprayClumps_BBF.png.meta")):
    m = open(os.path.join(RES_DIR, src)).read()
    m = re.sub(r"guid: [0-9a-f]{32}", "guid: " + uuid.uuid4().hex, m, count=1)
    mp = p + ".meta"
    if not os.path.exists(mp): open(mp, "w", newline="\n").write(m)

bg = np.array([20, 70, 80]) / 255.0
sheet = np.zeros((8 * CELL, 8 * CELL, 3), np.float32)
for f in range(NFR):
    r, c = divmod(f, 8)
    t1 = A1[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL] / 255.0
    t2 = A2[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL] / 255.0
    a = t1[..., 3:]; front = t2[..., 2:3]
    col = np.clip(front * 1.05 + 0.08, 0, 1) ** (1 / 2.2)
    sheet[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL] = col * a + bg * (1 - a)
os.makedirs(os.path.join(OUT, "deliver"), exist_ok=True)
Image.fromarray((np.clip(sheet, 0, 1) * 255).astype(np.uint8)).save(os.path.join(OUT, "deliver", "preview.png"))
print("wrote", p1, p2)

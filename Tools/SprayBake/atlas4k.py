"""Full-resolution repack: RLT / BBF / NCM atlases at 512 px cells -> 4096x4096 from the existing 512 renders (no re-render).
Same layout/contract as pack_atlas.py + pack_ncm.py (8x8, row-major from top-left, gutter 3 px -> 6, bleed 10 px -> 20, straight alpha),
same global light scale (computed exactly as before from the 2x box-downsampled renders, so channel levels are unchanged).
Thickness is a 256 map, upsampled bilinearly. Old 2048 files are NOT touched here (back them up first; see NOTES).
Venv python (numpy scipy PIL cv2).   python atlas4k.py spray|hull"""
import os, sys, numpy as np, cv2
from PIL import Image
from scipy import ndimage

KIND = sys.argv[1]
OUT, PREFIX = {"spray": (r"D:\FoilLabSprayBake", "FoilLabSprayClumps"), "hull": (r"D:\FoilLabHullRollBake", "FoilLabHullRoll")}[KIND]
RES = r"C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp\Assets\FoilLab\Resources"
NFR, CELL, GUT, BLEED = 64, 512, 6, 20
LIGHTS = ["right", "left", "top", "bottom", "back", "front"]
load = lambda f, n: np.load(f"{OUT}/render/f{f:02d}_{n}.npy")
def down2(x): return x.reshape(256, 2, 256, 2, -1).mean((1, 3))

# pass 1: global light scale (old definition) + thickness max
vals, tmax = [], 0.0
for f in range(NFR):
    for n in LIGHTS:
        d = down2(load(f, n)); m = d[..., 3] > 0.5
        if m.any(): vals.append((d[..., :3].mean(-1) / d[..., 3].clip(1e-4))[m])
    tmax = max(tmax, float(np.load(f"{OUT}/thick/f{f:02d}.npy").max()))
scale = 1.0 / np.percentile(np.concatenate(vals), 99.5); del vals
print("light scale", scale, "thickness max (m)", tmax)

border = np.ones((CELL, CELL), bool); border[GUT:-GUT, GUT:-GUT] = False
def bleed(rgb, hole, k):
    if hole.any() and (~hole).any():
        dist, idx = ndimage.distance_transform_edt(hole, return_indices=True)
        rgb = rgb[idx[0], idx[1]]
        rgb = np.where((dist < k)[..., None], rgb, 0)
    return rgb
u8 = lambda x: (np.clip(x, 0, 1) * 255 + 0.5).astype(np.uint8)
S = CELL * 8
A1, A2, A3 = (np.zeros((S, S, 4), np.uint8) for _ in range(3))
for f in range(NFR):
    d = {n: load(f, n) for n in LIGHTS}
    a = np.mean([d[n][..., 3] for n in LIGHTS], 0)
    al = np.where(border, 0, a)
    hole = al < 0.02
    ch = {}
    for n in LIGHTS:
        rgb = np.clip(d[n][..., :3] / np.maximum(d[n][..., 3:4], 1e-4) * scale, 0, 1)
        ch[n] = bleed(rgb, hole, BLEED).mean(-1)
    th = np.load(f"{OUT}/thick/f{f:02d}.npy").T[::-1].astype(np.float32)
    th = cv2.resize(np.ascontiguousarray(th), (CELL, CELL), interpolation=cv2.INTER_LINEAR)
    thk = np.where(border, 0, np.clip(th / tmax, 0, 1))
    al8 = u8(al)
    # NCM (renders already 512): premultiplied -> straight, bleed 20 px, A = RLT alpha byte for byte
    px = load(f, "ncm"); an = px[..., 3]; rgb = px[..., :3] / np.maximum(an[..., None], 1e-4)
    nrgb = np.clip(bleed(rgb, an <= 0.05, BLEED), 0, 1)
    r, c = divmod(f, 8); sl = (slice(r * CELL, (r + 1) * CELL), slice(c * CELL, (c + 1) * CELL))
    A1[sl] = u8(np.stack([ch["right"], ch["left"], ch["top"], al], -1)); A1[sl][..., 3] = al8
    A2[sl] = u8(np.stack([ch["bottom"], ch["back"], ch["front"], thk], -1))
    A3[sl] = np.concatenate([u8(nrgb), al8[..., None]], -1)
for s, A in (("RLT", A1), ("BBF", A2), ("NCM", A3)):
    Image.fromarray(A, "RGBA").save(f"{RES}/{PREFIX}_{s}.png", optimize=False)
print("wrote 3 atlases", S)

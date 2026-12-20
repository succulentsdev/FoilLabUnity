"""NCM atlas: pack the per-frame normal/clear-mask renders into <prefix>_NCM.png (2048x2048, 8x8 cells of 256, linear 8-bit RGBA) + .meta + ncm_preview.png.
R,G camera-space normal x/y * 0.5 + 0.5; B clear-water mask (1 = clear, 0 = white foam); A = the RLT atlas alpha (copied byte for byte).
Same 10 px colour bleed into the transparent surround as the lit atlases. System python (numpy, scipy, PIL).   python pack_ncm.py spray|hull"""
import os, re, sys, uuid, numpy as np
from PIL import Image
from scipy import ndimage

KIND = sys.argv[1]
OUT, PREFIX = {"spray": (r"D:\FoilLabSprayBake", "FoilLabSprayClumps"), "hull": (r"D:\FoilLabHullRollBake", "FoilLabHullRoll")}[KIND]
RES_DIR = r"C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp\Assets\FoilLab\Resources"
NFR, CELL = 64, 256
rlt = np.asarray(Image.open(os.path.join(RES_DIR, f"{PREFIX}_RLT.png")).convert("RGBA"))
A = np.zeros((2048, 2048, 4), np.uint8)
stats = []
for f in range(NFR):
    r, c = divmod(f, 8)
    sl = (slice(r * CELL, (r + 1) * CELL), slice(c * CELL, (c + 1) * CELL))
    al8 = rlt[sl][..., 3]
    p = f"{OUT}/render/f{f:02d}_ncm.npy"
    if os.path.exists(p):
        px = np.load(p)
        k = px.shape[0] // CELL
        px = px.reshape(CELL, k, CELL, k, 4).mean((1, 3))           # premultiplied box downsample
        a = px[..., 3]
        rgb = px[..., :3] / np.maximum(a[..., None], 1e-4)
        valid = a > 0.05
        hole = ~valid
        if valid.any():
            dist, idx = ndimage.distance_transform_edt(hole, return_indices=True)
            rgb = rgb[idx[0], idx[1]]
            rgb = np.where((dist < 10)[..., None], rgb, 0)
        else:
            rgb = np.zeros_like(rgb)
        rgb = np.clip(rgb, 0, 1)
    else:
        rgb = np.zeros((CELL, CELL, 3), np.float32)
    cell = np.concatenate([(rgb * 255 + 0.5).astype(np.uint8), al8[..., None]], -1)
    A[sl] = cell
    cov = al8 > 127
    if cov.any():
        stats.append((f, float(cell[..., 2][cov].mean() / 255), float((cell[..., 2] * (al8 / 255.0)).sum() / 255 / (al8 / 255.0).sum()), int(cov.sum())))
out_png = os.path.join(RES_DIR, f"{PREFIX}_NCM.png")
Image.fromarray(A, "RGBA").save(out_png)
src_meta = open(os.path.join(RES_DIR, f"{PREFIX}_RLT.png.meta")).read()
mp = out_png + ".meta"
if not os.path.exists(mp):
    open(mp, "w", newline="\n").write(re.sub(r"guid: [0-9a-f]{32}", "guid: " + uuid.uuid4().hex, src_meta, count=1))

# stats + preview of the B channel
cov_all = A[..., 3] > 127
meanB = A[..., 2][cov_all].mean() / 255
wB = (A[..., 2] / 255.0 * (A[..., 3] / 255.0)).sum() / (A[..., 3] / 255.0).sum()
dl = os.path.join(OUT, "deliver"); os.makedirs(dl, exist_ok=True)
with open(os.path.join(dl, "ncm_stats.txt"), "w") as fh:
    fh.write(f"mean B over covered pixels (A>0.5): {meanB:.4f}   alpha-weighted: {wB:.4f}   covered px: {int(cov_all.sum())}\n")
    for f, m, w, n in stats: fh.write(f"frame {f:02d} meanB {m:.3f} wB {w:.3f} px {n}\n")
a = A[..., 3:] / 255.0
b = A[..., 2:3] / 255.0
img = np.repeat(b, 3, -1) * a + (1 - a) * 0.12
Image.fromarray((np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8)).save(os.path.join(dl, "ncm_preview.png"))
print(f"wrote {out_png}  mean B (covered) {meanB:.3f}, alpha-weighted {wB:.3f}")

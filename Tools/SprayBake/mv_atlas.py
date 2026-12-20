"""Motion atlas <prefix>_MV.png (4096x4096, 8x8 cells of 512, linear 8-bit RGBA) from the packed RLT/BBF atlases.
RG = forward optical flow frame f -> f+1 in CELL UV units (1 = one cell width), x right, y UP, encoded 0.5 + flow/(2*0.125) (+-0.125 cell/frame).
Hull roll: frame 63 -> 0 wraps. Spray: last frame -> zero flow.  B = 1, A = RLT alpha.
Flow: OpenCV Farneback on an alpha+luminance feature image of the six-way-summed frame; filled into transparent pixels by nearest-covered fill, then lightly smoothed.
Venv python (numpy scipy PIL cv2).   python mv_atlas.py spray|hull   (writes <OUT>/deliver/mv_stats.txt)"""
import os, sys, uuid, re, numpy as np, cv2
from PIL import Image
from scipy import ndimage

KIND = sys.argv[1]
OUT, PREFIX, WRAP = {"spray": (r"D:\FoilLabSprayBake", "FoilLabSprayClumps", False), "hull": (r"D:\FoilLabHullRollBake", "FoilLabHullRoll", True)}[KIND]
RES = r"C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp\Assets\FoilLab\Resources"
NFR, CELL, RNG = 64, 512, 0.125
rlt = np.asarray(Image.open(f"{RES}/{PREFIX}_RLT.png").convert("RGBA"))
bbf = np.asarray(Image.open(f"{RES}/{PREFIX}_BBF.png").convert("RGBA"))
def cellsl(f): r, c = divmod(f, 8); return (slice(r * CELL, (r + 1) * CELL), slice(c * CELL, (c + 1) * CELL))
def feature(f):
    s = cellsl(f); a = rlt[s][..., 3] / 255.0
    lum = (rlt[s][..., :3].sum(-1) + bbf[s][..., :3].sum(-1)) / (6 * 255.0)
    return a, np.clip(a * (0.35 + 0.65 * np.clip(lum * 1.2, 0, 1)), 0, 1)
feats = [feature(f) for f in range(NFR)]
g8 = [(g * 255 + 0.5).astype(np.uint8) for _, g in feats]
def farneback(a, b):
    return cv2.calcOpticalFlowFarneback(a, b, None, 0.5, 6, 25, 5, 7, 1.5, 0)
def fill(flow, alpha):
    cov = alpha > 0.05
    if not cov.any(): return np.zeros_like(flow)
    cov = ndimage.binary_opening(cov, iterations=1) | (alpha > 0.5)
    _, idx = ndimage.distance_transform_edt(~cov, return_indices=True)
    fl = flow[idx[0], idx[1]]
    return cv2.GaussianBlur(fl, (0, 0), 2.0)
A = np.zeros((CELL * 8, CELL * 8, 4), np.uint8)
mags, err0, err1, lowcov = [], [], [], 0
def warp_back(img, fl):   # sample img at (x - fl): predicts the next frame from this frame's forward flow
    H, W = img.shape[:2]
    X, Y = np.meshgrid(np.arange(W, dtype=np.float32), np.arange(H, dtype=np.float32))
    return cv2.remap(img, X - fl[..., 0], Y - fl[..., 1], cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
for f in range(NFR):
    s = cellsl(f); a = feats[f][0]
    n = f + 1
    if n >= NFR and not WRAP:
        fl = np.zeros((CELL, CELL, 2), np.float32)
    else:
        n %= NFR
        fl = fill(farneback(g8[f], g8[n]), np.maximum(a, feats[n][0]))   # px, x right, y down
    # encode in cell-UV, y up
    uv = np.stack([fl[..., 0] / CELL, -fl[..., 1] / CELL], -1)
    cov = a > 0.5
    if cov.any(): mags.append(np.hypot(uv[..., 0], uv[..., 1])[cov])
    enc = np.clip(0.5 + uv / (2 * RNG), 0, 1)
    q = (enc * 255 + 0.5).astype(np.uint8)
    A[s][..., 0] = q[..., 0]; A[s][..., 1] = q[..., 1]; A[s][..., 2] = 255; A[s][..., 3] = rlt[s][..., 3]
    # validation with the DECODED (quantised) flow
    dec = (q.astype(np.float32) / 255 - 0.5) * 2 * RNG
    dfl = np.stack([dec[..., 0] * CELL, -dec[..., 1] * CELL], -1)
    if not (n >= NFR and not WRAP) and f + 1 < NFR + (1 if WRAP else 0):
        gA, gB = feats[f][1], feats[n][1]
        m = (feats[f][0] > 0.05) | (feats[n][0] > 0.05)
        err0.append(np.abs(gA - gB)[m].mean()); err1.append(np.abs(warp_back(gA, dfl) - gB)[m].mean())
Image.fromarray(A, "RGBA").save(f"{RES}/{PREFIX}_MV.png")
m = np.concatenate(mags); p99 = np.percentile(m, 99) ; pmax = m.max()
clip = (m > RNG).mean()
txt = (f"{KIND}: |flow| (cell UV/frame, covered px) mean {m.mean():.4f} p50 {np.percentile(m,50):.4f} p99 {p99:.4f} p99.9 {np.percentile(m,99.9):.4f} max {pmax:.4f}; "
       f"fraction > range {RNG}: {clip*100:.3f}%\n"
       f"validation (mean abs err on alpha/lum feature, pixels covered in either frame): f vs f+1 {np.mean(err0):.4f}  warp(f,flow) vs f+1 {np.mean(err1):.4f}  ratio {np.mean(err1)/np.mean(err0):.3f}\n")
print(txt)
os.makedirs(f"{OUT}/deliver", exist_ok=True); open(f"{OUT}/deliver/mv_stats.txt", "w").write(txt)
mp = f"{RES}/{PREFIX}_MV.png.meta"
if not os.path.exists(mp):
    src = open(f"{RES}/{PREFIX}_NCM.png.meta").read()
    open(mp, "w", newline="\n").write(re.sub(r"guid: [0-9a-f]{32}", "guid: " + uuid.uuid4().hex, src, count=1))

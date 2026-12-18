"""Fills the CDA waterfront canopy the lidar tree detector under-counts -> StreamingAssets/landmarks/cda-astra/cda-astra-canopy.bytes (CdaAstra.Scatter
draws it with the scatter). Run with system python after export_cda_astra.py:

  python -I Tools/VenueBake/cda_canopy_fill.py

Why: the pipeline's tree tops (5 m local maxima of the 1 m CHM) merge touching crowns, so a dense stand like the NIC point gets ~1 tree per 100 m^2
of canopy where the photos show ~1 per 35 m^2. This Poisson-disc samples the canopy itself (CHM > 7 m, rough, not water, within SHORE_M of the lake)
at CROWN_M spacing, skipping any spot within KEEP_M of an existing scatter tree. Same FLAT format as cda-astra-scatter.bytes (web-frame x, z, height m,
yaw rad, variant 0 conifer / 1 broadleaf by ortho brightness like the pipeline)."""
import json, math, struct, sys
from pathlib import Path
import numpy as np
from scipy import ndimage as ndi
from scipy.spatial import cKDTree
from PIL import Image

Image.MAX_IMAGE_PIXELS = None
ROOT = Path(__file__).resolve().parents[2]
PROC = Path(r"C:\Users\Grant\Desktop\CDABlenderProject\data\processed")
OUT = ROOT / "Assets" / "StreamingAssets" / "landmarks" / "cda-astra"
CROWN_M, KEEP_M, SHORE_M, MIN_H, COVER_M = 5.2, 4.2, 650.0, 7.0, 30.0

man = json.loads((OUT / "cda-astra.json").read_text()); A = man["affine"]
def web(E, N): return A["a"] * E + A["b"] * N + A["tx"], A["c"] * E + A["d"] * N + A["tz"]

L = np.load(PROC / "core_lidar.npz"); chm = L["dsm"] - L["ground"]; H, W = chm.shape   # 1 m, row 0 = N +2000, col 0 = E -2000
meta = json.loads((PROC / "core_meta.json").read_text()); wm = np.load(PROC / "core_water.npz")["mask"]
ri = np.clip(np.round((np.arange(H) + 0.5) / meta["cy"]).astype(int), 0, meta["ny"] - 1); ci = np.clip(np.round((np.arange(W) + 0.5) / meta["cx"]).astype(int), 0, meta["nx"] - 1)
water = wm[np.ix_(ri, ci)]
shore = ndi.distance_transform_edt(~water) < SHORE_M
rough = ndi.generic_filter(chm, np.std, size=3) if False else np.sqrt(np.maximum(ndi.uniform_filter(chm * chm, 3) - ndi.uniform_filter(chm, 3) ** 2, 0))
# building footprints (pipeline buildings.json: OSM + Overture + lidar, local E/N) + the west / east waterfront models, dilated: roof edges read as crowns
from PIL import ImageDraw
bimg = Image.new("L", (W, H), 0); dr = ImageDraw.Draw(bimg)
for bd in json.loads((PROC / "buildings.json").read_text()):
    pts = [(e + 2000, 2000 - n) for e, n in bd["pts"]]
    if len(pts) >= 3: dr.polygon(pts, fill=255)
bmask = ndi.binary_dilation(np.asarray(bimg) > 0, iterations=4)
cand = (chm > MIN_H) & ~bmask & (rough > 0.7) & ~ndi.binary_dilation(water, iterations=3) & shore
print("canopy cells", int(cand.sum()))

# existing scatter (web frame)
b = (OUT / "cda-astra-scatter.bytes").read_bytes(); n = struct.unpack("<I", b[8:12])[0]
S = np.frombuffer(b[12:12 + n * 20], dtype=np.dtype([("x", "<f4"), ("z", "<f4"), ("h", "<f4"), ("r", "<f4"), ("v", "<u4")]))
keep_tree = cKDTree(np.c_[S["x"], S["z"]] / 0.7)   # compare in real metres

# Poisson-disc by dart throwing on a shuffled candidate list against a grid
rng = np.random.default_rng(20261218)
rr, cc = np.nonzero(cand); order = rng.permutation(len(rr)); rr, cc = rr[order], cc[order]
E = -2000 + cc + rng.uniform(0, 1, len(cc)); N = 2000 - rr - rng.uniform(0, 1, len(rr))
wx, wz = web(E, N)
dist = keep_tree.query(np.c_[wx, wz] / 0.7, distance_upper_bound=COVER_M)[0]
near_existing = (dist < KEEP_M) | ~(dist < COVER_M)   # too close to a scatter tree, or outside the scatter's coverage (the bake forest plants there)
g = {}; pick = []
for i in np.nonzero(~near_existing)[0]:
    k = (int(E[i] // CROWN_M), int(N[i] // CROWN_M)); ok = True
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            for j in g.get((k[0] + dx, k[1] + dy), ()):
                if (E[j] - E[i]) ** 2 + (N[j] - N[i]) ** 2 < CROWN_M * CROWN_M: ok = False; break
            if not ok: break
        if not ok: break
    if ok: g.setdefault(k, []).append(i); pick.append(i)
pick = np.array(pick, int)
hmax = ndi.maximum_filter(chm, size=3)
h = np.clip(hmax[rr[pick], cc[pick]] * rng.uniform(0.9, 1.0, len(pick)), MIN_H, 45.0)
rgb = np.asarray(Image.open(PROC / "core_texture.png").convert("RGB").resize((W, H), Image.BOX), dtype=np.float32)
bright = ndi.uniform_filter(rgb.mean(2), 3)[rr[pick], cc[pick]]
var = ((bright > 1.12 * np.median(bright)) & (h < 25)).astype(np.uint32)
rot = rng.uniform(0, 2 * math.pi, len(pick)).astype(np.float32)
rec = np.zeros(len(pick), dtype=S.dtype); rec["x"], rec["z"], rec["h"], rec["r"], rec["v"] = wx[pick], wz[pick], h, rot, var
with open(OUT / "cda-astra-canopy.bytes", "wb") as f:
    f.write(b"FLAT"); f.write(struct.pack("<II", 1, len(rec))); f.write(rec.tobytes())
print("canopy fill", len(rec), "trees (existing scatter", n, ") variants", np.bincount(var, minlength=2).tolist(), "median h", float(np.median(h)))
if "--plot" in sys.argv:
    import matplotlib; matplotlib.use("Agg"); import matplotlib.pyplot as plt
    fig, ax = plt.subplots(figsize=(10, 7)); ax.scatter(S["x"], S["z"], s=0.3, c="g", label="scatter"); ax.scatter(rec["x"], rec["z"], s=0.3, c="r", label="fill")
    ax.set_xlim(-200, 900); ax.set_ylim(-150, -650); ax.set_aspect("equal"); ax.legend(); fig.savefig(ROOT / "ArtSource" / "captures" / "cda-trees" / "canopy_fill_nic.png", dpi=150)

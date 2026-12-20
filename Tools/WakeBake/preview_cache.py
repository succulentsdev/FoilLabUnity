# preview_cache.py - render a wake cache (.bytes, format v1 or v2) as a straight trail: top-down + side elevation.
#   python -I Tools/WakeBake/preview_cache.py Assets/StreamingAssets/wake/hobie16_u45.bytes D:/FoilLabWakeBake/preview_v2
# Lays cells of cellLen along -x from the stern (cell n holds age n*cellLen/speed, negative = hull alongside),
# each drawing its age bin, like WakeBakePlayback (ageing/fade simplified away). Writes <name>_top.png (100 px/m)
# and <name>_side.png (x vs z, 100 px/m along, 400 px/m vertical = 4x exaggeration). Prints z percentiles per kind.
import numpy as np, struct, sys, os
from PIL import Image, ImageDraw

src, outdir = sys.argv[1], sys.argv[2]
os.makedirs(outdir, exist_ok=True)
b = open(src, "rb").read()
assert b[:4] == b"FLWK"
ver, U, CELL, DT, TAU, YH, ZMIN, ZR, NX, NA, NP = struct.unpack_from("<I7f3I", b, 4)
off = 4 + struct.calcsize("<I7f3I")
table = np.frombuffer(b, "<u4", NA * NX + 1, off); off += 4 * (NA * NX + 1)
raw = np.frombuffer(b, "<u2", NP * 4, off).reshape(NP, 4)
if ver == 1:
    kind = (raw[:, 3] >> 15).astype(np.int64) * 2          # v1: bit15 = spray -> kind 2
else:
    kind = (raw[:, 3] >> 14).astype(np.int64)
name = os.path.splitext(os.path.basename(src))[0]
PPM, PPZ = 100, 400
n_lo, n_hi = int(np.floor(TAU * U / CELL)), int(np.ceil((TAU + NA * DT) * U / CELL))
X, Y, Z, K, AGE = [], [], [], [], []
for n in range(n_lo, n_hi):
    age = n * CELL / U
    k = int(np.floor((age - TAU) / DT))
    if k < 0 or k >= NA: continue
    s, e = table[k * NX + n % NX], table[k * NX + n % NX + 1]
    if e <= s: continue
    r = raw[s:e]
    X.append(-(n + 1) * CELL + r[:, 0] / 65535.0 * CELL)
    Y.append((r[:, 1] / 65535.0 * 2 - 1) * YH)
    Z.append(ZMIN + r[:, 2] / 65535.0 * ZR)
    K.append(kind[s:e]); AGE.append(np.full(e - s, age))
X, Y, Z, K, AGE = map(np.concatenate, (X, Y, Z, K, AGE))
print("%s v%d speed %.2f points laid %d" % (name, ver, U, len(X)))
for lab, sel in (("alongside (age<0)", AGE < 0), ("wake (age>0)", AGE >= 0)):
    for ki, kn in enumerate(("foam", "bubble", "spray")):
        s = sel & (K == ki)
        if s.sum() == 0: print("  %-18s %-6s n=0" % (lab, kn)); continue
        p = np.percentile(Z[s], [1, 10, 50, 90, 99])
        print("  %-18s %-6s n=%8d z p1/10/50/90/99 = %s" % (lab, kn, s.sum(), " ".join("%.3f" % v for v in p)))
COL = np.array([[255, 255, 255], [60, 220, 255], [255, 220, 40]], np.uint8)
x0 = X.min()
W = int((X.max() - x0) * PPM) + 20
order = np.argsort(K, kind="stable")        # foam first, spray on top
px = ((X - x0) * PPM).astype(int) + 10
img = np.zeros((int(2 * YH * PPM) + 40, W, 3), np.uint8)
py = ((Y + YH) * PPM).astype(int) + 20
img[py[order], (W - 1 - px)[order]] = COL[K[order]]         # +x (bow) to the right: flip so trail runs left
img = img[::-1] if False else img
im = Image.fromarray(img); d = ImageDraw.Draw(im)
d.text((6, 4), "%s top-down 100 px/m  white=foam cyan=bubble yellow=spray  bow at left, stern x=0 at %.1f m" % (name, -x0), fill=(255, 255, 255))
im.save(os.path.join(outdir, name + "_top.png"))
H = int(ZR * PPZ) + 40
img = np.zeros((H, W, 3), np.uint8)
pz = H - 20 - ((Z - ZMIN) * PPZ).astype(int)
img[pz[order], (W - 1 - px)[order]] = COL[K[order]]
im = Image.fromarray(img); d = ImageDraw.Draw(im)
y0 = H - 20 - int((0 - ZMIN) * PPZ)
d.line([(0, y0), (W, y0)], fill=(70, 70, 255))
d.text((6, 4), "%s side elevation, vertical x4 exaggeration (400 px/m vs 100 px/m), blue line = still water z=0, z %.2f..%.2f" % (name, ZMIN, ZMIN + ZR), fill=(255, 255, 255))
im.save(os.path.join(outdir, name + "_side.png"))

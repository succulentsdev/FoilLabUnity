# make_wake_cache.py - turn bake_hull_wake.py's points.npz into the binary wake cache Unity plays back.
#
#   python -I Tools/WakeBake/make_wake_cache.py D:/FoilLabWakeBake/u45 Assets/StreamingAssets/wake/hobie16_u45.bytes
#       [cell=0.125] [--hull D:/FoilLabWakeBake/u45_hull] [--hull-tau 0.15] [--cap-scale 1.0]
#
# The simulation is a hull running at constant speed U through still water, so every point of foam can be
# described as "x metres along the track, y to the side, z up, AGE seconds after the stern passed that x"
# (age < 0: the hull is still alongside, i.e. bow-wave and hull-side foam). Each simulated frame holds every x
# of the recorded slab at a different age; this script re-sorts all frames into bins of constant age, and
# within a bin into cells along the track. Unity then lays the same cells along the real boat's path and, for
# each cell, draws the bin matching the time since the stern passed it. The slab repeats every `slab` metres.
#
# File (format version 2):
#       'FLWK' u32 version(2) | f32 speed cellLen dtAge tauMin yHalf zMin zRange | u32 nx nAge nPoints |
#       u32 table[nAge*nx + 1] (start of each (age bin, cell), last = nPoints) |
#       per point 4 x u16: x in cell, y, z, tag
#   x in cell = fraction of cellLen (0..65535); y = (y/yHalf*0.5+0.5)*65535; z = (z-zMin)/zRange*65535.
#   Version 2 tag: bits 15..14 = kind (0 foam, 1 bubble, 2 spray), bits 13..0 = stable seed (3 cm water cell hash).
#   (Version 1 had: bit 15 = spray, bits 14..0 = seed; no bubbles; z range -0.1..0.5, foam under -0.06 dropped.)
#   Version 2 z range: zMin -0.25, zRange 0.75 => z covers -0.25..+0.50 m; points below -0.25 are dropped.
#
# --hull DIR: a second bake of the SAME speed recorded at finer resolution for the water alongside the hull.
#   Points with age < --hull-tau (default 0.15 s) come ONLY from the hull folder, points with age >= hull-tau ONLY
#   from the main folder. Each folder's ages use its own meta (x0, xs, fps). Output tauMin = min of both, nAge
#   covers both, bins use the main folder's dt and CELL. The hull slab (length P_h) is mapped to the main slab
#   (length P, nx cells) by tiling: a hull point at xr (0 <= xr < P_h) is emitted at xr + k*P_h for k = 0.. while
#   xr + k*P_h < P (one copy when P_h >= P). --cap-scale multiplies the density cap (lower it for a smaller file).
import numpy as np, json, sys, struct, os

args = [a for a in sys.argv[1:]]
def opt(name, default, cast=float):
    if name in args:
        i = args.index(name); v = cast(args[i + 1]); del args[i:i + 2]; return v
    return default
HULL = opt("--hull", None, str)
HULL_TAU = opt("--hull-tau", 0.15)
CAP_SCALE = opt("--cap-scale", 1.0)
src, dst = args[0], args[1]
CELL = float(args[2]) if len(args) > 2 else 0.125

def load(folder):
    m = json.load(open(os.path.join(folder, "meta.json")))
    return m, np.load(os.path.join(folder, "points.npz"))

m, z = load(src)
mh = zh = None
if HULL:
    mh, zh = load(HULL)
    assert abs(mh["speed"] - m["speed"]) <= 0.01 * m["speed"], "hull bake speed differs from main"
U, FPS, P, XS, X0 = m["speed"], m["fps"], m["slab"], m["xs"], m["x0"]
dt = 1.0 / FPS
tau_min = -(XS - X0) / U
max_age = m["age"]
if mh:
    tau_min = min(tau_min, -(mh["xs"] - mh["x0"]) / U)
    max_age = max(max_age, mh["age"])
n_age = int(np.floor((max_age - tau_min) / dt))
nx = int(round(P / CELL))
Y_HALF, Z_MIN, Z_RANGE = 1.3, -0.25, 0.75
KIND = {"FOAM": 0, "BUBBLE": 1, "SPRAY": 2}

def collect(meta, npz, age_lo, age_hi, tile):
    """Binned points (k*nx+j, xfrac, y, z, tag) of one folder with age_lo <= age < age_hi, as an (n,5) int32."""
    fps, xs, x0, p = meta["fps"], meta["xs"], meta["x0"], meta["slab"]
    fdt = 1.0 / fps
    out = []
    for key in npz.files:
        kind, f = key.split("_")
        if kind not in KIND: continue
        a = npz[key]
        if not len(a): continue
        t = (int(f) - 1) * fdt
        x, y, h = a[:, 0], a[:, 1], a[:, 2]
        age = t - (x - x0) / U
        xr0 = x - xs
        ok = (age >= age_lo) & (age < age_hi) & (np.abs(y) < Y_HALF) & (h >= Z_MIN) & (xr0 >= 0) & (xr0 < p)
        if not ok.any(): continue
        age, xr0, y, h = age[ok], xr0[ok], y[ok], h[ok]
        k = np.floor((age - tau_min) / dt).astype(np.int64)
        good = (k >= 0) & (k < n_age)
        age, xr0, y, h, k = age[good], xr0[good], y[good], h[good], k[good]
        for rep in range(int(np.ceil(P / p)) if tile else 1):
            xr = xr0 + rep * p
            s = xr < P
            if not s.any(): continue
            xr_, y_, h_, k_ = xr[s], y[s], h[s], k[s]
            j = np.floor(xr_ / CELL).astype(np.int64)
            j = np.clip(j, 0, nx - 1)
            # stable-ish seed: the 3 cm water cell the grain sits in (so it keeps its seed while it stays put)
            gx, gy = np.floor((xr_ + xs) / 0.03).astype(np.int64), np.floor((y_ + 4) / 0.03).astype(np.int64)
            seed = ((gx * 73856093) ^ (gy * 19349663)) & 0x3fff
            tag = seed | (KIND[kind] << 14)
            out.append(np.stack([k_ * nx + j,
                                 np.clip((xr_ - j * CELL) / CELL * 65535, 0, 65535).astype(np.int64),
                                 np.clip((y_ / Y_HALF * 0.5 + 0.5) * 65535, 0, 65535).astype(np.int64),
                                 np.clip((h_ - Z_MIN) / Z_RANGE * 65535, 0, 65535).astype(np.int64), tag], 1).astype(np.int32))
    return np.concatenate(out) if out else np.zeros((0, 5), np.int32)

if mh:
    pts = np.concatenate([collect(mh, zh, -1e9, HULL_TAU, True), collect(m, z, HULL_TAU, 1e9, False)])
else:
    pts = collect(m, z, -1e9, 1e9, False)
# Density cap: Unity's pool gives each hull about 250,000 grains for its whole visible trail (baked age plus the
# 3.5 s fade-out), so the cap per metre depends on the speed. Points have no identity between frames, so a
# denser bake cannot be thinned at random per frame (a different subset every frame is static noise). Instead
# a fixed 5 mm mosaic in the water decides: a grain is kept while it sits in a "kept" tile. That is fine
# enough to keep the filaments, and slow foam keeps the same grains for several frames.
CAP = 250000.0 / (U * (m["age"] + 3.5)) * P * CAP_SCALE
per = len(pts) / max(1, n_age - int((XS - X0 - m['hull_length']) / U / dt) - int(m['hull_length'] / U / dt) // 2)   # bins that actually hold foam
if per > CAP:
    print("WARNING: %.0f points per age bin, thinning to about %.0f (cap scale %.2f)" % (per, CAP, CAP_SCALE))
    xa = (pts[:, 0] % nx) * CELL + pts[:, 1] / 65535.0 * CELL
    ya = (pts[:, 2] / 65535.0 * 2 - 1) * Y_HALF
    tx, ty = np.floor(xa / 0.005).astype(np.int64), np.floor((ya + 4) / 0.005).astype(np.int64)
    hsh = (tx.astype(np.uint64) * np.uint64(0x9E3779B97F4A7C15)) ^ (ty.astype(np.uint64) * np.uint64(0xC2B2AE3D27D4EB4F))
    hsh ^= hsh >> np.uint64(29); hsh *= np.uint64(0xBF58476D1CE4E5B9); hsh ^= hsh >> np.uint64(32)   # splitmix finaliser: no lattice
    hsh = (hsh & np.uint64(0xffff)).astype(np.int64)
    pts = pts[hsh < 65536 * CAP / per]
pts = pts[np.argsort(pts[:, 0], kind="stable")]
table = np.searchsorted(pts[:, 0], np.arange(n_age * nx + 1)).astype(np.uint32)
per_bin = np.diff(table[::nx])
print("speed %.2f  bins %d x %d cells  points %d  per age bin: min %d median %d max %d  (%.0f per metre of track)"
      % (U, n_age, nx, len(pts), per_bin.min(), np.median(per_bin), per_bin.max(), np.median(per_bin) / P))
kinds = (pts[:, 4] >> 14) & 3
print("by kind: foam %d  bubble %d  spray %d" % tuple(int((kinds == i).sum()) for i in range(3)))
os.makedirs(os.path.dirname(os.path.abspath(dst)), exist_ok=True)
with open(dst, "wb") as fh:
    fh.write(b"FLWK" + struct.pack("<I7f3I", 2, U, CELL, dt, tau_min, Y_HALF, Z_MIN, Z_RANGE, nx, n_age, len(pts)))
    fh.write(table.tobytes())
    fh.write(pts[:, 1:].astype("<u2").tobytes())
print("wrote", dst, "%.1f MB" % (os.path.getsize(dst) / 1e6))

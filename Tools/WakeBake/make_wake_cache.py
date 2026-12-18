# make_wake_cache.py - turn bake_hull_wake.py's points.npz into the binary wake cache Unity plays back.
#
#   python -I Tools/WakeBake/make_wake_cache.py D:/FoilLabWakeBake/u45 Assets/StreamingAssets/wake/hobie16_u45.bytes
#
# The simulation is a hull running at constant speed U through still water, so every point of foam can be
# described as "x metres along the track, y to the side, z up, AGE seconds after the stern passed that x"
# (age < 0: the hull is still alongside, i.e. bow-wave and hull-side foam). Each simulated frame holds every x
# of the recorded slab at a different age; this script re-sorts all frames into bins of constant age, and
# within a bin into cells along the track. Unity then lays the same cells along the real boat's path and, for
# each cell, draws the bin matching the time since the stern passed it. The slab repeats every `slab` metres.
#
# File: 'FLWK' u32 version(1) | f32 speed cellLen dtAge tauMin yHalf zMin zRange | u32 nx nAge nPoints |
#       u32 table[nAge*nx + 1] (start of each (age bin, cell), last = nPoints) |
#       per point 4 x u16: x in cell, y, z, tag (bit 15 = spray, low 15 bits = stable seed)
import numpy as np, json, sys, struct, os

src, dst = sys.argv[1], sys.argv[2]
CELL = float(sys.argv[3]) if len(sys.argv) > 3 else 0.125
m = json.load(open(os.path.join(src, "meta.json")))
z = np.load(os.path.join(src, "points.npz"))
U, FPS, P, XS, X0 = m["speed"], m["fps"], m["slab"], m["xs"], m["x0"]
dt = 1.0 / FPS
tau_min = -(XS - X0) / U
n_age = int(np.floor((m["age"] - tau_min) / dt))
nx = int(round(P / CELL))
Y_HALF, Z_MIN, Z_RANGE = 1.3, -0.1, 0.6

parts = []
for key in z.files:
    kind, f = key.split("_")
    if kind not in ("FOAM", "SPRAY"): continue
    a = z[key]
    if not len(a): continue
    t = (int(f) - 1) * dt
    x, y, h = a[:, 0], a[:, 1], a[:, 2]
    age = t - (x - X0) / U
    k = np.floor((age - tau_min) / dt).astype(np.int64)
    xr = x - XS
    j = np.floor(xr / CELL).astype(np.int64)
    ok = (k >= 0) & (k < n_age) & (j >= 0) & (j < nx) & (np.abs(y) < Y_HALF)
    if kind == "FOAM": ok &= h > -0.06            # foam under the surface is a bubble: not drawn as white
    if not ok.any(): continue
    k, j, xr, y, h = k[ok], j[ok], xr[ok], y[ok], h[ok]
    # stable-ish seed: the 3 cm water cell the grain sits in (so it keeps its seed while it stays put)
    gx, gy = np.floor((xr + XS) / 0.03).astype(np.int64), np.floor((y + 4) / 0.03).astype(np.int64)
    seed = ((gx * 73856093) ^ (gy * 19349663)) & 0x7fff
    tag = seed | (0x8000 if kind == "SPRAY" else 0)
    parts.append(np.stack([k * nx + j,
                           np.clip((xr - j * CELL) / CELL * 65535, 0, 65535).astype(np.int64),
                           np.clip((y / Y_HALF * 0.5 + 0.5) * 65535, 0, 65535).astype(np.int64),
                           np.clip((h - Z_MIN) / Z_RANGE * 65535, 0, 65535).astype(np.int64), tag], 1))
pts = np.concatenate(parts)
# Density cap: Unity's pool gives each hull about 250,000 grains for its whole visible trail (baked age plus the
# 3.5 s fade-out), so the cap per metre depends on the speed. Points have no identity between frames, so a
# denser bake cannot be thinned at random per frame (a different subset every frame is static noise). Instead
# a fixed 5 mm mosaic in the water decides: a grain is kept while it sits in a "kept" tile. That is fine
# enough to keep the filaments, and slow foam keeps the same grains for several frames.
CAP = 250000.0 / (U * (m["age"] + 3.5)) * P
per = len(pts) / max(1, n_age - int((XS - X0 - m['hull_length']) / U / dt) - int(m['hull_length'] / U / dt) // 2)   # bins that actually hold foam
if per > CAP:
    print("WARNING: %.0f points per age bin, thinning to about %.0f" % (per, CAP))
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
os.makedirs(os.path.dirname(os.path.abspath(dst)), exist_ok=True)
with open(dst, "wb") as fh:
    fh.write(b"FLWK" + struct.pack("<I7f3I", 1, U, CELL, dt, tau_min, Y_HALF, Z_MIN, Z_RANGE, nx, n_age, len(pts)))
    fh.write(table.tobytes())
    fh.write(pts[:, 1:].astype("<u2").tobytes())
print("wrote", dst, "%.1f MB" % (os.path.getsize(dst) / 1e6))

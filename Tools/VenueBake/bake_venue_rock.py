"""Bake per-pixel exposed-rock material maps from a venue's DEM levels (run bake_venue_dem.py first).

  python -I Tools/VenueBake/bake_venue_rock.py [venue ...] [--levels mid far]      (default: garda, mid + wide + far)

Writes Assets/FoilLab/Resources/TerrainMacro/<id>-<level>-rock.bytes (+ .meta; PNG, TextAsset). Same extent, size and pixel convention as that
level's DEM and macro map: pixel (i, j) centre = (-half + (i+.5)*px, -half + (j+.5)*px) geo m in the web frame, i along +x, j along +z. RGBA8:
  R  exposed-rock mask 0..1 (soft; the shader sharpens it). True cliff delineation from the DEM slope (fine slope, then a wall-scale test), stacked
     into tiers: an altitude phase (period 35-95 m, warped by low-frequency noise so the tiers dip gently) puts a LEDGE band (10-24 % of each tier)
     where the rock threshold rises ~10 deg, and any pixel whose slope relaxes below the wall's mean slope loses rock too, so tree-covered ledge
     stripes run along the contours across the walls. Above ~1700 m a.s.l. the threshold falls (bare crest, karst).
  G  scree / talus 0..1: rock pixels shed material that follows the steepest descent for ~90-310 m (longer below the biggest walls: the apron
     grows with the wall mass in 300 m), through ground of 14-40 deg, grading into forest by a patch noise; suppressed on ledge bands.
  B  rock tone: 0 weathered grey .. 0.5 normal .. 1 fresh warm scar. Most rock sits at 0.2-0.6 (large patches); scars are ~3.5 % of the rock,
     clustered (1.5 km cells), fall-line elongated (3D noise, vertical axis stretched 2.2x) and favoured on the biggest walls.
  A  streak potential 0..1: D8 flow accumulation (on the DEM plus a ~2 m rill noise so flow splits into rills) pulled up the face, log-scaled, only
     on steep rock, so the dark water streaks follow the real fall line and concentrate below gullies.
Water pixels: all zero. Levels: wide (21.5 m/px, render-only) lowers the slope threshold 3 deg, far (39 m/px) 6 deg, because their slopes are averaged (LEVEL_P).
"""
import io
import sys
import uuid
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import bake_venue_macro as M  # noqa: E402

LAKE_ASL = 65.0
# per level: DEM smoothing sigma (px), slope threshold (deg; lower where the px is coarser and slopes are averaged), min component px, min relief (m), scree steps, flow iterations
LEVEL_P = {"mid": dict(smooth=0.8, thr=50.0, size=40, rel=35.0, steps=45, flow=110),
           "wide": dict(smooth=0.6, thr=47.0, size=15, rel=55.0, steps=14, flow=60),
           "far": dict(smooth=0.5, thr=44.0, size=6, rel=80.0, steps=7, flow=36)}
OFFS = [(-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1)]


def _lattice(shape, seed, smooth):
    r = np.random.default_rng(seed).random(shape).astype(np.float32)
    return ndi.gaussian_filter(r, smooth, mode="wrap") if smooth else r


_LAT = {}


def noise2(X, Z, cell, seed):
    """Smooth value noise 0..1 anchored to geo metres (cell m features)."""
    k = (2, seed)
    if k not in _LAT:
        L = _lattice((256, 256), seed, 0.7); _LAT[k] = (L - L.min()) / (L.max() - L.min())
    return ndi.map_coordinates(_LAT[k], [(Z / cell) % 256, (X / cell) % 256], order=1, mode="grid-wrap").astype(np.float32)


def noise3(X, Z, Y, cell, ystretch, seed):
    k = (3, seed)
    if k not in _LAT:
        L = _lattice((64, 64, 64), seed, 0.7); _LAT[k] = (L - L.min()) / (L.max() - L.min())
    return ndi.map_coordinates(_LAT[k], [(Y / (cell * ystretch)) % 64, (Z / cell) % 64, (X / cell) % 64], order=1, mode="grid-wrap").astype(np.float32)


def ss(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)


def neighbour_index(h, up):
    """Flat index of the steepest-ascent (up=True) or steepest-descent neighbour, itself if none is higher / lower."""
    n = h.shape[0]
    best = np.zeros_like(h); idx = np.zeros(h.shape, np.int64); jj, ii = np.mgrid[0:n, 0:n]
    own = (jj * n + ii).astype(np.int64); idx[:] = own
    fill = -1e5 if up else 1e5
    for dx, dz in OFFS:
        nb = M.shifted(h, dx, dz, fill)
        d = ((nb - h) if up else (h - nb)) / np.hypot(dx, dz)
        better = d > best
        best = np.where(better, d, best)
        ni = np.clip(ii + dx, 0, n - 1); nj = np.clip(jj + dz, 0, n - 1)
        idx = np.where(better, nj * n + ni, idx)
    return idx


def rock_maps(vid, level):
    h, water = M.decode(vid, level)
    n = h.shape[0]; px = 2 * M.HALF[level] / n
    c = (-M.HALF[level] + (np.arange(n) + 0.5) * px).astype(np.float32); X, Z = np.meshgrid(c, c)
    alt = h + LAKE_ASL
    far = level == "far"
    P = LEVEL_P[level]
    land = ~water & (h > 0.5)
    hs = ndi.gaussian_filter(h, P["smooth"])
    gy, gx = np.gradient(hs, px)
    slope = np.degrees(np.arctan(np.hypot(gx, gy))).astype(np.float32)
    big = ndi.gaussian_filter(slope, max(45.0 / px, 1.0))   # wall-scale mean slope

    # --- R: rock with tiers and ledges (only the near-vertical tiers; 40-50 deg slopes stay forested)
    lap = ndi.laplace(ndi.gaussian_filter(hs, max(60.0 / px, 1.0))) / (px * px)
    curv = -lap * 60.0
    cs = max(float(np.percentile(np.abs(curv[land]), 98)), 1e-6)
    cv = np.clip(curv / cs, -1, 1)                                # + convex spur, - gully
    thr = P["thr"]
    thr = thr - 12.0 * ss(1500, 2050, alt)
    period = 35.0 + 60.0 * noise2(X, Z, 2600, 11)
    phase = alt / period + 0.9 * noise2(X, Z, 700, 12) + 0.35 * noise2(X, Z, 180, 13)   # gentle dip, undulating tiers
    f = phase - np.floor(phase)
    wl = (12.0 + 23.0 * noise2(X, Z, 420, 14)) / period                                    # ledge 12-35 m of height
    band = 1.0 - ss(wl * 0.8, wl, f)
    tid = np.floor(phase)
    allfor = (np.abs(np.sin(tid * 12.9898 + noise2(X, Z, 3000, 16) * 5.0) * 43758.5453) % 1.0) > 0.80   # some tiers entirely forested
    brk = ss(0.30, 0.55, noise2(X, Z, 140, 17) * 0.7 + noise2(X, Z, 45, 18) * 0.3)       # ledge broken along the contour
    ledge = np.maximum(band * brk, allfor.astype(np.float32))
    ledge = ndi.gaussian_filter(ledge.astype(np.float32), 1.0) * ss(28, 36, big)          # only on walls, no single-pixel lines
    relax = np.clip((0.78 * big - slope) / np.maximum(0.3 * big, 1.0), 0, 1) * ss(32, 38, big)
    dev = (noise2(X, Z, 75, 15) - 0.5) * 6.0 + 4.0 * np.maximum(cv, 0) - 12.0 * np.maximum(-cv, 0) - 8.0 * relax
    r = ss(thr - 4.0, thr + 4.0, slope + dev)
    r = r * (1.0 - ss(0.3, 0.7, ledge))
    r = ss(0.25, 0.75, ndi.gaussian_filter(r, 0.7))
    r = np.where(land, r, 0.0).astype(np.float32)
    # drop small components; keep a face only if it spans real vertical relief
    lab, nl = ndi.label(r > 0.5)
    if nl:
        idx = np.arange(1, nl + 1)
        size = ndi.sum(np.ones_like(r), lab, idx)
        rel = ndi.maximum(alt, lab, idx) - ndi.minimum(alt, lab, idx)
        keep = (size >= P["size"]) & (rel >= P["rel"])
        km = np.concatenate([[False], keep])[lab]
        r = np.where(km | ((r <= 0.5) & ndi.binary_dilation(km, iterations=2)), r, 0.0).astype(np.float32)
        wallh = np.concatenate([[0.0], np.where(keep, rel, 0.0)])[lab]
    else:
        wallh = np.zeros_like(r)
    wallh = ndi.maximum_filter(wallh, size=3).astype(np.float32)
    rk0 = r > 0.5

    # --- G: scree at the foot of walls taller than ~60 m and in couloir outlets, following the steepest descent
    wall = ndi.gaussian_filter(rk0.astype(np.float32), max(300.0 / px, 1.5))
    wall = np.clip(wall / 0.35, 0, 1)
    up = neighbour_index(hs, True).ravel()
    L = 70.0 + 160.0 * wall
    steps = P["steps"]
    stepd = px * 1.15
    dec = np.exp(-stepd / L).astype(np.float32)
    gate = ss(11, 18, slope)
    gully = np.maximum(-cv, 0) * ss(32, 42, slope) * 0.5                                     # couloirs feed outlets too
    g = (np.maximum(r * ss(55.0, 90.0, wallh), gully) * (0.5 + 0.5 * wall)).astype(np.float32)
    for k in range(steps):
        pull = g.ravel()[up].reshape(g.shape) * dec * gate
        g = np.maximum(g, pull)
        if k % 5 == 4: g = np.maximum(g, ndi.gaussian_filter(g, 1.4) * 1.05)
    ground = ss(13, 21, slope) * (1.0 - ss(37, 45, slope))
    patch = ss(0.20, 0.60, noise2(X, Z, 160, 21) * 0.6 + noise2(X, Z, 45, 22) * 0.4)
    g = g * ground * (1.0 - r) * (0.3 + 0.7 * patch) * (1.0 - 0.9 * ledge)
    g = ndi.gaussian_filter(np.clip(g * 1.5, 0, 1), 1.0)
    g = np.where(land, g, 0.0).astype(np.float32)

    # --- B: tone, scars
    nt = noise2(X, Z, 520, 31) * 0.6 + noise2(X, Z, 140, 32) * 0.4
    tone = np.clip(0.38 + (nt - 0.5) * 1.1 + (noise2(X, Z, 40, 33) - 0.5) * 0.3, 0.05, 0.62)
    rk = r > 0.5
    n3 = noise3(X, Z, alt, 120.0, 2.2, 41) * 0.65 + noise3(X, Z, alt, 45.0, 2.2, 42) * 0.35
    clus = ss(0.35, 0.65, noise2(X, Z, 1500, 43))
    n3 = n3 + 0.07 * wall + 0.10 * clus
    t3 = np.percentile(n3[rk], 96.5) if rk.sum() > 100 else 1.0                          # ~3 % of rock pixels
    scar = ss(t3 - 0.02, t3 + 0.03, n3)
    b = np.clip(tone + (0.92 - tone) * scar, 0, 1)

    # --- A: streak potential from flow accumulation
    hp = hs + (noise2(X, Z, 20, 51) - 0.5) * 4.0 + (noise2(X, Z, 55, 52) - 0.5) * 3.0
    down = neighbour_index(hp, False).ravel()
    sink = (water | ~land).ravel()
    own = np.arange(down.size); down = np.where(sink, own, down)
    flows = down != own
    acc = np.ones(down.size, np.float32)
    for k in range(P["flow"]):
        acc = 1.0 + np.bincount(down[flows], weights=acc[flows], minlength=down.size).astype(np.float32)
    acc = acc.reshape(h.shape)
    la = np.log2(np.maximum(acc, 1.0))
    a = ss(0.8, 4.2, la) * ss(36, 48, slope) * ss(0.1, 0.5, ndi.gaussian_filter(r, 1.0))
    a = np.where(land, a, 0.0)
    return r, g, b.astype(np.float32), a.astype(np.float32), px, slope


def bake(vid, level):
    r, g, b, a, px, slope = rock_maps(vid, level)
    n = r.shape[0]
    rgba = np.clip(np.round(np.stack([r, g, b, a], -1) * 255), 0, 255).astype(np.uint8)
    buf = io.BytesIO(); Image.fromarray(rgba, "RGBA").save(buf, "PNG", optimize=True)
    M.OUT.mkdir(parents=True, exist_ok=True)
    f = M.OUT / f"{vid}-{level}-rock.bytes"
    f.write_bytes(buf.getvalue())
    m = Path(str(f) + ".meta")
    if not m.exists(): m.write_text(M.META.format(g=uuid.uuid4().hex), newline="\n")
    print(f"  {level}: {n}px @ {px:.1f} m/px, {f.stat().st_size / 1e6:.2f} MB; rock {100 * (r > 0.5).mean():.2f}% of px, scree {100 * (g > 0.3).mean():.2f}%, "
          f"scar {100 * ((b > 0.75) & (r > 0.5)).sum() / max(1, (r > 0.5).sum()):.1f}% of rock, streak>0.3 {100 * (a > 0.3).mean():.2f}%")


if __name__ == "__main__":
    args = [x for x in sys.argv[1:] if not x.startswith("--")]
    levels = ["mid", "wide", "far"]
    if "--levels" in sys.argv:
        i = sys.argv.index("--levels"); levels = [x for x in sys.argv[i + 1:] if not x.startswith("--")]; args = [x for x in args if x not in levels]
    for vid in args or ["garda"]:
        print(vid)
        for lv in levels: bake(vid, lv)

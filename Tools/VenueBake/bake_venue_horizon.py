"""Bake terrain horizon maps (for soft, physically placed mountain self-shadows at any sun position) from a venue's DEM levels
(run bake_venue_dem.py first).

  python -I Tools/VenueBake/bake_venue_horizon.py [venue ...] [--levels mid far]      (default: garda, mid + far)

Writes Assets/FoilLab/Resources/TerrainMacro/<id>-<level>-horizon0..3.bytes (+ .meta, TextScriptImporter like the *-macro.bytes; PNGs imported as
TextAssets so Resources.Load works in player builds). Output grid: 1024 x 1024 per level over that level's DEM extent (mid +-8000 geo m =
15.6 m texels, far +-40000 geo m = 78 m texels); pixel (i, j) centre = (-half + (i+.5)*px, -half + (j+.5)*px) geo m in the web frame, i along +x,
j along +z (same convention as the DEM and macro PNGs, so the shader reuses the macro uv).
Per texel and per azimuth k = 0..15 (web frame: azimuth 0 = +x, increasing toward +z, az = k * 22.5 deg, direction (cos az, sin az) in (x, z)):
the maximum elevation angle of the terrain seen from the texel toward that azimuth, out to 25 km, seen from the texel's own ground height
(lake surface = 0, as baked in the DEM). Encoding: 8 bits of sin(angle) over [LO, HI] = [-0.10, 0.80]  (byte = round((s - LO) / (HI - LO) * 255),
step 0.0035 = 0.2 deg near the horizontal; angles above 53 deg clamp to 0.80, below -5.7 deg to -0.10). Four RGBA PNGs per level:
horizon<t> holds azimuths 4t..4t+3 in R, G, B, A (so decode: s = LO + byte/255 * (HI - LO)).
Earth curvature IS included: the terrain at distance d is dropped by d^2 / (2 * 6371 km) (49 m at 25 km); sun rays are not refracted.
Method: marching with lattice shifts of the height field (bilinear-blended up to 64 texels, integer beyond; vectorised numpy), geometric step ratio 1.04, each sample from a max-pooled copy of the
heights with a window ~ step / 32 (so a ridge much narrower than the step spacing cannot be missed and a peak is not averaged away). Mid texels
see beyond the mid extent: the mid DEM (2x2 mean to 15.6 m) is padded with the far DEM; the mid level handles 0..6 km by shifts and 6..25 km on a
256^2 target lattice (62 m) from the far DEM, bilinearly upsampled; the far level marches 0..25 km directly on its own lattice.
"""
import io
import sys
import time
import uuid
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
AREAS = ROOT / "Assets" / "FoilLab" / "Data" / "Baked" / "areas"
OUT = ROOT / "Assets" / "FoilLab" / "Resources" / "TerrainMacro"
HALF = {"mid": 8000.0, "far": 40000.0}
N_OUT = 1024
N_AZ = 16
LO, HI = -0.10, 0.80
MAX_DIST = 25000.0
R_EARTH = 6371000.0
RATIO = 1.04
POOL_DIV = 32.0
META = "fileFormatVersion: 2\nguid: {g}\nTextScriptImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n"


def decode(vid, level):
    """Geo-m heights (lake 0, water 0) exactly as bake_venue_macro.py decodes them."""
    a = np.asarray(Image.open(io.BytesIO((AREAS / f"{vid}-{level}.png.bytes").read_bytes())).convert("RGB")).astype(np.float64)
    h = (a[..., 0] * 256 + a[..., 1]) / 10 - 200
    water = a[..., 2] > 127
    return np.where(water, 0.0, np.maximum(h, 0.0)).astype(np.float32)


def mean_down(h, n):
    f = h.shape[0] // n
    return h.reshape(n, f, n, f).mean(axis=(1, 3)).astype(np.float32)


def steps_px(s_max):
    out, s = [], 1
    while s <= s_max:
        out.append(s); s = max(s + 1, int(np.ceil(s * RATIO)))
    return out


def march_shifts(hp, pad, n, px, s_max):
    """Max tan(elevation) for all N_AZ azimuths on an n x n lattice of pitch px; hp = heights padded by `pad` texels all around.
    Returns (N_AZ, n, n) float32 tan values."""
    h0 = hp[pad:pad + n, pad:pad + n]
    best = np.full((N_AZ, n, n), -1e9, np.float32)
    tmp = np.empty((n, n), np.float32)
    pooled_f, pooled = 0, hp
    for s in steps_px(s_max):
        f = max(1, int(round(s / POOL_DIV))); f = 2 * (f // 2) + 1
        if f != pooled_f:
            pooled = hp if f == 1 else ndi.maximum_filter(hp, size=f, mode="nearest")
            pooled_f = f
        for k in range(N_AZ):
            az = 2 * np.pi * k / N_AZ
            fx, fz = np.cos(az) * s, np.sin(az) * s
            d = s * px
            if d > MAX_DIST * 1.05: continue
            drop = d * d / (2 * R_EARTH)
            if s <= 64:   # near field: exact direction by bilinear blending of the four neighbouring integer shifts (rounding would bend short rays)
                ix, iz = int(np.floor(fx)), int(np.floor(fz)); ax, az_ = fx - ix, fz - iz
                def sl(a, b): return pooled[pad + b:pad + b + n, pad + a:pad + a + n]
                np.multiply(sl(ix, iz), (1 - ax) * (1 - az_), out=tmp)
                tmp += sl(ix + 1, iz) * (ax * (1 - az_)); tmp += sl(ix, iz + 1) * ((1 - ax) * az_); tmp += sl(ix + 1, iz + 1) * (ax * az_)
                tmp -= h0
            else:
                dx, dz = int(round(fx)), int(round(fz))
                np.subtract(pooled[pad + dz:pad + dz + n, pad + dx:pad + dx + n], h0, out=tmp)
            tmp *= 1.0 / d
            tmp -= drop / d
            np.maximum(best[k], tmp, out=best[k])
    return best


def mid_level(vid):
    mid = mean_down(decode(vid, "mid"), N_OUT)           # 15.6 m
    far_full = decode(vid, "far"); far_px = 2 * HALF["far"] / far_full.shape[0]
    px = 2 * HALF["mid"] / N_OUT
    s_max = int(MAX_DIST / px)
    s_shift = int(6000.0 / px)                           # 384
    pad = s_shift + 2
    m = N_OUT + 2 * pad
    # composite: far DEM bilinearly resampled on the padded 15.6 m lattice, the mid DEM over its own extent
    c = (-HALF["mid"] + (np.arange(m) - pad + 0.5) * px)
    fi = np.clip((c + HALF["far"]) / far_px - 0.5, 0, far_full.shape[0] - 1.001)
    comp = ndi.map_coordinates(far_full, np.meshgrid(fi, fi), order=1).astype(np.float32)
    comp[pad:pad + N_OUT, pad:pad + N_OUT] = mid
    tan = march_shifts(comp, pad, N_OUT, px, s_shift)
    del comp
    # 6 .. 25 km from the far DEM on a coarse lattice of targets, upsampled
    T = 256; tp = 2 * HALF["mid"] / T
    tc = -HALF["mid"] + (np.arange(T) + 0.5) * tp
    TX, TZ = np.meshgrid(tc, tc)
    fc = np.clip((tc + HALF["mid"]) / px - 0.5, 0, N_OUT - 1.001)
    h0 = ndi.map_coordinates(mid, np.meshgrid(fc, fc), order=1)
    tanc = np.full((N_AZ, T, T), -1e9, np.float32)
    d = (s_shift + 1) * px; pooled_f, pooled = 0, far_full
    ds = []
    while d <= MAX_DIST: ds.append(d); d *= RATIO
    for d in ds:
        f = max(1, int(round(d / far_px / POOL_DIV))); f = 2 * (f // 2) + 1
        if f != pooled_f:
            pooled = far_full if f == 1 else ndi.maximum_filter(far_full, size=f, mode="nearest"); pooled_f = f
        drop = d * d / (2 * R_EARTH)
        for k in range(N_AZ):
            az = 2 * np.pi * k / N_AZ
            xi = np.clip((TX + np.cos(az) * d + HALF["far"]) / far_px - 0.5, 0, far_full.shape[0] - 1.001)
            zi = np.clip((TZ + np.sin(az) * d + HALF["far"]) / far_px - 0.5, 0, far_full.shape[0] - 1.001)
            hh = ndi.map_coordinates(pooled, [zi, xi], order=1)
            tanc[k] = np.maximum(tanc[k], (hh - h0 - drop) / d)
    up = (np.arange(N_OUT) + 0.5) / (N_OUT / T) - 0.5
    UI, UJ = np.meshgrid(up, up)
    for k in range(N_AZ):
        tan[k] = np.maximum(tan[k], ndi.map_coordinates(tanc[k], [UJ, UI], order=1, mode="nearest").astype(np.float32))
    return tan, px


def far_level(vid):
    far = mean_down(decode(vid, "far"), N_OUT)           # 78 m
    px = 2 * HALF["far"] / N_OUT
    s_max = int(MAX_DIST / px)
    pad = s_max + 2
    hp = np.full((N_OUT + 2 * pad,) * 2, -1e4, np.float32)
    hp[pad:pad + N_OUT, pad:pad + N_OUT] = far
    return march_shifts(hp, pad, N_OUT, px, s_max), px


def write(vid, level, tan):
    s = tan / np.sqrt(1.0 + tan * tan)
    b = np.clip(np.round((s - LO) / (HI - LO) * 255), 0, 255).astype(np.uint8)
    OUT.mkdir(parents=True, exist_ok=True)
    sizes = []
    for t in range(4):
        rgba = np.stack([b[4 * t + c] for c in range(4)], -1)
        buf = io.BytesIO(); Image.fromarray(rgba, "RGBA").save(buf, "PNG", optimize=True)
        f = OUT / f"{vid}-{level}-horizon{t}.bytes"
        f.write_bytes(buf.getvalue()); sizes.append(f.stat().st_size)
        m = Path(str(f) + ".meta")
        if not m.exists(): m.write_text(META.format(g=uuid.uuid4().hex), newline="\n")
    deg = np.degrees(np.arcsin(np.clip(s, LO, HI)))
    print(f"  {level}: {N_OUT}px, files {[round(x / 1e6, 2) for x in sizes]} MB, total {sum(sizes) / 1e6:.2f} MB; "
          f"horizon deg mean {deg.mean():.2f} p50 {np.percentile(deg, 50):.2f} p95 {np.percentile(deg, 95):.2f} p99.9 {np.percentile(deg, 99.9):.1f} "
          f"clamped hi {np.mean(s > HI) * 100:.2f}% lo {np.mean(s < LO) * 100:.3f}%")


if __name__ == "__main__":
    args = [x for x in sys.argv[1:] if not x.startswith("--")]
    levels = ["mid", "far"]
    if "--levels" in sys.argv:
        i = sys.argv.index("--levels"); levels = [x for x in sys.argv[i + 1:] if not x.startswith("--")]; args = [x for x in args if x not in levels]
    for vid in args or ["garda"]:
        print(vid)
        for lv in levels:
            t0 = time.time()
            tan, px = (mid_level if lv == "mid" else far_level)(vid)
            write(vid, lv, tan)
            print(f"  {lv}: {px:.1f} m/texel, {time.time() - t0:.0f} s")

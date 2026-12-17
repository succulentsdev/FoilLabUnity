"""Bake per-pixel macro relief textures from a venue's DEM levels (run bake_venue_dem.py first).

  python -I Tools/VenueBake/bake_venue_macro.py [venue ...] [--levels mid far]      (default: garda, mid + wide + far)

Writes Assets/FoilLab/Resources/TerrainMacro/<id>-<level>-macro.bytes (+ .meta; a PNG, imported as a TextAsset so Resources.Load works in
player builds). Same extent, size and pixel convention as that level's DEM (Data/Baked/areas/<id>-<level>.png.bytes): pixel (i, j) centre =
(-half + (i+.5)*px, -half + (j+.5)*px) geo m in the web frame, i along +x, j along +z. RGBA8:
  R, G  surface normal web-frame x and z components, n*0.5+0.5 (y = sqrt(1-x^2-z^2)); from the DEM's central differences at its own px
  B     curvature, 0.5 planar, >0.5 convex ridge, <0.5 concave gully: -Laplacian of the DEM smoothed with a ~90 m gaussian, scaled by the
        98th percentile of |curvature| over land and clamped
  A     sky-view ambient occlusion 0..1 (1 = open): 1 - mean(sin(horizon elevation)) over 16 azimuths, horizon searched out to ~1.5 km
        (mid) / ~3 km (wide, +-22 km, render-only) / ~5 km (far), land heights as baked (lake surface = 0)
Water pixels: flat normal (0.5, 0.5), B = 0.5, A = 1 (255).
"""
import io
import json
import sys
import uuid
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
AREAS = ROOT / "Assets" / "FoilLab" / "Data" / "Baked" / "areas"
OUT = ROOT / "Assets" / "FoilLab" / "Resources" / "TerrainMacro"
HALF = {"near": 1600, "mid": 8000, "wide": 22000, "far": 40000}
KERNEL_M = 90.0
AO_RADIUS_M = {"mid": 1500.0, "wide": 3000.0, "far": 5000.0}
META = "fileFormatVersion: 2\nguid: {g}\nTextScriptImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n"
FOLDER_META = "fileFormatVersion: 2\nguid: {g}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n"


def decode(vid, level):
    a = np.asarray(Image.open(io.BytesIO((AREAS / f"{vid}-{level}.png.bytes").read_bytes())).convert("RGB")).astype(np.float64)
    h = (a[..., 0] * 256 + a[..., 1]) / 10 - 200
    water = a[..., 2] > 127
    return np.where(water, 0.0, np.maximum(h, 0.0)).astype(np.float32), water


def shifted(a, dx, dz, fill):
    """b[j, i] = a[j + dz, i + dx], fill outside."""
    b = np.full_like(a, fill)
    h, w = a.shape
    js, je = max(0, -dz), min(h, h - dz); is_, ie = max(0, -dx), min(w, w - dx)
    if js < je and is_ < ie: b[js:je, is_:ie] = a[js + dz:je + dz, is_ + dx:ie + dx]
    return b


def sky_view(h, px, radius):
    n_az = 16
    steps = sorted({int(round(s)) for s in np.geomspace(1, max(2.0, radius / px), 22)})
    acc = np.zeros_like(h)
    for k in range(n_az):
        az = 2 * np.pi * k / n_az
        best = np.zeros_like(h)   # tan of the horizon elevation, >= 0
        for s in steps:
            dx, dz = int(round(np.cos(az) * s)), int(round(np.sin(az) * s))
            d = np.hypot(dx, dz) * px
            if d == 0: continue
            best = np.maximum(best, (shifted(h, dx, dz, -1e4) - h) / d)
        acc += np.sin(np.arctan(best))
    return np.clip(1 - acc / n_az, 0, 1)


def bake(vid, level):
    h, water = decode(vid, level)
    n = h.shape[0]; px = 2 * HALF[level] / n
    hy, hx = np.gradient(h, px)   # axis 0 runs along +z, axis 1 along +x
    nx, nz = -hx, -hy; ny = np.ones_like(h)
    inv = 1 / np.sqrt(nx * nx + ny * ny + nz * nz); nx *= inv; nz *= inv
    sig = max(KERNEL_M / px, 1.5)
    lap = ndi.laplace(ndi.gaussian_filter(h, sig)) / (px * px)
    curv = -lap * KERNEL_M   # dimensionless-ish (1/m * m), + convex
    scale = max(float(np.percentile(np.abs(curv[~water]), 98)), 1e-6)
    b = 0.5 + 0.5 * np.clip(curv / scale, -1, 1)
    ao = sky_view(h, px, AO_RADIUS_M[level])
    nx = np.where(water, 0, nx); nz = np.where(water, 0, nz); b = np.where(water, 0.5, b); ao = np.where(water, 1.0, ao)
    rgba = np.stack([nx * 0.5 + 0.5, nz * 0.5 + 0.5, b, ao], -1)
    rgba = np.clip(np.round(rgba * 255), 0, 255).astype(np.uint8)
    buf = io.BytesIO(); Image.fromarray(rgba, "RGBA").save(buf, "PNG", optimize=True)
    OUT.mkdir(parents=True, exist_ok=True)
    if not (OUT.parent / "TerrainMacro.meta").exists(): (OUT.parent / "TerrainMacro.meta").write_text(FOLDER_META.format(g=uuid.uuid4().hex), newline="\n")
    f = OUT / f"{vid}-{level}-macro.bytes"
    f.write_bytes(buf.getvalue())
    m = Path(str(f) + ".meta")
    if not m.exists(): m.write_text(META.format(g=uuid.uuid4().hex), newline="\n")
    land = ~water
    print(f"  {level}: {n}px @ {px:.1f} m/px, {f.stat().st_size / 1e6:.2f} MB, curv scale {scale:.4f}, AO land mean {ao[land].mean():.2f} min {ao[land].min():.2f}")


if __name__ == "__main__":
    args = [x for x in sys.argv[1:] if not x.startswith("--")]
    levels = ["mid", "wide", "far"]
    if "--levels" in sys.argv:
        i = sys.argv.index("--levels"); levels = [x for x in sys.argv[i + 1:] if not x.startswith("--")]; args = [x for x in args if x not in levels]
    for vid in args or ["garda"]:
        print(vid)
        for lv in levels: bake(vid, lv)

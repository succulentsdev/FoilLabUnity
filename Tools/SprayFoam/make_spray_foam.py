"""Bakes Assets/FoilLab/Resources/FoilLabSprayFoam.png: a seamlessly tiling 2048^2 whitewater detail map for the
bow sheet (BowSheet.shader) and hull-side spray (ChineSpray.shader). One tile is meant to span about 0.8 m, so a
pixel is ~0.4 mm and the smallest bubbles (~2 mm) still cover several pixels at mip 0.

Channels (linear, every channel normalised to mean 0.5 so the shaders treat 0.5 as "no change", which is also what
the far mips converge to):
  R  foam    bright bubble walls (Plateau borders) at three bubble sizes, brightest where clumps are dense
  G  density lacy coverage: dense clumps, open lace, holes where large bubbles have burst
  B  fine    1-3 mm specks and micro bubbles for close-up sparkle
  A  height  foam thickness, for cavity darkening

Run with any Python that has numpy and Pillow (Blender's bundled Python works too):
  python Tools/SprayFoam/make_spray_foam.py [out.png] [--size 2048] [--seed 7]
"""
import argparse
import os

import numpy as np
from PIL import Image


def worley(n, cells, rng):
    """F1 and F2 distances (in cell units) to jittered points on a cells x cells grid wrapping at n pixels."""
    pts = rng.random((cells, cells, 2))
    rad = 0.55 + 0.45 * rng.random((cells, cells))          # per-bubble size variation
    c = np.arange(n) * cells / n
    gx, gy = np.meshgrid(c, c)
    ix, iy = np.floor(gx).astype(int), np.floor(gy).astype(int)
    fx, fy = gx - ix, gy - iy
    f1 = np.full((n, n), 9.0); f2 = np.full((n, n), 9.0); r1 = np.ones((n, n))
    for oy in (-1, 0, 1):
        for ox in (-1, 0, 1):
            cx, cy = (ix + ox) % cells, (iy + oy) % cells
            p = pts[cy, cx]
            d = np.hypot(ox + p[..., 0] - fx, oy + p[..., 1] - fy) / rad[cy, cx]
            closer = d < f1
            f2 = np.where(closer, f1, np.minimum(f2, d))
            r1 = np.where(closer, rad[cy, cx], r1)
            f1 = np.where(closer, d, f1)
    return f1, f2, r1


def value_noise(n, freq, rng):
    g = rng.random((freq, freq))
    c = np.arange(n) * freq / n
    i = np.floor(c).astype(int); f = c - i; f = f * f * (3 - 2 * f)
    i1 = (i + 1) % freq
    a = g[np.ix_(i, i)]; b = g[np.ix_(i, i1)]; cc = g[np.ix_(i1, i)]; d = g[np.ix_(i1, i1)]
    fx = f[None, :]; fy = f[:, None]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (cc * (1 - fx) + d * fx) * fy


def fbm(n, base, octaves, rng):
    out = np.zeros((n, n)); amp = 1.0; tot = 0.0
    for o in range(octaves):
        out += amp * value_noise(n, base << o, rng); tot += amp; amp *= 0.5
    return out / tot


def ss(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def normalise(x, mean=0.5, spread=0.22):
    x = (x - x.mean()) / (x.std() + 1e-6)
    return np.clip(mean + spread * x, 0, 1)


def main():
    ap = argparse.ArgumentParser()
    here = os.path.dirname(os.path.abspath(__file__))
    ap.add_argument("out", nargs="?", default=os.path.join(here, "..", "..", "Assets", "FoilLab", "Resources", "FoilLabSprayFoam.png"))
    ap.add_argument("--size", type=int, default=2048)
    ap.add_argument("--seed", type=int, default=7)
    a = ap.parse_args()
    n = a.size
    rng = np.random.default_rng(a.seed)

    # Large-scale clumping (8-30 cm) decides where foam is dense, lacy or open.
    clump = fbm(n, 3, 5, rng)
    lace_f1, lace_f2, _ = worley(n, 9, rng)                    # ~9 cm lace cells
    lace = 1 - ss(0.0, 0.16 + 0.22 * clump, lace_f2 - lace_f1)   # bright lace strands

    # Bubbles at three sizes: ~2.5 cm, ~9 mm, ~3.5 mm (tile = 0.8 m). Walls are bright, interiors darker and thinner.
    walls = np.zeros((n, n)); holes = np.zeros((n, n)); height = np.zeros((n, n))
    for cells, w, weight in ((32, 0.10, 0.45), (90, 0.13, 0.35), (230, 0.18, 0.20)):
        f1, f2, r = worley(n, cells, rng)
        edge = f2 - f1
        wall = 1 - ss(0.0, w, edge)
        dome = np.sqrt(np.clip(1 - f1 * f1, 0, 1))              # a rounded cap inside each bubble
        walls += weight * wall
        height += weight * (0.55 * dome + 0.45 * wall)
        if cells == 32:
            holes = ss(0.62, 0.30, f1) * (r > 0.8)                 # the largest bubbles burst open

    dense = ss(0.35, 0.75, clump)
    foam = walls * (0.45 + 0.55 * dense) + 0.35 * lace * (1 - dense)
    density = 0.55 * dense + 0.45 * lace + 0.25 * walls - 0.55 * holes * (1 - 0.6 * dense)

    # Fine specks: tiny bubbles and droplets that catch the sun up close.
    s1, s2, _ = worley(n, 520, rng)
    speck = ss(0.45, 0.10, s1) * (fbm(n, 24, 2, rng) > 0.5)
    fine = 0.6 * speck + 0.4 * (1 - ss(0.0, 0.22, s2 - s1))

    rgba = np.stack([normalise(foam), normalise(density, spread=0.24), normalise(fine, spread=0.2),
                     normalise(height * (0.5 + 0.5 * dense))], axis=-1)
    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    Image.fromarray((rgba * 255 + 0.5).astype(np.uint8), "RGBA").save(a.out)
    print("wrote", os.path.abspath(a.out), "means", [round(float(rgba[..., k].mean()), 3) for k in range(4)])


if __name__ == "__main__":
    main()

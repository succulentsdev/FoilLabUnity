# Generates a tileable PVC-coated plain-weave trampoline mesh texture set (basecolor sRGB, normal OpenGL, ORM linear).
# 512 px tile = 0.192 m (the Mat_Trampoline mapping scale 5.2083 per metre), 40 cells -> 4.8 mm pitch.
import sys, numpy as np
from PIL import Image
out = sys.argv[1]; S = 512; N = 40
y, x = np.mgrid[0:S, 0:S].astype(np.float64)
u = (x + 0.5) / S; v = 1.0 - (y + 0.5) / S
cu, cv = u * N, v * N
i, j = np.floor(cu), np.floor(cv); fu, fv = cu - i, cv - j
w = 0.64  # thread width as a fraction of pitch
rng = np.random.default_rng(16)
def profile(d):  # round thread section, 1 at centre, 0 at edge
    t = np.clip(1 - (d / (w / 2)) ** 2, 0, 1); return np.sqrt(t)
# warp threads run along u, centred in each v cell; over/under alternates every cell
warp_p = profile(np.abs(fv - 0.5)); warp_s = np.cos(np.pi * (cu - 0.5) + np.pi * j)
weft_p = profile(np.abs(fu - 0.5)); weft_s = -np.cos(np.pi * (cv - 0.5) + np.pi * i)
warp_h = warp_p * (0.55 + 0.38 * warp_s); weft_h = weft_p * (0.55 + 0.38 * weft_s)
warp_h[warp_p <= 0] = 0; weft_h[weft_p <= 0] = 0
h = np.maximum(warp_h, weft_h)
on_warp = warp_h >= weft_h
thread = (warp_p > 0) | (weft_p > 0)
# per-thread tone and fibre streaks along each thread
tw = rng.normal(0, 1, N); tf = rng.normal(0, 1, N)
tone = np.where(on_warp, tw[j.astype(int) % N], tf[i.astype(int) % N])
fib_w = np.sin(2 * np.pi * (fv * 7.0) + 3 * np.sin(2 * np.pi * u * 3)) ; fib_f = np.sin(2 * np.pi * (fu * 7.0) + 3 * np.sin(2 * np.pi * v * 3))
fib = np.where(on_warp, fib_w, fib_f)
# tileable low-frequency mottling (sum of integer-frequency sines)
mot = sum(np.sin(2 * np.pi * (a * u + b * v) + p) / (a + b) for a, b, p in [(1, 2, 0.3), (3, 1, 1.7), (2, 3, 4.1), (5, 4, 2.2)])
# albedo (linear), charcoal PVC coating, holes show shadow below
base = 0.030 + 0.004 * tone + 0.0025 * fib + 0.003 * mot + 0.010 * h
alb = np.where(thread, base, 0.006)
alb = np.clip(alb, 0.003, 0.08)
def to_srgb(c): return np.where(c <= 0.0031308, 12.92 * c, 1.055 * np.power(c, 1 / 2.4) - 0.055)
rgb = np.stack([alb * 0.97, alb * 0.99, alb * 1.03], -1)
Image.fromarray((to_srgb(rgb) * 255 + 0.5).astype(np.uint8), 'RGB').save(f"{out}/tex_hobie-16_tramp_mesh_basecolor.png", optimize=True)
# normal from height (thread height ~1.3 mm; 1 px = 0.375 mm)
hp = h * (1.3 / 0.375) + 0.15 * fib * thread
dx = (np.roll(hp, -1, 1) - np.roll(hp, 1, 1)) / 2; dr = (np.roll(hp, -1, 0) - np.roll(hp, 1, 0)) / 2
nx, ny, nz = -dx, dr, np.ones_like(hp)  # rows go down = -v, so dh/dv = -dr and n.y = -dh/dv = dr
l = np.sqrt(nx * nx + ny * ny + nz * nz); n = np.stack([nx / l, ny / l, nz / l], -1)
Image.fromarray(((n * 0.5 + 0.5) * 255 + 0.5).astype(np.uint8), 'RGB').save(f"{out}/tex_hobie-16_tramp_mesh_normal.png", optimize=True)
# ORM: R occlusion, G roughness, B metallic
ao = np.where(thread, 0.55 + 0.45 * np.clip(h / 0.9, 0, 1), 0.25)
rough = np.where(thread, 0.46 + 0.10 * (1 - h) + 0.03 * fib + 0.03 * mot, 0.92)
orm = np.stack([ao, np.clip(rough, 0, 1), np.zeros_like(ao)], -1)
Image.fromarray((orm * 255 + 0.5).astype(np.uint8), 'RGB').save(f"{out}/tex_hobie-16_tramp_mesh_orm.png", optimize=True)
print("ok", float(thread.mean()))

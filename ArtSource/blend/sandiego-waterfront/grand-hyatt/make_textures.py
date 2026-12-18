"""system python: tileable textures for the Grand Hyatt -> textures/*.png (re-runnable). Albedos in sRGB."""
import numpy as np
from PIL import Image
from pathlib import Path
OUT = Path(__file__).parent / "textures"; OUT.mkdir(exist_ok=True)
rng = np.random.default_rng(11)
S = 512
def save(n, a): Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).save(OUT / (n + ".png"))
def blur_noise(cells, amp):
    n = rng.normal(0, 1, (cells, cells)); big = np.kron(n, np.ones((S // cells, S // cells)))
    return big * amp
def col(c): return np.array(c, float)[None, None, :]

# precast: pale cream, 4 m tile, joints every 2 m (256 px), fine aggregate speckle, soft stains
a = np.ones((S, S, 3)) * col((230, 224, 211))
a += blur_noise(64, 2.2)[..., None] + blur_noise(8, 2.0)[..., None] + rng.normal(0, 2.0, (S, S, 1))
sp = rng.random((S, S)) < 0.012; a[sp] *= 0.9
for k in (0, 256):
    a[k:k + 2, :, :] *= 0.9; a[:, k:k + 2, :] *= 0.9
yy = np.linspace(0, 1, S)[:, None, None]; a *= 1 + 0.012 * blur_noise(4, 1)[..., None]
save("precast", a)

# concrete (podium roofs, plant)
a = np.ones((S, S, 3)) * col((172, 170, 164)) + blur_noise(32, 4)[..., None] + blur_noise(4, 3)[..., None] + rng.normal(0, 3, (S, S, 1))
a[::128, :, :] *= 0.82; a[:, ::128, :] *= 0.86
save("concrete", a)

# stone (water table, arch surrounds): lighter limestone blocks 1 m x 0.5 m
a = np.ones((S, S, 3)) * col((226, 220, 206)); a += blur_noise(32, 3)[..., None] + rng.normal(0, 2, (S, S, 1))
for r in range(0, S, 64):
    a[r:r + 2, :, :] *= 0.8
    off = 0 if (r // 64) % 2 == 0 else 64
    for x in range(off, S, 128): a[r:r + 64, x:x + 2, :] *= 0.82
save("stone", a)

# copper roof: weathered green patina, 0.5 m standing seams (8 across a 4 m tile), vertical streaks
a = np.ones((S, S, 3)) * col((128, 170, 148))
x = np.arange(S)[None, :, None]
a *= 0.93 + 0.07 * blur_noise(16, 1)[..., None] / 1.0 * 0.5
a += blur_noise(32, 3)[..., None] + rng.normal(0, 2.2, (S, S, 1)) + 5 * np.sin(x * 0.07 + rng.normal(0, 1, (1, S, 1)))
seam = (np.arange(S) % 64)
a[:, seam < 3, :] *= 0.62; a[:, seam == 3, :] *= 1.18
for k in range(0, S, 128): a[:, k:k + 64, :] *= 0.97     # panel tone alternation
save("copper", a)

# glass atlas 4x4 cells of 128: dark blue-green reflective glass; per-cell variation, some with warm blinds half drawn, some dark
cell = 128; img = np.zeros((S, S, 3))
for cy in range(4):
    for cx in range(4):
        i = cy * 4 + cx
        top = np.array([120, 150, 172.]) * rng.uniform(0.85, 1.15); bot = np.array([70, 96, 114.]) * rng.uniform(0.8, 1.25)
        g = np.linspace(0, 1, cell)[:, None, None]; c = top * (1 - g) + bot * g
        c = np.broadcast_to(c, (cell, cell, 3)).copy()
        if i == 6:   # blinds drawn from the top
            h = int(cell * rng.uniform(0.25, 0.7)); c[:h] = np.array([170, 168, 160.]) * rng.uniform(0.8, 1.0) + rng.normal(0, 3, (h, cell, 3))
        if i in (3, 12): c *= 0.8
        c += rng.normal(0, 1.5, (cell, cell, 3))
        img[cy * cell:(cy + 1) * cell, cx * cell:(cx + 1) * cell] = c
save("glass", img)

# crown glass: pale green-white sky-reflecting glazing
g = np.linspace(0, 1, S)[:, None, None]
a = (col((150, 190, 182)) * (1 - g) + col((96, 140, 138)) * g) + rng.normal(0, 1.5, (S, S, 1))
a[:, ::64, :] *= 0.8
save("glass_crown", a)
print("textures ok")

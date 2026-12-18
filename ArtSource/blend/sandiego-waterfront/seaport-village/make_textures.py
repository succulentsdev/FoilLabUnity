"""system python (numpy + PIL): tileable albedo + normal textures for Seaport Village -> textures/*.png. Run: python make_textures.py"""
import numpy as np
from PIL import Image
from pathlib import Path
OUT = Path(__file__).parent / "textures"; OUT.mkdir(exist_ok=True)
rng = np.random.default_rng(11)
S = 512

def save(name, arr, alpha=None):
    a = np.clip(arr, 0, 255).astype(np.uint8)
    if alpha is not None: a = np.dstack([a, np.clip(alpha, 0, 255).astype(np.uint8)])
    Image.fromarray(a).save(OUT / (name + ".png"))

def normal(name, h, k=2.0):
    """height map (S,S float, periodic) -> OpenGL tangent normal map."""
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * k
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * k
    n = np.dstack([-dx, dy, np.ones_like(h)]); n /= np.linalg.norm(n, axis=2, keepdims=True)
    save(name + "_n", (n * 0.5 + 0.5) * 255)

def noise(cells, amp, sz=S):
    n = rng.normal(0, 1, (cells, cells))
    # bilinear-ish periodic upsample via FFT-free approach: repeat then blur by roll average
    up = np.kron(n, np.ones((sz // cells, sz // cells)))
    for _ in range(2): up = (up + np.roll(up, sz // cells // 2, 0) + np.roll(up, sz // cells // 2, 1) + np.roll(np.roll(up, sz // cells // 2, 0), sz // cells // 2, 1)) / 4
    return up * amp
def col(c): return np.array(c, float)[None, None, :]
def grain(a, s=2.0): return a + rng.normal(0, s, (S, S, 1))

# ---- stucco ------------------------------------------------------------------------------------------------------------------------------
def stucco(name, c, stain=0.06):
    a = np.ones((S, S, 3)) * col(c) + noise(64, 3)[..., None] + noise(8, 3.5)[..., None] + noise(4, 2.5)[..., None]
    y = np.arange(S)[:, None, None] / S
    a = a * (1 - stain * np.clip(1 - y * 6, 0, 1))        # faint soiling band at the tile's base
    a = grain(a, 2.5); save(name, a)
    normal(name, noise(128, 1.0) + noise(32, 0.6), 0.9)
stucco("stucco_cream", (238, 224, 190)); stucco("stucco_white", (240, 236, 224)); stucco("stucco_salmon", (216, 150, 118)); stucco("stucco_peach", (232, 188, 150))

# ---- terracotta barrel tile (2 m x 2 m: 10 pans; u across the roll, v up the slope) --------------------------------------------------------
def tile_roof():
    a = np.zeros((S, S, 3)); h = np.zeros((S, S))
    cols, rows = 10, 5; cw, rh = S // cols, S // rows
    base = [np.array(c, float) for c in ((196, 96, 62), (178, 82, 54), (206, 112, 74), (168, 74, 50), (190, 104, 70))]
    for r in range(rows):
        for k in range(cols):
            tint = base[rng.integers(0, 5)] * rng.normal(1, 0.045)
            x0, x1 = k * cw, (k + 1) * cw; y0, y1 = r * rh, (r + 1) * rh
            xs = (np.arange(cw) + 0.5) / cw
            prof = np.sin(np.pi * xs)                         # half-round cover tile
            for yy in range(y0, y1):
                t = (yy - y0) / rh                            # 0 at the top (up-slope) of the row in image space
                shade = 0.72 + 0.42 * prof * (0.9 + 0.1 * t)
                shade *= 0.78 + 0.22 * np.clip(t * 1.6, 0, 1) if False else 1.0
                a[yy, x0:x1] = tint[None, :] * shade[:, None]
                h[yy, x0:x1] = prof * 1.0 - 0.9 * (1 - t) ** 6 * 0.0
            # overlap: the lower edge of each row is the thick end (a step + dark shadow line under it)
            a[y1 - 6:y1, x0:x1] *= 0.55; a[y1 - 2:y1, x0:x1] *= 0.6
            h[y1 - 10:y1, x0:x1] += 0.8
            a[y0:y0 + 3, x0:x1] *= 0.9
        # dark pan between rolls
    for k in range(cols):
        a[:, k * cw:k * cw + 3] *= 0.52; a[:, (k + 1) * cw - 2:(k + 1) * cw] *= 0.62
    a = grain(a * (1 + noise(16, 0.03)[..., None]), 4)
    # weathering streaks / lichen tint
    a[..., 1] += noise(8, 2)[..., 0] if False else 0
    save("tile_roof", a); normal("tile_roof", h + noise(64, 0.05), 3.0)
tile_roof()

# ---- clapboard (2 m: 13 boards) and shingle (wall + roof) ------------------------------------------------------------------------------------
def clapboard(name, c):
    a = np.ones((S, S, 3)) * col(c); h = np.zeros((S, S)); bh = S // 13 + 1
    yy = np.arange(S); ph = (yy % 39) / 39.0
    a = a * (0.9 + 0.12 * ph)[None, :, None].transpose(1, 0, 2)
    a[(yy % 39) < 3] *= 0.5
    h[:] = ph[:, None] * 1.0; h[(yy % 39) < 3] = -0.5
    a = a * (1 + 0.025 * np.sin(np.arange(S)[None, :, None] * 0.7 + rng.normal(0, 3, (S, 1, 1)))) + noise(32, 2.0)[..., None]
    save(name, grain(a, 2)); normal(name, h + noise(128, 0.05), 3.0)
clapboard("clapboard_navy", (52, 60, 76)); clapboard("clapboard_brown", (86, 62, 48))

def shingle(name, c, rowpx=24, w=40):
    a = np.ones((S, S, 3)) * col(c); h = np.zeros((S, S))
    rws = S // rowpx
    for r in range(rws + 1):
        off = rng.integers(0, w)
        for k in range(S // w + 2):
            x0 = (k * w - off) % S; tint = rng.normal(1, 0.1)
            xs = np.arange(x0, x0 + w) % S; ys = np.arange(r * rowpx, min((r + 1) * rowpx, S))
            if len(ys) == 0: continue
            a[np.ix_(ys, xs)] = c_ = a[np.ix_(ys, xs)] * tint
            h[np.ix_(ys, xs)] = (np.arange(len(ys))[:, None] / rowpx) * 1.2
            a[np.ix_(ys, xs[:2])] *= 0.55
        a[r * rowpx:r * rowpx + 3] *= 0.5
    a = a + noise(16, 3)[..., None]; save(name, grain(a, 2.5)); normal(name, h + noise(64, 0.05), 3.0)
shingle("shingle_brown", (82, 60, 46)); shingle("shingle_grey", (96, 94, 92))

# ---- glass: dark blue-green with a soft sky gradient and faint streaks (reflection variation) ---------------------------------------------------
def glass():
    y = np.linspace(0, 1, S)[:, None, None]
    top = col((96, 128, 150)); mid = col((44, 66, 84)); bot = col((26, 40, 52))
    a = np.where(y < 0.5, top + (mid - top) * (y / 0.5), mid + (bot - mid) * ((y - 0.5) / 0.5)) * np.ones((S, S, 1))
    a = a + noise(4, 5)[..., None] + (noise(64, 2)[..., None] * np.array([0.6, 1, 1.2]))
    a = a * (1 + 0.05 * np.sin(np.arange(S)[None, :, None] / S * 2 * np.pi * 3))
    save("glass", a)
glass()

# ---- wood (balconies, beams), deck planks ---------------------------------------------------------------------------------------------------
def wood(name, c, plank=None):
    a = np.ones((S, S, 3)) * col(c); h = np.zeros((S, S))
    x = np.arange(S)[None, :, None]
    a = a * (1 + 0.07 * np.sin(x * 0.55 + rng.normal(0, 1.5, (S, 1, 1)) * 2)) + noise(32, 2)[..., None]
    if plank:
        y = np.arange(S); a[(y % plank) < 3] *= 0.5; h[(y % plank) < 3] = -1
        for r in range(S // plank + 1): a[r * plank:(r + 1) * plank] *= rng.normal(1, 0.06)
    save(name, grain(a, 2)); normal(name, h + noise(128, 0.1), 2.0)
wood("wood_dark", (88, 58, 40)); wood("deck_plank", (126, 98, 76), 32)

# ---- paving: terracotta stamped pavers (4 m: 400x200 mm bricks, running bond) ----------------------------------------------------------------
def paver():
    a = np.ones((S, S, 3)) * col((120, 112, 104)); h = np.zeros((S, S))
    bw, bh = S // 10, S // 20
    for r in range(20):
        off = (r % 2) * bw // 2
        for k in range(11):
            x0 = (k * bw + off) % S; tint = np.array((176, 102, 78)) * rng.normal(1, 0.08) + rng.normal(0, 5, 3)
            xs = np.arange(x0 + 2, x0 + bw - 1) % S; ys = np.arange(r * bh + 2, (r + 1) * bh - 1)
            a[np.ix_(ys, xs)] = tint; h[np.ix_(ys, xs)] = 1.0
    a = grain(a + noise(16, 4)[..., None], 3); save("paver", a); normal("paver", h + noise(128, 0.1), 2.0)
paver()

def concrete():
    a = np.ones((S, S, 3)) * col((196, 192, 184)) + noise(64, 3)[..., None] + noise(8, 4)[..., None]
    a[::128, :] *= 0.8; a[:, ::256] *= 0.85; save("concrete", grain(a, 2.5)); normal("concrete", noise(128, 0.5), 0.8)
concrete()

# ---- awning (cream / terracotta stripes; 0.4 m stripes) ----------------------------------------------------------------------------------------------
def awning():
    a = np.ones((S, S, 3)); x = np.arange(S)[None, :, None]
    s = ((x // 51) % 2)
    a = np.where(s == 0, col((238, 228, 204)), col((176, 66, 48))) * np.ones((S, S, 1))
    save("awning", grain(a, 2))
awning()

# ---- foliage: leaf-mass tile (opaque, for canopy blobs) and a palm frond card (alpha) ------------------------------------------------------------------
def leaves():
    a = np.ones((S, S, 3)) * col((52, 84, 40)) + noise(32, 14)[..., None] * np.array([0.6, 1, 0.5]) + noise(128, 8)[..., None] * np.array([0.5, 1, 0.4])
    save("canopy", grain(a, 3))
leaves()
def frond():
    a = np.zeros((S, S, 3)); al = np.zeros((S, S))
    # rib along +u at v=0.5; leaflets angled toward the tip, length tapering
    cx = S // 2
    for i in range(0, S - 8, 9):
        t = i / S; ln = int(S * 0.46 * (1 - 0.6 * abs(t - 0.45) ** 1.2) * (0.25 + 0.75 * np.sin(np.pi * min(1, t * 1.1 + 0.05))))
        for sgn in (-1, 1):
            for j in range(ln):
                x = int(i + j * 0.55); y = cx + sgn * j
                if 0 <= x < S and 0 <= y < S:
                    al[max(0, x - 2):x + 3, y] = 255
                    a[max(0, x - 2):x + 3, y] = (60 + 26 * (j / max(ln, 1)), 92 + 22 * (j / max(ln, 1)), 36)
    al[:, cx - 2:cx + 3] = 255; a[:, cx - 2:cx + 3] = (96, 84, 44)
    save("frond", a, al)
frond()
print("textures", len(list(OUT.glob("*.png"))))

"""Tileable numpy textures for the San Diego Convention Center asset (runs inside Blender; PNGs into ./textures)."""
import os, numpy as np, bpy
HERE = os.path.dirname(os.path.abspath(__file__)); TEX = os.path.join(HERE, "textures")

def _noise(h, w, cell, seed, passes=2):
    rng = np.random.default_rng(seed); gh, gw = max(2, h // cell), max(2, w // cell)
    out = np.kron(rng.random((gh, gw)), np.ones((h // gh + 1, w // gw + 1)))[:h, :w]
    for _ in range(passes):
        for ax in (0, 1):
            k = max(1, cell // 2); out = sum(np.roll(out, s, axis=ax) for s in range(-k, k + 1)) / (2 * k + 1)
    return (out - out.min()) / max(1e-6, out.max() - out.min())

def _save(name, rgb):
    h, w, _ = rgb.shape; rgba = np.ones((h, w, 4), np.float32); rgba[..., :3] = np.clip(rgb, 0, 1)
    img = bpy.data.images.new(name, w, h, alpha=False); img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = os.path.join(TEX, name + ".png"); img.file_format = "PNG"; img.save(); bpy.data.images.remove(img)

def _c(c): return np.array(c, np.float32) / 255.0
def _grad(H, W): return np.linspace(0, 1, H)[:, None] * np.ones((1, W))     # 0 bottom .. 1 top (v up)

def concrete_cream(S=512):
    """Warm cream precast, 2 m panels with joints, tie holes, vertical weather streaks (tile = 4 m)."""
    n = _noise(S, S, 32, 1) * 0.45 + _noise(S, S, 5, 2, 1) * 0.3 + np.repeat(_noise(1, S, 6, 3, 1), S, axis=0)[:S] * 0.25
    img = _c((222, 218, 208))[None, None, :] * (0.90 + 0.17 * n[..., None])
    for o in (0, S // 2):
        img[:, o:o + 3] *= 0.86; img[o:o + 3, :] *= 0.86
    for oy in (S // 4, 3 * S // 4):
        for ox in (S // 4, 3 * S // 4): img[oy - 2:oy + 2, ox - 2:ox + 2] *= 0.7
    _save("concrete_cream", img)

def concrete_white(S=512):
    n = _noise(S, S, 32, 11) * 0.5 + _noise(S, S, 6, 12, 1) * 0.5
    img = _c((232, 229, 221))[None, None, :] * (0.92 + 0.12 * n[..., None]); _save("concrete_white", img)

def teal_vault(W=512, H=512):
    """Barrel-vault glazing, tile = 5 m x 5 m: sky-reflecting teal-green with a soft glint, thin frame lines on two edges."""
    y = _grad(H, W); x = np.linspace(0, 1, W)[None, :] * np.ones((H, 1))
    top, bot = _c((150, 200, 196)), _c((22, 74, 76))
    img = bot * (1 - y[..., None] ** 1.3) + top * (y[..., None] ** 1.3)
    img *= 0.88 + 0.22 * _noise(H, W, 64, 21, 3)[..., None]
    g = np.exp(-((x - 0.25 - 0.5 * y) / 0.05) ** 2); img += g[..., None] * 0.18
    img[:, :4] = _c((200, 205, 200)); img[:4, :] = _c((200, 205, 200))
    img[:, W // 2 - 1:W // 2 + 1] *= 0.7
    _save("teal_vault", img)

def dark_glass(W=512, H=512):
    y = _grad(H, W); img = _c((14, 26, 44)) * (1 - y[..., None] ** 1.6) + _c((88, 120, 150)) * (y[..., None] ** 1.6) * 0.8
    img *= 0.85 + 0.3 * _noise(H, W, 48, 22)[..., None]; img[:4] = _c((24, 26, 28)); img[:, :4] = _c((24, 26, 28)); _save("dark_glass", img)

def blue_panel(S=128):
    img = _c((30, 62, 148))[None, None, :] * (0.9 + 0.2 * _noise(S, S, 16, 23)[..., None]); _save("blue_panel", img)

def fabric(S=512):
    """White PTFE tensile fabric: tiny weave, soft blotchy translucency, faint panel seams (tile = 3 m)."""
    yy, xx = np.mgrid[0:S, 0:S]; weave = 0.5 + 0.5 * np.sin(xx * 1.4) * np.sin(yy * 1.4)
    n = _noise(S, S, 64, 24, 3)
    img = _c((240, 240, 236))[None, None, :] * (0.93 + 0.05 * n[..., None] + 0.02 * weave[..., None])
    img[:, S // 2 - 1:S // 2 + 1] *= 0.93; _save("fabric", img)

def roof_gravel(S=256):
    n = _noise(S, S, 4, 25, 1); _save("roof_gravel", _c((108, 106, 100))[None, None, :] * (0.8 + 0.4 * n[..., None]))

def silver_roof(S=512):
    """Hall barrel roof: pale silver standing-seam metal, seams every 0.5 m across a 4 m tile."""
    xx = np.arange(S)[None, :] * np.ones((S, 1)); n = _noise(S, S, 32, 26, 2)
    img = _c((176, 182, 186))[None, None, :] * (0.92 + 0.1 * n[..., None])
    seam = (xx % (S // 8)) < 3; img[seam] *= 0.78; _save("silver_roof", img)

def paver(S=512):
    n = _noise(S, S, 16, 27, 1); img = _c((200, 195, 186))[None, None, :] * (0.88 + 0.2 * n[..., None])
    for k in range(7):
        o = k * S // 7; img[:, o:o + 3] = _c((118, 110, 98)); img[o:o + 3, :] = _c((118, 110, 98))
    _save("paver", img)

def foliage(S=256):
    n = _noise(S, S, 6, 28, 1); m = _noise(S, S, 20, 29, 1)
    img = _c((52, 96, 46))[None, None, :] * (0.55 + 0.8 * n[..., None]) * (0.8 + 0.4 * m[..., None]); _save("foliage", img)

def ivy(S=256):
    n = _noise(S, S, 5, 30, 1); img = _c((70, 120, 52))[None, None, :] * (0.55 + 0.8 * n[..., None]); _save("ivy", img)

def bark(S=128):
    y = _grad(S, S); n = _noise(S, S, 8, 9, 1)
    img = _c((120, 100, 78))[None, None, :] * (0.7 + 0.5 * n[..., None]); img[(y * 12 % 1) < 0.12] *= 0.6; _save("bark", img)

def make_all():
    os.makedirs(TEX, exist_ok=True)
    for f in (concrete_cream, concrete_white, teal_vault, dark_glass, blue_panel, fabric, roof_gravel, silver_roof, paver, foliage, ivy, bark): f()
    print("textures written", TEX)

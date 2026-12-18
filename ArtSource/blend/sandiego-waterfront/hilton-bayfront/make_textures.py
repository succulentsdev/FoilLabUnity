"""Tileable numpy textures for the Hilton Bayfront asset (run inside Blender; saves PNGs through bpy into ./textures)."""
import os, numpy as np, bpy
HERE = os.path.dirname(os.path.abspath(__file__)); TEX = os.path.join(HERE, "textures")

def _noise(h, w, cell, seed, passes=2):
    rng = np.random.default_rng(seed); gh, gw = max(2, h // cell), max(2, w // cell); g = rng.random((gh, gw))
    out = np.kron(g, np.ones((h // gh + 1, w // gw + 1)))[:h, :w]
    for _ in range(passes):
        for ax in (0, 1):
            k = max(1, cell // 2); out = sum(np.roll(out, s, axis=ax) for s in range(-k, k + 1)) / (2 * k + 1)
    return (out - out.min()) / max(1e-6, out.max() - out.min())

def _save(name, rgb):
    h, w, _ = rgb.shape; rgba = np.ones((h, w, 4), dtype=np.float32); rgba[..., :3] = np.clip(rgb, 0, 1)
    img = bpy.data.images.new(name, w, h, alpha=False); img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = os.path.join(TEX, name + ".png"); img.file_format = "PNG"; img.save(); bpy.data.images.remove(img)

def _col(c): return np.array(c, dtype=np.float32) / 255.0

def tower_glass(W=1024, H=640):
    """4 bays (3.2 m each) x 2 floors (3.83 m each). Dark navy reflective glass in white frames: vertical frame on the tile edge + each bay,
    a transom per floor, white slab-edge bands at the tile top/bottom. Row 0 = bottom (V0)."""
    img = np.zeros((H, W, 3), np.float32); rng = np.random.default_rng(7)
    cw, ch = W // 4, H // 2
    y = np.linspace(0, 1, ch)[:, None]
    for bx in range(4):
        for fl in range(2):
            x0, y0 = bx * cw, fl * ch
            k = rng.random(); tone = 0.88 + 0.3 * rng.random()
            top, bot = _col((82, 112, 142)), _col((38, 58, 80))
            cell = (bot[None, None, :] * (1 - y[..., None] ** 1.4) + top[None, None, :] * (y[..., None] ** 1.4)) * tone
            cell = np.repeat(cell, cw, axis=1)
            if k < 0.025: cell = cell * 0.5 + _col((226, 184, 118)) * 0.35 * (0.55 + 0.4 * (1 - y[..., None]))
            elif k < 0.2:
                m = np.repeat((y > 0.45) & (y < 0.78), cw, axis=1); cell[m] = cell[m] * 0.45 + _col((188, 190, 186)) * 0.55
            img[y0:y0 + ch, x0:x0 + cw] = cell
            tr = int(ch * 0.63); img[y0 + tr:y0 + tr + 3, x0:x0 + cw] = _col((200, 205, 210))                  # transom
            img[y0:y0 + 8, x0:x0 + cw] = _col((200, 205, 210))                                                 # sill / spandrel
            img[y0:y0 + ch, x0:x0 + 3] = _col((200, 205, 210)); img[y0:y0 + ch, x0 + cw - 3:x0 + cw] = _col((200, 205, 210))  # bay frame
            img[y0:y0 + ch, x0 + cw // 2 - 1:x0 + cw // 2 + 1] = _col((120, 130, 140))  # mid mullion
    img[:5] = _col((200, 205, 210)); img[-5:] = _col((200, 205, 210)); img[:, :4] = _col((200, 205, 210)); img[:, -4:] = _col((200, 205, 210))
    img += (_noise(H, W, 24, 3)[..., None] - 0.5) * 0.04
    _save("tower_glass", img)

def tower_glass_flat():
    """Same with no frame emphasis, used on the recessed SW slab (identical look)."""
    pass

def precast_win(W=512, H=512):
    """Podium panel: pale precast 5.6 m x 4.5 m tile with a punched window 3.4 x 2.6 (dark reflective glass, dark frame, reveal), joint lines."""
    n = _noise(H, W, 32, 1) * 0.5 + _noise(H, W, 6, 2, 1) * 0.5
    img = _col((214, 212, 204))[None, None, :] * (0.92 + 0.14 * n[..., None]); img = np.array(img)
    wx0, wx1 = int(W * 0.2), int(W * 0.8); wy0, wy1 = int(H * 0.16), int(H * 0.76)
    img[wy0 - 6:wy1 + 6, wx0 - 6:wx1 + 6] = _col((150, 148, 142))                 # reveal / shadow
    y = np.linspace(0, 1, wy1 - wy0)[:, None, None]
    g = _col((20, 36, 54)) * (1 - y) + _col((96, 128, 156)) * y
    img[wy0:wy1, wx0:wx1] = np.repeat(g, wx1 - wx0, axis=1)
    mid = (wx0 + wx1) // 2
    img[wy0:wy1, mid - 3:mid + 3] = _col((60, 64, 70)); img[wy0 + (wy1 - wy0) // 3:wy0 + (wy1 - wy0) // 3 + 4, wx0:wx1] = _col((60, 64, 70))
    img[:3] *= 0.8; img[:, :3] *= 0.8
    _save("precast_win", img)

def concrete_pale(S=512):
    n = _noise(S, S, 32, 1) * 0.5 + _noise(S, S, 6, 2, 1) * 0.5
    img = _col((214, 212, 204))[None, None, :] * (0.9 + 0.16 * n[..., None]); img[:, S // 2 - 1:S // 2 + 1] *= 0.86; img[S // 2 - 1:S // 2 + 1, :] *= 0.86
    _save("concrete_pale", img)

def white_paint(S=128):
    n = _noise(S, S, 16, 3)
    _save("white_paint", _col((232, 233, 231))[None, None, :] * (0.95 + 0.06 * n[..., None]))

def roof_dark(S=256):
    n = _noise(S, S, 8, 4, 1); _save("roof_dark", _col((84, 86, 88))[None, None, :] * (0.8 + 0.4 * n[..., None]))

def lobby_glass(W=512, H=512):
    y = np.linspace(0, 1, H)[:, None] * np.ones((1, W))
    img = _col((12, 22, 32)) * (1 - y[..., None]) + _col((66, 96, 118)) * (y[..., None] ** 2)
    img = img * (0.8 + 0.4 * _noise(H, W, 40, 2)[..., None])
    for x in (0, W // 2):
        for dx in range(-3, 4): img[:, (x + dx) % W] = _col((200, 202, 200))
    img[int(H * 0.72):int(H * 0.76)] = _col((200, 202, 200)); img[:6] = _col((200, 202, 200)); img[-6:] = _col((200, 202, 200))
    _save("lobby_glass", img)

def paver(S=512):
    n = _noise(S, S, 16, 6, 1); img = _col((190, 184, 172))[None, None, :] * (0.88 + 0.2 * n[..., None]); img = np.array(img)
    for k in range(4):
        o = k * S // 4; img[:, o:o + 3] = _col((120, 116, 108)); img[o:o + 3, :] = _col((120, 116, 108))
    _save("paver", img)

def promenade(S=512):
    n = _noise(S, S, 24, 12, 1); img = _col((140, 136, 128))[None, None, :] * (0.9 + 0.16 * n[..., None]); img = np.array(img)
    for k in range(2):
        o = k * S // 2; img[:, o:o + 3] = _col((110, 106, 100)); img[o:o + 3, :] = _col((110, 106, 100))
    _save("promenade", img)

def lawn(S=256):
    n = _noise(S, S, 10, 5, 1) * 0.6 + _noise(S, S, 3, 6, 0) * 0.4
    _save("lawn", _col((72, 112, 52))[None, None, :] * (0.75 + 0.5 * n[..., None]))

def garage_deck(W=1024, H=512):
    """One deck: 8 m x 3.5 m bay: pale slab edge (top 0.45 m), dark open interior with faint car/column hints, pale pier at the tile edge."""
    img = np.zeros((H, W, 3), np.float32); img[:] = _col((58, 60, 62))
    n = _noise(H, W, 20, 3); img *= (0.75 + 0.6 * n[..., None])
    rng = np.random.default_rng(4); y = np.linspace(0, 1, H)[:, None]
    for c in range(4):
        x0 = int(W * (0.06 + 0.24 * c) + rng.integers(-8, 8)); wd = int(W * 0.17); hh = int(H * 0.3)
        col = _col(rng.choice([[160, 160, 164], [50, 54, 60], [120, 30, 30], [200, 200, 200], [30, 50, 80]]))
        img[int(H * 0.04):int(H * 0.04) + hh, x0:x0 + wd] = col * 0.55
    img[:, :int(W * 0.06)] = _col((206, 204, 196)); img[:, -int(W * 0.0):] = img[:, -int(W * 0.0):]
    img[int(H * 0.86):] = _col((208, 206, 198)); img[int(H * 0.82):int(H * 0.86)] *= 0.45
    img[:int(H * 0.02)] = _col((120, 118, 112))
    _save("garage_deck", img)

def seawall(S=512):
    n = _noise(S, S, 20, 21, 1) * 0.6 + _noise(S, S, 4, 22, 0) * 0.4
    img = _col((120, 116, 108))[None, None, :] * (0.7 + 0.6 * n[..., None]); img = np.array(img)
    for k in range(4): o = k * S // 4; img[o:o + 3, :] *= 0.55
    for k in range(8): o = k * S // 8; img[:, o:o + 2] *= 0.7
    _save("seawall", img)

def bark(S=128):
    y = np.linspace(0, 1, S)[:, None] * np.ones((1, S)); n = _noise(S, S, 8, 9, 1)
    img = _col((118, 98, 74))[None, None, :] * (0.7 + 0.5 * n[..., None]); img = np.array(img); img[(y * 12 % 1) < 0.12] *= 0.6; _save("bark", img)

def frond(S=128):
    n = _noise(S, S, 6, 10, 1); img = _col((56, 104, 46))[None, None, :] * (0.7 + 0.6 * n[..., None]); img = np.array(img); img[::8] *= 0.7; _save("frond", img)

def make_all():
    os.makedirs(TEX, exist_ok=True)
    for f in (tower_glass, precast_win, concrete_pale, white_paint, roof_dark, lobby_glass, paver, promenade, lawn, garage_deck, seawall, bark, frond): f()
    print("textures written", TEX)

"""Tileable numpy textures for the Marriott Marquis asset (run inside Blender; saves PNGs through bpy into ./textures)."""
import os, numpy as np, bpy

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.join(HERE, "textures")
FLOOR_V = 0.88          # fraction of the curtain tile that is visible glass (the rest hides behind the next slab)


def _noise(h, w, cell, seed, passes=2):
    """Tileable smooth value noise in [0,1], feature size `cell` px."""
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // cell), max(2, w // cell)
    g = rng.random((gh, gw))
    out = np.kron(g, np.ones((h // gh + 1, w // gw + 1)))[:h, :w]
    for _ in range(passes):
        for ax in (0, 1):
            k = max(1, cell // 2)
            out = sum(np.roll(out, s, axis=ax) for s in range(-k, k + 1)) / (2 * k + 1)
    out = (out - out.min()) / max(1e-6, out.max() - out.min())
    return out


def _save(name, rgb):
    h, w, _ = rgb.shape
    rgba = np.ones((h, w, 4), dtype=np.float32); rgba[..., :3] = np.clip(rgb, 0, 1)   # byte image: pixels are written as stored (sRGB-encoded)
    img = bpy.data.images.new(name, w, h, alpha=False)
    img.pixels.foreach_set(rgba.ravel())   # row 0 = bottom (Blender images are bottom-up, v = 0)
    img.filepath_raw = os.path.join(TEX, name + ".png"); img.file_format = "PNG"; img.save()
    bpy.data.images.remove(img)


def _col(c): return np.array(c, dtype=np.float32) / 255.0


def curtain_glass(W=1024, H=640):
    """One floor (V 0..1, V0 = slab top) x 6 m (U 0..1) of balcony-recess glazing: 4 sliding-door panes, dark mullions, reflective gradient,
    per-pane tone variation, a few warm-lit rooms and half-drawn curtains. The bottom (1 - FLOOR_V) hides behind the next slab."""
    img = np.zeros((H, W, 3), np.float32)
    y = np.linspace(0, 1, H)[:, None]            # V: 0 at the bottom of the tile (slab top), 1 at the top
    rng = np.random.default_rng(11)
    base_top, base_bot = _col((92, 128, 160)), _col((28, 48, 70))        # sky-reflecting upper pane, dark room below
    pw = W // 4
    for p in range(4):
        x0, x1 = p * pw, (p + 1) * pw
        t = np.clip((y - 0.08) / (FLOOR_V - 0.1), 0, 1)
        pane = base_bot[None, None, :] * (1 - t[..., None]) + base_top[None, None, :] * (t[..., None] ** 1.5)
        pane = np.repeat(pane, x1 - x0, axis=1)[:H]
        k = rng.random()
        tone = 0.8 + 0.4 * rng.random()
        pane = pane * tone
        if k < 0.10:       # warm lit room
            pane = pane * 0.55 + _col((230, 190, 120)) * 0.55 * (0.5 + 0.5 * np.clip(1 - y, 0, 1)[..., None] * np.ones((1, x1 - x0, 1)))
        elif k < 0.26:     # curtain half drawn on the top of the pane
            m = (y > 0.52) & (y < 0.80)
            m = np.repeat(m, x1 - x0, axis=1)
            pane[m] = pane[m] * 0.55 + _col((150, 150, 148)) * 0.45
        img[:, x0:x1] = pane
        # sliding-door frame: vertical divider in the middle of each pane
        c = (x0 + x1) // 2
        img[:, c - 2:c + 2] = _col((38, 42, 46))
    # mullions between panes (dark anodised), head rail and the sill (black strip)
    for p in range(4):
        x = p * pw
        for dx in range(-5, 6): img[:, (x + dx) % W] = _col((22, 26, 30))
    img[int(H * (FLOOR_V - 0.02)):int(H * (FLOOR_V + 0.01))] = _col((20, 24, 28))      # head
    img[:int(H * 0.08)] = _col((26, 30, 34))                                          # sill / balcony base shadow
    img[int(H * (FLOOR_V + 0.01)):] = _col((16, 20, 24))                             # hidden part
    img += (_noise(H, W, 24, 3)[..., None] - 0.5) * 0.06
    _save("curtain_glass", img)


def mirror_glass(W=1024, H=640):
    """Full-height end panels / core bay: continuous vision glass with 1.5 m pane joints and a spandrel band per floor."""
    y = np.linspace(0, 1, H)[:, None] * np.ones((1, W))
    top, bot = _col((62, 94, 122)), _col((30, 50, 72))
    t = np.clip(y, 0, 1)[..., None]
    img = bot * (1 - t) + top * t
    img = img * (0.94 + 0.12 * _noise(H, W, 128, 5)[..., None])
    sp = (y > 0.80)                                           # spandrel (opaque back-painted glass, a darker blue-grey)
    img[sp] = img[sp] * 0.45 + _col((34, 52, 66)) * 0.55
    img[(y > 0.796) & (y < 0.806)] = _col((20, 26, 32))
    pw = W // 4
    for p in range(4):
        for dx in range(-2, 3): img[:, (p * pw + dx) % W] = _col((26, 34, 42))
    _save("mirror_glass", img)


def crown_glass(W=1024, H=256):
    """Plain reflective top-floor glass (the crown band): no spandrel, faint pane joints."""
    y = np.linspace(0, 1, H)[:, None] * np.ones((1, W))
    img = _col((34, 60, 88)) * (1 - y[..., None]) + _col((78, 114, 146)) * y[..., None]
    img = img * (0.95 + 0.1 * _noise(H, W, 128, 8)[..., None])
    pw = W // 4
    for p in range(4):
        for dx in range(-2, 3): img[:, (p * pw + dx) % W] = _col((24, 32, 40))
    img[:3] = _col((24, 30, 36)); img[-3:] = _col((24, 30, 36))
    _save("crown_glass", img)


def lobby_glass(W=512, H=512):
    """Ground-floor storefront / lobby glazing: dark tinted, 3 m panes, wide transom."""
    y = np.linspace(0, 1, H)[:, None] * np.ones((1, W))
    img = _col((14, 24, 34)) * (1 - y[..., None]) + _col((52, 78, 98)) * (y[..., None] ** 2)
    img = img * (0.8 + 0.4 * _noise(H, W, 40, 2)[..., None])
    for x in (0, W // 2):
        for dx in range(-3, 4): img[:, (x + dx) % W] = _col((16, 18, 20))
    img[int(H * 0.72):int(H * 0.76)] = _col((20, 22, 24)); img[:6] = _col((16, 18, 20)); img[-6:] = _col((16, 18, 20))
    _save("lobby_glass", img)


def concrete_pale(S=512):
    """Poured / precast concrete, pale warm grey, faint board marks and stains (4 m tile)."""
    n = _noise(S, S, 32, 1) * 0.5 + _noise(S, S, 6, 2, 1) * 0.5
    img = _col((178, 172, 162))[None, None, :] * (0.88 + 0.2 * n[..., None])
    img[:, S // 2 - 1:S // 2 + 1] *= 0.85
    img[S // 2 - 1:S // 2 + 1, :] *= 0.85
    _save("concrete_pale", img)


def roof_dark(S=256):
    n = _noise(S, S, 8, 4, 1)
    _save("roof_dark", _col((74, 76, 78))[None, None, :] * (0.8 + 0.4 * n[..., None]))


def deck_paver(S=512):
    """Pool-deck pavers: sandy-beige 1 m squares with grout lines (4 m tile)."""
    n = _noise(S, S, 16, 6, 1)
    img = _col((205, 190, 165))[None, None, :] * (0.88 + 0.2 * n[..., None])
    for k in range(4):
        o = k * S // 4
        img[:, o:o + 3] = _col((120, 112, 100)); img[o:o + 3, :] = _col((120, 112, 100))
    _save("deck_paver", img)


def bark(S=128):
    y = np.linspace(0, 1, S)[:, None] * np.ones((1, S))
    n = _noise(S, S, 8, 9, 1)
    img = _col((110, 92, 70))[None, None, :] * (0.7 + 0.5 * n[..., None])
    img[(y * 12 % 1) < 0.12] *= 0.6
    _save("bark", img)


def frond(S=128):
    n = _noise(S, S, 6, 10, 1)
    img = _col((52, 98, 44))[None, None, :] * (0.7 + 0.6 * n[..., None])
    img[::8] *= 0.7
    _save("frond", img)


def make_all():
    os.makedirs(TEX, exist_ok=True)
    for f in (curtain_glass, mirror_glass, crown_glass, lobby_glass, concrete_pale, roof_dark, deck_paver, bark, frond): f()
    print("textures written to", TEX)


if __name__ == "__main__":
    make_all()

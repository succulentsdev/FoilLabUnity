"""Numpy tileable textures for broadway-pier (run inside Blender or plain python+numpy via PIL-less bpy save). All 512 px unless noted; real-metre UVs in the build."""
import os, numpy as np, bpy
HERE = os.path.dirname(os.path.abspath(__file__)); TEX = os.path.join(HERE, "textures")
def _noise(h, w, cell, seed, passes=2):
    rng = np.random.default_rng(seed); gh, gw = max(2, h // cell), max(2, w // cell); g = rng.random((gh, gw))
    out = np.kron(g, np.ones((h // gh + 1, w // gw + 1)))[:h, :w]
    for _ in range(passes):
        for ax in (0, 1):
            k = max(1, cell // 2); out = sum(np.roll(out, s, axis=ax) for s in range(-k, k + 1)) / (2 * k + 1)
    return (out - out.min()) / max(1e-6, out.max() - out.min())
def _col(c): return np.array(c, dtype=np.float32) / 255.0
def _save(name, rgb):
    h, w, _ = rgb.shape; rgba = np.ones((h, w, 4), dtype=np.float32); rgba[..., :3] = np.clip(rgb, 0, 1)
    img = bpy.data.images.new(name, w, h, alpha=False); img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = os.path.join(TEX, name + ".png"); img.file_format = "PNG"; img.save(); bpy.data.images.remove(img)

def deck(S=512):
    """4 m tile: cruise-pier concrete apron, 4 m saw-cut panels (joint on the tile edge), tyre/oil staining, faint 2 m expansion line."""
    n = _noise(S, S, 20, 11, 1) * 0.5 + _noise(S, S, 3, 12, 0) * 0.5
    img = _col((176, 174, 168))[None, None, :] * (0.88 + 0.2 * n[..., None])
    st = _noise(S, S, 40, 13, 2); img *= (1 - 0.18 * np.clip((st - 0.62) * 4, 0, 1))[..., None]
    img[:3, :] *= 0.62; img[:, :3] *= 0.62; img[S // 2 - 1:S // 2 + 1, :] *= 0.8
    _save("bp_deck", img)
def glass(S=256):
    """1 m panel (U,V in metres): mid blue-grey glass, sky-bright upper gradient + a soft diagonal reflection streak."""
    yy, xx = np.mgrid[0:S, 0:S] / S
    g = 0.78 + 0.34 * yy + 0.18 * np.clip(1 - np.abs((xx + yy * 0.6) % 1.0 - 0.5) * 7, 0, 1)
    _save("bp_glass", _col((74, 106, 136))[None, None, :] * g[..., None])
    _save("bp_teal", _col((62, 122, 134))[None, None, :] * g[..., None])
def white(S=512):
    """4 m x 4 m: white painted steel panels, 1.2 m seams, faint streaking."""
    n = _noise(S, S, 12, 21, 1)
    img = _col((232, 232, 228))[None, None, :] * (0.95 + 0.07 * n[..., None])
    yy, xx = np.mgrid[0:S, 0:S]; seam = ((xx % (S // 3)) < 2) | ((yy % (S // 3)) < 2)
    img[seam] *= 0.82; _save("bp_white", img)
def roof(S=512):
    """4 m: white standing-seam roof, seams every 0.5 m (along V)."""
    n = _noise(S, S, 16, 22, 1); img = _col((226, 226, 222))[None, None, :] * (0.93 + 0.1 * n[..., None])
    xx = np.arange(S)[None, :] * np.ones((S, 1)); seam = (xx % (S // 8)) < 3; img[seam] *= 0.78
    _save("bp_roof", img)
def clad(S=512):
    """4 m: ribbed pale grey wall cladding, vertical ribs every 0.25 m, dirt streaks, dark weathering band low (V 0 = wall base)."""
    yy, xx = np.mgrid[0:S, 0:S] / S; n = _noise(S, S, 20, 23, 1)
    rib = 0.93 + 0.07 * np.sin(xx * 16 * 2 * np.pi)
    img = _col((208, 208, 204))[None, None, :] * (rib * (0.92 + 0.12 * n))[..., None]
    streak = _noise(S, 8, 2, 24, 0); streak = np.repeat(streak, S // 8 + 1, axis=1)[:, :S]
    img *= (0.94 + 0.08 * streak)[..., None]; img *= (1 - 0.14 * np.clip((0.12 - yy) / 0.12, 0, 1))[..., None]
    _save("bp_clad", img)
def stucco(S=512):
    n = _noise(S, S, 14, 31, 1) * 0.5 + _noise(S, S, 3, 32, 0) * 0.5
    img = _col((226, 222, 212))[None, None, :] * (0.92 + 0.14 * n[..., None]); yy = np.mgrid[0:S, 0:S][0] / S
    img *= (1 - 0.12 * np.clip((0.10 - yy) / 0.10, 0, 1))[..., None]; _save("bp_stucco", img)
def awning(S=256):
    """2 m: navy / white vertical awning stripes (0.25 m)."""
    xx = np.arange(S)[None, :] * np.ones((S, 1)); stripe = ((xx // (S // 8)) % 2 == 0)
    img = np.where(stripe[..., None], _col((38, 62, 112))[None, None, :], _col((232, 232, 228))[None, None, :]) * np.ones((S, S, 3), np.float32)
    _save("bp_awning", img)
def sign(S=256):
    yy, xx = np.mgrid[0:S, 0:S] / S; img = np.ones((S, S, 3), np.float32) * _col((30, 66, 120))[None, None, :]
    img[(yy > 0.12) & (yy < 0.88) & (((xx * 14) % 1.0) < 0.55) & (xx > 0.06) & (xx < 0.94)] = _col((236, 236, 232))
    _save("bp_sign", img)
def make_all():
    os.makedirs(TEX, exist_ok=True)
    for f in (deck, glass, white, roof, clad, stucco, awning, sign): f()

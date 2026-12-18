"""Numpy textures for tenth-ave-terminal (run inside Blender: D:/Blender/blender.exe -b --factory-startup -P make_textures.py). All tileable (periodic noise); tile sizes in metres per texture.
Pixel row 0 = bottom (v = 0). Neutral, light pale colours (HDRP golden-hour sun turns warm tones orange)."""
import os, math, numpy as np, bpy

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.join(HERE, "textures")


def pn(H, W, cell, seed, passes=1):
    """Periodic value noise 0..1: coarse grid (cell px) repeated, then wrap-around box blur."""
    rng = np.random.default_rng(seed)
    g = rng.random((max(1, H // cell), max(1, W // cell)))
    out = np.kron(g, np.ones((H // g.shape[0], W // g.shape[1])))
    k = max(1, cell // 2)
    for _ in range(passes):
        for ax in (0, 1):
            out = sum(np.roll(out, s, axis=ax) for s in range(-k, k + 1)) / (2 * k + 1)
    return (out - out.min()) / max(1e-6, out.max() - out.min())


def col(c): return np.array(c, dtype=np.float32) / 255.0


def save(name, rgb):
    h, w, _ = rgb.shape
    rgba = np.ones((h, w, 4), dtype=np.float32); rgba[..., :3] = np.clip(rgb, 0, 1)
    img = bpy.data.images.new(name, w, h, alpha=False)
    img.pixels.foreach_set(rgba.ravel()); img.filepath_raw = os.path.join(TEX, name + ".jpg"); img.file_format = "JPEG"
    bpy.context.scene.render.image_settings.quality = 92; img.save(); bpy.data.images.remove(img)


def grid(H, W):
    return np.mgrid[0:H, 0:W] / np.array([H, W])[:, None, None]


def fascia():
    """U 8 m x V 5.2 m (V 0 = z -1.4): weathered pale-grey cast concrete wharf face. Panel joints every 4 m, construction joint at z 1.9 (under the cap beam),
    dark algae / barnacle band below z 0.45 grading out by z 1.0, soft rust streaks. Seamless in U."""
    H, W = 512, 1024
    yy, xx = grid(H, W)
    n = pn(H, W, 32, 1, 1) * 0.55 + pn(H, W, 4, 2, 0) * 0.45
    streak = np.tile(pn(1, W, 16, 3, 1)[:1], (H, 1)) if False else np.tile(np.interp(np.linspace(0, 40, W, endpoint=False), np.arange(41), np.append(np.random.default_rng(5).random(40), 0)[:41])[None, :], (H, 1))
    img = col((160, 160, 156))[None, None, :] * (0.86 + 0.24 * n[..., None]) * (0.95 + 0.08 * streak[..., None])
    for u in (0.0, 0.5):                                    # vertical panel joints
        d = np.abs(((xx - u + 0.5) % 1.0) - 0.5) * 8.0
        img *= (1 - 0.35 * (d < 0.02)[..., None])
    z = yy * 5.2 - 1.4
    img *= (1 - 0.28 * (np.abs(z - 1.9) < 0.03)[..., None])
    img *= (1 - 0.18 * (np.abs(z - 0.9) < 0.02)[..., None])
    # rust streaks (neutral-brown, low strength)
    rs = pn(H, W, 8, 9, 1); rs = np.clip((rs - 0.62) * 4, 0, 1) * np.clip((z - 0.5) / 2.0, 0, 1) * (0.5 + 0.5 * np.tile(np.sin(xx[0] * 2 * math.pi * 11)[None, :] ** 2, (H, 1)))
    img = img * (1 - 0.30 * rs[..., None]) + col((120, 100, 86))[None, None, :] * 0.30 * rs[..., None] * 0.9
    wet = np.clip((1.0 - z) / 0.7, 0, 1) ** 1.4
    alg = np.clip((0.55 - z) / 0.25, 0, 1)
    img = img * (1 - 0.30 * wet[..., None])
    algc = col((48, 58, 44))[None, None, :] * (0.7 + 0.6 * pn(H, W, 8, 4, 1)[..., None])
    img = img * (1 - alg[..., None]) + algc * alg[..., None]
    fringe = np.clip(1 - np.abs(z - 0.62) / 0.18, 0, 1) * (pn(H, W, 4, 6, 0) > 0.45)
    img = img * (1 - 0.55 * fringe[..., None]) + col((86, 104, 66))[None, None, :] * 0.55 * fringe[..., None]
    save("tw_fascia", img)


def asphalt():
    """8 m tile: worn dark-grey apron asphalt, aggregate speckle, sealed patches, tar cracks."""
    S = 1024
    yy, xx = grid(S, S)
    n = pn(S, S, 64, 11, 2) * 0.5 + pn(S, S, 8, 12, 1) * 0.3 + pn(S, S, 2, 13, 0) * 0.2
    img = col((92, 92, 94))[None, None, :] * (0.78 + 0.40 * n[..., None])
    sp = (pn(S, S, 2, 14, 0) > 0.82)[..., None]
    img = np.where(sp, img * 1.35, img)
    patch = np.zeros((S, S))
    rng = np.random.default_rng(15)
    for _ in range(7):
        x0, y0, w, h = rng.integers(0, S, 2).tolist() + [int(rng.integers(90, 260)), int(rng.integers(50, 160))]
        patch[y0:y0 + h, x0:x0 + w] = rng.choice([-1, 1])
    patch = patch[:, :, None]
    img *= (1 + 0.10 * patch)
    for _ in range(9):                                        # cracks (random walks)
        x, y = rng.integers(0, S, 2); a = rng.random() * 6.28
        for _k in range(rng.integers(60, 200)):
            a += rng.normal(0, 0.35); x = (x + math.cos(a) * 3) % S; y = (y + math.sin(a) * 3) % S
            img[int(y) % S, int(x) % S] *= 0.55
    save("tw_asphalt", img)


def concrete():
    """4 m tile: pale precast / pavement concrete: pitting, saw-cut joints at the tile edge."""
    S = 512
    n = pn(S, S, 32, 21, 1) * 0.5 + pn(S, S, 4, 22, 0) * 0.5
    img = col((184, 185, 183))[None, None, :] * (0.86 + 0.22 * n[..., None])
    img[:3, :] *= 0.62; img[:, :3] *= 0.62
    save("tw_concrete", img)


def corrugated(name, base, ribs, rib_depth, panel_w=1.0, tile=4.0, seed=30, stain=0.10, S=1024, rust=0.0):
    """tile x tile m corrugated sheet: ribs across U (ribs per tile), per-panel tone, thin panel seams, long vertical weathering streaks. Seamless."""
    yy, xx = grid(S, S)
    n = pn(S, S, 32, seed, 1) * 0.5 + pn(S, S, 4, seed + 1, 0) * 0.5
    ph = (xx * ribs) % 1.0
    prof = np.where(ph < 0.5, 0.5 + 0.5 * np.sin(ph * 2 * math.pi + 0.0), 0.5 + 0.5 * np.sin(ph * 2 * math.pi))
    shade = 1.0 - rib_depth * (0.5 - 0.5 * np.cos(ph * 2 * math.pi))     # groove darker
    shade = shade + 0.35 * rib_depth * np.sin(ph * 2 * math.pi)           # one flank lit, one shaded
    npan = int(round(tile / panel_w))
    rng = np.random.default_rng(seed + 2); tone = 1.0 + (0.10 if tile >= 4 else 0.04) * rng.normal(size=npan); tone[rng.integers(0, npan, 1)] = 1.16
    pid = np.minimum((xx * npan).astype(int), npan - 1)
    panel = tone[pid]
    seam = (np.abs(((xx * npan) % 1.0)) < 0.006) | (np.abs(((xx * npan) % 1.0) - 1) < 0.006)
    streak = np.tile(np.interp(np.linspace(0, 53, S, endpoint=False), np.arange(54), np.append(np.random.default_rng(seed + 3).random(53), 0)[:54])[None, :], (S, 1))
    img = col(base)[None, None, :] * (0.92 + 0.14 * n[..., None]) * shade[..., None] * panel[..., None] * (1 - stain + stain * 2 * streak[..., None] * 0.5 + 0.0)
    img *= (1 - 0.18 * seam[..., None])
    hs = (np.abs(yy - 0.0) < 0.004) | (np.abs(yy - 1.0) < 0.004)
    img *= (1 - 0.10 * hs[..., None])
    if rust > 0:
        r = np.clip((pn(S, S, 8, seed + 5, 1) - 0.70) * 5, 0, 1) * rust
        img = img * (1 - r[..., None]) + col((130, 112, 98))[None, None, :] * r[..., None]
    save(name, img)


def door(name="tw_door", base=(150, 160, 170)):
    """1 m x 1 m roll-up door: 10 horizontal slats, soft blue-grey steel, edge shadow lines."""
    S = 512
    yy, xx = grid(S, S)
    sl = (yy * 10) % 1.0
    shade = 0.80 + 0.28 * np.sin(sl * math.pi) ** 0.6
    n = pn(S, S, 16, 41, 1)
    img = col(base)[None, None, :] * shade[..., None] * (0.92 + 0.14 * n[..., None])
    img *= (1 - 0.45 * (sl < 0.06)[..., None])
    save(name, img)


def silo():
    """U 6 m x V 8 m: white slip-formed concrete silo shell: faint vertical form lines each 0.5 m, horizontal lift joints each 4 m, grey weathering streaks, a few rust drips."""
    H, W = 1024, 768
    yy, xx = grid(H, W)
    n = pn(H, W, 32, 51, 1) * 0.5 + pn(H, W, 4, 52, 0) * 0.5
    img = col((228, 230, 230))[None, None, :] * (0.90 + 0.14 * n[..., None])
    fl = (xx * 12) % 1.0
    img *= (1 - 0.07 * (fl < 0.04)[..., None])
    lift = (yy * 2) % 1.0
    img *= (1 - 0.12 * ((lift < 0.012) | (lift > 0.99))[..., None])
    st = np.tile(np.interp(np.linspace(0, 31, W, endpoint=False), np.arange(32), np.append(np.random.default_rng(53).random(31), 0)[:32])[None, :], (H, 1))
    grad = np.clip(0.4 + 0.8 * (1 - yy), 0, 1)
    img *= (1 - 0.13 * (st * grad)[..., None])
    rs = np.clip((pn(H, W, 8, 54, 1) - 0.72) * 5, 0, 1) * (0.3 + 0.7 * st)
    img = img * (1 - 0.30 * rs[..., None]) + col((150, 138, 128))[None, None, :] * 0.30 * rs[..., None]
    save("tw_silo", img)


def pile():
    """1 m tile: dark creosoted timber pile, vertical grain."""
    S = 256
    yy, xx = grid(S, S)
    n = np.tile(np.interp(np.linspace(0, 20, S, endpoint=False), np.arange(21), np.append(np.random.default_rng(61).random(20), 0)[:21])[None, :], (S, 1))
    img = col((74, 66, 58))[None, None, :] * (0.7 + 0.5 * n[..., None]) * (0.9 + 0.2 * pn(S, S, 8, 62, 1)[..., None])
    save("tw_pile", img)


def container(name, base, S=512):
    """2.4 m x 2.6 m container side: 12 vertical ribs, frame rails top and bottom, weathering."""
    yy, xx = grid(S, S)
    ph = (xx * 12) % 1.0
    shade = 0.84 + 0.2 * np.sin(ph * 2 * math.pi) * 0.7 + 0.1
    n = pn(S, S, 16, 71, 1)
    img = col(base)[None, None, :] * shade[..., None] * (0.92 + 0.16 * n[..., None])
    fr = (yy < 0.05) | (yy > 0.95)
    img = np.where(fr[..., None], img * 0.78, img)
    save(name, img)


def grass(S=512):
    yy, xx = grid(S, S)
    fine = pn(S, S, 2, 81, 0); mid = pn(S, S, 16, 82, 1); big = pn(S, S, 128, 83, 2)
    base = col((78, 112, 48))[None, None, :]; dry = col((124, 130, 66))[None, None, :]
    k = (0.55 * big + 0.25 * mid)[..., None]
    img = (base * (1 - 0.55 * k) + dry * 0.55 * k) * (0.80 + 0.30 * fine[..., None])
    save("tw_grass", img)


def timber(S=512):
    """4 m x 4 m weathered pier planks: grey-brown boards 0.15 m wide along U with gaps."""
    yy, xx = grid(S, S)
    row = (yy * 26) % 1.0
    n = np.tile(np.interp(np.linspace(0, 26, S, endpoint=False), np.arange(27), np.append(np.random.default_rng(91).random(26), 0)[:27])[None, :].T, (1, S))
    grain = pn(S, S, 2, 92, 0)
    img = col((132, 120, 106))[None, None, :] * (0.78 + 0.34 * n[..., None]) * (0.9 + 0.2 * grain[..., None])
    img *= (1 - 0.6 * (row < 0.07)[..., None])
    save("tw_timber", img)


def make_all():
    os.makedirs(TEX, exist_ok=True)
    fascia(); asphalt(); concrete()
    corrugated("tw_shedwall", (200, 203, 205), 20, 0.22, 1.0, seed=30, stain=0.10)
    corrugated("tw_shedwall2", (186, 190, 194), 20, 0.22, 1.0, seed=34, stain=0.12, rust=0.4)   # slightly cooler grey sheds
    corrugated("tw_roof", (146, 149, 152), 16, 0.26, 1.0, seed=36, stain=0.12, rust=0.35)
    door(); door("tw_door_b", (96, 124, 158)); door("tw_door_g", (96, 122, 108)); door("tw_door_r", (150, 150, 152)); silo(); pile(); grass(); timber()
    container("tw_cont_white", (232, 232, 228)); container("tw_cont_blue", (86, 112, 146)); container("tw_cont_grey", (150, 156, 158))


if __name__ == "__main__":
    make_all()
    print("textures done", sorted(os.listdir(TEX)))

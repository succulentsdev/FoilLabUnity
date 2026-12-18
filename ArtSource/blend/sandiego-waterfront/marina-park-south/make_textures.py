"""Numpy textures for marina-park-south (run inside Blender). All tileable; tile sizes in metres are noted per texture."""
import os, math, numpy as np, bpy, sys
HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.join(HERE, "textures")
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "_shared"))
from palms import _noise, _col


def _save(name, rgb):
    h, w, _ = rgb.shape
    rgba = np.ones((h, w, 4), dtype=np.float32); rgba[..., :3] = np.clip(rgb, 0, 1)
    img = bpy.data.images.new(name, w, h, alpha=False)
    img.pixels.foreach_set(rgba.ravel()); img.filepath_raw = os.path.join(TEX, name + ".png"); img.file_format = "PNG"; img.save(); bpy.data.images.remove(img)


def grass(S=512):
    """8 m tile: mown park grass, fine blade noise, broad light/dark patches, faint mowing stripes (every 2 m)."""
    yy, xx = np.mgrid[0:S, 0:S] / S
    fine = _noise(S, S, 2, 1, 0); mid = _noise(S, S, 12, 2, 1); big = _noise(S, S, 96, 3, 2)
    stripe = 0.5 + 0.5 * np.cos(xx * 2 * math.pi * 4)
    base = _col((70, 112, 40))[None, None, :]
    dry = _col((118, 128, 58))[None, None, :]
    k = (0.55 * big + 0.25 * mid)[..., None]
    img = base * (1 - 0.55 * k) + dry * (0.55 * k)
    img *= (0.80 + 0.30 * fine[..., None]) * (0.94 + 0.10 * stripe[..., None])
    _save("mps_grass", img)


def concrete_cap(S=512):
    """4 m tile: pale precast seawall cap / curb: warm light grey, fine pitting, saw-cut joint at the tile edge."""
    n = _noise(S, S, 24, 4, 1) * 0.5 + _noise(S, S, 3, 5, 0) * 0.5
    img = _col((196, 192, 184))[None, None, :] * (0.86 + 0.22 * n[..., None])
    img[:3, :] *= 0.6; img[:, :3] *= 0.6
    _save("mps_cap", img)


def wall_face(S=512):
    """U 6 m x V 4.8 m (V 0 = z -1.4): weathered pale-grey cast concrete, horizontal pour lines every 1.2 m, dark wet/algae band low, soft vertical streaks, seamless in U."""
    yy, xx = np.mgrid[0:S, 0:S] / S
    n = _noise(S, S, 24, 6, 1) * 0.6 + _noise(S, S, 4, 7, 0) * 0.4
    rng = np.random.default_rng(77); knots = rng.random(24); xs = np.linspace(0, 24, S, endpoint=False)
    streak1 = np.interp(xs, np.arange(25), np.append(knots, knots[0])); streak = np.tile(streak1[None, :], (S, 1))
    img = _col((165, 162, 155))[None, None, :] * (0.88 + 0.22 * n[..., None]) * (0.97 + 0.06 * streak[..., None])
    pour = (yy * 4.0) % 1.0
    img[(pour < 0.012) | (pour > 0.99)] *= 0.72
    wet = np.clip((0.40 - yy) / 0.10, 0, 1)[..., None]
    img = img * (1 - wet) + _col((70, 72, 62))[None, None, :] * (0.85 + 0.3 * n[..., None]) * wet
    _save("mps_wallface", img)


def paver(S=512):
    """4 m tile: promenade paving, 1 m x 1 m light concrete panels with broom finish and darker joints, slight tonal variation per panel."""
    n = _noise(S, S, 16, 9, 1)
    img = _col((186, 178, 166))[None, None, :] * (0.88 + 0.2 * n[..., None])
    q = S // 4
    for i in range(4):
        for j in range(4):
            t = 0.92 + 0.12 * ((i * 7 + j * 13) % 5) / 5.0
            img[i * q:(i + 1) * q, j * q:(j + 1) * q] *= t
    for k in range(4):
        o = k * q; img[o:o + 4, :] = _col((110, 104, 96)); img[:, o:o + 4] = _col((110, 104, 96))
    img *= (0.94 + 0.1 * _noise(S, S, 2, 10, 0)[..., None])
    _save("mps_paver", img)


def rock(S=256):
    """Riprap granite: grey with brown/white speckle and lichen patches; 3 m tile."""
    n = _noise(S, S, 20, 11, 1) * 0.5 + _noise(S, S, 4, 12, 0) * 0.5
    img = _col((152, 142, 126))[None, None, :] * (0.78 + 0.5 * n[..., None])
    sp = _noise(S, S, 2, 13, 0)
    img[sp > 0.8] = img[sp > 0.8] * 0.5 + _col((220, 215, 205)) * 0.4
    img[sp < 0.12] *= 0.6
    li = _noise(S, S, 32, 14, 1)
    img[li > 0.78] = img[li > 0.78] * 0.7 + _col((150, 150, 100)) * 0.3
    _save("mps_rock", img)


def shell_white(S=512):
    """4 m x 4 m: Rady Shell membrane panel, warm white, seam lines at the tile edge, very fine weave, light dirt streaks."""
    n = _noise(S, S, 48, 15, 2); fine = _noise(S, S, 2, 16, 0)
    img = _col((236, 235, 230))[None, None, :] * (0.94 + 0.06 * n[..., None]) * (0.985 + 0.03 * fine[..., None])
    yy = np.mgrid[0:S, 0:S][0] / S
    img *= (1 - 0.05 * np.clip(_noise(S, S, 10, 17, 1) - 0.6, 0, 1) * 3)[..., None]
    for o in (0, S // 2):
        img[o:o + 3, :] *= 0.62; img[:, o:o + 3] *= 0.62
    _save("mps_shell", img)


def timber(S=512):
    """4 m tile: weathered grey-brown deck planks 0.15 m wide (long grain along U), gaps between."""
    yy, xx = np.mgrid[0:S, 0:S] / S
    grain = _noise(S, S, 4, 18, 0); grain = np.repeat(_noise(S, 8, 1, 19, 0)[:, :1], S, axis=1) * 0 + _noise(S, S, 3, 20, 0)
    n = _noise(S, S, 12, 21, 1)
    img = _col((132, 112, 92))[None, None, :] * (0.7 + 0.5 * n[..., None]) * (0.9 + 0.2 * grain[..., None])
    p = (yy * 4 / 0.15) % 1.0
    img[p < 0.06] = _col((40, 32, 26))
    tone = ((np.floor(yy * 4 / 0.15) * 0.618) % 1.0)[..., None]
    img *= 0.88 + 0.22 * tone
    _save("mps_timber", img)


def pile(S=128):
    """Weathered creosote pile: dark brown, vertical cracks, green/white splash band; V tile 3 m."""
    yy, xx = np.mgrid[0:S, 0:S] / S
    n = _noise(S, S, 4, 22, 0); crack = _noise(S, 16, 1, 23, 0); crack = np.resize(np.repeat(crack, 8, axis=1), (S, S))
    img = _col((70, 58, 46))[None, None, :] * (0.7 + 0.5 * n[..., None]) * (0.8 + 0.4 * crack[..., None])
    band = np.clip(1 - np.abs(yy - 0.25) / 0.2, 0, 1)[..., None]
    img = img * (1 - 0.5 * band) + _col((90, 104, 70)) * 0.5 * band
    _save("mps_pile", img)


def tree_leaf(S=256):
    """Broadleaf canopy: dense dark-green leaf mass with sunlit speckle."""
    n = _noise(S, S, 10, 24, 1); f = _noise(S, S, 3, 25, 0)
    img = _col((66, 108, 46))[None, None, :] * (0.65 + 0.7 * n[..., None]) * (0.7 + 0.5 * f[..., None])
    lit = f > 0.78
    img[lit] = img[lit] * 0.6 + _col((120, 150, 60)) * 0.4
    _save("mps_leaf", img)


def tree_bark(S=128):
    n = _noise(S, S, 6, 26, 1); crack = np.resize(np.repeat(_noise(S, 16, 1, 27, 0), 8, axis=1), (S, S))
    img = _col((128, 112, 98))[None, None, :] * (0.65 + 0.5 * n[..., None]) * (0.75 + 0.5 * crack[..., None])
    _save("mps_bark", img)


def make_all():
    os.makedirs(TEX, exist_ok=True)
    for f in (grass, concrete_cap, wall_face, paver, rock, shell_white, timber, pile, tree_leaf, tree_bark): f()
    print("textures ->", TEX)


if __name__ == "__main__":
    make_all()

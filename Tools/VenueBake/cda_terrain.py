"""CDA DEM sampler (web frame x, wz) for Blender-side placement: mirrors TerrainQueries (near level, then mid)."""
import numpy as np
from PIL import Image
S = 0.7
class Level:
    def __init__(s, path, half_geo):
        a = np.array(Image.open(path).convert('RGB')).astype(np.float64)
        s.h = (a[..., 0] * 256 + a[..., 1]) / 10 - 200; s.h *= S
        s.w = a[..., 2] > 127
        s.H, s.W = s.h.shape; s.half = half_geo * S; s.px = 2 * s.half / s.W
    def inside(s, x, z): return abs(x) < s.half - s.px and abs(z) < s.half - s.px
    def idx(s, x, z): return min(max(int((z + s.half) / s.px), 0), s.H - 1), min(max(int((x + s.half) / s.px), 0), s.W - 1)
    def height(s, x, z):
        fx = min(max((x + s.half) / s.px - .5, 0), s.W - 1.0001); fz = min(max((z + s.half) / s.px - .5, 0), s.H - 1.0001)
        ix, iz = int(fx), int(fz); tx, tz = fx - ix, fz - iz; a = s.h
        wat = s.w
        v = lambda j, i: min(a[j, i], 0) if wat[j, i] else max(a[j, i], 0)
        return (v(iz, ix) * (1 - tx) + v(iz, ix + 1) * tx) * (1 - tz) + (v(iz + 1, ix) * (1 - tx) + v(iz + 1, ix + 1) * tx) * tz
    def water(s, x, z): j, i = s.idx(x, z); return bool(s.w[j, i])
class Terrain:
    def __init__(s, root):
        b = root + '/Assets/FoilLab/Data/Baked/'
        s.lv = [Level(b + 'cda-near.png.bytes', 1600), Level(b + 'cda-mid.png.bytes', 8000)]
    def L(s, x, z): return s.lv[0] if s.lv[0].inside(x, z) else s.lv[1]
    def height(s, x, z): return s.L(x, z).height(x, z)
    def water(s, x, z): return s.L(x, z).water(x, z)

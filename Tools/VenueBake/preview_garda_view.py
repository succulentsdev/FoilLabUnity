"""Offline director preview of Lake Garda from the spawn (the venues.json origin), straight from the baked DEMs. No Unity needed.

  python -I Tools/VenueBake/preview_garda_view.py [outdir]        (default Shots/GardaPreview/)

Needs bake_venue_dem.py + bake_venue_ground.py garda run first. Writes garda_N|E|S|W.png (1600x500, 3 m eye height, 70 deg horizontal FOV)
and garda_aerial_NNE.png (1600x600, 250 m altitude, looking NNE, 20 deg compass).
Exact heightfield ray cast in 2.5D: a pitch-0 camera makes every image column a vertical plane, so each column marches its azimuth once
(sample spacing 0.4 % of the distance, from 5 m out to 55 km) and every pixel finds its first hit with a searchsorted on the running maximum of
the elevation angle. Heights are real geo metres (vertical scale exact; the sim's x0.7 world scale is not applied), mid DEM inside +-8 km, far
DEM outside. Earth curvature is ignored. Colours come from bake_venue_ground.alpine_land on the DEM grids (the same palette and zoning as the
ground mesh vertex colours); sun from the SW at 35 deg elevation (diffuse + sky ambient, no cast shadows); water is deep blue-green plus a
Fresnel reflection of a gradient sky (no mirrored mountains); aerial perspective: transmittance exp(-sigma d exp(-h_mid / 2200)), sigma set so
low ground at 15 km is 40 % veiled, bluish-grey and warmer toward the sun. Tone mapped (filmic), sRGB.
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import bake_venue_ground as G  # noqa: E402

VID = "garda"
S = G.S
HALF = {"mid": 8000.0, "far": 40000.0}
BEARING = np.radians(G.VENUES[VID]["bearing"])
SUN_AZ, SUN_EL = np.radians(225.0), np.radians(35.0)
SIGMA = -np.log(0.6) / 15000.0


def compass_to_geo(az):
    """Unit (x, z) geo direction of a compass azimuth (rad): east = sin, north = cos, then the venue frame (bearing of +x)."""
    e, n = np.sin(az), np.cos(az)
    return e * np.sin(BEARING) + n * np.cos(BEARING), e * np.sin(BEARING + np.pi / 2) + n * np.cos(BEARING + np.pi / 2)


class Layer:
    def __init__(self, level):
        hw, water = G.decode(VID, level)   # world m
        h = (hw / S).astype(np.float32)    # geo m
        n = h.shape[0]; self.n = n; self.half = HALF[level]; self.px = 2 * self.half / n
        c = (-self.half + (np.arange(n) + 0.5) * self.px) * S
        X, Z = np.meshgrid(c, c)
        col = G.alpine_land(VID, level, X, Z, hw, water, self.px * S, np.zeros_like(hw), hw, self.px * S).astype(np.float32)
        col = np.where(water[..., None], np.array([0.02, 0.07, 0.08], np.float32), col)
        hy, hx = np.gradient(h, self.px)
        nrm = np.stack([-hx, np.ones_like(h), -hy], -1); nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
        self.ch = np.concatenate([h[None], water[None].astype(np.float32), np.moveaxis(col, -1, 0), np.moveaxis(nrm, -1, 0).astype(np.float32)], 0)
        print(f"  {level}: {n}px @ {self.px:.1f} m/px, max {h.max():.0f} m")

    def inside(self, x, z, m=0.0):
        return (np.abs(x) < self.half - m) & (np.abs(z) < self.half - m)

    def sample(self, x, z, idx):
        fi = np.clip((x + self.half) / self.px - 0.5, 0, self.n - 1.001); fj = np.clip((z + self.half) / self.px - 0.5, 0, self.n - 1.001)
        return [ndi.map_coordinates(self.ch[k], [fj, fi], order=1) for k in idx]


MID, FAR = None, None


def sample(x, z, idx):
    """Channels idx at geo (x, z): mid inside its square (a 100 m blend would add nothing here), far elsewhere."""
    out_far = FAR.sample(x, z, idx); m = MID.inside(x, z, 20)
    if not m.any(): return out_far
    out_mid = MID.sample(np.where(m, x, 0), np.where(m, z, 0), idx)
    return [np.where(m, a, b) for a, b in zip(out_mid, out_far)]


def tonemap(c):
    c = c * 0.85
    c = (c * (2.51 * c + 0.03)) / (c * (2.43 * c + 0.59) + 0.14)
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def sky(elev, sun_dot):
    e = np.clip(elev, 0, np.pi / 2)[..., None]
    t = np.sin(e) ** 0.55
    hor, zen = np.array([0.40, 0.50, 0.66]), np.array([0.09, 0.22, 0.52])
    s = hor + (zen - hor) * t
    return s + np.array([0.9, 0.55, 0.25]) * (np.maximum(sun_dot, 0) ** 6 * 0.35)[..., None]


def render(path, w, h, az_deg, eye_h, horizon_frac, hfov=70.0):
    f = (w / 2) / np.tan(np.radians(hfov) / 2)
    az0 = np.radians(az_deg)
    u = (np.arange(w) + 0.5 - w / 2) / f                       # tan of azimuth offset
    ph = np.arctan(u)
    cols = az0 + ph
    dx, dz = compass_to_geo(cols)
    K = 2600
    d = 5.0 * 1.004 ** np.arange(K); d = d[d < 55000.0]
    px_, pz_ = dx[:, None] * d[None], dz[:, None] * d[None]
    hh = sample(px_.ravel(), pz_.ravel(), [0])[0].reshape(px_.shape)
    T = (hh - eye_h) / d[None]
    M = np.maximum.accumulate(T, axis=1)
    v = (np.arange(h) + 0.5 - horizon_frac * h)               # px below horizon
    tane = -(v[:, None] / f) / np.cos(ph)[None]                # (h, w) tan of elevation, planar camera
    sdx, sdz = compass_to_geo(SUN_AZ); sun = np.array([sdx * np.cos(SUN_EL), np.sin(SUN_EL), sdz * np.cos(SUN_EL)])
    sun_col = np.array([1.00, 0.93, 0.80]) * 1.9
    img = np.zeros((h, w, 3))
    for c in range(w):
        te = tane[:, c]
        k = np.searchsorted(M[c], te, side="left")
        hit = k < len(d)
        kk = np.clip(k, 1, len(d) - 1)
        m0, m1 = M[c, kk - 1], M[c, kk]
        fr = np.clip((te - m0) / np.maximum(m1 - m0, 1e-9), 0, 1)
        dist = np.where(hit, d[kk - 1] + (d[kk] - d[kk - 1]) * fr, d[-1])
        hx_, hz_ = dx[c] * dist, dz[c] * dist
        # view vector (geo, unit) of each pixel: horizontal dir (dx, dz) * cos e, up sin e
        ce = 1 / np.sqrt(1 + te * te); se = te * ce
        el = np.arctan(te)
        vdir = np.stack([dx[c] * ce, se, dz[c] * ce], -1)
        sdot = vdir @ sun
        ch = sample(hx_, hz_, [0, 1, 2, 3, 4, 5, 6, 7])
        ht, wat, alb, nrm = ch[0], ch[1] > 0.5, np.stack(ch[2:5], -1), np.stack(ch[5:8], -1)
        nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
        ndl = np.clip(nrm @ sun, 0, 1)
        amb = np.array([0.30, 0.40, 0.62]) * (0.55 + 0.45 * nrm[:, 1:2])
        lit = alb * (sun_col[None] * ndl[:, None] + amb * 0.9)
        # water: deep body colour + Fresnel sky reflection + sun glint
        cos_t = np.clip(np.abs(se), 0.02, 1)
        F = 0.02 + 0.98 * (1 - cos_t) ** 5
        refl = sky(np.abs(el), sdot) * 0.9
        wcol = alb * 0.55 + refl * F[:, None] + sun_col[None] * (np.clip(sdot, 0, 1) ** 400 * 6 * F)[:, None]
        surf = np.where(wat[:, None], wcol, lit)
        # aerial perspective: denser low, thinner at height
        hmid = np.maximum((np.maximum(ht, 0) + eye_h) / 2, 0)
        tr = np.exp(-SIGMA * dist * np.exp(-hmid / 2200.0))
        warm = np.clip(sdot, 0, 1) ** 4
        haze = np.array([0.30, 0.38, 0.52])[None] + np.array([0.22, 0.12, 0.03])[None] * warm[:, None]
        skyc = sky(el, sdot)
        sky_tr = np.exp(-SIGMA * 30000.0 * np.exp(-0.0 / 2200.0))
        col = np.where(hit[:, None], surf * tr[:, None] + haze * (1 - tr[:, None]), skyc * 0 + (skyc + (haze - skyc) * (0.5 * np.exp(-np.clip(el, 0, 1) * 18))[:, None]))
        img[:, c] = col
    out = (tonemap(img) * 255 + 0.5).astype(np.uint8)
    Image.fromarray(out, "RGB").save(path)
    print("  wrote", path)


if __name__ == "__main__":
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else HERE.parents[1] / "Shots" / "GardaPreview"
    out.mkdir(parents=True, exist_ok=True)
    MID, FAR = Layer("mid"), Layer("far")
    for name, az in (("N", 0), ("E", 90), ("S", 180), ("W", 270)):
        render(out / f"garda_{name}.png", 1600, 500, az, 3.0, 0.62)
    render(out / "garda_aerial_NNE.png", 1600, 600, 20, 250.0, 0.55)

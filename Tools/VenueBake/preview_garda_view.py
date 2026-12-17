"""Offline director preview of Lake Garda from the spawn (the venues.json origin), straight from the baked DEMs. No Unity needed.

  python -I Tools/VenueBake/preview_garda_view.py [outdir] [--sun COMPASS_AZ ELEV_DEG]        (default Shots/GardaPreview/)

With no --sun: the five views at the default sun (compass 225, 35 deg) plus the low-sun set: garda_E_low.png and garda_aerial_NNE_low.png (sun at
compass 265, 8 deg: late evening, Baldo's west face lit, valleys in shadow) and garda_W_morning.png (sun at compass 95, 10 deg: the west shore's
ridges throw shadows down the slopes toward the lake). With --sun: only the five views, files named garda_<view>_sun<az>_<el>.png.
Cast shadows (land only) use the baked horizon maps (bake_venue_horizon.py run first), the same ones TerrainGround.shader samples: sin(horizon) of the
two nearest of 16 azimuths, lerped, then smoothstep over sin(sun elevation) with the shader's penumbra (sun disc 0.27 deg + 1.5 deg mid / 3 deg far).

Needs bake_venue_dem.py + bake_venue_ground.py garda run first. Writes garda_N|E|S|W.png (1600x500, 3 m eye height, 70 deg horizontal FOV)
and garda_aerial_NNE.png (1600x600, 250 m altitude, looking NNE, 20 deg compass).
Options: --nowide skips the wide ring (the before-wide comparison); --spawn only garda_spawn_wall / _N / _S (1600x700, 70 deg, looking at the sheer wall and along the fjord).
Level priority at each sample: mid (+-8 km) > wide (+-22 km, 21.5 m/px, render-only) > far (+-40 km).
Exact heightfield ray cast in 2.5D: a pitch-0 camera makes every image column a vertical plane, so each column marches its azimuth once
(sample spacing 0.4 % of the distance, from 5 m out to 55 km) and every pixel finds its first hit with a searchsorted on the running maximum of
the elevation angle. Heights are real geo metres (vertical scale exact; the sim's x0.7 world scale is not applied), mid DEM inside +-8 km, wide inside +-22 km, far
DEM outside. Earth curvature is ignored. Colours come from bake_venue_ground.alpine_land on the DEM grids (the same palette and zoning as the
ground mesh vertex colours); sun from the SW at 35 deg elevation (diffuse + sky ambient + horizon-map cast shadows); water is deep blue-green plus a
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
import bake_venue_macro as BM  # noqa: E402
import bake_venue_rock as RK  # noqa: E402

VID = "garda"
S = G.S
HALF = {"mid": 8000.0, "wide": 22000.0, "far": 40000.0}
BEARING = np.radians(G.VENUES[VID]["bearing"])
SUN_AZ, SUN_EL = np.radians(225.0), np.radians(35.0)
HOR_LO, HOR_HI = -0.10, 0.80
PEN_DEG = {"mid": 0.27 + 1.5, "far": 0.27 + 3.0}   # full penumbra width, as FoilLabTerrainShadow.hlsl
RES = HERE.parents[1] / "Assets" / "FoilLab" / "Resources" / "TerrainMacro"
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
        rock = np.asarray(Image.open(BM.OUT / f"{VID}-{level}-rock.bytes").convert("RGBA")).astype(np.float32) / 255.0   # channels 8..11: R rock, G scree, B tone, A streaks
        self.ch = np.concatenate([h[None], water[None].astype(np.float32), np.moveaxis(col, -1, 0), np.moveaxis(nrm, -1, 0).astype(np.float32), np.moveaxis(rock, -1, 0)], 0)
        print(f"  {level}: {n}px @ {self.px:.1f} m/px, max {h.max():.0f} m")

    def inside(self, x, z, m=0.0):
        return (np.abs(x) < self.half - m) & (np.abs(z) < self.half - m)

    def sample(self, x, z, idx):
        fi = np.clip((x + self.half) / self.px - 0.5, 0, self.n - 1.001); fj = np.clip((z + self.half) / self.px - 0.5, 0, self.n - 1.001)
        return [ndi.map_coordinates(self.ch[k], [fj, fi], order=1) for k in idx]


class Horizon:
    """The 16-azimuth horizon maps of one level (1024^2), sin(elevation), azimuth k = web direction (cos, sin)(k * 22.5 deg) in (x, z)."""
    def __init__(self, level):
        import io
        tex = [np.asarray(Image.open(io.BytesIO((RES / f"{VID}-{level}-horizon{t}.bytes").read_bytes())).convert("RGBA")) for t in range(4)]
        self.hor = np.stack([tex[k >> 2][..., k & 3] for k in range(16)]).astype(np.float32) / 255 * (HOR_HI - HOR_LO) + HOR_LO
        self.n = self.hor.shape[1]; self.half = HALF[level]; self.px = 2 * self.half / self.n; self.level = level
        self.cur = None

    def set_sun(self, az_web, sun_sin):
        t = (az_web % (2 * np.pi)) * 16 / (2 * np.pi); k0 = int(np.floor(t)) % 16; f = t - np.floor(t)
        self.cur = self.hor[k0] * (1 - f) + self.hor[(k0 + 1) % 16] * f
        self.sun_sin = sun_sin; self.w = np.sin(np.radians(PEN_DEG[self.level] * 0.5))

    def vis(self, x, z):
        fi = np.clip((x + self.half) / self.px - 0.5, 0, self.n - 1.001); fj = np.clip((z + self.half) / self.px - 0.5, 0, self.n - 1.001)
        h = ndi.map_coordinates(self.cur, [fj, fi], order=1)
        t = np.clip((self.sun_sin - h + self.w) / (2 * self.w), 0, 1)
        return t * t * (3 - 2 * t)


MID, WIDE, FAR = None, None, None   # WIDE: the render-only +-22 km ring (None with --nowide: the before-wide comparison renders)
SPAWN_WALL_AZ = 300.0   # compass azimuth from the spawn to the sheer wall (the spot search of the origin pick)
CLIFF = None   # {'close': (x, z, az), 'mid': (x, z, az)}: set after the DEM is known (find_cliff_views)


def rock_look(alb, nrm, rk, ht, x, z, fp_m):
    """Port of FoilLabTerrainMacro.hlsl (FL_RockNormal + the rock part of FL_PrealpineLook), per ray hit. x, z geo m; fp_m geo m per pixel on the ground."""
    ss = RK.ss; n2 = lambda cell, sd: RK.noise2(x.astype(np.float32), z.astype(np.float32), cell / S, sd)
    fp = np.maximum(fp_m * S, 0.001); h = ht * S; hw = fp * 0.9
    elev = ht + 65.0
    n1 = n2(420, 61); nb = n2(1500, 62)
    det = 1 - ss(1.0, 6.0, fp)
    r = rk[0] + (n2(5.5, 63) * 0.6 + n2(1.9, 64) * 0.4 - 0.5) * 0.42 * det
    rock = ss(0.36, 0.64, r)
    steep = 1 - nrm[:, 1]
    # normal perturbation: bedding steps and jointing, rock only, each faded by its footprint
    sd = nrm[:, [0, 2]] / (np.linalg.norm(nrm[:, [0, 2]], axis=1, keepdims=True) + 1e-5); tg = np.stack([-sd[:, 1], sd[:, 0]], 1)
    m = rock * ss(0.15, 0.30, steep)
    nn = n2(37, 65); hb = h + 2.0 * np.sin(h * 0.21 + nn) + 1.2 * np.sin(h * 0.57 + 2.0); p1 = hb * 1.25 + (nn - 0.5) * 6.0; p2 = hb * 0.37 + nn * 4.0   # as the shader: irregular bed spacing
    ba = 0.35 + 1.3 * RK.noise2((h * 0.11 * 40).astype(np.float32), (x * S * 0.017 * 40).astype(np.float32), 40.0, 69)
    bed = ((np.sin(p1) + 0.45 * np.sin(2 * p1 + 1.3)) * 0.05 * (1 - ss(0.15, 0.6, hw * 1.25)) + np.sin(p2) * 0.04 * (1 - ss(0.15, 0.6, hw * 0.37))) * ba
    joint = (n2(8, 66) * 0.6 + n2(3, 76) * 0.4 - 0.5) * 0.26 * ba * (1 - ss(0.15, 0.6, fp / 3.0))
    nxz = nrm[:, [0, 2]] + (sd * bed[:, None] + tg * joint[:, None]) * m[:, None]
    nl = (nxz ** 2).sum(1); nxz = np.where((nl > 0.9801)[:, None], nxz * (0.99 / np.sqrt(np.maximum(nl, 1e-6)))[:, None], nxz)
    nrm2 = np.stack([nxz[:, 0], np.sqrt(np.maximum(1 - (nxz ** 2).sum(1), 1e-4)), nxz[:, 1]], 1)
    # colour
    scree = ss(0.05, 0.55, rk[1] * (0.6 + 0.8 * (n2(55, 78) + (0.5 - n2(55, 78)) * ss(0.5, 2.0, fp / 55.0)))) * (1 - rock)
    cW, cN, cS = np.array([0.120, 0.113, 0.100]), np.array([0.190, 0.180, 0.155]), np.array([0.340, 0.270, 0.185])
    cStreak, cScree = np.array([0.050, 0.048, 0.043]), np.array([0.172, 0.172, 0.162])
    b = rk[2][:, None]
    rc = np.where(b < 0.5, cW + (cN - cW) * (b * 2), cN + (cS - cN) * ss(0.55, 0.85, b))
    tier = elev / 46.0 + (n1 - 0.5) * 1.5
    th = np.modf(np.sin(np.floor(tier) * 12.9898) * 43758.5453)[0] % 1.0
    rc = rc * (1 + (th - 0.5) * 0.22 * (1 - ss(0.3, 1.0, hw / 32.2)))[:, None]
    rockZone = ss(1850, 2150, elev + (n1 - 0.5) * 72)
    hbc = h + 2.0 * np.sin(h * 0.21 + n1) + 1.2 * np.sin(h * 0.57 + 2.0)
    rc = rc * (1 + 0.05 * np.sin(hbc * 0.9 + (n1 - 0.5) * 5) * (1 - ss(0.4, 1.2, hw * 0.9)) + 0.07 * np.sin(hbc * 0.26 + (nb - 0.5) * 4) * (1 - ss(0.4, 1.2, hw * 0.26)))[:, None]
    sdn = nrm[:, [0, 2]] / (np.linalg.norm(nrm[:, [0, 2]], axis=1, keepdims=True) + 1e-5); tgn = np.stack([-sdn[:, 1], sdn[:, 0]], 1)   # smooth (unperturbed) fall line
    lx = x * S - 256.0 * np.floor(x * S / 256.0 + 0.5); lz = z * S - 256.0 * np.floor(z * S / 256.0 + 0.5)
    sc3 = (lx * tgn[:, 0] + lz * tgn[:, 1]).astype(np.float32); hh_ = h.astype(np.float32)
    sN = RK.noise2(sc3 + 40.0, hh_ * 3.0 / 40.0, 3.0, 70) * 0.6 + RK.noise2(sc3 - 9.0, hh_ * 1.1 / 14.0, 1.1, 71) * 0.4
    seg = 1.0
    thin = ss(0.50, 0.72, sN * (0.45 + 1.0 * rk[3])) * seg
    streak = thin + (rk[3] * 0.35 - thin) * ss(0.6, 2.0, fp / 3.0)
    fd = lambda cell: 1 - ss(0.3, 1.0, fp / cell)
    grain = (n2(23, 72) - 0.5) * 0.26 * fd(23) + (n2(7, 73) - 0.5) * 0.22 * fd(7) + (n2(2.3, 74) - 0.5) * 0.16 * fd(2.3)
    rc = rc * (1 + grain)[:, None]
    rc = rc + (cStreak - rc) * (streak * 0.85)[:, None]
    sc = cScree[None] * (0.85 + 0.3 * n2(9, 68) + (n2(2.2, 75) - 0.5) * 0.28 * fd(2.2))[:, None]
    meadow = ss(1450, 1750, elev + (n1 - 0.5) * 84) * (1 - rockZone)
    ledge = np.array([0.020, 0.027, 0.014])[None] * (0.8 + 0.5 * n1)[:, None]
    veg = alb + (ledge - alb) * (0.75 * ss(0.17, 0.27, steep) * (1 - meadow) * (1 - rockZone))[:, None]
    out = veg + (rc - veg) * rock[:, None]
    out = out + (sc - out) * (scree * 0.92)[:, None]
    out = np.where((rk[0] + rk[1] + 0.0 > -1)[:, None] & (ht > 1.0)[:, None], out, alb)
    return out, nrm2
HMID, HFAR = None, None


def sun_vis(x, z):
    """Terrain cast-shadow visibility 0..1: mid horizon map inside its extent (blended out over its outer 20 %), far outside."""
    vf = HFAR.vis(x, z); em = np.maximum(np.abs(x), np.abs(z)) / HMID.half
    wm = 1 - np.clip((em - 0.80) / 0.17, 0, 1); wm = wm * wm * (3 - 2 * wm)
    if not (wm > 0).any(): return vf
    return vf + (HMID.vis(np.where(wm > 0, x, 0), np.where(wm > 0, z, 0)) - vf) * wm


def sample(x, z, idx):
    """Channels idx at geo (x, z): mid inside its square, else wide inside its square (a 100 m blend would add nothing here), else far."""
    out = FAR.sample(x, z, idx)
    for L in (WIDE, MID):   # coarse to fine: the finer level overwrites
        if L is None: continue
        m = L.inside(x, z, 20)
        if not m.any(): continue
        o = L.sample(np.where(m, x, 0), np.where(m, z, 0), idx)
        out = [np.where(m, a, b) for a, b in zip(o, out)]
    return out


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


def find_cliff_view(layer, lat, lon, off_m, min_h=120.0):
    """Open-water point about off_m from the nearest exposed rock (>= min_h m up), nearest to (lat, lon); returns (x, z, compass azimuth toward the rock)."""
    rock = (layer.ch[8] > 0.5) & (layer.ch[0] > min_h); wat = layer.ch[1] > 0.5
    d, (ij, ii) = ndi.distance_transform_edt(~rock, return_indices=True)
    land_d = ndi.distance_transform_edt(wat)
    x0, z0 = G.latlon_to_geo(G.VENUES[VID], lat, lon)
    c = -layer.half + (np.arange(layer.n) + 0.5) * layer.px; X, Z = np.meshgrid(c, c)
    ok = wat & (np.abs(d * layer.px - off_m) < layer.px * 1.5 + 30) & (land_d * layer.px > 250)
    if not ok.any(): return None
    dd = np.where(ok, np.hypot(X - x0, Z - z0), 1e9); j, i = np.unravel_index(np.argmin(dd), dd.shape)
    tx, tz = c[ii[j, i]] - c[i], c[ij[j, i]] - c[j]
    e = tx * np.sin(BEARING) + tz * np.cos(BEARING); n = tx * np.cos(BEARING) - tz * np.sin(BEARING)
    return float(c[i]), float(c[j]), float(np.degrees(np.arctan2(e, n)))


def render(path, w, h, az_deg, eye_h, horizon_frac, hfov=70.0, sun_az=None, sun_el=None, origin=(0.0, 0.0)):
    sun_az = SUN_AZ if sun_az is None else sun_az; sun_el = SUN_EL if sun_el is None else sun_el
    f = (w / 2) / np.tan(np.radians(hfov) / 2)
    az0 = np.radians(az_deg)
    u = (np.arange(w) + 0.5 - w / 2) / f                       # tan of azimuth offset
    ph = np.arctan(u)
    cols = az0 + ph
    dx, dz = compass_to_geo(cols)
    K = 2600
    d = 5.0 * 1.004 ** np.arange(K); d = d[d < 55000.0]
    ox, oz = origin
    px_, pz_ = ox + dx[:, None] * d[None], oz + dz[:, None] * d[None]
    hh = sample(px_.ravel(), pz_.ravel(), [0])[0].reshape(px_.shape)
    T = (hh - eye_h) / d[None]
    M = np.maximum.accumulate(T, axis=1)
    v = (np.arange(h) + 0.5 - horizon_frac * h)               # px below horizon
    tane = -(v[:, None] / f) / np.cos(ph)[None]                # (h, w) tan of elevation, planar camera
    sdx, sdz = compass_to_geo(sun_az); sun = np.array([sdx * np.cos(sun_el), np.sin(sun_el), sdz * np.cos(sun_el)])
    for hm in (HMID, HFAR): hm.set_sun(np.arctan2(sdz, sdx), np.sin(sun_el))
    kk = np.sqrt(np.clip(sun_el / np.radians(30), 0, 1))   # low sun: redder, dimmer
    sun_col = (np.array([1.00, 0.52, 0.24]) * 1.5) * (1 - kk) + (np.array([1.00, 0.93, 0.80]) * 1.9) * kk
    img = np.zeros((h, w, 3))
    for c in range(w):
        te = tane[:, c]
        k = np.searchsorted(M[c], te, side="left")
        hit = k < len(d)
        kk = np.clip(k, 1, len(d) - 1)
        m0, m1 = M[c, kk - 1], M[c, kk]
        fr = np.clip((te - m0) / np.maximum(m1 - m0, 1e-9), 0, 1)
        dist = np.where(hit, d[kk - 1] + (d[kk] - d[kk - 1]) * fr, d[-1])
        hx_, hz_ = ox + dx[c] * dist, oz + dz[c] * dist
        # view vector (geo, unit) of each pixel: horizontal dir (dx, dz) * cos e, up sin e
        ce = 1 / np.sqrt(1 + te * te); se = te * ce
        el = np.arctan(te)
        vdir = np.stack([dx[c] * ce, se, dz[c] * ce], -1)
        sdot = vdir @ sun
        ch = sample(hx_, hz_, [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11])
        ht, wat, alb, nrm = ch[0], ch[1] > 0.5, np.stack(ch[2:5], -1), np.stack(ch[5:8], -1)
        nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
        lnd = (~wat) & hit
        if lnd.any():   # exposed rock, scree, streaks, ledge forest per pixel (FoilLabTerrainMacro.hlsl)
            li = np.where(lnd)[0]
            a2, n2_ = rock_look(alb[li], nrm[li], [q[li] for q in ch[8:12]], ch[0][li], hx_[li], hz_[li], dist[li] / f)
            alb = alb.copy(); nrm = nrm.copy(); alb[li] = a2; nrm[li] = n2_
        ndl = np.clip(nrm @ sun, 0, 1)
        amb = np.array([0.30, 0.40, 0.62]) * (0.55 + 0.45 * nrm[:, 1:2])
        cast = sun_vis(hx_, hz_)
        lit = alb * (sun_col[None] * (ndl * cast)[:, None] + amb * 0.9)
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
    out = Path(sys.argv[1]) if len(sys.argv) > 1 and not sys.argv[1].startswith("--") else HERE.parents[1] / "Shots" / "GardaPreview"
    out.mkdir(parents=True, exist_ok=True)
    MID, FAR = Layer("mid"), Layer("far")
    WIDE = None if "--nowide" in sys.argv else Layer("wide")
    CLIFFL = WIDE or FAR   # the layer the exposed-rock walls are searched in
    HMID, HFAR = Horizon("mid"), Horizon("far")
    CLIFF = {}
    v = find_cliff_view(CLIFFL, 45.74, 10.70, 1200.0)       # the big walls between Gargnano and Limone (outside the mid DEM: wide, or far with --nowide)
    if v: CLIFF["close"] = v; print("  cliffs_close at", v)
    v2 = find_cliff_view(CLIFFL, 45.74, 10.70, 4000.0)
    if v2: CLIFF["mid"] = v2; print("  cliffs_mid at", v2)
    v3 = find_cliff_view(MID, 45.69, 10.68, 1200.0)      # Gargnano / Bogliaco walls: inside the 7.8 m mid DEM
    if v3: CLIFF["gargnano"] = v3; print("  cliffs_gargnano at", v3)
    if "--spawn" in sys.argv:   # the spawn views: the sheer wall (compass SPAWN_WALL_AZ), and along the fjord north and south
        for nm, az in (("wall", SPAWN_WALL_AZ), ("N", 0.0), ("S", 180.0)):
            render(out / f"garda_spawn_{nm}.png", 1600, 700, az, 3.0, 0.52, hfov=70.0)
        sys.exit(0)
    if "--cliffs" in sys.argv:
        for nm, (ox, oz, az) in CLIFF.items(): render(out / f"garda_cliffs_{nm}.png", 1600, 700, az, 3.0, 0.52, hfov=60.0, origin=(ox, oz))
        sys.exit(0)
    if "--sun" in sys.argv:
        i = sys.argv.index("--sun"); saz, sel = float(sys.argv[i + 1]), float(sys.argv[i + 2]); tag = f"_sun{saz:g}_{sel:g}"
        a, e = np.radians(saz), np.radians(sel)
        for name, az in (("N", 0), ("E", 90), ("S", 180), ("W", 270)):
            render(out / f"garda_{name}{tag}.png", 1600, 500, az, 3.0, 0.62, sun_az=a, sun_el=e)
        render(out / f"garda_aerial_NNE{tag}.png", 1600, 600, 20, 250.0, 0.55, sun_az=a, sun_el=e)
        sys.exit(0)
    for name, az in (("N", 0), ("E", 90), ("S", 180), ("W", 270)):
        render(out / f"garda_{name}.png", 1600, 500, az, 3.0, 0.62)
    for nm, az in (("wall", SPAWN_WALL_AZ), ("N", 0.0), ("S", 180.0)):
        render(out / f"garda_spawn_{nm}.png", 1600, 700, az, 3.0, 0.52, hfov=70.0)
    render(out / "garda_aerial_NNE.png", 1600, 600, 20, 250.0, 0.55)
    ev = (np.radians(265.0), np.radians(8.0))
    render(out / "garda_E_low.png", 1600, 500, 90, 3.0, 0.62, sun_az=ev[0], sun_el=ev[1])
    render(out / "garda_aerial_NNE_low.png", 1600, 600, 20, 250.0, 0.55, sun_az=ev[0], sun_el=ev[1])
    render(out / "garda_W_morning.png", 1600, 500, 270, 3.0, 0.62, sun_az=np.radians(95.0), sun_el=np.radians(10.0))
    if CLIFF is not None:  # noqa
        for nm, (ox, oz, az) in CLIFF.items(): render(out / f"garda_cliffs_{nm}.png", 1600, 700, az, 3.0, 0.52, hfov=60.0, origin=(ox, oz))

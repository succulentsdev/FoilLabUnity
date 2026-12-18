# zz_skyline_c.py: bespoke Little Italy / Kettner / north-west downtown towers (replace the generic _di_hero / _hd_tower / _hB_* builds). Helper prefix _zzC_.
# Water-facing detail only (bay lies SW, bearing ~235). Positions, heights, hero names and keep-out boxes are the ones of the generic versions they replace.
import random as _zzC_random

_zzC_REPLACE = ("Downtown Tower Ash and Kettner", "Downtown Slab Kettner and Hawthorn", "Sapphire Tower", "Savina", "Little Italy Tower A",
                "Treo@Kettner", "First National Bank Center")
heroes[:] = [h_ for h_ in heroes if h_.name not in _zzC_REPLACE]

# ---- helpers -----------------------------------------------------------------------------------------------------------------------------
def _zzC_dir(h, bearing=235.0):
    b = math.radians(bearing); wx, wy = math.sin(b), math.cos(b); r = math.radians(h.heading)
    ex = (math.sin(r), math.cos(r)); ey = (-math.cos(r), math.sin(r))
    return (wx * ex[0] + wy * ex[1], wx * ey[0] + wy * ey[1])

def _zzC_off(ring, d):
    ring = ccw(ring); n = len(ring); out = []
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nrm(a, b):
            l = math.hypot(b[0] - a[0], b[1] - a[1]) or 1.0
            return ((b[1] - a[1]) / l, -(b[0] - a[0]) / l)
        n1, n2 = nrm(p0, p1), nrm(p1, p2)
        k = d / max(0.35, 1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _zzC_edges(ring, wd, thr=-0.2, minlen=3.0):
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < minlen: continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if n[0] * wd[0] + n[1] * wd[1] < thr: continue
        out.append((a, b, L, t, n))
    return out

def _zzC_P(a, t, n, u, o, z): return (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)

def _zzC_slab(h, g, a, t, n, u0, u1, d, z0, z1):
    """Closed box d proud of the wall edge (front, top, bottom, ends)."""
    P = lambda u, o, z: _zzC_P(a, t, n, u, o, z)
    h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
    h.quad(g, P(u0, d, z1), P(u1, d, z1), P(u1, 0, z1), P(u0, 0, z1))
    h.quad(g, P(u0, 0, z0), P(u1, 0, z0), P(u1, d, z0), P(u0, d, z0))
    h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
    h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _zzC_fin(h, g, a, t, n, u0, u1, d, z0, z1):
    P = lambda u, o, z: _zzC_P(a, t, n, u, o, z)
    h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
    h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
    h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _zzC_fins(h, g, ring, wd, z0, z1, bay, w, d, thr=-0.2, minlen=3.0, margin=0.0):
    for a, b, L, t, n in _zzC_edges(ring, wd, thr, minlen):
        nb = max(1, int(round((L - 2 * margin) / bay)))
        for k in range(nb + 1):
            u = margin + (L - 2 * margin) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            _zzC_fin(h, g, a, t, n, u0, u1, d, z0, z1)

def _zzC_bands(h, g, ring, wd, z0, z1, pitch, th, d, thr=-0.2, minlen=3.0, every=1):
    nfl = int((z1 - z0) / pitch)
    for a, b, L, t, n in _zzC_edges(ring, wd, thr, minlen):
        for k in range(every, nfl + 1, every):
            z = z0 + k * pitch
            if z > z1 - 0.2: break
            _zzC_slab(h, g, a, t, n, 0.0, L, d, z - th, z)

def _zzC_cells(h, g, ring, wd, z0, z1, pitch, bay, p, rnd, d=0.05, thr=-0.2, minlen=3.0, pad=0.25, th=0.5):
    """Seeded darker (or lighter) pane cells, one bay wide and one storey tall."""
    nfl = int((z1 - z0) / pitch)
    for a, b, L, t, n in _zzC_edges(ring, wd, thr, minlen):
        nb = max(1, int(round(L / bay)))
        for k in range(nb):
            for f in range(1, nfl - 1):
                if rnd.random() > p: continue
                u0, u1 = L * k / nb + pad, L * (k + 1) / nb - pad; zb = z0 + f * pitch + th
                P = lambda u, z: _zzC_P(a, t, n, u, d, z)
                h.quad(g, P(u0, zb), P(u1, zb), P(u1, zb + pitch - th - 0.3), P(u0, zb + pitch - th - 0.3))

def _zzC_balc(h, ring, wd, z0, z1, fl, every, phase, bay, depth, wfrac, rnd, p=1.0, slab="paint", rail="glass", recess="darkglass", thr=-0.2, minlen=4.0, rail_h=1.0, pad_u=0.0):
    nfl = int((z1 - z0) / fl)
    for a, b, L, t, n in _zzC_edges(ring, wd, thr, minlen):
        nb = max(1, int(round((L - 2 * pad_u) / bay))); cw = (L - 2 * pad_u) / nb
        for k in range(nb):
            ua = pad_u + cw * k + cw * (1 - wfrac) / 2; ub = pad_u + cw * (k + 1) - cw * (1 - wfrac) / 2
            for f in range(phase, nfl - 1, every):
                if rnd.random() > p: continue
                zf = z0 + f * fl
                P = lambda u, o, z: _zzC_P(a, t, n, u, o, z)
                if recess: h.quad(recess, P(ua, 0.07, zf + 0.35), P(ub, 0.07, zf + 0.35), P(ub, 0.07, zf + fl - 0.35), P(ua, 0.07, zf + fl - 0.35))
                _zzC_slab(h, slab, a, t, n, ua, ub, depth, zf, zf + 0.3)
                if rail: h.quad(rail, P(ua, depth, zf + 0.3), P(ub, depth, zf + 0.3), P(ub, depth, zf + 0.3 + rail_h), P(ua, depth, zf + 0.3 + rail_h))

def _zzC_cornice(h, ring, z, d=0.5, t=0.9, g="stone", top_g="roof", top=True):
    h.prism(g, _zzC_off(ring, d), z, z + t, top=top, top_g=top_g)

def _zzC_mast(h, x, y, z, hgt, r=0.18):
    h.beam("metal", (x, y, z), (x, y, z + hgt), r)
    for k in (0.55, 0.8):
        zz = z + hgt * k; h.box("metal", x - 1.0, x + 1.0, y - 0.07, y + 0.07, zz, zz + 0.14, top=False); h.box("metal", x - 0.07, x + 0.07, y - 1.0, y + 1.0, zz, zz + 0.14, top=False)

def _zzC_plant(h, cx, cy, z, hx, hy, hg, rnd):
    """Roof plant: concrete screen box, a cooling unit and a BMU post."""
    h.box("concrete", cx - hx, cx + hx, cy - hy, cy + hy, z, z + hg)
    h.box("metal", cx - hx * 0.5, cx + hx * 0.2, cy - hy * 0.4, cy + hy * 0.4, z + hg, z + hg + 1.5)
    h.beam("metal", (cx + hx * 0.6, cy, z + hg), (cx + hx * 0.6, cy, z + hg + 5.0), 0.12)
    h.beam("metal", (cx + hx * 0.6, cy, z + hg + 5.0), (cx + hx * 0.1, cy, z + hg + 5.0), 0.09)

def _zzC_lobby(h, ring, wd, pod, stone="stone", bay=4.5, base="darkglass", thr=-0.2):
    """Dark glazed base storeys with stone piers on the water-facing walls and a cornice."""
    h.prism(base, ring, SK, pod, top=False)
    _zzC_fins(h, stone, ring, wd, 0.0, pod, bay, 0.8, 0.45, thr, 5.0)

def _zzC_hero(name, lat, lon, hd, kx, ky): return Hero(name, lat, lon, hd, kx, ky)

# =================================================================================================================================================
# 1. "Downtown Tower Ash and Kettner" (OSM 143 m glass, L-plan). Not positively identified: modelled as a blue-green curtain-wall office/condo tower with white painted
#    mullion fins, mechanical bands, a stepped glass lantern crown and an antenna mast.
def _zzC_ash():
    h = _zzC_hero("Downtown Tower Ash and Kettner", 32.71849823473613, -117.16784298309835, 90.0, 33.7, 26.9); wd = _zzC_dir(h); rnd = _zzC_random.Random(105)
    ring = ccw([(x - 0.75, y - 2.25) for x, y in [(-1.3, -20.6), (-28.9, -20.6), (-28.9, 25.1), (29.9, 25.1), (30.4, -4.5), (-1.3, -4.5)]])
    H = 143.0; fl = 3.6; pod = 9.0; hs = H - 13.0
    _zzC_lobby(h, ring, wd, pod, "stone", 4.5)
    _zzC_cornice(h, ring, pod, 0.6, 1.4, "stone", None, top=False)
    h.prism("glass", ring, pod + 1.4, hs, top=False)
    _zzC_bands(h, "paint", ring, wd, pod + 1.4, hs, fl, 0.55, 0.14)
    _zzC_fins(h, "paint", ring, wd, pod + 1.4, hs, 3.6, 0.35, 0.3)
    _zzC_cells(h, "darkglass", ring, wd, pod + 1.4, hs, fl, 3.6, 0.10, rnd)
    _zzC_fins(h, "metal", ring, wd, pod + 1.4, hs, 1.8, 0.1, 0.12)                              # fine mullion rhythm between the painted fins
    for f in (0.40, 0.74):                                   # mechanical floors
        z = pod + 1.4 + (hs - pod - 1.4) * f; h.prism("steel", _zzC_off(ring, 0.2), z, z + 3.2, top=False)
    _zzC_cornice(h, ring, hs, 0.5, 1.2, "stone", "roof")
    r1 = _zzC_off(ring, -3.0); h.prism("glass", r1, hs + 1.2, H - 2.0, top=False)
    _zzC_fins(h, "paint", r1, wd, hs + 1.2, H - 2.0, 3.6, 0.35, 0.3, -0.2, 4.0)
    _zzC_cornice(h, r1, H - 2.0, 0.4, 1.0, "stone", "roof")
    r2 = _zzC_off(ring, -9.0); h.prism("concrete", r2, H - 1.0, H + 3.0, top_g="roof")
    c = centroid(ring); _zzC_plant(h, c[0] + 4.0, c[1] + 4.0, H + 3.0, 6.0, 3.5, 2.6, rnd); _zzC_mast(h, c[0] - 8.0, c[1], H + 3.0, 9.0)

# 2. "Downtown Slab Kettner and Hawthorn" (OSM 136 m precast slab, 37 x 112 m). Not identified: a tan precast residential slab on a garage podium; water (west) face carries
#    stacked recessed balconies between painted pilasters, stepped crown with a trellis pergola.
def _zzC_hawthorn():
    h = _zzC_hero("Downtown Slab Kettner and Hawthorn", 32.71934009443481, -117.16715363835928, 90.0, 22.9, 54.2); wd = _zzC_dir(h); rnd = _zzC_random.Random(107)
    ring = ccw([(x - 1.25, y + 6.55) for x, y in [(17.6, 43.6), (19.1, 40.1), (20.1, -56.2), (-10.0, -56.7), (-17.6, -49.7), (-17.6, 35.6), (-11.6, 43.6)]])
    H = 136.0; fl = 3.1; pod = 17.0; hs = H - 9.0
    h.prism("darkglass", ring, SK, 6.0, top=False); _zzC_fins(h, "stone", ring, wd, 0.0, 6.0, 4.2, 0.8, 0.45, -0.2, 5.0)      # retail / lobby base
    h.prism("precast", ring, 6.0, pod, top=False)
    _zzC_bands(h, "stone", ring, wd, 6.0, pod, 3.8, 0.4, 0.2, -0.2, 5.0)                                                       # garage deck edges
    _zzC_cornice(h, ring, pod, 0.5, 1.0, "stone", None, top=False)
    h.prism("precast", ring, pod + 1.0, hs, top=False)
    _zzC_fins(h, "paint", ring, wd, pod + 1.0, hs, 4.2, 0.55, 0.45, -0.2, 5.0)
    _zzC_balc(h, ring, wd, pod + 1.0, hs, fl, 2, 1, 4.2, 1.5, 0.72, rnd, 1.0, "paint", "glass", "darkglass", -0.2, 8.0, pad_u=0.7)
    _zzC_bands(h, "paint", ring, wd, pod + 1.0, hs, fl, 0.3, 0.1, -0.2, 8.0, every=2)
    z = pod + 1.0 + fl * 17; h.prism("stone", _zzC_off(ring, 0.15), z, z + fl, top=False)                                      # mechanical floor
    _zzC_cornice(h, ring, hs, 0.5, 1.0, "stone", "roof")
    r1 = _zzC_off(ring, -2.4); h.prism("precast", r1, hs + 1.0, H - 1.0, top=False); _zzC_fins(h, "paint", r1, wd, hs + 1.0, H - 1.0, 4.2, 0.4, 0.3, -0.2, 5.0)
    _zzC_cornice(h, r1, H - 1.0, 0.35, 0.8, "stone", "roof")
    c = centroid(ring)
    for sy in (-12.0, 6.0):                                                                                                    # trellis pergolas
        for sx in (-6.0, 6.0):
            for sy2 in (0.0, 9.0): h.box("paint", c[0] + sx - 0.25, c[0] + sx + 0.25, c[1] + sy + sy2 - 0.25, c[1] + sy + sy2 + 0.25, H, H + 3.5)
        h.box("paint", c[0] - 6.3, c[0] + 6.3, c[1] + sy - 0.3, c[1] + sy + 0.3, H + 3.5, H + 3.8); h.box("paint", c[0] - 6.3, c[0] + 6.3, c[1] + sy + 8.7, c[1] + sy + 9.3, H + 3.5, H + 3.8)
    _zzC_plant(h, c[0], c[1] - 24.0, H, 6.0, 4.0, 3.0, rnd); _zzC_plant(h, c[0], c[1] + 28.0, H, 5.0, 3.5, 2.4, rnd); _zzC_mast(h, c[0], c[1] - 24.0, H + 3.0, 8.0)

# 3. Sapphire Tower (1262 Kettner area, ~118 m, 33 storeys): blue reflective curtain wall, white spandrel stripes, chamfered corners, notched SW corner, stepped glass crown + spire.
def _zzC_sapphire():
    h = _zzC_hero("Sapphire Tower", 32.718532, -117.169589, 90.0, 18.3, 12.5); wd = _zzC_dir(h); rnd = _zzC_random.Random(112)
    ring = chamfer(16.8, 11.05, 1.6); H = 118.0; fl = 3.2; pod = 8.0; hs = H - 11.0
    h.prism("darkglass", ring, SK, pod, top=False); _zzC_fins(h, "stone", ring, wd, 0.0, pod, 4.2, 0.7, 0.4, -0.2, 4.0)
    _zzC_cornice(h, ring, pod, 0.5, 0.9, "stone", None, top=False)
    h.prism("glass", ring, pod + 0.9, hs, top=False)
    _zzC_bands(h, "paint", ring, wd, pod + 0.9, hs, fl, 0.9, 0.15)                                         # white spandrel stripes
    _zzC_fins(h, "metal", ring, wd, pod + 0.9, hs, 2.8, 0.18, 0.22)
    _zzC_cells(h, "darkglass", ring, wd, pod + 0.9, hs, fl, 2.8, 0.07, rnd, th=1.0)
    _zzC_fins(h, "metal", ring, wd, pod + 0.9, hs, 1.4, 0.08, 0.1, -0.2, 3.0)
    z = pod + 0.9 + fl * 18; h.prism("steel", _zzC_off(ring, 0.12), z, z + fl, top=False)
    _zzC_cornice(h, ring, hs, 0.5, 1.1, "stone", "roof")
    r1 = scale(ring, 0.84, (0, 0)); h.prism("glass", r1, hs + 1.1, hs + 5.8, top=False); _zzC_fins(h, "paint", r1, wd, hs + 1.1, hs + 5.8, 3.0, 0.2, 0.2, -0.2, 4.0)
    _zzC_cornice(h, r1, hs + 5.8, 0.35, 0.7, "stone", "roof")
    r2 = scale(ring, 0.56, (0, 0)); h.prism("glass", r2, hs + 6.5, H - 0.4, top=False); _zzC_fins(h, "metal", r2, wd, hs + 6.5, H - 0.4, 2.6, 0.18, 0.18, -0.2, 3.0)
    h.prism("stone", _zzC_off(r2, 0.3), H - 1.0, H - 0.4, top_g="roof")
    h.beam("metal", (0, 0, H - 0.4), (0, 0, H + 14.0), 0.2); h.box("metal", -0.9, 0.9, -0.1, 0.1, H + 7.0, H + 7.2, top=False)
    _zzC_plant(h, 3.0, 0.0, hs + 1.1, 3.5, 2.5, 0.9, rnd)

# 4. Savina (126 m tan precast condo tower, 15 m podium): corner balconies every other floor, stepped crown with trellis + plant.
def _zzC_savina():
    h = _zzC_hero("Savina", 32.71949, -117.16952, 179.0, 19.5, 17.0); wd = _zzC_dir(h); rnd = _zzC_random.Random(111)
    ring = ccw([(-18.2, -14.9), (-17.2, 15.7), (17.9, 14.6), (17.9, -15.1)]); pr = ccw([(-26.1, 19.8), (60.2, 18.3), (59.9, -22.3), (-27.0, -28.3)])
    H = 126.0; fl = 3.0; pod = 15.0; hs = H - 9.0; c = centroid(ring)
    h.prism("concrete", pr, SK, pod, top=True, top_g="roof"); _zzC_fins(h, "stone", pr, wd, 0.0, pod, 5.0, 0.8, 0.45, -0.1, 5.0)
    _zzC_bands(h, "stone", pr, wd, 0.0, pod, 3.75, 0.35, 0.2, -0.1, 5.0)
    _zzC_cornice(h, pr, pod, 0.5, 0.9, "stone", "roof")
    z0 = pod + 0.9
    h.prism("precast", ring, z0, hs, top=False)
    _zzC_fins(h, "paint", ring, wd, z0, hs, 4.0, 0.5, 0.35, -0.2, 6.0)
    _zzC_balc(h, ring, wd, z0, hs, fl, 2, 2, 5.8, 1.7, 0.75, rnd, 1.0, "paint", "glass", "darkglass", -0.2, 6.0, pad_u=0.8)
    _zzC_bands(h, "paint", ring, wd, z0, hs, fl, 0.28, 0.1, -0.2, 6.0, every=2)
    # corner balcony wraps: a slab hugging each water-facing corner every other floor
    nfl = int((hs - z0) / fl)
    for p in ring:
        sx = -1 if p[0] < 0 else 1; sy = -1 if p[1] < 0 else 1
        if sx * wd[0] + sy * wd[1] < 0.2: continue
        for f in range(1, nfl - 1, 2):
            zf = z0 + f * fl
            h.box("paint", p[0] - (3.0 if sx > 0 else 1.5), p[0] + (1.5 if sx > 0 else 3.0), p[1] - (3.0 if sy > 0 else 1.5), p[1] + (1.5 if sy > 0 else 3.0), zf, zf + 0.3)
    _zzC_cornice(h, ring, hs, 0.5, 1.0, "stone", "roof")
    r1 = scale(ring, 0.8, c); h.prism("precast", r1, hs + 1.0, hs + 6.0, top_g="roof"); _zzC_fins(h, "paint", r1, wd, hs + 1.0, hs + 6.0, 4.2, 0.4, 0.3, -0.2, 5.0)
    r2 = scale(ring, 0.5, c); h.prism("precast", r2, hs + 6.0, H - 1.0, top_g="roof")
    for p in rect(8.4, 7.2, c[0], c[1]): h.box("paint", p[0] - 0.3, p[0] + 0.3, p[1] - 0.3, p[1] + 0.3, hs + 1.0, hs + 10.0)
    h.box("paint", c[0] - 8.4, c[0] + 8.4, c[1] - 7.5, c[1] - 6.9, hs + 10.0, hs + 10.4); h.box("paint", c[0] - 8.4, c[0] + 8.4, c[1] + 6.9, c[1] + 7.5, hs + 10.0, hs + 10.4)
    _zzC_plant(h, c[0] + 4.0, c[1], H - 1.0, 5.0, 3.5, 2.5, rnd); _zzC_mast(h, c[0] - 3.0, c[1], H - 1.0, 6.5)

# 5. Little Italy Tower A (121 m glass residential tower, skewed 7-gon plan): blue-grey glass, dark spandrels, balcony ladders, pale podium, slanted open-frame crown.
def _zzC_lita():
    h = _zzC_hero("Little Italy Tower A", 32.71914, -117.170567, 91.0, 22.7, 13.7); wd = _zzC_dir(h); rnd = _zzC_random.Random(116)
    ring = ccw([(-19.4, 10.9), (7.2, 10.8), (20.8, 9.6), (21.6, -6.0), (14.1, -8.6), (-4.4, -12.5), (-19.0, -11.2)])
    H = 121.0; fl = 3.1; pod = 8.0; hs = H - 8.0; c = centroid(ring)
    h.prism("darkglass", ring, SK, pod, top=False); _zzC_fins(h, "precast", ring, wd, 0.0, pod, 5.0, 0.8, 0.45, -0.2, 5.0)
    _zzC_cornice(h, ring, pod, 0.5, 0.9, "stone", None, top=False)
    z0 = pod + 0.9
    h.prism("glass", ring, z0, hs, top=False)
    _zzC_bands(h, "steel", ring, wd, z0, hs, fl, 0.8, 0.14)
    _zzC_fins(h, "paint", ring, wd, z0, hs, 3.4, 0.25, 0.25)
    _zzC_cells(h, "darkglass", ring, wd, z0, hs, fl, 3.4, 0.10, rnd, th=0.9)
    _zzC_balc(h, ring, wd, z0, hs, fl, 3, 2, 6.8, 1.5, 0.6, rnd, 0.55, "paint", "glass", "darkglass", -0.2, 6.0, pad_u=0.6)
    _zzC_cornice(h, ring, hs, 0.5, 1.0, "stone", "roof")
    r1 = scale(ring, 0.78, c); h.prism("glass", r1, hs + 1.0, H - 3.0, top=False); _zzC_fins(h, "paint", r1, wd, hs + 1.0, H - 3.0, 3.4, 0.3, 0.25, -0.2, 5.0)
    for p in r1: h.box("steel", p[0] - 0.3, p[0] + 0.3, p[1] - 0.3, p[1] + 0.3, H - 3.0, H + 2.5)
    for i in range(len(r1)):                                                           # slanted open-frame braces
        p, q = r1[i], r1[(i + 1) % len(r1)]
        if math.hypot(q[0] - p[0], q[1] - p[1]) > 8.0: h.beam("steel", (p[0], p[1], H - 3.0), (q[0], q[1], H + 2.5), 0.15)
    h.prism("stone", r1, H + 2.5, H + 2.9, top_g="roof"); _zzC_plant(h, c[0] + 3.0, c[1], H - 3.0, 4.0, 3.0, 1.4, rnd); _zzC_mast(h, c[0] - 5.0, c[1], H + 2.9, 6.0)

# 6. Treo@Kettner: two stucco/concrete residential towers (82 m W, 66 m E) on one 11 m podium; sand/white stucco, balcony rails, pergola + screen crowns.
def _zzC_treo():
    h = _zzC_hero("Treo@Kettner", 32.71829967761299, -117.1686044641552, 0.0, 46.4, 17.0); wd = _zzC_dir(h); rnd = _zzC_random.Random(104)
    dx, dy = 3.3, 2.85; S = lambda r: ccw([(x - dx, y - dy) for x, y in r])
    pod = S([(48.7, 7.9), (48.7, -12.7), (-4.0, -12.2), (-4.0, -7.7), (-11.5, -7.7), (-12.0, -13.2), (-42.1, -13.2), (-42.1, 7.9), (-34.1, 7.9), (-34.1, 18.9), (-12.5, 18.9), (-12.5, 15.4), (-3.5, 14.9), (-3.5, 8.4)])
    tw = S([(-42.1, -13.2), (-12.0, -13.2), (-12.5, 18.9), (-34.1, 18.9), (-34.1, 7.9), (-42.1, 7.9)]); te = S([(-4.0, -12.5), (48.7, -12.7), (48.7, 7.9), (-4.0, 8.0)])
    P = 11.0
    h.prism("stucco", pod, SK, P, top=True, top_g="roof"); _zzC_fins(h, "concrete", pod, wd, 0.0, P, 4.6, 0.7, 0.4, -0.1, 4.0)
    h.prism("darkglass", _zzC_off(pod, 0.05), SK, 4.0, top=False)                                                              # retail base
    _zzC_cornice(h, pod, P, 0.4, 0.7, "stone", "roof")
    h.box("stucco", -42.1 - dx, -35.1 - dx, 9.4 - dy, 18.9 - dy, P, 13.3)                                                       # the low stucco wing (clipped to the keep-out)
    for ring, Ht, body, slab, crown, seed in ((tw, 82.0, "stucco", "paint", "pergola", 1), (te, 66.0, "concrete", "paint", "screen", 2)):
        fl = 3.0; hs = Ht - 4.0; z0 = P + 0.7; r2 = _zzC_random.Random(seed + 40); c = centroid(ring)
        h.prism(body, ring, z0, hs, top=False)
        _zzC_fins(h, "paint", ring, wd, z0, hs, 5.2, 0.45, 0.3, -0.2, 5.0)
        _zzC_balc(h, ring, wd, z0, hs, fl, 1, 1, 5.2, 1.4, 0.62, r2, 0.85, slab, "glass", "darkglass", -0.2, 5.0, pad_u=0.6)
        _zzC_bands(h, "stone", ring, wd, z0, hs, fl * 5, 0.5, 0.14, -0.2, 5.0)
        _zzC_cornice(h, ring, hs, 0.4, 0.8, "stone", "roof")
        if crown == "pergola":
            bb = [min(p[0] for p in ring), max(p[0] for p in ring), min(p[1] for p in ring), max(p[1] for p in ring)]
            for sx in (bb[0] + 4, bb[1] - 4):
                for sy in (bb[2] + 3, bb[3] - 3): h.box("paint", sx - 0.2, sx + 0.2, sy - 0.2, sy + 0.2, hs + 0.8, hs + 4.0)
            h.box("paint", bb[0] + 3.8, bb[1] - 3.8, bb[2] + 2.8, bb[2] + 3.2, hs + 4.0, hs + 4.3); h.box("paint", bb[0] + 3.8, bb[1] - 3.8, bb[3] - 3.2, bb[3] - 2.8, hs + 4.0, hs + 4.3)
        else:
            r1 = _zzC_off(ring, -2.0); h.prism("concrete", r1, hs + 0.8, hs + 4.0, top_g="roof"); _zzC_fins(h, "paint", r1, wd, hs + 0.8, hs + 4.0, 2.6, 0.3, 0.2, -0.2, 3.0)
        _zzC_plant(h, c[0], c[1], hs + 0.8, 3.0, 2.0, 1.4, r2)

# 7. First National Bank Center (401 W A St, ~116 m, 1980s office): glass curtain wall in a stone grid on a chamfered octagon, stone podium, stepped crown and slim spire.
def _zzC_fnb():
    h = _zzC_hero("First National Bank Center", 32.718273220700844, -117.1669756595661, 1.0, 43.3, 28.4); wd = _zzC_dir(h); rnd = _zzC_random.Random(101)
    dx, dy = -23.6, 9.1; S = lambda r: ccw([(x - dx, y - dy) for x, y in r])
    ring = S([(13.5, 24.6), (18.6, 18.7), (18.7, -15.4), (16.2, -18.0), (-20.9, -18.1), (-24.5, -15.7), (-24.2, -2.1), (1.4, 23.4)])
    pod = S([(-62.6, -18.3), (-65.7, -14.9), (-65.9, 29.3), (-43.8, 29.2), (-38.9, 33.8), (-30.4, 35.4), (3.2, 36.5), (5.3, 33.5), (13.3, 34.2), (18.4, 29.2), (18.7, -15.4), (16.2, -18.0)])
    H = 116.0; PH = 31.2; fl = 3.9; hs = H - 11.0; c = centroid(ring)
    h.prism("stone", pod, SK, PH, top=True, top_g="roof")
    h.prism("darkglass", _zzC_off(pod, 0.06), SK, 7.0, top=False)
    _zzC_fins(h, "concrete", pod, wd, 0.0, PH, 4.5, 0.7, 0.4, -0.1, 5.0)
    _zzC_bands(h, "concrete", pod, wd, 7.0, PH, 3.8, 0.4, 0.2, -0.1, 5.0)
    _zzC_cornice(h, pod, PH, 0.5, 1.0, "stone", "roof")
    z0 = PH + 1.0
    h.prism("glass", ring, z0, hs, top=False)
    _zzC_fins(h, "stone", ring, wd, z0, hs, 5.5, 0.9, 0.35, -0.2, 3.0)
    _zzC_bands(h, "stone", ring, wd, z0, hs, fl, 0.9, 0.25, -0.2, 3.0)
    _zzC_cells(h, "darkglass", ring, wd, z0, hs, fl, 5.5, 0.08, rnd, th=1.0)
    _zzC_fins(h, "metal", ring, wd, z0, hs, 1.83, 0.1, 0.12, -0.2, 3.0)
    z = z0 + (hs - z0) * 0.5; h.prism("stone", _zzC_off(ring, 0.25), z, z + fl, top=False)
    _zzC_cornice(h, ring, hs, 0.5, 1.2, "stone", "roof")
    r1 = _zzC_off(ring, -2.6); h.prism("glass", r1, hs + 1.2, hs + 6.0, top=False); _zzC_fins(h, "stone", r1, wd, hs + 1.2, hs + 6.0, 5.0, 0.5, 0.3, -0.2, 3.0)
    _zzC_cornice(h, r1, hs + 6.0, 0.4, 0.8, "stone", "roof")
    r2 = _zzC_off(ring, -6.0); h.prism("precast", r2, hs + 6.8, H - 0.5, top=False)
    h.pyramid("roof", _zzC_off(r2, 0.2), H - 0.5, H + 7.0, c)
    h.beam("metal", (c[0], c[1], H + 7.0), (c[0], c[1], H + 20.0), 0.18); _zzC_plant(h, c[0] + 8.0, c[1] - 6.0, hs + 6.8, 3.0, 2.0, 1.0, rnd)

for _zzC_f in (_zzC_ash, _zzC_hawthorn, _zzC_sapphire, _zzC_savina, _zzC_lita, _zzC_treo, _zzC_fnb): _zzC_f()

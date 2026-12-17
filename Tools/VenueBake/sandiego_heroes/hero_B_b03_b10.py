# hero_B_b03_b10.py: Little Italy / north Embarcadero towers from the MapAudit "unmodeled" list (batches B03 + B10), each a hero with its own massing, body material and crown:
# Savina, Sapphire Tower, Ariel Suites, San Diego Central Courthouse, the Lane Field hotel blocks (two), a Little Italy tower, Vantage Pointe, Union-Tribune Building,
# La Vita, Park Summit and the Bankers Hill block. Footprints are the true OSM rings from Resources/Skylines/sandiego.bytes (rings in metres from each list.json anchor, x along
# `heading`, y to its left), so plan placement is within a few metres. The Emerald-side block is gone: it stood on Emerald Plaza's own towers (emerald.py owns them).
# Facade relief (storey bands, piers, balconies, glass ribbons) is only built on walls turned to the water (normal . bay bearing >= _hB_T); the bare body prism carries the other sides.
# Keep-outs are the footprint + ~1 m, shrunk or paired with a rebuilt podium so no podium ring is deleted without being replaced (VenueHeroes.Covered: centroid inside, or >= 20% covered).
# Self-contained (private _hb_/_hB_ helpers); budget ~0.8-2k tris per tower.

import random as _hb_random
def _hb_rng(s): return _hb_random.Random(s)

_hB_T = -0.05   # outward normal . bay direction needed for facade relief (water-facing walls and their ~90 degree returns only)

def _hb_off(ring, d):      # ring must be CCW (rect / chamfer / _hB_ring are)
    n = len(ring); out = []
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nrm(a, b):
            l = math.hypot(b[0] - a[0], b[1] - a[1]) or 1.0
            return ((b[1] - a[1]) / l, -(b[0] - a[0]) / l)
        n1, n2 = nrm(p0, p1), nrm(p1, p2)
        k = d / max(0.35, 1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _hB_ring(pts, dx=0.0, dy=0.0): return ccw([(x - dx, y - dy) for x, y in pts])    # OSM ring literal -> CCW ring in the hero frame (anchor shifted by dx, dy)

def _hB_at(lat, lon, hd, dx, dy):     # anchor moved by (dx along heading, dy to its left) metres
    r = math.radians(hd); ex, ey = (math.sin(r), math.cos(r)), (-math.cos(r), math.sin(r))
    e = dx * ex[0] + dy * ey[0]; n = dx * ex[1] + dy * ey[1]
    return lat + n / 111194.9, lon + e / (111194.9 * math.cos(math.radians(lat)))

def _hB_new(name, lat, lon, hd, kx, ky, dx=0.0, dy=0.0):
    la, lo = _hB_at(lat, lon, hd, dx, dy); return Hero(name, la, lo, hd, kx, ky)

def _hb_dir(h, bearing=240.0):
    b = math.radians(bearing); wx, wy = math.sin(b), math.cos(b); r = math.radians(h.heading)
    ex = (math.sin(r), math.cos(r)); ey = (-math.cos(r), math.sin(r))
    return (wx * ex[0] + wy * ex[1], wx * ey[0] + wy * ey[1])

def _hb_edges(ring, wdir=None, thr=_hB_T, minlen=3.0):
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < minlen: continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if wdir and n[0] * wdir[0] + n[1] * wdir[1] < thr: continue
        out.append((a, b, L, t, n, i))
    return out

def _hb_fin(h, g, a, t, n, u0, u1, d, z0, z1):
    P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
    h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
    h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
    h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _hb_piers(h, g, ring, z0, z1, bay, w, d, wd, thr=_hB_T, minlen=6.0, margin=0.3):
    for a, b, L, t, n, i in _hb_edges(ring, wd, thr, minlen):
        nb = max(1, int(round((L - 2 * margin) / bay)))
        for k in range(nb + 1):
            u = margin + (L - 2 * margin) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            _hb_fin(h, g, a, t, n, u0, u1, d, z0, z1)

def _hB_band(h, g, ring, z0, z1, d, wd, thr=_hB_T, minlen=3.0, under=False):
    """Slab-edge band standing d proud of the wall (front face, optional underside), water-facing walls only."""
    off = _hb_off(ring, d); n_ = len(ring)
    for a, b, L, t, n, i in _hb_edges(ring, wd, thr, minlen):
        oa, ob = off[i], off[(i + 1) % n_]
        h.quad(g, (oa[0], oa[1], z0), (ob[0], ob[1], z0), (ob[0], ob[1], z1), (oa[0], oa[1], z1))
        if under: h.quad(g, (a[0], a[1], z0), (b[0], b[1], z0), (ob[0], ob[1], z0), (oa[0], oa[1], z0))

def _hb_balc(h, slab, rail, ring, wd, z, depth, bay, rnd, thr=_hB_T, p=1.0, minlen=8.0, h_rail=1.1):
    """Balcony slab + dark glass rail on seeded bays of one floor (water-facing walls)."""
    for a, b, L, t, n, i in _hb_edges(ring, wd, thr, minlen):
        nb = max(1, int(round(L / bay)))
        for k in range(nb):
            if rnd.random() > p: continue
            u0, u1 = L * k / nb + 0.25, L * (k + 1) / nb - 0.25
            P = lambda u, o, zz: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, zz)
            h.quad(slab, P(u0, depth, z - 0.2), P(u1, depth, z - 0.2), P(u1, depth, z + 0.05), P(u0, depth, z + 0.05))
            h.quad(slab, P(u0, 0, z - 0.2), P(u1, 0, z - 0.2), P(u1, depth, z - 0.2), P(u0, depth, z - 0.2))
            h.quad(rail, P(u0, depth, z + 0.05), P(u1, depth, z + 0.05), P(u1, depth, z + h_rail), P(u0, depth, z + h_rail))

def _hb_mast(h, x, y, z, hh, arms=1.8):
    h.beam("metal", (x, y, z), (x, y, z + hh), 0.18)
    for f in (0.55, 0.8):
        h.box("metal", x - arms, x + arms, y - 0.1, y + 0.1, z + hh * f, z + hh * f + 0.18, top=False)

def _hb_plant(h, c, top, m):
    h.obox("concrete", c[0], c[1], 0.0, m * 0.2, m * 0.14, top, top + 3.2)
    h.obox("metal", c[0] + m * 0.22, c[1] - m * 0.1, 0.0, 1.8, 1.3, top, top + 2.3)
    h.obox("roof", c[0] - m * 0.24, c[1] + m * 0.1, 0.0, 1.5, 1.1, top, top + 1.8)

def _hb_shaft(h, ring, wd, z0, z1, body, fl, bay, band_g, band_d, fin_g, fin_w, fin_d, rnd, dark_p=0.0, every=1, thr=_hB_T):
    """Body prism + a slab band at every `every` floors + vertical fins every ~bay m + seeded dark spandrel cells (relief on water-facing walls only)."""
    h.prism(body, ring, z0, z1, top=False)
    z = z0 + fl * every
    while z < z1 - 0.5:
        _hB_band(h, band_g, ring, z - 0.45, z, band_d, wd, thr); z += fl * every
    if fin_g: _hb_piers(h, fin_g, ring, z0, z1, bay, fin_w, fin_d, wd, thr, 6.0)
    if dark_p > 0:
        for a, b, L, t, n, i in _hb_edges(ring, wd, thr, 8.0):
            nb = max(1, int(round(L / bay)))
            for k in range(nb):
                if rnd.random() > dark_p: continue
                zb = z0 + fl * (1 + int(rnd.random() * max(1, (z1 - z0) / fl - 3)))
                u0, u1 = L * k / nb + fin_w + 0.15, L * (k + 1) / nb - fin_w - 0.15
                P = lambda u, zz: (a[0] + t[0] * u + n[0] * 0.06, a[1] + t[1] * u + n[1] * 0.06, zz)
                h.quad("darkglass", P(u0, zb), P(u1, zb), P(u1, zb + fl * 2), P(u0, zb + fl * 2))

def _hb_podium(h, ring, wd, pod, bay=4.4, stone="stone", base="darkglass", cap=False, pad=0.0):
    """Podium to `pod`: body prism, piers on water-facing walls, stone cornice. cap=True closes a podium whose roof is exposed (a bigger ring than the tower on it)."""
    h.prism(base, ring, SK, pod, top=cap, top_g="roof")
    _hb_piers(h, stone, ring, 0.0, pod, bay, 0.8, 0.45, wd, _hB_T, 5.0)
    h.prism("stone", _hb_off(ring, 0.5), pod, pod + 0.9, top=cap, top_g="roof")

def _hB_roofcap(h, ring, z, g="stone", d=0.5, t=0.9):    # cornice slab around a setback
    h.prism(g, _hb_off(ring, d), z, z + t, top=False)

# ---------------------------------------------------------------------------------------------------------------------------------------------------
def _hB_savina():       # 126 m tan precast condo (OSM 4314) on its 15 m podium (OSM 4086, rebuilt): corner balconies every other floor, stepped crown with a trellis and plant
    h = _hB_new("Savina", 32.71949, -117.16952, 179.0, 19.5, 17.0); wd = _hb_dir(h); rnd = _hb_rng(11)
    ring = _hB_ring([(-18.2, -14.9), (-17.2, 15.7), (17.9, 14.6), (17.9, -15.1)]); pr = _hB_ring([(-26.1, 19.8), (60.2, 18.3), (59.9, -22.3), (-27.0, -28.3)])
    H = 126.0; fl = 3.0; pod = 15.0; hs = H - 9.0; c = centroid(ring)
    _hb_podium(h, pr, wd, pod, 5.0, "stone", "concrete", cap=True)
    _hb_shaft(h, ring, wd, pod + 0.9, hs, "precast", fl, 4.0, "paint", 0.3, "paint", 0.4, 0.3, rnd, 0.0, 1)
    for k in range(3, int((hs - pod) / fl) - 1, 2): _hb_balc(h, "paint", "darkglass", ring, wd, pod + 0.9 + k * fl, 1.6, 6.0, rnd, _hB_T, 0.55)
    _hB_roofcap(h, ring, hs, "stone", 0.5, 1.0)
    r1 = scale(ring, 0.8, c); h.prism("precast", r1, hs + 1.0, hs + 6.0, top_g="roof"); _hb_piers(h, "paint", r1, hs + 1.0, hs + 6.0, 4.2, 0.4, 0.3, wd, _hB_T, 5.0)
    r2 = scale(ring, 0.5, c); h.prism("precast", r2, hs + 6.0, H - 1.0, top_g="roof")
    for p in rect(8.4, 7.2, c[0], c[1]): h.box("paint", p[0] - 0.3, p[0] + 0.3, p[1] - 0.3, p[1] + 0.3, hs + 1.0, hs + 10.0)          # trellis posts + beams
    h.box("paint", c[0] - 8.4, c[0] + 8.4, c[1] - 7.5, c[1] - 6.9, hs + 10.0, hs + 10.4); h.box("paint", c[0] - 8.4, c[0] + 8.4, c[1] + 6.9, c[1] + 7.5, hs + 10.0, hs + 10.4)
    _hb_plant(h, (c[0] + 4.0, c[1]), H - 1.0, 14.0); _hb_mast(h, c[0] - 3.0, c[1], H - 1.0, 6.5)

def _hB_sapphire():    # 118 m blue glass tower (OSM 4305, 34 x 22), white spandrel/slab lines, stepped glass lantern crown + spire
    h = _hB_new("Sapphire Tower", 32.718532, -117.169589, 90.0, 18.3, 12.5); wd = _hb_dir(h); rnd = _hb_rng(12)
    ring = chamfer(16.8, 11.05, 1.4); H = 118.0; fl = 3.2; pod = 8.0; hs = H - 10.0; c = (0.0, 0.0)
    _hb_podium(h, ring, wd, pod, 4.5, "stone")
    _hb_shaft(h, ring, wd, pod + 0.9, hs, "glass", fl, 3.0, "paint", 0.12, "paint", 0.2, 0.18, rnd, 0.1, 1)
    z = pod + 0.9 + fl * 18; h.prism("steel", _hb_off(ring, 0.1), z, z + fl, top=False)                      # mechanical band
    _hB_roofcap(h, ring, hs, "stone", 0.5, 1.1)
    r1 = scale(ring, 0.84, c); h.prism("glass", r1, hs + 1.1, hs + 5.5, top=False); _hb_piers(h, "paint", r1, hs + 1.1, hs + 5.5, 3.0, 0.2, 0.2, wd, _hB_T, 4.0)
    h.prism("stone", _hb_off(r1, 0.35), hs + 5.5, hs + 6.2, top=False)
    r2 = scale(ring, 0.55, c); h.prism("glass", r2, hs + 6.2, H - 0.5, top_g="roof"); h.prism("stone", _hb_off(r2, 0.3), H - 1.2, H - 0.5, top=False)
    h.beam("metal", (0, 0, H - 0.5), (0, 0, H + 14.0), 0.22); h.box("metal", -0.9, 0.9, -0.1, 0.1, H + 7.0, H + 7.2, top=False)
    _hb_plant(h, (4.0, 0.0), hs + 1.1 + 0.01, 8.0)

def _hB_ariel():       # 82 m sand-tan apartment tower (OSM 4281): recessed windows between pilasters, balcony ladders, flat parapet with a set-back penthouse
    h = _hB_new("Ariel Suites", 32.720643, -117.16954, 90.0, 22.0, 14.5); wd = _hb_dir(h); rnd = _hb_rng(13)
    ring = rect(21.35, 13.8); H = 82.0; fl = 3.0; pod = 6.0; hs = H - 4.0
    _hb_podium(h, ring, wd, pod, 4.3)
    _hb_shaft(h, ring, wd, pod + 0.9, hs, "sand", fl, 4.3, "paint", 0.25, "precast", 0.5, 0.35, rnd, 0.0, 1)
    for k in range(2, int((hs - pod) / fl) - 1): _hb_balc(h, "paint", "darkglass", ring, wd, pod + 0.9 + k * fl, 1.3, 8.6, rnd, _hB_T, 0.28)
    _hB_roofcap(h, ring, hs, "stone", 0.5, 1.0)
    r1 = scale(ring, 0.86, (0, 0)); h.prism("stucco", r1, hs + 1.0, hs + 4.0, top_g="roof"); _hb_piers(h, "paint", r1, hs + 1.0, hs + 4.0, 4.3, 0.4, 0.3, wd, _hB_T, 5.0)
    _hb_plant(h, (0.0, 0.0), hs + 4.0, 24.0); _hb_mast(h, 6.0, 0.0, hs + 4.0, 6.0)

def _hB_courthouse():  # 119 m San Diego Central Courthouse: OSM 4150 base (90 x 57, 19 m), 68 x 32 tan precast tower (4306) and a 14 x 47 limestone slab on the east end (4309), both 119 m
    dx, dy = 4.55, -1.2                                                                                          # anchor = centre of the base ring; frame heading 0 (x north, y west)
    h = _hB_new("San Diego Central Courthouse", 32.717214, -117.166059, 0.0, 45.7, 30.1, dx, dy); wd = _hb_dir(h); rnd = _hb_rng(14)
    base = _hB_ring([(49.2, 27.9), (49.2, -29.3), (-24.1, -30.3), (-24.1, -16.3), (-40.1, -16.3), (-40.1, 26.9)], dx, dy)
    tw = _hb_off(_hB_ring([(-38.1, 20.4), (29.6, 21.4), (29.1, -10.3), (-38.1, -9.8)], dx, dy), -0.6)
    sl = _hb_off(_hB_ring([(29.6, 21.4), (29.6, 23.4), (40.2, 23.4), (40.2, -23.3), (27.1, -23.3), (26.6, -10.3), (29.1, -10.3)], dx, dy), -0.5)
    H = 119.0; fl = 4.0; bh = 19.0; hs = H - 12.0
    h.prism("stone", base, SK, bh, top_g="roof")                                                                # 4-storey limestone base across the block
    _hb_piers(h, "precast", base, 0.0, bh, 5.0, 0.7, 0.5, wd, _hB_T, 6.0)
    _hB_band(h, "darkglass", base, 0.4, 7.6, 0.12, wd); _hB_band(h, "stone", base, bh - 1.2, bh, 0.6, wd)      # glazed lobby arcade stays visible between the piers
    h.prism("precast", tw, bh, hs, top=False)                                                                  # tower: precast with limestone slab lines and glass ribbons
    z = bh + fl
    while z < hs - 1.0: _hB_band(h, "stone", tw, z - 0.7, z, 0.5, wd); z += fl
    _hb_piers(h, "stone", tw, bh, hs, 4.0, 0.8, 0.6, wd, _hB_T, 6.0)
    for a, b, L, t, n, i in _hb_edges(tw, wd, _hB_T, 8.0):
        for k in range(int((hs - bh) / (fl * 2))):
            zb = bh + 1.0 + k * fl * 2
            P = lambda u, zz: (a[0] + t[0] * u + n[0] * 0.08, a[1] + t[1] * u + n[1] * 0.08, zz)
            h.quad("glass", P(1.0, zb), P(L - 1.0, zb), P(L - 1.0, zb + fl * 1.2), P(1.0, zb + fl * 1.2))
    _hB_roofcap(h, tw, hs, "stone", 0.5, 1.2)
    c = centroid(tw); t1 = scale(tw, 0.88, c); h.prism("stone", t1, hs + 1.2, hs + 7.0, top_g="roof"); _hb_piers(h, "precast", t1, hs + 1.2, hs + 7.0, 4.0, 0.6, 0.5, wd, _hB_T, 5.0)
    t2 = scale(tw, 0.62, c); h.prism("glass", t2, hs + 7.0, H - 1.0, top_g="roof"); h.prism("stone", _hb_off(t2, 0.4), H - 1.4, H - 0.4, top=False)
    h.prism("stone", sl, bh, H - 4.0, top=False)                                                              # east slab: limestone, deep piers, set-back parapet
    zz = bh + fl
    while zz < H - 5.0: _hB_band(h, "precast", sl, zz - 0.5, zz, 0.35, wd); zz += fl
    _hb_piers(h, "precast", sl, bh, H - 4.0, 3.6, 0.7, 0.55, wd, _hB_T, 5.0)
    _hB_roofcap(h, sl, H - 4.0, "stone", 0.4, 0.9); h.prism("stone", scale(sl, 0.9, centroid(sl)), H - 3.1, H, top_g="roof")
    _hb_plant(h, (c[0] - 6.0, c[1]), H - 1.0, 12.0); _hb_mast(h, c[0] + 8.0, c[1], H - 1.0, 7.0)
    _hb_plant(h, (-22.0, 0.0), bh, 20.0)
    h.prism("stone", _hB_ring([(-24.1, -30.3), (-40.1, -30.3), (-40.1, -16.3), (-24.1, -16.3)], dx, dy), SK, 19.0, top_g="roof")      # OSM 4146, 19 m annex in the base's SE notch (inside the keep-out)

def _hB_lane_south():   # Lane Field South: two 59 m cream bars (OSM 4260, 97 x 30 H-plan) joined by a 63 m cross core (4261, 12 x 30); the 15 m podium rings (4083/4084) stay OSM
    dx, dy = -1.25, -1.65
    h = _hB_new("Lane Field South Hotel", 32.717094, -117.171802, 90.0, 48.75, 15.3, dx, dy); wd = _hb_dir(h); rnd = _hb_rng(21)
    ring = _hB_ring([(10.5, 13.4), (10.5, 7.4), (47.2, 7.4), (47.2, -12.2), (10.5, -12.2), (10.5, -16.7), (-1.5, -16.7), (-1.5, -6.7), (-49.7, -6.2), (-49.7, 11.9), (-1.5, 11.4), (-1.5, 13.4)], dx, dy)
    H = 59.0; fl = 3.2; pod = 6.0; hs = H - 4.5
    h.prism("darkglass", ring, SK, pod, top=False); _hb_piers(h, "stone", ring, 0.0, pod, 4.6, 0.8, 0.45, wd, _hB_T, 5.0); h.prism("stone", _hb_off(ring, 0.5), pod, pod + 0.9, top=False)
    _hb_shaft(h, ring, wd, pod + 0.9, hs, "stucco", fl, 4.6, "paint", 0.2, "precast", 0.5, 0.3, rnd, 0.0, 1)
    for k in range(2, int((hs - pod) / fl) - 1, 2): _hb_balc(h, "paint", "darkglass", ring, wd, pod + 0.9 + k * fl, 1.2, 9.2, rnd, _hB_T, 0.3)
    _hB_roofcap(h, ring, hs, "stone", 0.6, 0.9)
    r1 = _hb_off(ring, -1.8); h.prism("stucco", r1, hs + 0.9, H - 0.9, top=False); h.prism("terracotta", _hb_off(r1, 0.7), H - 0.9, H, top_g="roof")
    core = _hB_ring([(-0.9, -16.1), (9.9, -16.1), (9.9, 12.8), (-0.9, 12.8)], dx, dy)                            # 63 m cross core, stepped 0.6 m in from the bar walls
    h.prism("stucco", core, hs, 63.0 - 0.9, top=False); h.prism("terracotta", _hb_off(core, 0.6), 63.0 - 0.9, 63.0, top_g="roof"); _hb_piers(h, "paint", core, H, 63.0 - 0.9, 4.6, 0.4, 0.3, wd, _hB_T, 5.0)
    h.obox("metal", 2.0, 0.0, 0.0, 2.0, 1.4, 63.0, 65.4); _hb_mast(h, 2.0, 0.0, 65.4, 5.0)
    pod2 = _hB_ring([(-49.7, -6.2), (-1.5, -6.7), (-1.5, -16.7), (10.5, -16.7), (10.5, -12.2), (47.2, -12.2), (47.2, -22.8), (41.2, -22.3), (40.7, -26.8), (-27.1, -26.8), (-48.7, -23.3)], dx, dy)
    _hb_podium(h, pod2, wd, 15.0, 5.0, "stone", "concrete", cap=True)                                          # OSM 4084, 15 m podium south of the bars: the keep-out box reaches it, so it is rebuilt

def _hB_lane_north():   # Lane Field North: 48 m sand-toned comb block (OSM 3044: long south bar, four wings and a return), flat terracotta-edged roofline, rooftop plant
    dx, dy = -3.8, 6.45
    h = _hB_new("Lane Field North Hotel", 32.717533, -117.17182, 90.0, 53.3, 23.0, dx, dy); wd = _hb_dir(h); rnd = _hb_rng(22)
    ring = _hB_ring([(49.4, -14.9), (33.3, -14.4), (33.3, -16.4), (-57.0, -16.4), (-57.0, 15.3), (-41.5, 15.3), (-41.0, -6.8), (-26.9, -6.8), (-26.9, 15.8), (-11.4, 15.8), (-11.4, -6.3), (2.7, -6.3),
                      (2.7, 15.3), (18.8, 15.3), (18.8, -5.3), (32.8, -5.3), (32.8, 16.8), (31.3, 16.8), (31.3, 29.3), (48.9, 29.3)], dx, dy)
    H = 47.9; fl = 3.3; pod = 6.0; hs = H - 4.0
    h.prism("darkglass", ring, SK, pod, top=False); _hb_piers(h, "stone", ring, 0.0, pod, 4.6, 0.8, 0.45, wd, _hB_T, 5.0); h.prism("stone", _hb_off(ring, 0.5), pod, pod + 0.9, top=False)
    _hb_shaft(h, ring, wd, pod + 0.9, hs, "sand", fl, 4.6, "paint", 0.2, "precast", 0.5, 0.3, rnd, 0.0, 1)
    for k in range(2, int((hs - pod) / fl) - 1, 3): _hb_balc(h, "paint", "darkglass", ring, wd, pod + 0.9 + k * fl, 1.2, 9.2, rnd, _hB_T, 0.3)
    _hB_roofcap(h, ring, hs, "stone", 0.5, 0.9)
    r1 = _hb_off(ring, -1.6); h.prism("sand", r1, hs + 0.9, H - 0.6, top=False); h.prism("stone", _hb_off(r1, 0.5), H - 0.6, H, top_g="roof")
    h.obox("concrete", -12.0, -10.5, 0.0, 6.0, 2.4, H, H + 3.0); h.obox("metal", 12.0, -10.5, 0.0, 2.0, 1.4, H, H + 2.2)

def _hB_osm_a():       # 121 m glass residential tower (OSM 4312, skewed 7-gon plan), pale precast podium, dark spandrels; a slanted open-frame crown
    h = _hB_new("Little Italy Tower A", 32.71914, -117.170567, 91.0, 22.7, 13.7); wd = _hb_dir(h); rnd = _hb_rng(16)
    ring = _hB_ring([(-19.4, 10.9), (7.2, 10.8), (20.8, 9.6), (21.6, -6.0), (14.1, -8.6), (-4.4, -12.5), (-19.0, -11.2)])
    H = 121.0; fl = 3.1; pod = 8.0; hs = H - 7.0; c = centroid(ring)
    _hb_podium(h, ring, wd, pod, 5.0, "precast")
    _hb_shaft(h, ring, wd, pod + 0.9, hs, "glass", fl, 3.4, "paint", 0.15, "steel", 0.35, 0.3, rnd, 0.12, 1)
    for k in range(2, int((hs - pod) / fl) - 1, 3): _hb_balc(h, "paint", "darkglass", ring, wd, pod + 0.9 + k * fl, 1.5, 6.8, rnd, _hB_T, 0.2)
    _hB_roofcap(h, ring, hs, "stone", 0.5, 1.0)
    r1 = scale(ring, 0.78, c); h.prism("glass", r1, hs + 1.0, H - 3.0, top=False); _hb_piers(h, "paint", r1, hs + 1.0, H - 3.0, 3.4, 0.3, 0.25, wd, _hB_T, 5.0)
    for p in r1: h.box("steel", p[0] - 0.3, p[0] + 0.3, p[1] - 0.3, p[1] + 0.3, H - 3.0, H + 2.0)                # open lantern frame
    h.prism("stone", r1, H + 2.0, H + 2.4, top_g="roof"); _hb_plant(h, (c[0] + 3.0, c[1]), H - 3.0, 10.0); _hb_mast(h, c[0] - 5.0, c[1], H + 2.4, 6.0)

def _hB_vantage():     # 128 m cream condo (OSM 7849, L-shaped plan) rising from the OSM 33 m garage podium (7769, kept: keep-out is just the tower), flat stepped crown with a canopy slab
    dx, dy = 1.75, -1.35
    h = _hB_new("Vantage Pointe", 32.71849, -117.156264, 90.0, 17.85, 14.35, dx, dy); wd = _hb_dir(h); rnd = _hb_rng(19)
    ring = _hB_ring([(-15.8, 12.7), (19.3, 12.7), (18.8, -5.8), (6.3, -5.3), (6.3, -15.4), (-15.8, -15.4)], dx, dy)
    H = 128.0; fl = 3.1; z0 = 30.0; hs = H - 14.0; c = centroid(ring)
    _hb_shaft(h, ring, wd, z0, hs, "stucco", fl, 4.4, "paint", 0.28, "precast", 0.45, 0.35, rnd, 0.0, 1)
    for k in range(2, int((hs - z0) / fl) - 1): _hb_balc(h, "paint", "darkglass", ring, wd, z0 + k * fl, 1.5, 7.0, rnd, _hB_T, 0.3)
    _hB_roofcap(h, ring, hs, "stone", 0.6, 1.0)
    r1 = scale(ring, 0.86, c); h.prism("stucco", r1, hs + 1.0, hs + 6.0, top=False); _hb_piers(h, "paint", r1, hs + 1.0, hs + 6.0, 4.4, 0.4, 0.3, wd, _hB_T, 5.0)
    h.prism("stone", _hb_off(r1, 0.4), hs + 6.0, hs + 6.7, top=False)
    r2 = scale(ring, 0.66, c); h.prism("concrete", r2, hs + 6.7, H - 1.5, top=False)
    h.prism("stone", _hb_off(r2, 1.6), H - 1.5, H, top_g="roof")                                              # overhanging crown canopy
    h.obox("metal", c[0], c[1], 0.0, 0.3, 0.3, H, H + 6.0)

def _hB_ut():          # 104 m Union-Tribune Building (OSM 4299): grey concrete tower, deep pilasters, ribbon bays, tall louvered mechanical crown
    h = _hB_new("Union-Tribune Building", 32.718096, -117.158738, 179.0, 20.3, 20.0); wd = _hb_dir(h); rnd = _hb_rng(20)
    ring = rect(19.6, 19.2); H = 104.0; fl = 4.0; pod = 10.0; hs = H - 8.0
    h.prism("darkglass", ring, SK, pod, top=False); _hb_piers(h, "concrete", ring, 0.0, pod, 6.0, 1.0, 0.7, wd, _hB_T, 6.0)
    h.prism("concrete", _hb_off(ring, 0.6), pod, pod + 1.2, top=False)
    h.prism("concrete", ring, pod + 1.2, hs, top=False)
    z = pod + 1.2 + fl
    while z < hs - 1.0: _hB_band(h, "precast", ring, z - 0.6, z, 0.3, wd); z += fl;
    _hb_piers(h, "precast", ring, pod + 1.2, hs, 6.0, 1.0, 0.7, wd, _hB_T, 6.0)
    _hB_roofcap(h, ring, hs, "stone", 0.6, 1.2)
    r1 = scale(ring, 0.7, (0, 0)); h.prism("concrete", r1, hs + 1.2, H - 1.0, top_g="roof"); _hb_piers(h, "steel", r1, hs + 1.2, H - 1.0, 2.0, 0.3, 0.25, wd, _hB_T, 5.0)   # louvre blades
    _hb_plant(h, (2.0, 0.0), H - 1.0, 14.0); _hb_mast(h, -5.0, 0.0, H - 1.0, 7.0)

def _hB_lavita():      # 79 m La Vita (OSM 4274) on its 30 m brick-red courtyard podium (OSM 3107, rebuilt): sand tower, terracotta hip cap
    h = _hB_new("La Vita Little Italy", 32.72119, -117.166063, 90.0, 28.5, 14.5); wd = _hb_dir(h); rnd = _hb_rng(23)
    ring = rect(26.0, 13.0); H = 79.0; fl = 3.2; pod = 30.0; hs = H - 3.5
    pr = _hB_ring([(-29.5, 71.8), (30.7, 72.3), (30.7, 26.2), (9.1, 26.2), (8.6, 60.8), (-18.5, 60.8), (-18.5, 13.1), (22.2, 13.1), (22.2, 17.1), (30.7, 17.1), (30.7, -18.5), (-29.0, -18.5)])
    h.prism("terracotta", pr, SK, pod, top_g="roof"); _hb_piers(h, "stone", pr, 0.0, pod, 5.0, 0.8, 0.45, wd, _hB_T, 5.0)
    h.prism("stone", _hb_off(pr, 0.5), pod - 1.0, pod, top=False)
    _hb_shaft(h, ring, wd, pod, hs, "sand", fl, 4.4, "paint", 0.22, "precast", 0.5, 0.35, rnd, 0.0, 1)
    for k in range(2, int((hs - pod) / fl) - 1): _hb_balc(h, "paint", "darkglass", ring, wd, pod + k * fl, 1.3, 8.8, rnd, _hB_T, 0.35)
    zs = hs - fl * 2; h.prism("stone", _hb_off(ring, 0.4), zs - 0.2, zs + 0.4, top=False)
    _hB_roofcap(h, ring, hs, "stone", 0.5, 0.9)
    h.pyramid("terracotta", _hb_off(scale(ring, 0.88, (0, 0)), 0.6), hs + 0.9, H + 3.2)
    _hb_mast(h, 0.0, 0.0, H + 3.2, 4.0)

def _hB_summit():      # 77 m Park Summit (OSM 19603): pale precast slab, four corner pylons rising past the parapet
    h = _hB_new("Park Summit", 32.740576, -117.159921, 90.0, 32.1, 15.8); wd = _hb_dir(h); rnd = _hb_rng(24)
    ring = rect(31.6, 15.3); H = 77.0; fl = 3.2; pod = 6.0; hs = H - 3.5
    _hb_podium(h, ring, wd, pod, 4.4)
    _hb_shaft(h, ring, wd, pod + 0.9, hs, "precast", fl, 4.4, "paint", 0.22, "stone", 0.5, 0.35, rnd, 0.0, 1)
    for k in range(2, int((hs - pod) / fl) - 1): _hb_balc(h, "paint", "darkglass", ring, wd, pod + 0.9 + k * fl, 1.3, 8.8, rnd, _hB_T, 0.25)
    zs = hs - fl * 2; h.prism("stone", _hb_off(ring, 0.4), zs - 0.2, zs + 0.4, top=False)
    _hB_roofcap(h, ring, hs, "stone", 0.5, 0.9)
    r1 = scale(ring, 0.9, (0, 0)); h.prism("precast", r1, hs + 0.9, H, top_g="roof")
    for sx in (-1, 1):
        for sy in (-1, 1): h.box("stone", sx * 27.0 - 2.0, sx * 27.0 + 2.0, sy * 11.5 - 2.0, sy * 11.5 + 2.0, H, H + 6.0)
    _hb_plant(h, (0.0, 0.0), H, 22.0); _hb_mast(h, 8.0, 0.0, H + 3.0, 5.0)

def _hB_bankers():     # 46 m Bankers Hill block (OSM 2914, hipped plan; its 15 m wedge 2837 rebuilt): stucco, balcony ladders, flat parapet with penthouse
    dx, dy = 2.2, 1.3
    h = _hB_new("Bankers Hill Block", 32.731699, -117.169394, 71.0, 30.5, 16.5, dx, dy); wd = _hb_dir(h); rnd = _hb_rng(25)
    ring = _hB_ring([(-14.6, -14.9), (-27.3, -14.8), (-28.0, 17.3), (-2.4, 17.5), (32.3, 5.6), (32.4, -14.1)], dx, dy)
    H = 45.5; fl = 3.4; pod = 4.5; hs = H - 3.5
    _hb_podium(h, ring, wd, pod, 5.0)
    _hb_shaft(h, ring, wd, pod + 0.9, hs, "stucco", fl, 5.0, "paint", 0.22, "precast", 0.5, 0.35, rnd, 0.0, 1)
    for k in range(2, int((hs - pod) / fl) - 1): _hb_balc(h, "paint", "darkglass", ring, wd, pod + 0.9 + k * fl, 1.3, 10.0, rnd, _hB_T, 0.2)
    _hB_roofcap(h, ring, hs, "stone", 0.5, 0.9)
    r1 = scale(ring, 0.88, centroid(ring)); h.prism("stucco", r1, hs + 0.9, H, top_g="roof")
    h.prism("stucco", _hB_ring([(-2.4, 17.5), (32.2, 17.8), (32.3, 5.6)], dx, dy), SK, 15.4, top_g="roof")            # OSM 2837, 15 m wedge on the hip
    _hb_plant(h, centroid(ring), H, 20.0); _hb_mast(h, 6.0, 0.0, H + 3.0, 5.0)

_hB_savina(); _hB_sapphire(); _hB_ariel(); _hB_courthouse(); _hB_osm_a()
_hB_lane_south(); _hB_lane_north(); _hB_vantage(); _hB_ut(); _hB_lavita(); _hB_summit(); _hB_bankers()

# hero_G_coronado.py: Segment G of the waterline fill-in, the mid-size Coronado / Naval Amphibious Base / Silver Strand buildings that show from the bay
# and were still flat OSM boxes: twelve Naval Amphibious Base barracks / admin quads and Silver Strand naval housing (the low tan blocks on the NE tip of the
# NAB spit and along Silver Strand Blvd, 10-16 m, 3-5 storeys) and three Coronado Bay Club condo blocks on the bay shore south of the Marriott (stucco, tile hip roofs, balconies).
# exec'd into blender_sandiego_heroes.py; one new Hero per building (heading 90: x east, y north, metres from the footprint bbox centre; ring = the OSM footprint
# from Resources/Skylines/sandiego.bytes, simplified 1-3 m). Keep-out = footprint bbox + 3 m (tight), which clears the flat OSM extrusions by the centroid test; the few
# small sheds inside a keep-out are merged as extra rings. Only edges whose outward normal faces the bay viewers (NNE, _GK_SEA) get the facade: plinth, window bays with
# mullion piers, floor ledges, cornice / coping, stair-tower or centre bays, entrance canopy, balconies (condos). Landward and courtyard faces are plain walls.
# Guesses (no photos): colours (NAB tan stucco / precast / white paint), storey counts (OSM height / 3.3 m), the bay-facing detail, the roof plant. Budget ~400-1500 tris each.
import random as _gk_rnd
_GK_SEA = (0.30, 0.954)
_GK_DATA = [   # (name, lat, lon, rings (metres about the footprint centroid), OSM heights, kind bar/adm/con, storeys, wall group)
    ('Coronado NAB Naval Gateway Quad', 32.678646, -117.156485, [[(20.5, 55.5), (47.6, 26.8), (45.1, 24.3), (60.6, 11.8), (42.1, -6.3), (35.0, 1.2), (37.5, 3.7), (34.0, 7.8), (26.5, 0.2), (21.5, 5.2), (18.0, 2.2), (25.0, -5.3), (-29.7, -54.0), (-59.3, -22.4), (-43.8, -4.8), (-37.2, -11.8), (-22.2, 2.2), (-29.2, 9.3), (-20.7, 17.8), (-13.6, 10.3), (1.4, 24.3), (-5.1, 30.9)]], [13.4], 'bar', 4, 'stucco'),
    ('Coronado NAB East Admin', 32.678658, -117.157638, [[(-23.2, 55.7), (34.0, -4.6), (-34.3, -69.9), (-52.8, -49.3), (2.4, 3.5), (-35.8, 43.6)], [(-10.2, 68.7), (40.0, 17.5), (64.6, 41.1), (72.1, 33.1), (40.0, 1.4), (-18.2, 60.7)]], [13.8, 12.1], 'adm', 4, 'precast'),
    ('Coronado NAB BEQ Slab', 32.678366, -117.160046, [[(23.3, 40.4), (41.4, 21.8), (-23.3, -40.4), (-41.4, -21.8)]], [15.9], 'bar', 5, 'paint'),
    ('Coronado NAB Glorietta Block', 32.674087, -117.166505, [[(10.8, 47.4), (58.0, -1.8), (56.0, -8.4), (49.0, -10.9), (47.0, -8.4), (19.9, -33.5), (17.9, -31.5), (-4.7, -57.1), (-40.4, -14.9), (-43.4, -17.4), (-56.4, -3.4), (-26.8, 24.8), (-32.8, 31.3), (-15.8, 47.9), (-6.2, 37.8), (2.8, 46.9)]], [13.3], 'adm', 4, 'stucco'),
    ('Coronado NAB Hall 19807', 32.674904, -117.163519, [[(12.5, 51.8), (54.7, 8.6), (3.5, -41.1), (-8.0, -29.0), (-25.6, -46.1), (-56.2, -14.5)]], [11.7], 'adm', 3, 'precast'),
    ('Coronado NAB Barracks Court', 32.674038, -117.162006, [[(-2.0, 51.3), (12.5, 36.2), (7.5, 30.7), (47.6, -10.0), (8.0, -48.6), (-13.1, -27.0), (-17.1, -31.1), (-27.6, -21.0), (-13.6, -7.0), (-21.6, 1.1), (-34.2, -11.0), (-49.7, 5.1)]], [15.2], 'bar', 4, 'stucco'),
    ('Coronado NAB Barracks 19815', 32.675441, -117.161500, [[(22.9, 40.3), (33.4, 29.8), (26.9, 23.2), (35.9, 14.2), (-13.3, -34.0), (-21.3, -25.5), (-29.8, -33.5), (-41.4, -21.4)]], [15.0], 'bar', 4, 'paint'),
    ('Coronado NAB Quad 19851', 32.675726, -117.159839, [[(-9.5, 50.3), (5.5, 34.3), (-3.0, 25.7), (9.0, 13.2), (34.6, 32.3), (51.2, 15.7), (48.7, 13.2), (53.2, 8.2), (-12.5, -54.6), (-35.1, -35.0), (-14.1, -9.9), (-26.1, 2.1), (-29.6, -1.4), (-45.7, 15.2)]], [13.1], 'bar', 4, 'precast'),
    ('Coronado NAB Hall 19852', 32.674833, -117.159164, [[(14.6, 56.2), (6.6, 48.2), (-3.9, 59.2), (-21.5, 42.7), (5.1, 15.6), (28.2, 37.6), (36.7, 28.6), (13.1, 6.5), (40.7, -22.1), (57.8, -5.5), (47.2, 5.0), (56.3, 13.5), (73.8, -7.5), (5.1, -73.8), (-15.0, -56.2), (-6.0, -47.2), (4.6, -57.8), (29.2, -33.7), (23.7, -27.6), (26.7, -24.6), (7.6, -5.0), (2.1, -6.0), (-17.5, -24.6), (-6.0, -36.7), (-14.5, -45.2), (-44.6, -13.6), (-36.1, -5.0), (-25.0, -16.1), (-4.5, 7.5), (-33.1, 32.1), (-59.7, 6.5), (-48.6, -5.0), (-56.1, -12.6), (-73.7, 9.0), (-5.5, 74.8)]], [10.0], 'adm', 3, 'stucco'),
    ('Coronado NAB Quad 19847', 32.674035, -117.160135, [[(14.6, 56.1), (6.6, 48.5), (-4.0, 59.6), (-21.0, 42.5), (5.1, 15.4), (28.2, 38.0), (36.7, 28.9), (13.6, 6.3), (40.7, -21.8), (57.8, -5.7), (47.7, 4.8), (56.3, 13.4), (73.8, -7.2), (5.6, -73.5), (-15.0, -55.9), (-5.5, -46.9), (4.6, -57.4), (29.7, -33.3), (23.6, -27.3), (26.7, -24.3), (8.1, -5.2), (2.1, -5.7), (-17.5, -24.8), (-6.0, -36.8), (-14.5, -44.9), (-44.6, -13.7), (-35.6, -5.2), (-25.0, -16.2), (-6.0, 2.3), (-4.5, 7.9), (-23.5, 27.9), (-26.0, 25.4), (-32.6, 32.5), (-59.2, 6.9), (-48.1, -4.7), (-56.2, -12.2), (-73.7, 8.9), (-5.5, 74.6)]], [14.0], 'bar', 4, 'stucco'),
    ('Coronado NAB Barracks 19823', 32.672651, -117.162152, [[(-21.0, 34.2), (-14.5, 27.7), (-2.0, 29.2), (2.6, 17.6), (31.7, 46.3), (42.7, 34.7), (1.6, -0.9), (8.6, -8.5), (39.7, 21.7), (50.2, 11.1), (22.6, -15.5), (9.6, -15.5), (24.1, -30.6), (15.6, -39.6), (12.1, -36.1), (9.6, -38.6), (13.6, -42.6), (2.6, -53.2), (-18.0, -32.1), (-8.5, -22.5), (-15.0, -16.0), (-22.0, -23.0), (-50.1, 5.6)]], [14.4], 'bar', 4, 'precast'),
    ('Coronado Silver Strand Naval Housing', 32.671273, -117.166737, [[(-50.8, 30.3), (-68.4, 48.4), (-25.7, 88.6), (-28.2, 91.1), (-25.2, 94.1), (-19.7, 88.1), (-22.2, 85.6), (6.9, 60.0), (17.0, 44.4), (94.3, -37.0), (52.6, -76.1), (27.0, -49.0), (40.1, -35.9), (46.1, -42.5), (43.6, -45.0), (57.1, -55.5), (77.7, -35.9), (4.4, 41.4), (-9.6, 28.3), (-22.2, 41.9), (-8.1, 55.4), (-16.2, 63.5)], [(-43.8, 21.8), (-26.7, 37.9), (33.5, -24.9), (16.5, -41.0)], [(-63.8, -51.0), (-46.3, -34.9), (-40.8, -41.0), (-35.7, -35.9), (-24.2, -48.5), (-28.7, -53.5), (-13.6, -69.6), (-31.2, -86.2)]], [14.5, 15.4, 13.7], 'bar', 4, 'stucco'),
    ('Coronado Bay Club West', 32.694306, -117.168569, [[(-17.9, -49.1), (-15.9, -44.6), (-23.5, -34.1), (-11.4, -26.1), (-22.0, -21.0), (-15.4, -7.0), (-28.5, -7.0), (-26.0, -2.5), (-35.0, 2.1), (-26.0, 8.1), (-30.5, 10.1), (-28.0, 15.6), (-40.5, 22.1), (-30.5, 43.2), (-2.4, 29.2), (3.1, 34.2), (0.1, 28.2), (13.7, 21.1), (8.7, 10.6), (13.2, 2.1), (23.2, -3.0), (26.7, 4.1), (43.8, -4.5), (16.7, -58.2), (-6.4, -47.1), (-9.4, -53.2)], [(21.2, 25.6), (1.1, 38.2), (-15.4, 35.7), (-13.4, 40.7), (-17.9, 43.2), (-10.7, 62.3), (7.4, 62.3), (4.6, 50.2), (27.7, 38.2)]], [11.6, 9.4], 'con', 3, 'stucco'),
    ('Coronado Bay Club Mid', 32.693801, -117.167731, [[(-17.0, 25.1), (-8.0, 43.6), (34.7, 21.5), (37.2, 12.5), (34.2, 1.5), (25.6, -5.1), (22.1, 5.0), (24.6, 8.0), (12.1, 13.5), (-2.5, -17.1), (0.5, -23.1), (17.6, -20.1), (20.6, -29.2), (17.1, -35.2), (3.0, -39.7), (-35.6, -22.1), (-38.1, -14.6), (-31.1, -0.5), (-19.5, -10.1), (-3.5, 20.0), (-5.0, 23.5)]], [13.9], 'con', 4, 'stucco'),
    ('Coronado Bay Club East', 32.694476, -117.167352, [[(-32.4, -8.8), (-13.8, 29.8), (19.3, 14.8), (22.8, 10.3), (30.3, 9.8), (28.3, -0.3), (22.3, 1.2), (19.3, -11.8), (22.8, -12.8), (21.8, -21.4), (14.8, -31.9), (1.2, -25.9), (3.2, -21.4), (-3.3, -21.4), (-1.8, -17.9), (-4.8, -16.3)]], [13.8], 'con', 4, 'stucco'),
]

def _gk_frame(a, b):
    L = math.hypot(b[0] - a[0], b[1] - a[1]) or 1e-6
    t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L)
    return L, t, (t[1], -t[0])

def _gk_p(a, t, n, s, d, z): return (a[0] + t[0] * s + n[0] * d, a[1] + t[1] * s + n[1] * d, z)

def _gk_slab(h, g, a, t, n, s0, s1, d1, z0, z1, top=True, bottom=False):
    p = lambda s, d, z: _gk_p(a, t, n, s, d, z)
    h.quad(g, p(s0, d1, z0), p(s1, d1, z0), p(s1, d1, z1), p(s0, d1, z1))
    if top: h.quad(g, p(s0, d1, z1), p(s1, d1, z1), p(s1, 0.0, z1), p(s0, 0.0, z1))
    if bottom: h.quad(g, p(s0, 0.0, z0), p(s1, 0.0, z0), p(s1, d1, z0), p(s0, d1, z0))

def _gk_inset(ring, d):
    n = len(ring); out = []
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nrm(a, b):
            L = math.hypot(b[0] - a[0], b[1] - a[1]) or 1.0; return (-(b[1] - a[1]) / L, (b[0] - a[0]) / L)
        n1, n2 = nrm(p0, p1), nrm(p1, p2)
        k = d / max(1.0 + n1[0] * n2[0] + n1[1] * n2[1], 0.35)
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _gk_inside(ring, x, y, m):
    c = False
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        if (a[1] > y) != (b[1] > y) and x < (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1]) + a[0]: c = not c
        L, t, n = _gk_frame(a, b); s = (x - a[0]) * t[0] + (y - a[1]) * t[1]; d = (x - a[0]) * n[0] + (y - a[1]) * n[1]
        if -m < d < m and -m < s < L + m: return False
        if math.hypot(x - a[0], y - a[1]) < m: return False
    return c

def _gk_bay(h, g, a, t, n, s, w, proud, z0, z1, kind):
    """Projecting stair / centre bay: three faces, a full-height glazed strip on the front, cap slab."""
    p = lambda ss, d, z: _gk_p(a, t, n, ss, d, z)
    s0, s1 = s - w / 2, s + w / 2
    h.quad(g, p(s0, proud, z0), p(s1, proud, z0), p(s1, proud, z1), p(s0, proud, z1))
    h.quad(g, p(s0, 0.0, z0), p(s0, proud, z0), p(s0, proud, z1), p(s0, 0.0, z1))
    h.quad(g, p(s1, proud, z0), p(s1, 0.0, z0), p(s1, 0.0, z1), p(s1, proud, z1))
    gw = 0.34 * w if kind == 'bar' else 0.38 * w
    h.quad("glass" if kind == 'adm' else "darkglass", p(s - gw, proud + 0.05, 2.2), p(s + gw, proud + 0.05, 2.2), p(s + gw, proud + 0.05, z1 - 0.9), p(s - gw, proud + 0.05, z1 - 0.9))
    h.quad("paint", p(s0 - 0.3, proud + 0.3, z1), p(s1 + 0.3, proud + 0.3, z1), p(s1 + 0.3, proud + 0.3, z1 + 0.35), p(s0 - 0.3, proud + 0.3, z1 + 0.35))
    h.quad("roof", p(s0 - 0.3, proud + 0.3, z1 + 0.35), p(s1 + 0.3, proud + 0.3, z1 + 0.35), p(s1 + 0.3, 0.0, z1 + 0.35), p(s0 - 0.3, 0.0, z1 + 0.35))

def _gk_facade(h, a, t, n, L, P, rng, top_h, nf, kind, big):
    wg = P['wall']; fh = P['wh'] / nf
    p = lambda s, d, z: _gk_p(a, t, n, s, d, z)
    nb = max(2, int(round(L / P['bay']))); bw = L / nb
    _gk_slab(h, "concrete", a, t, n, 0.0, L, 0.15, -0.4, 0.95)                      # plinth
    for k in range(nf):
        zb = fh * k
        if k > 0: _gk_slab(h, "paint", a, t, n, 0.0, L, 0.2, zb - 0.18, zb + 0.18, bottom=True)   # floor ledge
        zlo = zb + (1.15 if k == 0 else 0.85); zhi = zb + fh - 0.62
        for i in range(nb):
            sc = bw * (i + 0.5); ww = bw * P['ww'] / 2
            g = "darkglass" if rng.random() < 0.18 else "window"
            h.quad(g, p(sc - ww, 0.05, zlo), p(sc + ww, 0.05, zlo), p(sc + ww, 0.05, zhi), p(sc - ww, 0.05, zhi))
            if kind == 'con' and k > 0 and i % 3 != 2:        # balcony: slab and glass rail
                b0, b1 = sc - bw * 0.46, sc + bw * 0.46
                _gk_slab(h, "paint", a, t, n, b0, b1, 1.4, zb - 0.2, zb + 0.1, bottom=True)
                h.quad("glass", p(b0, 1.36, zb + 0.1), p(b1, 1.36, zb + 0.1), p(b1, 1.36, zb + 1.1), p(b0, 1.36, zb + 1.1))
            if kind == 'adm' and k % 2 == 0 and i % 2 == 0:   # spandrel panel under the window
                h.quad("paint", p(sc - ww, 0.04, zb + 0.3), p(sc + ww, 0.04, zb + 0.3), p(sc + ww, 0.04, zlo), p(sc - ww, 0.04, zlo))
    _gk_slab(h, "paint", a, t, n, 0.0, L, 0.3, top_h - 0.55, top_h, top=True)   # cornice / coping band
    if big and kind != 'con':
        for s in ([L * 0.28, L * 0.72] if L > 46 else [L * 0.25]):
            _gk_bay(h, "precast" if wg != "precast" else "stucco", a, t, n, s, P['bay_w'], 1.0, -0.4, top_h + 1.4, kind)
        s = L * 0.5 + (0.0 if L > 46 else 5.0)     # entrance canopy and glazed door
        h.quad("darkglass", p(s - 1.8, 0.06, 0.95), p(s + 1.8, 0.06, 0.95), p(s + 1.8, 0.06, 3.1), p(s - 1.8, 0.06, 3.1))
        _gk_slab(h, "concrete", a, t, n, s - 3.2, s + 3.2, 2.4, 3.2, 3.55, bottom=True)
        for sx in (-3.0, 3.0): h.quad("metal", p(s + sx - 0.12, 2.3, 0.95), p(s + sx + 0.12, 2.3, 0.95), p(s + sx + 0.12, 2.3, 3.2), p(s + sx - 0.12, 2.3, 3.2))

def _gk_block(h, ring, H, kind, nf, wall, rng):
    ring = ccw(ring); n_ = len(ring)
    hip = kind == 'con'
    wh = H - 2.9 if hip else H
    P = dict(wall=wall, wh=wh, bay={'bar': 3.4, 'adm': 4.4, 'con': 4.8}[kind], ww={'bar': 0.5, 'adm': 0.62, 'con': 0.42}[kind], bay_w=3.4 if kind == 'bar' else 5.2)
    top = wh + (0.0 if hip else 0.7)
    h.prism(wall, ring, SK, top, top=False)
    fr = [_gk_frame(ring[i], ring[(i + 1) % n_]) for i in range(n_)]
    vis = [fr[i][2][0] * _GK_SEA[0] + fr[i][2][1] * _GK_SEA[1] > -0.12 and fr[i][0] > 4.0 for i in range(n_)]
    longest = max([fr[i][0] for i in range(n_) if vis[i]] or [0.0])
    for i in range(n_):
        if not vis[i]: continue
        L, t, n = fr[i]
        _gk_facade(h, ring[i], t, n, L, P, rng, top, nf, kind, big=(L >= longest * 0.7 and L > 18.0))
    if hip:
        re = _gk_inset(ring, -0.8); rt = _gk_inset(ring, 2.6); zE = wh - 0.35; zT = wh + 2.9
        for i in range(n_):
            j = (i + 1) % n_
            h.quad("terracotta", (re[i][0], re[i][1], zE), (re[j][0], re[j][1], zE), (rt[j][0], rt[j][1], zT), (rt[i][0], rt[i][1], zT))
            if vis[i]: h.quad("paint", (re[i][0], re[i][1], zE - 0.5), (re[j][0], re[j][1], zE - 0.5), (re[j][0], re[j][1], zE), (re[i][0], re[i][1], zE))   # fascia
        h.cap("terracotta", rt, zT, True)
        cx, cy = centroid(rt)
        for k in range(2):
            x, y = cx + (k * 2 - 1) * 4.0, cy + (rng.random() - 0.5) * 3.0
            if _gk_inside(rt, x, y, 1.5): h.obox("stucco", x, y, 0.0, 0.5, 0.5, zT - 0.3, zT + 1.7)
    else:
        h.cap("roof", ring, top - 0.25, True)
        ar = abs(area(ring)); cx, cy = centroid(ring); cnt = 1 + int(ar / 1500.0); placed = 0; tries = 0
        while placed < cnt and tries < 60:
            tries += 1
            x, y = cx + (rng.random() - 0.5) * 70.0, cy + (rng.random() - 0.5) * 50.0
            if not _gk_inside(ring, x, y, 5.5): continue
            hx, hy = 1.0 + rng.random() * 1.8, 0.9 + rng.random() * 1.2
            h.obox("metal" if placed % 2 else "concrete", x, y, rng.random() * 3.0, hx, hy, top - 0.25, top + 1.2 + rng.random() * 1.2); placed += 1

def _gk_hero(name, lat, lon, rings, hs, kind, nf, wall):
    allp = [q for r in rings for q in r]
    x0, x1 = min(q[0] for q in allp), max(q[0] for q in allp); y0, y1 = min(q[1] for q in allp), max(q[1] for q in allp)
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    h = Hero(name, lat + cy / 111195.0, lon + cx / (111195.0 * math.cos(math.radians(lat))), 90.0, (x1 - x0) / 2 + 3.0, (y1 - y0) / 2 + 3.0)
    rng = _gk_rnd.Random(sum(ord(c) * (i + 3) for i, c in enumerate(name)))
    for r, H in zip(rings, hs): _gk_block(h, [(x - cx, y - cy) for x, y in r], H, kind, nf, wall, rng)
    return h

for _d in _GK_DATA: _gk_hero(*_d)

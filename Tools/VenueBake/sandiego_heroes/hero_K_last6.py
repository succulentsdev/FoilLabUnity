# hero_K_last6.py: the last six hero slots (total 255), chosen by a bay ray-march (150 viewpoints >= 150 m offshore, 2 m eye) over every still-unmodelled OSM building >= 15 m:
#  1 "West" (OSM 4320, 136 m, seen from 46 of 150 viewpoints): slate-blue curtain-wall tower on its rebuilt 30 m parking podium (OSM 4222, removed by the keep-out and rebuilt here);
#  2 Neyensch Printers (OSM 2902, 47 m; the Neyensch hero in hero_E_b06_b09.py stands on the neighbouring OSM 2501, 66 m north, so this footprint stayed uncovered) + its 17 m triangular annex (2506);
#  3 Harbor Island east-end hotel block (OSM 2884, 27 m);  4 Harbor Island Drive office + low block (OSM 2888 34 m + 2887 20 m, one hero) + the 16 m shed 2889;
#  5 Pacific Hwy courtyard office (OSM 2999, 29 m) + 20 m wing 3000;  6 Harbor Island north office block (OSM 2477, 31 m) + annex 2497.
# Rings are the true OSM footprints (Resources/Skylines/sandiego.bytes) in metres east/north of each hero's anchor = bbox centre of the main building(s) (heading 90); keep-out =
# that bbox + 2.5 m; every other OSM building the keep-out removes is rebuilt here as a plain prism. Detail (window ribbons, piers, ledges, rails) only on walls facing the bay;
# heights are the OSM heights, nothing above them. Self-contained (_k6_* helpers). SD_HERO_MODULES=hero_K_last6.py for an isolated build.
_K6 = {
'west': {'lat': 32.716233, 'lon': -117.165043, 'hx': 15.6, 'hy': 34.4,
  'rings': [(4320, 136.0, [(15.1, 34.4), (15.6, -34.4), (-15.1, -34.4), (-15.6, 33.9)])],
  'nbs': [(4222, 30.0, [(-25.6, -2.3), (-25.6, 12.3), (-27.1, 12.3), (-27.1, 45.4), (15.1, 45.9), (15.6, -34.4), (-31.1, -33.9), (-32.1, -2.3)])]},
'ney': {'lat': 32.731586, 'lon': -117.173100, 'hx': 35.1, 'hy': 28.4,
  'rings': [(2902, 47.0, [(-23.1, 28.4), (19.5, 28.4), (35.1, -11.3), (-9.5, -28.4), (-16.1, -28.4), (-35.1, 24.3)])],
  'nbs': [(2506, 16.9, [(-23.1, 28.4), (14.6, 40.9), (19.5, 28.4)])]},
'p2884': {'lat': 32.728240, 'lon': -117.176732, 'hx': 29.6, 'hy': 27.6,
  'rings': [(2884, 27.0, [(5.5, -9.5), (5.5, -13.0), (0.5, -14.6), (3.5, -23.1), (-8.0, -27.6), (-11.0, -18.6), (-10.0, -18.1), (-12.0, -12.0), (-22.1, -18.6), (-29.6, 1.0), (-9.0, 10.5), (-11.0, 16.1), (18.6, 27.6), (29.6, -1.5)])],
  'nbs': []},
'p2888': {'lat': 32.728763, 'lon': -117.174972, 'hx': 40.2, 'hy': 33.1,
  'rings': [(2888, 34.5, [(19.1, -2.0), (5.0, -7.0), (10.5, -22.6), (-18.6, -33.1), (-27.6, -9.5), (-33.6, -12.0), (-40.2, 6.0), (-33.1, 8.5), (-34.6, 12.0), (8.5, 27.6)]), (2887, 19.8, [(24.6, -17.6), (8.5, 27.6), (24.1, 33.1), (40.2, -12.0)])],
  'nbs': [(2889, 15.6, [(-40.7, -38.1), (-48.2, -17.1), (-33.6, -12.0), (-26.1, -32.6)])]},
'p2999': {'lat': 32.725521, 'lon': -117.172979, 'hx': 19.3, 'hy': 20.8,
  'rings': [(2999, 28.9, [(1.8, 8.8), (0.8, 11.8), (-2.3, 10.8), (-3.8, 16.3), (9.3, 20.8), (19.3, -7.3), (12.8, -9.3), (13.8, -11.8), (-11.3, -20.8), (-19.3, 3.3), (-2.3, 9.3), (-0.3, 3.3), (1.8, 3.8), (6.3, -8.8), (12.3, -6.8), (8.3, 3.8)])],
  'nbs': [(3000, 19.9, [(-1.8, 17.3), (-23.3, 9.8), (-26.4, 17.3), (-10.8, 22.3), (-12.8, 28.4), (-4.3, 31.4), (-2.8, 25.8), (-4.3, 25.3)])]},
'p2477': {'lat': 32.734048, 'lon': -117.174739, 'hx': 44.9, 'hy': 45.2,
  'rings': [(2477, 30.8, [(-44.9, 28.6), (-23.3, 45.2), (-5.3, 21.1), (7.3, 30.6), (44.9, -19.6), (10.3, -45.2)])],
  'nbs': [(2497, 27.0, [(45.9, -64.2), (41.4, -65.7), (37.9, -62.2), (38.9, -60.2), (24.8, -39.6), (39.4, -28.6), (56.0, -52.2), (44.4, -61.7)])]},
}

# ---- helpers (prefix _k6_) ----------------------------------------------------------------------------------------------------------------------------------
def _k6_off(ring, d):
    ring = ccw(ring); n = len(ring); out = []
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nr(a, b):
            l = math.hypot(b[0] - a[0], b[1] - a[1]) or 1.0
            return ((b[1] - a[1]) / l, -(b[0] - a[0]) / l)
        n1, n2 = nr(p0, p1), nr(p1, p2)
        k = d / max(0.35, 1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _k6_hash(*v):
    x = 2166136261
    for i in v: x = ((x ^ (int(round(i * 7)) & 0xffff)) * 16777619) & 0xffffffff
    return (x >> 8) & 0xffff

def _k6_new(key, name, mains=None):
    d = _K6[key]
    h = Hero(name, d["lat"], d["lon"], 90.0, d["hx"] + 2.5, d["hy"] + 2.5)
    return h, d

def _k6_ring(d, k, n=None):
    r = d["rings"][k][2]
    return ccw([tuple(p) for p in (r[:n] if n else r)])

def _k6_plain(h, d, k, g="concrete", z1=None, bay=None):
    """A neighbour the keep-out removed, rebuilt as a plain prism (OSM height unless z1)."""
    e = d["nbs"][k]; ring = ccw([tuple(p) for p in e[2]])
    H = z1 or e[1]
    h.prism(g, ring, SK, H, top=False)
    h.prism("roof", ring, H - 0.02, H, top=True)
    if bay is not None:
        _k6_bands(h, ring, bay, 0.5, H - 0.4, 3.5, [("window", 3), ("darkglass", 1)], 3.8, -0.2, 0.9, 0.9)
        _k6_piers(h, "paint", ring, bay, 0.0, H, 6.0, 0.4, 0.25, -0.2)
    return ring, H

def _k6_edges(ring, bay, thr=-0.2, minlen=2.0):
    bx, by = math.sin(math.radians(bay)), math.cos(math.radians(bay)); out = []
    ring = ccw(ring)
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < minlen: continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if n[0] * bx + n[1] * by < thr: continue
        out.append((a, b, L, t, n))
    return out

def _k6_piers(h, g, ring, bay, z0, z1, sp, w, d, thr=-0.2, margin=0.3):
    for a, b, L, t, n in _k6_edges(ring, bay, thr, 3.0):
        nb = max(1, int(round((L - 2 * margin) / sp)))
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for k in range(nb + 1):
            u = margin + (L - 2 * margin) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
            if k < nb: h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
            if k > 0: h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _k6_bands(h, ring, bay, z0, z1, fl, tones, seg=4.5, thr=-0.2, sill=0.9, head=0.7, inset=0.08):
    """Window ribbons on the bay-facing walls: per floor, per ~seg m run, glazing group seeded from tones [(group, weight)]."""
    tot = sum(w for _, w in tones)
    for a, b, L, t, n in _k6_edges(ring, bay, thr, 3.0):
        ns = max(1, int(round((L - 0.6) / seg)))
        P = lambda u, z: (a[0] + t[0] * u + n[0] * inset, a[1] + t[1] * u + n[1] * inset, z)
        z = z0
        while z + fl <= z1 + 1e-6:
            for k in range(ns):
                u0 = 0.3 + (L - 0.6) * k / ns; u1 = 0.3 + (L - 0.6) * (k + 1) / ns - 0.25
                r = _k6_hash(a[0] + u0, a[1], z) % tot; g = tones[-1][0]; acc = 0
                for gg, w in tones:
                    acc += w
                    if r < acc: g = gg; break
                h.quad(g, P(u0, z + sill), P(u1, z + sill), P(u1, z + fl - head), P(u0, z + fl - head))
            z += fl

def _k6_ledges(h, g, ring, bay, z0, z1, every, thick, d, thr=-0.2):
    for a, b, L, t, n in _k6_edges(ring, bay, thr, 3.0):
        A = (a[0] + n[0] * d, a[1] + n[1] * d); B = (b[0] + n[0] * d, b[1] + n[1] * d)
        z = z0 + every
        while z < z1 - 0.4:
            h.quad(g, (A[0], A[1], z), (B[0], B[1], z), (B[0], B[1], z + thick), (A[0], A[1], z + thick))
            h.quad(g, (A[0], A[1], z + thick), (B[0], B[1], z + thick), (b[0], b[1], z + thick), (a[0], a[1], z + thick))
            z += every

def _k6_rail(h, ring, bay, z, hgt=1.0, g="metal", thr=-0.2, d=0.5):
    for a, b, L, t, n in _k6_edges(ring, bay, thr, 3.0):
        A = (a[0] + n[0] * d, a[1] + n[1] * d); B = (b[0] + n[0] * d, b[1] + n[1] * d)
        h.quad("darkglass", (A[0], A[1], z), (B[0], B[1], z), (B[0], B[1], z + hgt), (A[0], A[1], z + hgt))
        h.quad(g, (A[0], A[1], z + hgt), (B[0], B[1], z + hgt), (B[0], B[1], z + hgt + 0.12), (A[0], A[1], z + hgt + 0.12))
        h.quad(g, (A[0], A[1], z), (B[0], B[1], z), (b[0], b[1], z), (a[0], a[1], z))

def _k6_roof(h, ring, z, par=0.9, pg="concrete"):
    h.prism(pg, ring, z, z + par, top=False)
    h.prism("roof", ring, z - 0.02, z, top=True)

def _k6_plant(h, ring, z, n=3, sz=3.0, g="metal"):
    c = centroid(ring); xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
    sx = (max(xs) - min(xs)) * 0.16; sy = (max(ys) - min(ys)) * 0.12
    for k in range(n):
        ox = c[0] + (k - (n - 1) / 2) * sx * 1.5; oy = c[1] + (0.6 if k % 2 else -0.6) * sy
        h.obox(g, ox, oy, 0.0, 2.0 + (k % 2), 1.5, z, z + sz * (0.7 + 0.3 * (k % 3)))

def _k6_park(h, ring, bay, z0, levels, lh, thr=-0.2, sp=7.5):
    """Open parking decks: precast spandrels, dark voids and piers on the bay walls, solid precast elsewhere."""
    z1 = z0 + levels * lh
    h.prism("precast", ring, z0, z1, top=False)
    for a, b, L, t, n in _k6_edges(ring, bay, thr, 3.0):
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for k in range(levels):
            z = z0 + k * lh
            h.quad("darkglass", P(0.4, 0.12, z + 1.0), P(L - 0.4, 0.12, z + 1.0), P(L - 0.4, 0.12, z + lh - 0.1), P(0.4, 0.12, z + lh - 0.1))
    _k6_piers(h, "concrete", ring, bay, z0, z1, sp, 0.5, 0.3, thr)
    _k6_roof(h, ring, z1, 1.1)
    return z1

def _k6_mid(h, ring, bay, z0, H, fl, body, tones, pier, led, lobby=4.5, seg=4.5, pw=0.4, pd=0.3, pierg=6.0, base_g="darkglass", base_pier="stone", every=1):
    """Lobby + shaft + cornice + roof: a mid-rise mass, the roof deck at exactly H; returns the shaft top."""
    h.prism(base_g, ring, SK if z0 <= 0 else z0, z0 + lobby, top=False)
    _k6_piers(h, base_pier, ring, bay, z0, z0 + lobby, 5.0, 0.6, 0.35, -0.2)
    h.prism("stone", _k6_off(ring, 0.4), z0 + lobby, z0 + lobby + 0.7, top=False)
    zs = z0 + lobby + 0.7; zt = H - 0.9
    h.prism(body, ring, zs, zt, top=False)
    _k6_bands(h, ring, bay, zs + 0.3, zt, fl, tones, seg, -0.2, 0.9, 0.8)
    if pw: _k6_piers(h, pier, ring, bay, zs, zt, pierg, pw, pd, -0.2)
    if led: _k6_ledges(h, led, ring, bay, zs, zt, fl * every, 0.3, 0.3, -0.2)
    h.prism("stone", _k6_off(ring, 0.5), zt, H, top=False)
    return zs, zt

# ---- buildings ----------------------------------------------------------------------------------------------------------------------------------------------
def _k6_west():
    # "West" (OSM 136 m, 31 x 69 m, OSM colour #515d7b): slate-blue curtain-wall tower on a 30 m parking podium. Podium = the rebuilt OSM 4222 (six open decks over a glazed
    # lobby); tower = transfer floor, 24 floors of blue glass with dark ribbons and steel spandrels, a two-floor louvre band at 78 m, stone cornice, setback crown + louvred screen (top = 136 m).
    h, d = _k6_new("west", "West (Broadway tower)")
    bay = 235; tw = _k6_ring(d, 0); pod = ccw([tuple(p) for p in d["nbs"][0][2]])
    h.prism("darkglass", pod, SK, 6.0, top=False)
    _k6_piers(h, "stone", pod, bay, 0.0, 6.0, 5.0, 0.6, 0.35, -0.2)
    h.prism("stone", _k6_off(pod, 0.4), 6.0, 6.7, top=False)
    zp = _k6_park(h, pod, bay, 6.7, 6, 3.9, sp=7.8)                                        # 30.1
    h.prism("concrete", _k6_off(pod, 0.15), zp - 1.2, zp - 0.1, top=False)                 # parapet
    z0 = 29.9
    h.prism("darkglass", tw, z0, 34.0, top=False)
    _k6_piers(h, "steel", tw, bay, z0, 34.0, 5.2, 0.5, 0.3, -0.2)
    h.prism("stone", _k6_off(tw, 0.45), 34.0, 34.8, top=False)
    zb = 34.8
    for za, zb2 in ((zb, 78.0), (82.0, 122.0)):
        h.prism("glass", tw, za, zb2, top=False)
        _k6_bands(h, tw, bay, za + 0.2, zb2, 4.0, [("darkglass", 5), ("glass", 4), ("window", 1)], 3.9, -0.2, 0.7, 0.6)
        _k6_piers(h, "steel", tw, bay, za, zb2, 3.9, 0.22, 0.28, -0.2, 0.3)
        _k6_ledges(h, "steel", tw, bay, za, zb2, 4.0, 0.45, 0.22, -0.2)
    h.prism("steel", tw, 78.0, 82.0, top=False)                                             # plant-floor louvre band
    for a, b, L, t, n in _k6_edges(tw, bay, -0.2, 4.0):
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for k in range(int(L // 1.1)):
            h.quad("metal", P(0.5 + k * 1.1, 0.1, 78.4), P(0.9 + k * 1.1, 0.1, 78.4), P(0.9 + k * 1.1, 0.1, 81.6), P(0.5 + k * 1.1, 0.1, 81.6))
    h.prism("stone", _k6_off(tw, 0.5), 122.0, 123.2, top=False)
    cr = _k6_off(tw, -2.4)
    h.prism("glass", cr, 123.2, 132.0, top=False)
    _k6_bands(h, cr, bay, 123.4, 132.0, 4.3, [("glass", 3), ("darkglass", 2)], 4.0, -0.2, 0.7, 0.6)
    _k6_piers(h, "steel", cr, bay, 123.2, 132.0, 4.0, 0.3, 0.25, -0.2)
    h.prism("stone", _k6_off(cr, 0.35), 131.4, 132.0, top=False)
    sc = _k6_off(tw, -6.5)
    h.prism("metal", sc, 132.0, 136.0, top=False)
    _k6_piers(h, "steel", sc, bay, 132.0, 136.0, 2.4, 0.3, 0.2, -0.2)
    h.prism("roof", sc, 135.98, 136.0, top=True)
    h.prism("roof", cr, 131.98, 132.0, top=True)

def _k6_ney():
    # Neyensch Printers (OSM 2902, 47 m, six-sided 70 x 57 m plan): grey-white precast printing-works office, solid loading base, darkglass ribbons, slab edges, plant crown.
    h, d = _k6_new("ney", "Neyensch Printers (OSM 2902)")
    bay = 250; r = _k6_ring(d, 0); H = 47.0
    h.prism("concrete", r, SK, 8.0, top=False)
    _k6_piers(h, "stone", r, bay, 0.0, 8.0, 6.2, 0.7, 0.4, -0.2)
    for a, b, L, t, n in _k6_edges(r, bay, -0.2, 8.0):
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for k in range(int(L // 12.5)):
            h.quad("darkglass", P(2.5 + 12.5 * k, 0.1, 0.3), P(6.2 + 12.5 * k, 0.1, 0.3), P(6.2 + 12.5 * k, 0.1, 4.6), P(2.5 + 12.5 * k, 0.1, 4.6))      # dock doors
        h.quad("steel", P(1.5, 0.15, 5.4), P(L - 1.5, 0.15, 5.4), P(L - 1.5, 0.15, 6.0), P(1.5, 0.15, 6.0))
    h.prism("stone", _k6_off(r, 0.4), 8.0, 8.8, top=False)
    h.prism("paint", r, 8.8, H - 1.1, top=False)
    _k6_bands(h, r, bay, 9.0, H - 1.1, 3.9, [("darkglass", 5), ("window", 1)], 6.0, -0.2, 1.0, 0.8)
    _k6_piers(h, "stone", r, bay, 8.8, H - 1.1, 6.2, 0.6, 0.35, -0.2)
    _k6_ledges(h, "concrete", r, bay, 8.8, H - 1.1, 3.9, 0.35, 0.4, -0.2)
    h.prism("concrete", _k6_off(r, 0.5), H - 1.1, H, top=False)
    h.prism("roof", r, H - 0.02, H, top=True)
    _k6_plant(h, _k6_off(r, -8.0), H, 3, 3.2)
    for x, y in ((-14.0, 8.0), (13.0, -9.0)): h.obox("paint", x, y, 0.0, 3.4, 2.8, H, H + 1.8)       # lift penthouses
    _k6_plain(h, d, 0, "paint", 16.9, bay)                                                        # the 17 m triangular annex (OSM 2506)

def _k6_hotel():
    # Harbor Island east end (OSM 2884, 27 m, 3-wing plan): sand-coloured resort-hotel block, balconied bay wing, terracotta-capped cornice, stair towers.
    h, d = _k6_new("p2884", "Harbor Island East Hotel Block")
    bay = 190; r = _k6_ring(d, 0); H = 27.0
    zs, zt = _k6_mid(h, r, bay, 0.0, H, 3.6, "sand", [("window", 4), ("darkglass", 2)], "stucco", None, lobby=4.4, seg=3.8, pw=0.35, pierg=7.6, base_pier="wood")
    _k6_ledges(h, "stucco", r, bay, zs, zt, 3.6, 0.3, 0.55, -0.2)
    _k6_rail(h, r, bay, zs + 3.6, 1.0, "metal", -0.2, 0.6)
    h.prism("terracotta", _k6_off(r, 0.3), H - 0.1, H + 0.5, top=False)
    h.prism("roof", r, H - 0.02, H, top=True)
    _k6_plant(h, _k6_off(r, -5.0), H + 0.5, 3, 2.6)

def _k6_harbor():
    # Harbor Island Drive: the 34 m teal-glass office (OSM 2888, ten-sided plan) beside a 20 m pale precast block (2887) and the 16 m shed 2889.
    h, d = _k6_new("p2888", "Harbor Island Drive Office Pair")
    bay = 222; o = _k6_ring(d, 0); lo = _k6_ring(d, 1)
    zs, zt = _k6_mid(h, o, bay, 0.0, 34.5, 3.6, "glass", [("glass", 4), ("darkglass", 3), ("window", 1)], "steel", "paint", lobby=4.6, seg=4.2, pw=0.3, pd=0.25, pierg=4.2, base_pier="steel")
    h.prism("roof", o, 34.48, 34.5, top=True)
    h.prism("metal", _k6_off(o, -9.0), 34.5, 36.4, top=False); h.prism("roof", _k6_off(o, -9.0), 36.38, 36.4, top=True)
    _k6_mid(h, lo, bay, 0.0, 19.8, 3.4, "precast", [("window", 3), ("darkglass", 2)], "paint", None, lobby=3.8, seg=3.4, pw=0.4, pierg=6.8, base_g="window")
    h.prism("roof", lo, 19.78, 19.8, top=True)
    _k6_plant(h, lo, 19.8, 2, 2.2)
    _k6_plain(h, d, 0, "stucco", 15.6, bay)

def _k6_pacific():
    # Pacific Hwy courtyard office (OSM 2999, 29 m): tan precast, seven floors of ribbon windows, stone belt, set-back top floor; the 20 m wing 3000 beside it.
    h, d = _k6_new("p2999", "Pacific Hwy Courtyard Office")
    bay = 245; r = _k6_ring(d, 0, 11); H = 28.9
    zs, zt = _k6_mid(h, r, bay, 0.0, H - 3.4, 3.7, "stone", [("window", 4), ("glass", 1), ("darkglass", 1)], "paint", "concrete", lobby=4.0, seg=3.4, pw=0.5, pd=0.3, pierg=6.8, base_pier="concrete")
    top = _k6_off(r, -1.8)
    h.prism("glass", top, H - 3.4, H - 0.4, top=False)
    _k6_bands(h, top, bay, H - 3.3, H - 0.4, 2.9, [("glass", 3), ("darkglass", 1)], 3.6, -0.2, 0.5, 0.4)
    h.prism("stone", _k6_off(top, 0.3), H - 0.4, H, top=False)
    h.prism("roof", top, H - 0.02, H, top=True)
    _k6_plant(h, top, H, 2, 2.4)
    h.prism("roof", r, H - 3.42, H - 3.4, top=True)
    _k6_plain(h, d, 0, "paint", 19.9, bay)

def _k6_north():
    # Harbor Island north office block (OSM 2477, 31 m, 90 m long irregular plan): pale precast, continuous window ribbons, steel piers, parapet cap + plant; annex 2497.
    h, d = _k6_new("p2477", "Harbor Island North Office Block")
    bay = 232; r = _k6_ring(d, 0); H = 30.8
    zs, zt = _k6_mid(h, r, bay, 0.0, H, 3.6, "precast", [("darkglass", 5), ("glass", 2), ("window", 1)], "steel", "paint", lobby=4.4, seg=5.0, pw=0.35, pd=0.3, pierg=5.0, base_pier="stone")
    h.prism("roof", r, H - 0.02, H, top=True)
    _k6_plant(h, _k6_off(r, -8.0), H, 4, 3.0)
    for x, y in ((-20.0, 20.0), (12.0, -10.0)): h.obox("concrete", x, y, 0.0, 3.0, 2.6, H, H + 1.8)
    _k6_plain(h, d, 0, "concrete", 27.0, bay)

for _f in (_k6_west, _k6_ney, _k6_hotel, _k6_harbor, _k6_pacific, _k6_north):
    _f()

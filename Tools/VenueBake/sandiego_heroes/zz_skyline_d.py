# zz_skyline_d.py: bespoke rebuilds of eight Broadway / B Street core towers that were generic procedural boxes (hero_K / hero_D_b04_b07 / hero_E / hero_B).
# Same names, anchors, heights and keep-out as the bake they replace; rings are the same OSM footprints. Detail only on bay-facing walls (bearing ~245): slab edges,
# balconies, mullion fins, plant louvres, setback crowns, slanted tops. Self-contained (_zzD_ helpers), needs only Hero / ccw / earclip / centroid / scale from the main script.
_REPLACE = ["West (Broadway tower)", "Tower 180", "Wells Fargo Plaza", "Imperial Bank Tower", "The Torrey", "Simone", "Andia", "San Diego Central Courthouse"]
heroes[:] = [h for h in heroes if h.name not in _REPLACE]
_zzD_BAY = 245.0
_zzD_T = -0.15

def _zzD_dir(h, bearing=_zzD_BAY):
    b = math.radians(bearing); wx, wy = math.sin(b), math.cos(b); r = math.radians(h.heading)
    ex = (math.sin(r), math.cos(r)); ey = (-math.cos(r), math.sin(r))
    return (wx * ex[0] + wy * ex[1], wx * ey[0] + wy * ey[1])

def _zzD_off(ring, d):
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

def _zzD_edges(ring, wd=None, thr=_zzD_T, minlen=2.5):
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < minlen: continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if wd and n[0] * wd[0] + n[1] * wd[1] < thr: continue
        out.append((a, b, L, t, n))
    return out

def _zzD_q(h, g, pts, out):
    nn = (0.0, 0.0, 0.0)
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        nn = (nn[0] + (a[1] - b[1]) * (a[2] + b[2]), nn[1] + (a[2] - b[2]) * (a[0] + b[0]), nn[2] + (a[0] - b[0]) * (a[1] + b[1]))
    if nn[0] * out[0] + nn[1] * out[1] + nn[2] * out[2] < 0: pts = list(reversed(pts))
    h.poly(g, pts, out)

def _zzD_slab(h, g, a, t, n, u0, u1, o0, o1, z0, z1, back=False):
    """Box on a wall edge (frame a + t*u + n*o), five outward faces."""
    P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
    nz = (n[0], n[1], 0.0); tt = (t[0], t[1], 0.0)
    _zzD_q(h, g, [P(u0, o0, z1), P(u1, o0, z1), P(u1, o1, z1), P(u0, o1, z1)], (0, 0, 1))
    _zzD_q(h, g, [P(u0, o0, z0), P(u1, o0, z0), P(u1, o1, z0), P(u0, o1, z0)], (0, 0, -1))
    _zzD_q(h, g, [P(u0, o1, z0), P(u1, o1, z0), P(u1, o1, z1), P(u0, o1, z1)], nz)
    _zzD_q(h, g, [P(u0, o0, z0), P(u0, o1, z0), P(u0, o1, z1), P(u0, o0, z1)], (-tt[0], -tt[1], 0))
    _zzD_q(h, g, [P(u1, o0, z0), P(u1, o1, z0), P(u1, o1, z1), P(u1, o0, z1)], tt)

def _zzD_fins(h, g, ring, z0, z1, bay, w, d, wd=None, minlen=3.0, thr=_zzD_T):
    for a, b, L, t, n in _zzD_edges(ring, wd, thr, minlen):
        nb = max(1, int(round((L - 0.6) / bay)))
        for k in range(nb + 1):
            u = 0.3 + (L - 0.6) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            _zzD_slab(h, g, a, t, n, u0, u1, 0.0, d, z0, z1)

def _zzD_bands(h, g, ring, z0, z1, every, sh, d, wd=None, minlen=2.5, thr=_zzD_T, first=None):
    z = z0 + (every if first is None else first)
    while z < z1 - 0.2:
        for a, b, L, t, n in _zzD_edges(ring, wd, thr, minlen):
            _zzD_slab(h, g, a, t, n, 0.0, L, 0.0, d, z - sh, z)
        z += every

def _zzD_ribbon(h, g, ring, z0, z1, fl, lo, hi, wd=None, minlen=3.0, thr=_zzD_T, d=0.06, m=0.5):
    for a, b, L, t, n in _zzD_edges(ring, wd, thr, minlen):
        P = lambda u, z: (a[0] + t[0] * u + n[0] * d, a[1] + t[1] * u + n[1] * d, z)
        z = z0
        while z + fl <= z1 + 0.01:
            _zzD_q(h, g, [P(m, z + lo), P(L - m, z + lo), P(L - m, z + hi), P(m, z + hi)], (n[0], n[1], 0)); z += fl

def _zzD_balc(h, ring, z0, z1, fl, wd, depth, slab_g, rail_g, bay, minlen=6.0, gap=0.6, every=1, skip=None, thr=_zzD_T, thick=0.28, rail=1.05):
    for a, b, L, t, n in _zzD_edges(ring, wd, thr, minlen):
        nb = max(1, int(round((L - 1.0) / bay))); bw = (L - 1.0) / nb
        z = z0 + fl; k = 0
        while z <= z1 - 0.4:
            for j in range(nb):
                if skip and skip(k, j): continue
                u0 = 0.5 + j * bw + gap / 2; u1 = 0.5 + (j + 1) * bw - gap / 2
                _zzD_slab(h, slab_g, a, t, n, u0, u1, 0.0, depth, z - thick, z)
                P = lambda u, zz: (a[0] + t[0] * u + n[0] * (depth - 0.05), a[1] + t[1] * u + n[1] * (depth - 0.05), zz)
                if rail_g: _zzD_q(h, rail_g, [P(u0, z), P(u1, z), P(u1, z + rail), P(u0, z + rail)], (n[0], n[1], 0))
            z += fl * every; k += 1

def _zzD_slant(h, g, ring, z0, zlo, zhi, dv, roof_g="roof"):
    ring = ccw(ring); pr = [p[0] * dv[0] + p[1] * dv[1] for p in ring]; lo, hi = min(pr), max(pr)
    zt = lambda p: zlo + (zhi - zlo) * ((p[0] * dv[0] + p[1] * dv[1]) - lo) / max(hi - lo, 1e-6)
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        h.poly(g, [(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], zt(b)), (a[0], a[1], zt(a))])
    for ia, ib, ic in earclip(ring):
        h.poly(roof_g, [(ring[k][0], ring[k][1], zt(ring[k])) for k in (ia, ib, ic)])

def _zzD_hero(name, lat, lon, hd, rings, keep=None, pad=1.0):
    allr = [ccw(r) for r in rings]
    xs = [p[0] for r in allr for p in r]; ys = [p[1] for r in allr for p in r]
    if keep: xs = [keep[0], keep[1]]; ys = [keep[2], keep[3]]
    cx, cy = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2
    r_ = math.radians(hd); mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(lat))
    ex = (math.sin(r_), math.cos(r_)); ey = (-math.cos(r_), math.sin(r_))
    h = Hero(name, lat + (cx * ex[1] + cy * ey[1]) / mlat, lon + (cx * ex[0] + cy * ey[0]) / mlon, hd, (max(xs) - min(xs)) / 2 + pad, (max(ys) - min(ys)) / 2 + pad)
    return h, (lambda r: [(p[0] - cx, p[1] - cy) for p in ccw(r)]), _zzD_dir(h)

def _zzD_pod(h, ring, H, wd, body, bay=5.0, lobby=5.5, fl=4.2, trim="stone", ribbon="darkglass"):
    """Base block: dark lobby storey between piers, body walls with ribbon windows, cornice."""
    h.prism(body, ring, SK, H, top_g="roof")
    _zzD_ribbon(h, "darkglass", ring, 0.2, lobby, lobby, 0.3, lobby - 0.5, wd, d=0.08, m=0.8)
    _zzD_fins(h, trim, ring, 0.0, lobby, bay, 0.7, 0.45, wd, minlen=5.0)
    _zzD_bands(h, trim, ring, 0.0, H, H, 0.9, 0.5, wd, first=lobby + 0.4 if False else lobby)    # belt over the lobby storey
    _zzD_ribbon(h, ribbon, ring, lobby + 0.6, H - 1.3, fl, 0.5, fl - 1.0, wd, minlen=5.0, d=0.07, m=0.9)
    _zzD_slab_ring(h, trim, ring, H - 1.1, H + 0.5, 0.6)

def _zzD_slab_ring(h, g, ring, z0, z1, d):
    h.prism(g, _zzD_off(ring, d), z0, z1, top_g="roof")

def _zzD_curtain(h, ring, z0, z1, wd, body, fl, bay, spg, fing, sh=1.0, sd=0.22, fw=0.28, fd=0.34):
    """Glass tower shaft: spandrel bands every floor + vertical mullion fins on the bay-facing walls."""
    h.prism(body, ring, z0, z1, top=False)
    _zzD_bands(h, spg, ring, z0, z1, fl, sh, sd, wd)
    _zzD_fins(h, fing, ring, z0, z1, bay, fw, fd, wd)

def _zzD_screen(h, ring, z0, z1, bay, g="metal", frame="steel"):
    """Open crown frame: roof slab + full-height fins on all sides (reads as a louvred crown)."""
    h.prism("roof", ring, z0, z0 + 0.3, top_g="roof")
    _zzD_fins(h, g, ring, z0 + 0.3, z1, bay, 0.3, 0.3, None, minlen=3.0)
    h.prism(frame, _zzD_off(ring, 0.15), z1 - 0.5, z1, top_g="roof")

def _zzD_plant(h, cx, cy, z, w=9.0, d=6.0, hgt=3.2, mast=0.0):
    h.obox("concrete", cx, cy, 0.0, w / 2, d / 2, z, z + hgt)
    h.obox("roof", cx, cy, 0.0, w / 2 + 0.2, d / 2 + 0.2, z + hgt, z + hgt + 0.25)
    if mast > 0: h.beam("metal", (cx + w * 0.3, cy, z + hgt), (cx + w * 0.3, cy, z + hgt + mast), 0.18)

# ======================= West (Broadway tower) =========================================================================================================================
# Real: 136 m slate-blue curtain-wall tower (31 x 69 m plan, long face to the bay) on a 30 m open parking podium; transfer floor, two glass runs split by a louvred plant band,
# stone cornice, setback glass crown with a louvre screen on top.
def _zzD_west():
    h = Hero("West (Broadway tower)", 32.716233, -117.165043, 90.0, 18.1, 36.9); wd = _zzD_dir(h)
    pod = ccw([(-25.6, -2.3), (-25.6, 12.3), (-27.1, 12.3), (-27.1, 45.4), (15.1, 45.9), (15.6, -34.4), (-31.1, -33.9), (-32.1, -2.3)])
    tw = [(x - 0.4, y) for x, y in chamfer(14.5, 33.7, 1.8)]
    h.prism("darkglass", pod, SK, 6.0, top=False)
    _zzD_fins(h, "stone", pod, 0.0, 6.0, 5.0, 0.6, 0.35, wd, minlen=5.0)
    z = 6.0
    h.prism("concrete", _zzD_off(pod, 0.3), 6.0, 6.8, top=False)
    h.prism("darkglass", pod, 6.8, 29.0, top=False)                                  # six open parking decks
    zz = 6.8
    while zz < 29.0:
        for a, b, L, t, n in _zzD_edges(pod, wd, -0.2, 4.0): _zzD_slab(h, "concrete", a, t, n, 0.0, L, 0.0, 0.3, zz + 2.7, zz + 3.9)
        zz += 3.9
    _zzD_fins(h, "concrete", pod, 6.8, 29.0, 7.8, 0.5, 0.35, wd, minlen=5.0)
    h.prism("concrete", _zzD_off(pod, 0.2), 29.0, 30.2, top_g="roof")
    for a, b, L, t, n in _zzD_edges(pod, wd, -0.2, 6.0):                              # perforated screen panels on two decks of the west face
        for k in range(int(L // 7.8)):
            _zzD_slab(h, "metal", a, t, n, 0.6 + k * 7.8, 7.4 + k * 7.8, 0.0, 0.18, 18.5, 22.4)
    z0 = 30.2
    h.prism("darkglass", tw, z0, 35.0, top=False); _zzD_fins(h, "steel", tw, z0, 35.0, 5.2, 0.5, 0.35, wd)
    h.prism("stone", _zzD_off(tw, 0.45), 35.0, 35.9, top=False)
    for za, zb in ((35.9, 78.0), (82.0, 122.0)):
        _zzD_curtain(h, tw, za, zb, wd, "glass", 4.0, 3.9, "steel", "steel", sh=1.1, sd=0.4, fw=0.25, fd=0.3)
    h.prism("steel", tw, 78.0, 82.0, top=False)                                       # louvred plant floors
    for a, b, L, t, n in _zzD_edges(tw, wd, -0.2, 4.0):
        for k in range(int(L // 1.2)): _zzD_slab(h, "metal", a, t, n, 0.5 + k * 1.2, 0.95 + k * 1.2, 0.0, 0.2, 78.3, 81.7)
    h.prism("stone", _zzD_off(tw, 0.5), 122.0, 123.2, top_g="roof")
    cr = _zzD_off(tw, -2.4)
    _zzD_curtain(h, cr, 123.2, 132.0, wd, "glass", 4.3, 4.0, "steel", "steel", sh=0.9, sd=0.2, fw=0.25, fd=0.25)
    h.prism("stone", _zzD_off(cr, 0.35), 131.4, 132.0, top_g="roof")
    _zzD_screen(h, _zzD_off(tw, -6.5), 132.0, 136.0, 2.4)
    _zzD_plant(h, 2.0, 0.0, 132.0, 8.0, 6.0, 1.8)
_zzD_west()

# ======================= Tower 180 =====================================================================================================================================
# Real: 33-storey tan precast condo tower, a balcony on every floor (glass rails, dark recess), 7 m base, glass lantern crown + mast.
def _zzD_t180():
    enu = [(14.9, -19.4), (-14.2, -19.9), (-14.7, 16.7), (-16.7, 17.2), (-16.7, 19.2), (14.4, 19.7)]
    hd = 179.0; r = math.radians(hd); s, c = math.sin(r), math.cos(r)
    loc = [(e * s + n * c, -e * c + n * s) for e, n in enu]
    xs = [p[0] for p in loc]; ys = [p[1] for p in loc]; cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(32.716062))
    h = Hero("Tower 180", 32.716062 + (cx * c + cy * s) / mlat, -117.163185 + (cx * s - cy * c) / mlon, hd, (max(xs) - min(xs)) / 2 + 1.5, (max(ys) - min(ys)) / 2 + 1.5)
    ring = ccw([(x - cx, y - cy) for x, y in loc]); wd = _zzD_dir(h)
    H = 107.0; pod = 7.0; fl = 3.05
    h.prism("darkglass", ring, SK, 5.0, top=False); _zzD_fins(h, "stone", ring, 0.0, 5.0, 4.6, 0.6, 0.4, wd, minlen=4.0)
    h.prism("stone", _zzD_off(ring, 0.4), 5.0, pod, top=False)                       # podium band
    hs = H - 11.0
    h.prism("precast", ring, pod, hs, top=False)
    _zzD_ribbon(h, "darkglass", ring, pod, hs, fl, 0.1, 2.5, wd, minlen=4.0, d=0.1, m=0.6)
    _zzD_balc(h, ring, pod, hs, fl, wd, 1.6, "paint", "glass", 4.6, minlen=5.0, gap=0.5)
    _zzD_fins(h, "stone", ring, pod, hs, 4.6, 0.4, 0.45, wd, minlen=5.0)
    h.prism("stone", _zzD_off(ring, 0.5), hs, hs + 1.0, top_g="roof")
    cr = _zzD_off(ring, -2.0)
    h.prism("glass", cr, hs + 1.0, H - 0.8, top=False)                               # glass lantern
    _zzD_fins(h, "metal", cr, hs + 1.0, H - 0.8, 3.8, 0.3, 0.3, None, minlen=3.0)
    h.prism("stone", _zzD_off(cr, 0.35), H - 0.8, H, top_g="roof")
    h.obox("concrete", 0.0, 0.0, 0.0, 5.0, 4.0, H, H + 3.2)
    h.beam("metal", (0, 0, H + 3.2), (0, 0, H + 7.0), 0.22)
_zzD_t180()

# ======================= Wells Fargo Plaza =============================================================================================================================
# Real: bronze-grey reflective glass office slab, 101 m with an angled (sloped) rooftop, joined to a lower 88 m wing; low stone plaza block at the foot.
def _zzD_wells():
    T = [(19.8, -17.6), (-19.5, -12.1), (-37.6, 12.0), (-30.3, 17.3), (10.5, 9.8), (19.6, 16.9), (35.7, -6.1)]
    Wg = [(19.6, 16.9), (39.8, -11.8), (2.3, -39.6), (-13.8, -19.1), (-13.2, -13.1), (-19.5, -12.1), (-37.6, 12.0), (-22.6, 22.9)]
    low = [(11.0, -64.3), (-3.2, -44.8), (45.7, -8.7), (60.2, -27.9)]
    h, mv, wd = _zzD_hero("Wells Fargo Plaza", 32.717384, -117.160646, 126.0, [T, Wg])
    tw = _zzD_off(mv(T), -1.0); wing = _zzD_off(mv(Wg), -1.6)
    lowr = mv(low)
    h.prism("stone", lowr, SK, 11.0, top_g="roof"); _zzD_ribbon(h, "darkglass", lowr, 0.5, 10.0, 5.0, 0.6, 3.8, wd, minlen=5.0, d=0.07)
    h.prism("stone", _zzD_off(lowr, 0.4), 10.0, 11.0, top_g="roof")
    z0 = 6.0
    h.prism("darkglass", tw, z0, 11.0, top=False); _zzD_fins(h, "stone", tw, z0, 11.0, 6.0, 0.7, 0.4, wd)
    h.prism("stone", _zzD_off(tw, 0.4), 11.0, 12.0, top=False)
    _zzD_curtain(h, tw, 12.0, 94.0, wd, "darkglass", 4.0, 3.0, "metal", "metal", sh=1.3, sd=0.25, fw=0.22, fd=0.3)
    _zzD_slant(h, "darkglass", tw, 94.0, 98.0, 108.0, (-wd[0], -wd[1]))                # angled top, rising away from the bay
    h.prism("glass", wing, 6.0, 87.0, top=False)
    _zzD_fins(h, "stone", wing, 6.0, 87.0, 6.0, 0.5, 0.35, wd)
    _zzD_bands(h, "stone", wing, 6.0, 87.0, 4.0, 1.1, 0.25, wd)
    h.prism("precast", _zzD_off(wing, 0.4), 86.0, 88.0, top_g="roof")
    _zzD_plant(h, 5.0, -18.0, 88.0, 10.0, 7.0, 3.0, 6.0)
_zzD_wells()

# ======================= Imperial Bank Tower ===========================================================================================================================
# Real (401 B St area): dark bronze glass office tower, dark-banded, with an angled-cut roof; sits on a 26 m stone-faced base block with ribbon windows.
def _zzD_imperial():
    T = [(10.4, -29.9), (-23.3, -29.9), (-23.8, 27.9), (-22.3, 28.9), (8.4, 28.9), (9.9, 28.4), (10.4, 24.3), (20.9, 23.8), (21.4, 8.3), (27.9, 2.8), (36.0, -1.8), (36.0, -13.3), (10.4, -13.8)]
    F1 = [(67.0, -29.9), (36.4, -29.9), (36.0, -1.8), (27.9, 2.8), (21.4, 8.3), (20.9, 27.9), (66.6, 28.9)]
    F2 = [(67.1, -33.4), (36.5, -33.4), (36.4, -29.9), (67.0, -29.9)]
    F3 = [(10.4, -29.9), (-23.3, -29.9), (-23.3, -30.9), (-22.3, -31.4), (10.4, -30.9)]
    h, mv, wd = _zzD_hero("Imperial Bank Tower", 32.717479, -117.157884, 180.0, [T, F1, F2, F3])
    tw = _zzD_off(mv(T), -1.0)
    for f in (F1, F2, F3): h.prism("stone", mv(f), SK, 26.0, top_g="roof")
    for f in (F1, F2): _zzD_ribbon(h, "darkglass", mv(f), 0.5, 25.0, 4.0, 0.5, 3.0, wd, minlen=5.0, d=0.07)
    _zzD_fins(h, "concrete", mv(F1), 0.0, 25.0, 5.5, 0.6, 0.4, wd, minlen=5.0)
    h.prism("concrete", _zzD_off(mv(F1), 0.35), 25.0, 26.0, top_g="roof")
    z0 = 26.0
    _zzD_curtain(h, tw, z0, 104.0, wd, "darkglass", 4.1, 2.8, "stone", "metal", sh=1.5, sd=0.25, fw=0.22, fd=0.3)
    h.prism("stone", _zzD_off(tw, 0.3), 100.0, 101.0, top=False)
    _zzD_slant(h, "darkglass", tw, 104.0, 108.0, 116.0, (-wd[0], -wd[1]))             # the notable angled top
    _zzD_plant(h, -6.0, 0.0, 108.0, 9.0, 6.0, 2.0)
_zzD_imperial()

# ======================= The Torrey ====================================================================================================================================
# Real: blue-glass residential tower on a 38 m L-shaped precast base; spandrel-banded curtain wall, stepped crown with an open frame on top.
def _zzD_torrey():
    T = [(-31.6, -12.0), (-31.7, 14.1), (29.1, 14.1), (29.5, -16.5), (2.9, -16.6), (3.0, -12.1)]
    B = [(-62.3, -45.6), (-62.3, 14.2), (29.6, 13.6), (29.5, -16.0), (2.9, -16.6), (2.7, -31.6), (-24.2, -45.7)]
    h, mv, wd = _zzD_hero("The Torrey", 32.718155, -117.165011, 179.0, [T, B], keep=(-63.3, 30.6, -27.0, 15.2))
    tw = _zzD_off(mv(T), -1.0); base = mv(B)
    _zzD_pod(h, base, 37.8, wd, "precast", bay=6.0, lobby=6.0, fl=3.8, trim="concrete")
    _zzD_fins(h, "concrete", base, 6.0, 37.0, 6.0, 0.7, 0.4, wd, minlen=6.0)
    hs = 122.0
    _zzD_curtain(h, tw, 37.8, hs, wd, "glass", 3.4, 5.0, "concrete", "metal", sh=1.0, sd=0.22, fw=0.26, fd=0.3)
    _zzD_balc(h, tw, 37.8, hs - 6.0, 3.4, wd, 1.2, "concrete", "glass", 5.0, minlen=8.0, gap=0.7, every=2, skip=lambda k, j: (k + j) % 3 != 0, thick=0.25)
    h.prism("precast", _zzD_off(tw, 0.4), hs, hs + 1.2, top_g="roof")
    c = centroid(tw); s1 = scale(tw, 0.84, c)
    _zzD_curtain(h, s1, hs + 1.2, 132.0, wd, "glass", 3.4, 5.0, "concrete", "metal", sh=0.9, sd=0.2, fw=0.22, fd=0.25)
    h.prism("precast", _zzD_off(s1, 0.35), 132.0, 133.0, top_g="roof")
    s2 = scale(tw, 0.56, c); _zzD_screen(h, s2, 133.0, 143.0, 3.2)                   # open frame crown
    _zzD_plant(h, c[0], c[1], 133.0, 7.0, 5.0, 3.0)
_zzD_torrey()

# ======================= Simone ========================================================================================================================================
# Real: 2020s grey concrete condo tower on a 12 m podium: continuous balcony slab on every floor, dark glazing, rooftop screen and pergola crown.
def _zzD_simone():
    T = [(-23.8, -15.5), (23.4, -15.5), (23.9, 15.7), (-23.3, 15.7)]
    h, mv, wd = _zzD_hero("Simone", 32.72012, -117.165255, 90.0, [T])
    ring = mv(T); tr = _zzD_off(ring, -1.0)
    _zzD_pod(h, tr, 12.0, wd, "concrete", bay=5.5, lobby=5.0, fl=3.5, trim="concrete")
    z0 = 12.0; hs = 122.0; fl = 3.1
    h.prism("concrete", tr, z0, hs, top=False)
    _zzD_ribbon(h, "darkglass", tr, z0, hs, fl, 0.1, 2.6, wd, minlen=5.0, d=0.1, m=0.5)
    _zzD_balc(h, tr, z0, hs, fl, wd, 1.7, "concrete", "glass", 5.5, minlen=5.0, gap=0.35)
    _zzD_fins(h, "concrete", tr, z0, hs, 5.5, 0.45, 0.5, wd, minlen=5.0)
    h.prism("concrete", _zzD_off(tr, 0.6), hs, hs + 1.2, top_g="roof")
    c = centroid(tr); cr = scale(tr, 0.8, c)
    h.prism("darkglass", cr, hs + 1.2, hs + 6.0, top=False)
    _zzD_fins(h, "concrete", cr, hs + 1.2, hs + 6.0, 4.0, 0.4, 0.3, None, minlen=3.0)
    h.prism("concrete", _zzD_off(cr, 0.5), hs + 6.0, hs + 7.0, top_g="roof")
    _zzD_screen(h, scale(tr, 0.5, c), hs + 7.0, hs + 10.0, 2.6, g="concrete", frame="concrete")
    _zzD_plant(h, c[0] - 4.0, c[1], hs + 7.0, 6.0, 5.0, 2.4, 5.0)
_zzD_simone()

# ======================= Andia =========================================================================================================================================
# Real: cream/light stucco condo tower on a 15 m podium, balconies with glass rails on every floor, two setback tiers and a tall spire-topped lantern crown.
def _zzD_andia():
    T = [(-28.7, -26.8), (-28.7, 27.4), (26.0, 27.4), (26.0, 18.9), (29.0, 18.9), (29.0, -27.3)]
    h, mv, wd = _zzD_hero("Andia", 32.717473, -117.156952, 90.0, [T])
    tr = _zzD_off(mv(T), -1.0)
    _zzD_pod(h, tr, 15.0, wd, "stucco", bay=5.0, lobby=5.5, fl=4.0, trim="paint")
    z0 = 15.0; hs = 115.0; fl = 3.1
    h.prism("stucco", tr, z0, hs, top=False)
    _zzD_ribbon(h, "window", tr, z0, hs, fl, 0.1, 2.5, wd, minlen=5.0, d=0.1, m=0.5)
    _zzD_balc(h, tr, z0, hs, fl, wd, 1.6, "paint", "glass", 5.0, minlen=5.0, gap=0.4)
    _zzD_fins(h, "paint", tr, z0, hs, 5.0, 0.4, 0.5, wd, minlen=5.0)
    h.prism("paint", _zzD_off(tr, 0.5), hs, hs + 1.0, top_g="roof")
    c = centroid(tr); t1 = scale(tr, 0.86, c)
    h.prism("stucco", t1, hs + 1.0, hs + 7.0, top=False); _zzD_fins(h, "paint", t1, hs + 1.0, hs + 7.0, 4.0, 0.4, 0.4, wd, minlen=4.0)
    h.prism("paint", _zzD_off(t1, 0.4), hs + 7.0, hs + 8.0, top_g="roof")
    t2 = scale(tr, 0.52, c)
    h.prism("glass", t2, hs + 8.0, hs + 17.0, top=False); _zzD_fins(h, "paint", t2, hs + 8.0, hs + 17.0, 4.0, 0.3, 0.3, None, minlen=3.0)
    h.prism("paint", _zzD_off(t2, 0.4), hs + 17.0, hs + 17.8, top_g="roof")
    h.pyramid("metal", scale(t2, 0.35, c), hs + 17.8, hs + 18.4 + 3.0, c)
    h.beam("metal", (c[0], c[1], hs + 18.0), (c[0], c[1], hs + 21.5), 0.2)
_zzD_andia()

# ======================= San Diego Central Courthouse (2017) ===========================================================================================================
# Real: 22-storey, ~119 m tan precast tower (68 x 32) with deep piers and slit glazing over a 4-storey limestone base, a 14 x 47 limestone slab on the east end, and a big flat
# overhanging canopy roof (steel-framed) over the tower top.
def _zzD_court():
    dx, dy = 4.55, -1.2; mlat = 111194.9; la0 = 32.717214
    h = Hero("San Diego Central Courthouse", la0 + dx / mlat, -117.166059 + (-dy) / (mlat * math.cos(math.radians(la0))), 0.0, 45.7, 30.1)   # heading 0: x north, y west
    wd = _zzD_dir(h)
    R = lambda pts: ccw([(x - dx, y - dy) for x, y in pts])
    base = R([(49.2, 27.9), (49.2, -29.3), (-24.1, -30.3), (-24.1, -16.3), (-40.1, -16.3), (-40.1, 26.9)])
    tw = _zzD_off(R([(-38.1, 20.4), (29.6, 21.4), (29.1, -10.3), (-38.1, -9.8)]), -0.6)
    sl = _zzD_off(R([(29.6, 21.4), (29.6, 23.4), (40.2, 23.4), (40.2, -23.3), (27.1, -23.3), (26.6, -10.3), (29.1, -10.3)]), -0.5)
    annex = R([(-24.1, -30.3), (-40.1, -30.3), (-40.1, -16.3), (-24.1, -16.3)])
    H = 119.0; fl = 4.0; bh = 19.0; hs = H - 10.0
    h.prism("stone", base, SK, bh, top_g="roof")                                      # limestone base
    h.prism("stone", annex, SK, bh, top_g="roof")
    _zzD_ribbon(h, "darkglass", base, 0.3, 8.0, 8.0, 0.4, 7.4, wd, minlen=5.0, d=0.1, m=1.0)  # glazed arcade between piers
    _zzD_fins(h, "precast", base, 0.0, bh, 5.0, 0.8, 0.55, wd, minlen=6.0)
    _zzD_ribbon(h, "darkglass", base, 8.0, bh - 1.5, 5.0, 0.6, 4.0, wd, minlen=5.0, d=0.08, m=0.9)
    h.prism("stone", _zzD_off(base, 0.5), bh - 1.2, bh, top_g="roof")
    h.prism("precast", tw, bh, hs, top=False)                                         # tower: precast, deep piers, slit glazing, stone slab lines
    _zzD_bands(h, "stone", tw, bh, hs, fl, 0.6, 0.45, wd, minlen=6.0)
    _zzD_fins(h, "stone", tw, bh, hs, 4.0, 0.8, 0.65, wd, minlen=6.0)
    _zzD_ribbon(h, "darkglass", tw, bh + 0.8, hs, fl, 0.5, fl - 1.1, wd, minlen=6.0, d=0.1, m=0.8)
    h.prism("stone", sl, bh, H - 4.0, top=False)                                      # east limestone slab
    _zzD_bands(h, "precast", sl, bh, H - 4.0, fl, 0.5, 0.35, wd, minlen=4.0)
    _zzD_fins(h, "precast", sl, bh, H - 4.0, 3.6, 0.7, 0.55, wd, minlen=4.0)
    h.prism("stone", _zzD_off(sl, 0.4), H - 4.0, H - 3.0, top_g="roof")
    # canopy: big flat roof slab overhanging the tower on steel posts, over a recessed glass top floor
    h.prism("glass", _zzD_off(tw, -1.8), hs, hs + 5.0, top=False)
    _zzD_fins(h, "steel", _zzD_off(tw, -1.8), hs, hs + 5.0, 4.0, 0.3, 0.3, wd, minlen=4.0)
    cy = _zzD_off(tw, 3.5)
    h.prism("stone", cy, hs + 5.0, hs + 6.4, top=False)
    h.prism("roof", cy, hs + 6.4, hs + 6.5, top_g="roof")
    h.prism("steel", _zzD_off(cy, 0.1), hs + 6.4, hs + 7.0, top_g="roof")
    c = centroid(tw)
    _zzD_plant(h, c[0] - 8.0, c[1], hs + 7.0, 14.0, 8.0, 3.0); h.beam("metal", (c[0] + 6.0, c[1], hs + 7.0), (c[0] + 6.0, c[1], hs + 14.0), 0.2)
_zzD_court()

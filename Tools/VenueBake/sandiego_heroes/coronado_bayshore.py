# coronado_bayshore.py: Coronado's bay-facing shore as seen from the San Diego waterfront (downtown is north / north-north-east of it; the water is on the
# north and east side of these blocks):
# the Coronado Island Marriott Resort & Spa (OSM relation 6410602, 76-vertex zig-zag of 4-storey cream-stucco wings with terracotta roofs and arcades),
# the Coronado Ferry Landing shopping village just north-west of it (four OSM footprints, low cream stucco with terracotta roofs), and the Ferry Landing
# T-pier (its own water hero) with a seawall / beach lip and palm trunks in front of the hotel.
# exec'd into blender_sandiego_heroes.py; defines and calls coronado_bayshore(). Local frame heading 90 (x east, y north), origin = each cluster's
# footprint bbox centre; the keep-out box is that bbox + 3 m, which clears the flat OSM extrusions (centroid test) so the blocks do not double up.
# Only the water-facing edges (outward normal within ~95 deg of _SEA) get the full facade: loggia + colonnade on the ground storey, pilasters, balcony
# ledges and rails, window bays, string course, eaved terracotta hip roof with fascia and gabled dormers, corner pavilions. Landward edges are plain walls.
# The OSM tags say 12 m for the Marriott; it is a 4-storey resort and reads ~15 m + roof in the reference aerial, so it is built at 14 m walls + 3 m roof.
import random as _rnd
_SEA = (0.55, 0.83)   # unit-ish vector from the hotel / village toward the bay water and downtown
MARRIOTT_RING = [(-69.3, -10.5), (-43.0, -21.9), (-46.9, -30.2), (-42.1, -41.8), (-33.4, -62.3), (-29.4, -71.9), (-29.6, -73.1), (-16.0, -79.7), (-18.6, -85.6),
                 (23.3, -104.2), (26.0, -98.2), (35.4, -102.4), (30.0, -114.6), (36.6, -117.5), (84.3, -138.6), (85.8, -135.1), (92.4, -138.0), (97.8, -125.7),
                 (89.8, -122.1), (94.6, -111.2), (79.2, -104.5), (86.5, -87.8), (63.6, -76.9), (60.2, -84.3), (58.9, -83.8), (57.5, -83.2), (59.6, -78.1),
                 (55.8, -76.7), (58.8, -68.0), (11.0, -46.4), (1.8, -21.4), (3.9, -15.9), (-4.5, -12.3), (-3.6, -10.4), (-2.7, -8.5), (3.8, -11.5), (30.0, 47.3),
                 (23.5, 50.0), (28.9, 63.1), (23.1, 65.5), (21.2, 60.6), (15.7, 62.8), (14.3, 59.1), (6.5, 62.1), (10.1, 70.8), (-23.3, 84.6), (-27.3, 74.7),
                 (-32.9, 77.0), (-27.1, 91.0), (-20.5, 88.3), (-4.3, 127.4), (-7.6, 128.8), (-5.5, 133.0), (-9.5, 134.8), (-7.0, 141.0), (-17.8, 145.2),
                 (-21.6, 135.1), (-23.3, 135.8), (-40.4, 96.4), (-31.2, 91.6), (-35.5, 82.0), (-41.7, 67.1), (-47.0, 69.3), (-52.9, 55.4), (-49.4, 54.0),
                 (-50.2, 52.0), (-46.7, 50.5), (-47.6, 48.3), (-16.8, 35.3), (-20.6, 26.4), (-25.4, 28.4), (-36.7, 1.5), (-30.5, -1.6), (-31.8, -4.3), (-61.8, 8.2)]
# Ferry Landing village footprints (east/north metres about 32.6985, -117.1714), from the cached OSM tile
FERRY_RINGS = [
    [(17, -6), (2, 3), (1, 5), (-3, 5), (-4, 2), (-12, 6), (-11, 9), (-14, 13), (-16, 13), (-39, 24), (-40, 21), (-53, 28), (-55, 36), (-36, 55), (-32, 53), (-28, 42),
     (-22, 44), (-21, 41), (-18, 42), (-17, 39), (-13, 40), (-12, 37), (-5, 39), (0, 26), (-3, 25), (-4, 20), (2, 17), (7, 22), (21, 61), (19, 65), (17, 63), (9, 56),
     (4, 47), (-9, 47), (-9, 49), (-15, 50), (-15, 52), (-17, 52), (-16, 72), (-8, 79), (-3, 79), (-3, 84), (3, 90), (8, 89), (9, 95), (13, 100), (19, 100), (19, 106),
     (24, 110), (30, 110), (33, 100), (31, 100), (37, 81), (40, 82), (48, 58), (47, 55), (48, 51), (45, 44), (46, 41), (42, 33), (39, 32), (40, 28), (36, 21),
     (34, 20), (35, 18), (30, 8), (24, 6), (26, 0), (24, -4)],
    [(-98, -51), (-97, -51), (-95, -48), (-97, -47), (-95, -43), (-92, -45), (-91, -44), (-81, -49), (-81, -48), (-96, -40), (-74, 6), (-63, 1), (-61, 3), (-41, -8),
     (-45, -18), (-48, -22), (-42, -24), (-52, -45), (-69, -37), (-61, -22), (-76, -15), (-77, -17), (-73, -19), (-82, -38), (-56, -51), (-60, -58), (-67, -55),
     (-70, -61), (-79, -56), (-80, -57), (-73, -61), (-75, -65), (-74, -65), (-75, -69), (-92, -61), (-93, -62), (-95, -61), (-95, -59), (-101, -56)],
    [(-69, -95), (-58, -72), (-55, -73), (-53, -71), (-52, -67), (-55, -66), (-43, -43), (-22, -53), (-22, -54), (-6, -61), (-12, -72), (-13, -72), (-17, -82),
     (-18, -82), (-20, -85), (-33, -78), (-35, -81), (-37, -80), (-37, -81), (-26, -86), (-25, -89), (-22, -91), (-25, -96), (-26, -96), (-27, -99), (-28, -99),
     (-29, -101), (-27, -102), (-32, -113)],
    [(-30, -14), (-26, -16), (-25, -17), (-12, -23), (-13, -25), (-7, -28), (-6, -26), (5, -31), (9, -32), (5, -40), (3, -39), (1, -43), (3, -44), (-4, -59),
     (-10, -56), (-11, -57), (-43, -41)],
]

def _simp(ring, mn):
    """Drop vertices whose shorter adjacent edge is under mn metres (OSM jogs), keeping at least 3."""
    r = list(ring)
    ch = True
    while ch and len(r) > 4:
        ch = False
        for i in range(len(r)):
            a, b = r[i], r[(i + 1) % len(r)]
            if math.hypot(b[0] - a[0], b[1] - a[1]) < mn: del r[(i + 1) % len(r)]; ch = True; break
    return r

def _inset(ring, d):
    """Mitre-offset a CCW ring inward by d (clamped at sharp corners)."""
    n = len(ring); out = []
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nrm(a, b):
            L = math.hypot(b[0] - a[0], b[1] - a[1]) or 1.0; return (-(b[1] - a[1]) / L, (b[0] - a[0]) / L)   # inward for CCW
        n1, n2 = nrm(p0, p1), nrm(p1, p2)
        k = d / max(1.0 + n1[0] * n2[0] + n1[1] * n2[1], 0.35)
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

# ---- facade kit ---------------------------------------------------------------------------------------------------------------------------
def _cb_p(a, t, n, s, d, z): return (a[0] + t[0] * s + n[0] * d, a[1] + t[1] * s + n[1] * d, z)

def _cb_poly(h, g, pts, hint):
    """h.poly, flipping the winding if its normal points against `hint` (so hand-built faces never come out inside-out)."""
    nx = ny = nz = 0.0
    for i in range(len(pts)):
        p, q = pts[i], pts[(i + 1) % len(pts)]
        nx += (p[1] - q[1]) * (p[2] + q[2]); ny += (p[2] - q[2]) * (p[0] + q[0]); nz += (p[0] - q[0]) * (p[1] + q[1])
    h.poly(g, pts if nx * hint[0] + ny * hint[1] + nz * hint[2] >= 0 else pts[::-1])

def _cb_slab(h, g, a, t, n, s0, s1, d0, d1, z0, z1, bottom=True, top=False):
    """Ledge / string course along an edge: front, top and (optionally) underside faces. d0 inner, d1 outer offset along the outward normal."""
    p = lambda s, d, z: _cb_p(a, t, n, s, d, z)
    h.quad(g, p(s0, d1, z0), p(s1, d1, z0), p(s1, d1, z1), p(s0, d1, z1))
    if top: h.quad(g, p(s0, d1, z1), p(s1, d1, z1), p(s1, d0, z1), p(s0, d0, z1))
    if bottom: h.quad(g, p(s0, d0, z0), p(s1, d0, z0), p(s1, d1, z0), p(s0, d1, z0))

def _cb_post(h, g, a, t, n, s, w, d0, d1, z0, z1):
    """Pilaster / column: the three faces a sailor can see."""
    p = lambda ss, d, z: _cb_p(a, t, n, ss, d, z)
    s0, s1 = s - w / 2, s + w / 2
    h.quad(g, p(s0, d1, z0), p(s1, d1, z0), p(s1, d1, z1), p(s0, d1, z1))
    h.quad(g, p(s0, d0, z0), p(s0, d1, z0), p(s0, d1, z1), p(s0, d0, z1))
    h.quad(g, p(s1, d1, z0), p(s1, d0, z0), p(s1, d0, z1), p(s1, d1, z1))

def _cb_vis(n, thr=-0.1): return n[0] * _SEA[0] + n[1] * _SEA[1] > thr

def _cb_dormer(h, wallg, a, t, n, sc, P, zsl, g):
    """Gabled dormer on the hip-roof slope at edge-parameter sc (slope height zsl(u) at inward distance u)."""
    u0, hw, dh, ap = P["dorm_u"], P["dorm_w"] / 2, P["dorm_h"], P["dorm_ap"]
    zf = zsl(u0); uc = u0 + dh / g; u1 = u0 + ap / g
    if u1 > P["inset"] - 0.15: return
    p = lambda s, u, z: _cb_p(a, t, n, s, -u, z)
    h.quad(wallg, p(sc - hw, u0, zf - 0.15), p(sc + hw, u0, zf - 0.15), p(sc + hw, u0, zf + dh), p(sc - hw, u0, zf + dh))
    h.poly(wallg, [p(sc - hw, u0, zf + dh), p(sc + hw, u0, zf + dh), p(sc, u0, zf + ap)])
    ww = hw * 0.62
    h.quad("window", p(sc - ww, u0 - 0.04, zf + 0.12), p(sc + ww, u0 - 0.04, zf + 0.12), p(sc + ww, u0 - 0.04, zf + dh - 0.12), p(sc - ww, u0 - 0.04, zf + dh - 0.12))
    for sd in (-1, 1):
        sx = sc + sd * hw
        _cb_poly(h, wallg, [p(sx, u0, zf), p(sx, u0, zf + dh), p(sx, uc, zf + dh)], (sd * t[0], sd * t[1], 0))
        hint = (sd * t[0] * 0.6 + n[0] * 0.4, sd * t[1] * 0.6 + n[1] * 0.4, 0.7)
        _cb_poly(h, "terracotta", [p(sx - sd * 0.0, u0 - 0.35, zf + dh - 0.1), p(sx, uc, zf + dh), p(sc, u1, zf + ap), p(sc, u0 - 0.35, zf + ap - 0.12)], hint)

def _cb_tower(h, ring, i, P, wallg):
    """Square corner pavilion at convex vertex i: stucco shaft, two window storeys on the sea faces, overhanging pyramid roof and a finial."""
    n_ = len(ring); v = ring[i]; p0, p2 = ring[i - 1], ring[(i + 1) % n_]
    L1, t1, n1 = _cb_edge_frame(p0, v); L2, t2, n2 = _cb_edge_frame(v, p2)
    w = (n1[0] + n2[0], n1[1] + n2[1]); wl = math.hypot(*w) or 1.0; w = (w[0] / wl, w[1] / wl)
    hs = P["tower_hs"]; c = (v[0] - w[0] * (hs - 1.0), v[1] - w[1] * (hs - 1.0))
    ex, ey = t1, n1
    pts = [(c[0] + ex[0] * sx + ey[0] * sy, c[1] + ex[1] * sx + ey[1] * sy) for sx, sy in ((-hs, -hs), (hs, -hs), (hs, hs), (-hs, hs))]
    # the tower's t1 / n1 frame is right-handed-clockwise; ccw() fixes the ring order for the prism
    top = P["wall_h"] + P["tower_up"]
    h.prism(wallg, pts, SK, top, top=False)
    pts = ccw(pts); cc = centroid(pts)
    ro = scale(pts, 1.0 + 0.75 / hs, cc)
    h.pyramid("terracotta", ro, top - 0.15, top + P["tower_roof"], cc)
    h.pyramid("metal", rect(0.09, 0.09, cc[0], cc[1]), top + P["tower_roof"] - 0.2, top + P["tower_roof"] + 1.7, cc)
    for k in range(4):   # windows on the faces that look seaward
        a, b = pts[k], pts[(k + 1) % 4]; L, t, n = _cb_edge_frame(a, b)
        if not _cb_vis(n, 0.15): continue
        for z0 in P["tower_win"]:
            for s in (L * 0.3, L * 0.7):
                h.quad("window", _cb_p(a, t, n, s - 0.45, 0.05, z0), _cb_p(a, t, n, s + 0.45, 0.05, z0), _cb_p(a, t, n, s + 0.45, 0.05, z0 + 1.7), _cb_p(a, t, n, s - 0.45, 0.05, z0 + 1.7))
        _cb_slab(h, "paint", a, t, n, 0.0, L, 0.0, 0.3, top - 0.6, top - 0.1)

def _cb_edge_frame(a, b):
    L = math.hypot(b[0] - a[0], b[1] - a[1]) or 1e-6
    t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L)
    return L, t, (t[1], -t[0])

def _cb_facade(h, a, t, n, L, wg, P, rng):
    gz, wh, nf = P["ground"], P["wall_h"], P["floors"]
    fh = (wh - gz) / nf
    p = lambda s, d, z: _cb_p(a, t, n, s, d, z)
    # --- upper storeys: flat wall with pilasters, balcony ledges, glazed rails and window bays
    h.quad(wg, p(0, 0, gz), p(L, 0, gz), p(L, 0, wh), p(0, 0, wh))
    nb = max(2, int(round(L / P["bay"]))); bw = L / nb
    for i in (range(0, nb + 1, P["pil"]) if P["pil"] else ()):
        _cb_post(h, "paint" if wg != "paint" else "stucco", a, t, n, min(max(bw * i, 0.35), L - 0.35), 0.6, 0.0, 0.5, gz, wh - 0.5)
    for k in range(nf):
        z0 = gz + fh * k
        _cb_slab(h, "paint", a, t, n, 0.0, L, 0.0, P["ledge"], z0 - 0.3, z0, bottom=(k == 0))
        if P["rail"]:
            h.quad("glass", p(0.3, P["ledge"] - 0.06, z0 + 0.05), p(L - 0.3, P["ledge"] - 0.06, z0 + 0.05), p(L - 0.3, P["ledge"] - 0.06, z0 + 1.0), p(0.3, P["ledge"] - 0.06, z0 + 1.0))
        for i in range(nb):
            sc = bw * (i + 0.5); ww = bw * 0.30
            g = "darkglass" if rng.random() < 0.22 else "window"
            zt = z0 + min(fh - 0.55, 2.55)
            h.quad(g, p(sc - ww, 0.03, z0 + 0.3), p(sc + ww, 0.03, z0 + 0.3), p(sc + ww, 0.03, zt), p(sc - ww, 0.03, zt))
    _cb_slab(h, "paint", a, t, n, 0.0, L, 0.0, 0.55, wh - 0.55, wh, bottom=False)   # cornice under the eave
    # --- ground storey
    if P["loggia"] and L >= 14.0:
        dep = P["loggia_d"]
        h.quad("stucco", p(0, -dep, SK), p(L, -dep, SK), p(L, -dep, 0.9), p(0, -dep, 0.9))
        h.quad("darkglass", p(0, -dep, 0.9), p(L, -dep, 0.9), p(L, -dep, gz - 0.9), p(0, -dep, gz - 0.9))
        h.quad("stucco", p(0, -dep, gz - 0.9), p(L, -dep, gz - 0.9), p(L, -dep, gz), p(0, -dep, gz))
        h.quad("concrete", p(0, -dep, gz), p(L, -dep, gz), p(L, 0, gz), p(0, 0, gz))   # soffit
        h.quad("stucco", p(0, 0, SK), p(0, -dep, SK), p(0, -dep, gz), p(0, 0, gz))
        h.quad("stucco", p(L, -dep, SK), p(L, 0, SK), p(L, 0, gz), p(L, -dep, gz))
        nc = max(2, int(round(L / P["col"])))
        for i in range(nc + 1):
            _cb_post(h, "paint", a, t, n, min(max(L * i / nc, 0.4), L - 0.4), 0.62, -0.6, 0.0, SK, gz)
            if i < nc:   # arch spandrels in the two top corners of the bay
                sm, sp = L * i / nc + 0.31, L * (i + 1) / nc - 0.31
                if P["spandrel"] and sp - sm > 1.8:
                    h.poly("stucco", [p(sm, -0.02, gz - 1.5), p(sm, -0.02, gz), p(sm + 0.9, -0.02, gz)]); h.poly("stucco", [p(sp, -0.02, gz - 1.5), p(sp - 0.9, -0.02, gz), p(sp, -0.02, gz)])
    else:
        h.quad(wg, p(0, 0, SK), p(L, 0, SK), p(L, 0, gz), p(0, 0, gz))
        if P["shops"]:
            nb2 = max(1, int(round(L / P["shop_w"]))); sw = L / nb2
            for i in range(nb2):
                s0, s1 = sw * i + 0.5, sw * (i + 1) - 0.5
                h.quad("darkglass", p(s0, 0.04, 0.4), p(s1, 0.04, 0.4), p(s1, 0.04, gz - 0.7), p(s0, 0.04, gz - 0.7))
                ag = "terracotta" if (i + int(L)) % 3 == 0 else "fabric"
                a0, a1 = gz - 0.55, gz - 1.15
                h.quad(ag, p(s0 - 0.2, 0.05, a0), p(s1 + 0.2, 0.05, a0), p(s1 + 0.2, 1.5, a1), p(s0 - 0.2, 1.5, a1))
        else:
            h.quad("darkglass", p(0.8, 0.04, 0.5), p(L - 0.8, 0.04, 0.5), p(L - 0.8, 0.04, gz - 1.0), p(0.8, 0.04, gz - 1.0))

def _cb_block(h, ring, P, seed):
    rng = _rnd.Random(seed)
    ring = ccw(_simp(ring, P["simp"])); n_ = len(ring)
    wh, rise, ins, ov = P["wall_h"], P["rise"], P["inset"], P["eave"]
    inn, out = _inset(ring, ins), _inset(ring, -ov)
    ze = wh - 0.3
    fr = [_cb_edge_frame(ring[i], ring[(i + 1) % n_]) for i in range(n_)]
    vis = [fr[i][0] >= P["min_face"] and _cb_vis(fr[i][2]) for i in range(n_)]
    # per-wing wall tone (existing groups only)
    cur = "stucco"; wg = []
    for i in range(n_):
        if i and rng.random() < P["tone_flip"]: cur = rng.choice(P["tones"])
        wg.append(cur)
    # roof: eaved terracotta hip skirt + flat cap
    for i in range(n_):
        j = (i + 1) % n_
        _cb_poly(h, "terracotta", [(out[i][0], out[i][1], ze), (out[j][0], out[j][1], ze), (inn[j][0], inn[j][1], wh + rise), (inn[i][0], inn[i][1], wh + rise)], (fr[i][2][0], fr[i][2][1], 0.8))
        if vis[i]:
            h.quad("paint", (out[i][0], out[i][1], ze), (out[j][0], out[j][1], ze), (out[j][0], out[j][1], ze - 0.5), (out[i][0], out[i][1], ze - 0.5))
    h.cap("roof", inn, wh + rise, True)
    g = (wh + rise - ze) / (ins + ov)
    zsl = lambda u: ze + (u + ov) * g
    for i in range(n_):
        a, b = ring[i], ring[(i + 1) % n_]; L, t, n = fr[i]
        if not vis[i]:
            h.quad(wg[i], (a[0], a[1], SK), (b[0], b[1], SK), (b[0], b[1], wh), (a[0], a[1], wh)); continue
        _cb_facade(h, a, t, n, L, wg[i], P, rng)
        if L >= P["dorm_min"]:
            nd = max(1, int(L / P["dorm_sp"])); 
            for k in range(nd): _cb_dormer(h, "paint" if wg[i] == "stucco" else "stucco", a, t, n, L * (k + 0.5) / nd, P, zsl, g)
    # corner pavilions
    if P["towers"]:
        picked = []
        for i in range(n_):
            p0, v, p2 = ring[i - 1], ring[i], ring[(i + 1) % n_]
            cr = (v[0] - p0[0]) * (p2[1] - v[1]) - (v[1] - p0[1]) * (p2[0] - v[0])
            if cr <= 0 or not (vis[i - 1] or vis[i]): continue
            if fr[i - 1][0] < 9 or fr[i][0] < 9: continue
            if any(math.hypot(v[0] - q[0], v[1] - q[1]) < P["tower_gap"] for q in picked): continue
            wv = (fr[i - 1][2][0] + fr[i][2][0], fr[i - 1][2][1] + fr[i][2][1])
            if wv[0] * _SEA[0] + wv[1] * _SEA[1] < 0.5: continue
            picked.append(v)
            if len(picked) <= P["towers"]: _cb_tower(h, ring, i, P, "paint" if wg[i] == "stucco" else "stucco")
    # seawall + beach lip + palm trunks in front of the faces that look straight at the water
    if P["shore"]:
        so = _inset(ring, -P["sea_off"]); po = _inset(ring, -(P["sea_off"] - 7.0))
        nsp = 0
        for i in range(n_):
            a, b = ring[i], ring[(i + 1) % n_]; L, t, n = fr[i]
            if L < 16.0 or n[0] * 0.9 + n[1] * 0.44 < 0.7: continue
            sa, sb = so[i], so[(i + 1) % n_]
            h.quad("concrete", (sa[0], sa[1], SK), (sb[0], sb[1], SK), (sb[0], sb[1], 0.95), (sa[0], sa[1], 0.95))
            ia, ib = (sa[0] - n[0] * 0.5, sa[1] - n[1] * 0.5), (sb[0] - n[0] * 0.5, sb[1] - n[1] * 0.5)
            h.quad("concrete", (sa[0], sa[1], 0.95), (sb[0], sb[1], 0.95), (ib[0], ib[1], 0.95), (ia[0], ia[1], 0.95))
            ea, eb = (sa[0] + n[0] * 9.0, sa[1] + n[1] * 9.0), (sb[0] + n[0] * 9.0, sb[1] + n[1] * 9.0)
            h.quad("sand", (sa[0], sa[1], 0.2), (sb[0], sb[1], 0.2), (eb[0], eb[1], 0.2), (ea[0], ea[1], 0.2))
            h.quad("sand", (ea[0], ea[1], SK), (eb[0], eb[1], SK), (eb[0], eb[1], 0.2), (ea[0], ea[1], 0.2))
            np_ = int(L / P["palm_sp"])
            for k in range(np_):
                if nsp >= P["palms"]: break
                s = L * (k + 0.5 + rng.uniform(-0.15, 0.15)) / np_
                _cb_palm(h, a[0] + t[0] * s + n[0] * (P["sea_off"] - 4.5), a[1] + t[1] * s + n[1] * (P["sea_off"] - 4.5), 7.5 + rng.random() * 3.0, rng); nsp += 1

def _cb_palm(h, x, y, ht, rng):
    r0, r1 = 0.3, 0.2; ang = rng.random() * 6.28
    b = [(x + r0 * math.cos(ang + k * 1.2566), y + r0 * math.sin(ang + k * 1.2566)) for k in range(5)]
    tp = [(x + 0.35 + r1 * math.cos(ang + k * 1.2566), y + 0.2 + r1 * math.sin(ang + k * 1.2566)) for k in range(5)]
    for k in range(5):
        k2 = (k + 1) % 5
        _cb_poly(h, "wood", [(b[k][0], b[k][1], 0.0), (b[k2][0], b[k2][1], 0.0), (tp[k2][0], tp[k2][1], ht), (tp[k][0], tp[k][1], ht)], (b[k][0] - x + b[k2][0] - x, b[k][1] - y + b[k2][1] - y, 0))
    cx, cy = x + 0.35, y + 0.2
    for k in range(5):
        a1 = ang + k * 1.2566; a2 = a1 + 0.75
        tip = (cx + 2.9 * math.cos(a1 + 0.35), cy + 2.9 * math.sin(a1 + 0.35), ht - 1.0)
        _cb_poly(h, "wood", [(cx + 0.2 * math.cos(a1), cy + 0.2 * math.sin(a1), ht), (cx + 0.2 * math.cos(a2), cy + 0.2 * math.sin(a2), ht), tip], (0, 0, 1))

def _cb_hero(name, lat, lon, rings, P, seed):
    allp = [p for r in rings for p in r]
    x0, x1 = min(p[0] for p in allp), max(p[0] for p in allp); y0, y1 = min(p[1] for p in allp), max(p[1] for p in allp)
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    h = Hero(name, lat + cy / 111195.0, lon + cx / (111195.0 * math.cos(math.radians(lat))), 90.0, (x1 - x0) / 2 + 3.0, (y1 - y0) / 2 + 3.0)
    for k, r in enumerate(rings): _cb_block(h, [(x - cx, y - cy) for x, y in r], P, seed + k * 17)
    return h

_CB_BASE = dict(simp=4.5, min_face=5.0, tone_flip=0.3, tones=("stucco", "stucco", "paint"), eave=0.9, loggia=False, loggia_d=1.9, col=7.5, spandrel=False, pil=3, shops=False, shop_w=4.4,
                bay=4.8, ledge=1.0, rail=True, dorm_u=1.0, dorm_w=2.4, dorm_h=1.1, dorm_ap=1.7, dorm_min=12.0, dorm_sp=14.0, towers=0, tower_gap=55.0, tower_hs=2.7,
                tower_up=3.2, tower_roof=4.2, tower_win=(5.0, 8.6), shore=False, sea_off=20.0, palms=0, palm_sp=21.0)

def _cb_pier():
    """Coronado Ferry Landing pier: concrete-and-timber stem with a T-head, a pile bent every few metres, lamp posts, a ticket shed and a boarding float. Water hero, z 0 = sea level."""
    lat0, lon0 = 32.6985, -117.1714; rx, ry = 28.0, 119.0
    h = Hero("Coronado Ferry Pier", lat0 + ry / 111195.0, lon0 + rx / (111195.0 * math.cos(math.radians(lat0))), 90.0, 55.0, 55.0, on_water=True)
    ang = math.radians(90.0 - 20.0); ux, uy = math.cos(ang), math.sin(ang); vx, vy = -uy, ux   # stem bearing 20 deg east of north
    Z = 2.3; stem = 74.0
    P = lambda s, v: (ux * s + vx * v, uy * s + vy * v)
    def deck(s0, s1, v0, v1, z0=Z - 0.5, z1=Z, g="concrete"):
        c = P((s0 + s1) / 2, (v0 + v1) / 2); h.obox(g, c[0], c[1], ang, (s1 - s0) / 2, (v1 - v0) / 2, z0, z1)
    deck(0, stem, -2.2, 2.2)                      # stem
    deck(stem - 3.0, stem + 3.5, -17.0, 17.0)       # T-head
    for side in (-1, 1):                          # timber curbs
        deck(0, stem, side * 2.2 - 0.15, side * 2.2 + 0.15, Z, Z + 0.35, "wood")
        deck(stem - 3.0, stem + 3.5, side * 17.0 - 0.15, side * 17.0 + 0.15, Z, Z + 0.35, "wood")
    deck(stem + 3.35, stem + 3.65, -17.0, 17.0, Z, Z + 0.35, "wood")
    deck(stem - 3.0, stem + 3.5, -0.0 - 17.0, 17.0, Z - 0.5, Z - 0.5, "wood") if False else None
    for i in range(0, 6):                         # pile bents along the stem
        s = 2.0 + i * 14.0
        for v in (-1.7, 1.7):
            c = P(s, v); h.obox("wood", c[0], c[1], ang, 0.22, 0.22, -0.8, Z - 0.5, top=False)
    for i in range(3):                            # pile bents under the T-head
        v0 = -15.0 + i * 15.0
        for s in (stem - 1.5, stem + 2.5):
            c = P(s, v0); h.obox("wood", c[0], c[1], ang, 0.22, 0.22, -0.8, Z - 0.5, top=False)
    for k, s in enumerate((10, 30, 50, 70)):   # lamp posts, alternating sides
        v = 1.95 if k % 2 else -1.95; c = P(s, v); h.obox("metal", c[0], c[1], ang, 0.1, 0.1, Z, Z + 3.6, top=True)
        c2 = P(s, v * 0.9); h.obox("fabric", c2[0], c2[1], ang, 0.28, 0.28, Z + 3.6, Z + 3.85)
    c = P(stem + 0.5, -9.0)                          # ticket shed with a hip roof
    h.obox("stucco", c[0], c[1], ang, 2.6, 1.7, Z, Z + 3.0, top=False)
    q = [(c[0] + ux * sx + vx * sy, c[1] + uy * sx + vy * sy) for sx, sy in ((-3.2, -2.3), (3.2, -2.3), (3.2, 2.3), (-3.2, 2.3))]
    h.pyramid("terracotta", ccw(q), Z + 3.0, Z + 4.6, c)
    for sx in (-1.0, 1.0):
        w = P(stem + 0.5 + sx * 2.0, -9.0 + 1.72 * (1 if True else -1))
    # boarding float down the west side of the head, with a gangway
    f = P(stem + 6.5, 0.0); h.obox("deck", f[0], f[1], ang, 1.6, 13.0, 0.3, 0.9)
    for v in (-12.0, 12.0): c = P(stem + 4.0, v); h.beam("metal", (c[0], c[1], Z), (c[0] + ux * 2.2, c[1] + uy * 2.2, 0.9), 0.08)
    return h

def coronado_bayshore():
    # Coronado Island Marriott Resort & Spa: 4 storeys (14 m walls), 3 m eaved roof, loggia on the ground storey
    m = dict(_CB_BASE, wall_h=14.0, rise=3.0, inset=4.0, ground=4.4, floors=3, loggia=True, towers=3, shore=True, palms=6, tone_flip=0.34)
    _cb_hero("Coronado Island Marriott", 32.6953, -117.1658, [MARRIOTT_RING], m, 11)
    # Ferry Landing village: two-storey shops, 7 m walls, awninged shopfronts under a balcony, terracotta roofs
    f = dict(_CB_BASE, wall_h=7.0, rise=2.6, inset=2.6, ground=3.4, floors=1, shops=True, simp=8.0, bay=7.0, pil=0, min_face=9.0, shop_w=9.0, ledge=0.9, eave=0.7, dorm_min=999.0, towers=1, tower_gap=80.0,
             tower_hs=2.3, tower_up=2.2, tower_roof=3.4, tower_win=(3.8,), tone_flip=0.45, tones=("stucco", "paint", "stucco", "precast"))
    _cb_hero("Coronado Ferry Landing", 32.6985, -117.1714, FERRY_RINGS, f, 31)
    _cb_pier()

coronado_bayshore()

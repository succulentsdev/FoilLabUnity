# barrio_logan.py: Barrio Logan / Tenth Avenue Marine Terminal / NASSCO / BAE shipyard waterfront (the NE shore of the bay under the Coronado
# Bridge, seen from the water to the SW). exec'd into blender_sandiego_heroes.py. Far-field read only: the water-facing (SW) long face of each big
# shipyard / terminal shed gets a dark door band + pilasters, a low-pitch ribbed-look gable roof and a roof vent; plus 3 wharf gantry cranes.
# Footprints = min-area rectangles fitted to OSM extrusions in Resources/Skylines/sandiego.bytes (lat, lon, angle of the u axis deg CCW from east,
# half-u, half-v m, OSM height) in the front row (nothing between them and the bay). Each hero keep-out clears the flat OSM box under it.
# Detail pass (brief 3): wall bays with seeded panel tone, vertical seams + girts, clerestory band, roll-up doors with loading docks (TAMT), downspouts + stains, gutter,
# roof sheet tone / seams / skylights / ridge monitors / vents, lattice-truss cranes (legs, portal, boom, A-frame, stays, trolley). Positions / eave heights / names unchanged.
# Not built (not visible from the water / no data): backsides, yards, the floating drydocks (position of the dock mooring is not in the OSM data).
# ESTIMATED: crane positions (wharf edge ~ 24 m SW of the shed face) and heights (real NASSCO/BAE gantries ~ 40-60 m), shed eave heights (OSM 8-16 m;
# shipyard halls raised to the OSM height + 2 m eave so the gable reads).
SHEDS = [
    # name, lat, lon, ang, hu, hv, eave
    ("TAMT Transit Shed",   32.698594, -117.154405, 141, 149.0, 62.0, 13.0),
    ("TAMT Shed 2",         32.701579, -117.150956, 141,  77.1, 27.7, 11.0),
    ("TAMT Shed 3",         32.703533, -117.151910, 141,  73.6, 31.9, 14.0),
    ("Barrio Logan Shed",   32.700678, -117.149642,  49,  25.7, 46.1, 12.0),
    ("NASSCO Shed 1",       32.693768, -117.146051,  57,  53.4, 29.7, 12.0),
    ("NASSCO Shed 2",       32.691225, -117.142493,  57,  59.4, 24.8, 10.0),
    ("BAE Shed 1",          32.690430, -117.138280,  56,  31.1, 35.8, 14.0),
    ("BAE Shed 2",          32.690077, -117.133833,  89,  16.3, 68.6, 14.0),
]
# wharf gantry cranes: name, lat, lon, boom bearing deg (compass, out over the water), height of the portal, boom reach
CRANES = [("NASSCO Gantry Crane", 32.6933, -117.1479, 225.0, 46.0, 46.0),
          ("BAE Gantry Crane", 32.6903, -117.1402, 220.0, 38.0, 40.0),
          ("TAMT Wharf Crane", 32.6992, -117.1560, 225.0, 34.0, 38.0)]


import random as _bl_random

def _bl_face(h, g, pts, want):
    """Polygon wound so its normal agrees with `want` (a world direction)."""
    n = cross(tuple(pts[1][i] - pts[0][i] for i in range(3)), tuple(pts[2][i] - pts[0][i] for i in range(3)))
    h.poly(g, pts if sum(n[i] * want[i] for i in range(3)) >= 0 else list(reversed(pts)))

def _bl_tri(h, g, a, b, r):
    """Cheap triangular-section member from a to b (6 tris, open ends) for lattice work."""
    d = [b[i] - a[i] for i in range(3)]; L = math.sqrt(sum(x * x for x in d))
    if L < 1e-6: return
    ex = [x / L for x in d]; up = (0.0, 0.0, 1.0) if abs(ex[2]) < 0.95 else (1.0, 0.0, 0.0)
    e1 = norm(cross(ex, up)); e2 = cross(ex, e1)
    ring = [tuple(e1[i] * math.cos(t) + e2[i] * math.sin(t) for i in range(3)) for t in (math.pi / 2, math.pi * 7 / 6, math.pi * 11 / 6)]
    for k in range(3):
        p0, p1 = ring[k], ring[(k + 1) % 3]
        pt = lambda o, p: tuple(o[i] + r * p[i] for i in range(3))
        _bl_face(h, g, [pt(a, p0), pt(b, p0), pt(b, p1), pt(a, p1)], tuple(p0[i] + p1[i] for i in range(3)))

def _bl_wall(h, P, outv, Lh, E, bw, rng, wall_g, light, dark, seam, docks, nd, dw, dh, clere=True):
    """Detail one wall: P(t, z, d) -> world point (t along the wall -Lh..Lh, d out of the wall), outv = world outward direction."""
    def Q(t0, t1, z0, z1, d, g): _bl_face(h, g, [P(t0, z0, d), P(t1, z0, d), P(t1, z1, d), P(t0, z1, d)], outv)
    doors = [-Lh + (k + 0.5) * (2 * Lh / nd) for k in range(nd)] if nd > 0 else []
    def in_door(t0, t1): return any(t1 > dc - dw / 2 - 0.5 and t0 < dc + dw / 2 + 0.5 for dc in doors)
    nb = max(2, int(round(2 * Lh / bw))); w = 2 * Lh / nb
    zt = E - 3.6                                                  # top of the plain wall; clerestory above
    Q(-Lh, Lh, 0.0, 1.1, 0.16, "concrete")                        # plinth / wainscot
    for gz in (E * 0.38, E * 0.68): Q(-Lh, Lh, gz, gz + 0.28, 0.1, seam)   # girt lines
    for b in range(nb):
        t0, t1 = -Lh + b * w, -Lh + (b + 1) * w
        r = rng.random()
        if not in_door(t0, t1):
            if r < 0.18: Q(t0 + 0.12, t1 - 0.12, 1.1, zt, 0.06, light)                 # sun-faded sheet run
            elif r < 0.34: Q(t0 + 0.12, t1 - 0.12, 1.1, zt, 0.06, dark)               # weathered / repaired run
            elif r < 0.40: Q(t0 + 0.12, t1 - 0.12, 1.1, zt * 0.55, 0.06, dark)
            Q(t1 - 0.14, t1 + 0.14, 1.1, E - 0.2, 0.1, seam)                          # panel seam
        if clere and rng.random() < 0.86: Q(t0 + 0.5, t1 - 0.5, E - 3.3, E - 1.5, 0.09, "darkglass")   # clerestory glazing
        if rng.random() < 0.22:                                                       # rain stain below the gutter
            sx = t0 + w * rng.random(); Q(sx, sx + 0.7, E * 0.45, E - 0.4, 0.05, "roof")
    for t in range(int(Lh / 12.5)):                               # downspouts
        for sg in (-1, 1):
            tt = sg * (Lh - 3.0 - t * 25.0)
            if abs(tt) < Lh - 2.0: Q(tt - 0.17, tt + 0.17, 0.0, E - 0.3, 0.2, "metal")
    for dc in doors:
        t0, t1 = dc - dw / 2, dc + dw / 2
        Q(dc - 0.5, dc + 0.5, dh + 0.7, dh + 1.2, 0.3, "metal")   # wall pack light
        Q(t0 - 0.2, t1 + 0.2, dh + 0.35, dh + 0.9, 0.17, seam)    # header beam
        Q(t0 - 0.35, t1 + 0.35, 0.0, dh + 0.35, 0.14, "metal")                     # frame
        if rng.random() < 0.4: Q(t0, t1, 0.0, dh, 0.22, "darkglass")               # open bay
        else:
            Q(t0, t1, 0.0, dh, 0.22, "steel" if wall_g != "steel" else "concrete")  # roll-up door
            for k in (1, 2, 3): Q(t0, t1, dh * k / 4 - 0.1, dh * k / 4 + 0.1, 0.27, "metal")   # slat lines
        if docks:                                                                   # loading dock + bumpers
            tn = (P(1, 0, 0)[0] - P(0, 0, 0)[0], P(1, 0, 0)[1] - P(0, 0, 0)[1], 0.0)
            z1, dd = 1.25, 3.4
            c = lambda t, z, d: P(t, z, d)
            _bl_face(h, "concrete", [c(t0 - 1, z1, 0), c(t1 + 1, z1, 0), c(t1 + 1, z1, dd), c(t0 - 1, z1, dd)], (0, 0, 1))
            _bl_face(h, "concrete", [c(t0 - 1, 0, dd), c(t1 + 1, 0, dd), c(t1 + 1, z1, dd), c(t0 - 1, z1, dd)], outv)
            for sg in (-1, 1):
                tt = t0 - 1 if sg < 0 else t1 + 1
                _bl_face(h, "concrete", [c(tt, 0, 0), c(tt, 0, dd), c(tt, z1, dd), c(tt, z1, 0)], tuple(sg * tn[i] for i in range(3)))
            for bt in (t0 + 1.2, t1 - 1.2): Q(bt - 0.4, bt + 0.4, 0.3, 1.0, 0.26, "metal")

def _bl_shed(name, lat, lon, ang, hx, hy, EAVE, tamt=False):
    th = math.radians(ang); c, s = math.cos(th), math.sin(th)
    R = lambda u, v, z=0.0: (c * u - s * v, s * u + c * v, z)
    kx = abs(c) * hx + abs(s) * hy + 3.0; ky = abs(s) * hx + abs(c) * hy + 3.0
    h = Hero(name, lat, lon, 90.0, kx, ky)
    rng = _bl_random.Random(sum(ord(ch) * (i + 3) for i, ch in enumerate(name)))
    long_u = hx >= hy
    La, Wb = (hx, hy) if long_u else (hy, hx)
    W = (lambda a, b, z=0.0: R(a, b, z)) if long_u else (lambda a, b, z=0.0: R(b, a, z))
    bd = W(0, 1); sd = 1 if (-bd[0] - bd[1]) >= 0 else -1       # water-facing long side (outward normal most to the SW)
    wall_g = "stone" if tamt else "steel"
    light, dark, seam = ("concrete", "steel", "metal") if tamt else ("concrete", "metal", "metal")
    h.prism(wall_g, [R(-hx, -hy)[:2], R(hx, -hy)[:2], R(hx, hy)[:2], R(-hx, hy)[:2]], SK, EAVE, top=False)
    o, RISE = 0.4, 2.2 + 0.04 * min(hx, hy) * 2
    top = EAVE + RISE; e0 = EAVE - 0.3
    def F(g, pts, want=(0.0, 0.0, 1.0)): _bl_face(h, g, pts, want)
    # gable roof (original two slopes) + gable-end triangles
    for sg in (-1, 1):
        F("roof", [W(-La - o, sg * (Wb + o), e0), W(La + o, sg * (Wb + o), e0), W(La + o, 0, top), W(-La - o, 0, top)])
    for se in (-1, 1):
        ob = W(se, 0); F(wall_g, [W(se * La, -Wb, EAVE), W(se * La, Wb, EAVE), W(se * La, 0, top)], (ob[0] - 0 * 0 + 0.0, ob[1], 0.0))
    ob = lambda se: (W(se, 0)[0] - W(0, 0)[0], W(se, 0)[1] - W(0, 0)[1], 0.0)
    # near roof slope (the one facing the water): RP(a, f, dz), f 0 = eave, 1 = ridge
    RP = lambda a, f, dz=0.07: W(a, sd * (Wb + o) * (1 - f), e0 + (top - e0) * f + dz)
    sw_ = 3.6
    n = max(2, int(2 * La / sw_))
    for k in range(n):                                            # full-slope sheet runs, seeded tone
        a0 = -La + k * 2 * La / n; a1 = a0 + 2 * La / n; r = rng.random()
        if r < 0.20: F("steel" if tamt else "concrete", [RP(a0 + 0.05, 0), RP(a1 - 0.05, 0), RP(a1 - 0.05, 1), RP(a0 + 0.05, 1)])
        elif r < 0.34: F("metal", [RP(a0 + 0.05, 0), RP(a1 - 0.05, 0), RP(a1 - 0.05, 1), RP(a0 + 0.05, 1)])
        if k % 2 == 0: F("metal", [RP(a0 - 0.12, 0, 0.12), RP(a0 + 0.12, 0, 0.12), RP(a0 + 0.12, 1, 0.12), RP(a0 - 0.12, 1, 0.12)])   # standing seam
    for k in range(int(La / 14)):                                 # skylight strips
        a = -La + 10 + k * 2 * (La - 10) / max(1, int(La / 14) - 0.0 if False else 1) * 0 + k * 28.0
        if a + 14 < La - 6: F("darkglass", [RP(a, 0.30, 0.12), RP(a + 14, 0.30, 0.12), RP(a + 14, 0.58, 0.12), RP(a, 0.58, 0.12)])
    for dz_ in (0.18,): F("metal", [RP(-La - o, 0.0, dz_), RP(La + o, 0.0, dz_), RP(La + o, 0.035, dz_), RP(-La - o, 0.035, dz_)])   # eave flashing
    _bl_tri(h, "metal", W(-La - o, sd * (Wb + o + 0.25), e0 - 0.15), W(La + o, sd * (Wb + o + 0.25), e0 - 0.15), 0.28)   # gutter
    _bl_tri(h, "metal", W(-La, 0, top + 0.18), W(La, 0, top + 0.18), 0.45)                                              # ridge cap
    if La > 28:                                                   # ridge monitor in segments with turbine vents between
        seg = max(14.0, min(40.0, La * 0.5)); a = -La + 6.0
        while a + seg < La - 6:
            m, bm, zb = 2.4, 2.3, top - 0.05
            for sg in (-1, 1):
                F("metal", [W(a, sg * bm, zb), W(a + seg, sg * bm, zb), W(a + seg, sg * bm, zb + 1.6), W(a, sg * bm, zb + 1.6)], (W(0, sg)[0], W(0, sg)[1], 0))
                F("darkglass", [W(a + 0.8, sg * (bm + 0.06), zb + 0.35), W(a + seg - 0.8, sg * (bm + 0.06), zb + 0.35), W(a + seg - 0.8, sg * (bm + 0.06), zb + 1.2), W(a + 0.8, sg * (bm + 0.06), zb + 1.2)], (W(0, sg)[0], W(0, sg)[1], 0))
                F("metal", [W(a - 0.3, sg * (bm + 0.3), zb + 1.55), W(a + seg + 0.3, sg * (bm + 0.3), zb + 1.55), W(a + seg + 0.3, 0, zb + 2.6), W(a - 0.3, 0, zb + 2.6)])
            for se, ee in ((-1, a), (1, a + seg)):
                F("metal", [W(ee, -bm, zb + 1.6), W(ee, bm, zb + 1.6), W(ee, 0, zb + 2.6)], ob(se))
            a += seg + 9.0
    for k in range(int((2 * La - 16) / 15.0) + 1):                 # roof plant: exhaust stacks, fan boxes, a few hatches on the near slope
        a = -La + 8 + k * 15.0; f = 0.5 + 0.18 * (rng.random() - 0.5); q = RP(a, f, -0.1); r = rng.random()
        if r < 0.45: h.obox("metal", q[0], q[1], th, 0.55, 0.55, q[2], q[2] + 1.4 + 1.2 * rng.random())
        elif r < 0.8: h.obox("steel" if tamt else "concrete", q[0], q[1], th, 1.4, 0.9, q[2], q[2] + 1.0)
        else: h.obox("metal", q[0], q[1], th, 0.9, 0.9, q[2], q[2] + 0.5); _bl_tri(h, "metal", (q[0], q[1], q[2] + 0.5), (q[0], q[1], q[2] + 3.0), 0.22)
    for fz in (0.25, 0.5, 0.75): F("metal", [RP(-La, fz, 0.1), RP(La, fz, 0.1), RP(La, fz + 0.012, 0.1), RP(-La, fz + 0.012, 0.1)])   # purlin lines
    # walls: the water-facing long face, plus any gable end turned toward the water
    nrmL = W(0, sd); nL = (nrmL[0] - W(0, 0)[0], nrmL[1] - W(0, 0)[1], 0.0)
    P = lambda t, z, d: W(t, sd * (Wb + d), z)
    big = (not tamt) or La > 60
    bw = 3.8 if La > 30 else 3.4
    _bl_wall(h, P, nL, La - 0.4, EAVE, bw, rng, wall_g, light, dark, seam, tamt, max(1, int(round(2 * La / (30.0 if tamt else 36.0)))), 9.0 if tamt else 12.0, min(EAVE - 3.9, 7.0 if tamt else 8.5))
    for se in (-1, 1):
        ov = ob(se)
        if -(ov[0] + ov[1]) > 0.3:                                # end wall seen from the bay
            PE = lambda t, z, d, se=se: W(se * (La + d), t * se * sd * -1 if False else t, z)
            _bl_wall(h, PE, ov, Wb - 0.4, EAVE, bw, rng, wall_g, light, dark, seam, False, 1, 14.0 if not tamt else 10.0, min(EAVE - 3.9, 9.0), True)
            F("darkglass", [W(se * (La + 0.1), -1.6, EAVE + 0.4), W(se * (La + 0.1), 1.6, EAVE + 0.4), W(se * (La + 0.1), 1.6, EAVE + 1.4), W(se * (La + 0.1), -1.6, EAVE + 1.4)], ov)   # gable louvre

def _bl_member(h, g, a, b, r): _bl_tri(h, g, a, b, r)

def _bl_crane(name, lat, lon, bearing, H, reach, frame="steel", lat_g="metal", house="steel", panel=3.5):
    h = Hero(name, lat, lon, 90.0, reach + 12.0, reach + 12.0)
    a = math.radians(90.0 - bearing)      # boom direction (CCW from east)
    d = (math.cos(a), math.sin(a)); p = (-d[1], d[0])
    X = lambda t, w, z: (d[0] * t + p[0] * w, d[1] * t + p[1] * w, z)
    hw, hl = 9.0, 7.0                      # half width along the rails, half gauge
    top = H - 6.0
    leg = lambda st, sw_, f: X(st * hl * (1 - 0.2 * f), sw_ * hw * (1 - 0.1 * f), -1.0 + (top + 1.0) * f)
    for st in (-1, 1):
        for sw_ in (-1, 1):
            h.beam(frame, leg(st, sw_, 0), leg(st, sw_, 1), 0.9)                     # the four legs
            h.obox("metal", X(st * hl, sw_ * hw, 0)[0], X(st * hl, sw_ * hw, 0)[1], a, 1.6, 1.3, -1.0, 0.6)   # wheel bogie
    for st in (-1, 1):
        _bl_member(h, "metal", X(st * hl, -hw - 7.0, -0.6), X(st * hl, hw + 7.0, -0.6), 0.28)   # rail
    pairs = [((st, -1), (st, 1)) for st in (-1, 1)] + [((-1, sw_), (1, sw_)) for sw_ in (-1, 1)]
    for (s0, w0), (s1, w1) in pairs:                                                # lattice bracing on all four faces
        for f in (0.33, 0.66): _bl_member(h, lat_g, leg(s0, w0, f), leg(s1, w1, f), 0.28)
        fs = (0.0, 0.33, 0.66, 1.0)
        for k in range(3):
            if k % 2 == 0: _bl_member(h, lat_g, leg(s0, w0, fs[k]), leg(s1, w1, fs[k + 1]), 0.2)
            else: _bl_member(h, lat_g, leg(s1, w1, fs[k]), leg(s0, w0, fs[k + 1]), 0.2)
    for st in (-1, 1):                                                              # portal girders (across the rails) and the boom runway girders
        h.beam(frame, X(st * hl * 0.8, -hw * 0.9, top - 0.4), X(st * hl * 0.8, hw * 0.9, top - 0.4), 0.95)
    for sw_ in (-1, 1):
        h.beam(frame, X(-hl * 0.8, sw_ * hw * 0.9, top - 0.4), X(hl * 0.8, sw_ * hw * 0.9, top - 0.4), 0.95)
    h.obox(frame, 0.0, 0.0, a, hl * 0.9, hw * 0.95, top - 1.4, top + 0.6)           # portal deck
    # machinery house on the landward half of the deck
    hc = X(-hl * 0.15, 0, 0)
    h.obox(house, hc[0], hc[1], a, hl * 0.55, hw * 0.55, top + 0.6, top + 5.4)
    h.obox("metal", hc[0], hc[1], a, hl * 0.6, hw * 0.6, top + 5.4, top + 5.9)
    for k in range(4):                                                              # louvre / window strips on the water-facing end
        zz = top + 1.4 + k * 1.0
        _bl_face(h, "darkglass", [X(hl * 0.4 + 0.05, -hw * 0.5, zz), X(hl * 0.4 + 0.05, hw * 0.5, zz), X(hl * 0.4 + 0.05, hw * 0.5, zz + 0.55), X(hl * 0.4 + 0.05, -hw * 0.5, zz + 0.55)], (d[0], d[1], 0))
    # boom truss, raised out over the water
    t0, t1 = -hl * 0.8, reach
    zc = lambda t: top + 3.0 + 6.0 * (t - t0) / (t1 - t0)
    bwid, bdep = 1.3, 1.5
    for sw_ in (-1, 1):
        for zs in (-1, 1):
            _bl_member(h, frame, X(t0, sw_ * bwid, zc(t0) + zs * bdep), X(t1, sw_ * bwid, zc(t1) + zs * bdep), 0.28)
    npan = max(4, int((t1 - t0) / panel))
    for k in range(npan):
        ta, tb = t0 + (t1 - t0) * k / npan, t0 + (t1 - t0) * (k + 1) / npan
        for sw_ in (-1, 1):
            za, zb = (-1, 1) if k % 2 == 0 else (1, -1)
            _bl_member(h, lat_g, X(ta, sw_ * bwid, zc(ta) + za * bdep), X(tb, sw_ * bwid, zc(tb) + zb * bdep), 0.14)
        _bl_member(h, lat_g, X(ta, -bwid, zc(ta) + bdep), X(tb, bwid, zc(tb) + bdep), 0.12) if k % 2 == 0 else _bl_member(h, lat_g, X(ta, bwid, zc(ta) + bdep), X(tb, -bwid, zc(tb) + bdep), 0.12)
    # backreach truss + counterweight
    tb0, tb1 = t0, -hl - 12.0
    zb_ = lambda t: top + 3.0 + 1.0 * (t - t0) / (tb1 - t0) * -1.0
    for sw_ in (-1, 1):
        for zs in (-1, 1): _bl_member(h, frame, X(tb0, sw_ * bwid, zc(t0) + zs * bdep), X(tb1, sw_ * bwid, zb_(tb1) + zs * bdep), 0.26)
    for k in range(4):
        ta = tb0 + (tb1 - tb0) * k / 4; tb = tb0 + (tb1 - tb0) * (k + 1) / 4
        for sw_ in (-1, 1):
            za, zz = (-1, 1) if k % 2 == 0 else (1, -1)
            _bl_member(h, lat_g, X(ta, sw_ * bwid, zb_(ta) + za * bdep), X(tb, sw_ * bwid, zb_(tb) + zz * bdep), 0.14)
    cw = X(tb1 - 1.8, 0, 0); h.obox("concrete", cw[0], cw[1], a, 2.4, bwid + 0.8, zb_(tb1) - bdep - 2.2, zb_(tb1) + bdep + 0.6)
    # A-frame and pendant stays
    apex = X(-hl * 0.3, 0, top + 20.0 * (H / 46.0))
    for sw_ in (-1, 1): h.beam(frame, X(-hl * 0.55, sw_ * bwid, top + 0.6), (apex[0], apex[1], apex[2]), 0.38)
    for tt in (0.35, 0.65, 0.95):
        te = t0 + (t1 - t0) * tt
        for sw_ in (-1, 1): _bl_member(h, "metal", apex, X(te, sw_ * bwid, zc(te) + bdep), 0.08)
    for sw_ in (-1, 1): _bl_member(h, "metal", apex, X(tb1, sw_ * bwid, zb_(tb1) + bdep), 0.1)
    # trolley, operator cab, hoist ropes and spreader
    tr = reach * 0.62; tz = zc(tr) - bdep
    tc = X(tr, 0, 0)
    h.obox("metal", tc[0], tc[1], a, 2.4, bwid + 0.7, tz - 1.0, tz + 0.2)
    cc = X(tr - 1.0, 0, 0); h.obox(house, cc[0], cc[1], a, 1.6, 1.3, tz - 3.4, tz - 1.0)
    sz = tz - 12.0 * (H / 46.0)
    for sw_ in (-1, 1):
        for st_ in (-1, 1): _bl_member(h, "metal", X(tr + st_ * 1.2, sw_ * 1.0, tz - 1.0), X(tr + st_ * 2.2, sw_ * 1.6, sz + 1.0), 0.06)
    sc = X(tr, 0, 0); h.obox("steel", sc[0], sc[1], a, 3.2, 1.3, sz, sz + 1.0)
    # boom tip sheave and a warning-light mast on the house roof
    _bl_member(h, "metal", X(t1, 0, zc(t1) + bdep), X(t1, 0, zc(t1) + bdep + 2.6), 0.12)
    _bl_member(h, "metal", X(hc[0] * 0 - hl * 0.15, 0, top + 5.9), X(-hl * 0.15, 0, top + 9.0), 0.1)

for _bs in SHEDS: _bl_shed(*_bs, tamt=_bs[0].startswith("TAMT") or _bs[0].startswith("Barrio"))
_bl_crane(*CRANES[0], frame="steel", lat_g="metal", house="steel", panel=3.4)
_bl_crane(*CRANES[1], frame="steel", lat_g="metal", house="concrete", panel=3.6)
_bl_crane(*CRANES[2], frame="concrete", lat_g="metal", house="stone", panel=3.6)

# hero_A_b01_b08.py: Embarcadero-core big blocks (audit batches B01 + B08) as heroes, rebuilt on the true OSM footprints (venue E/N, _HX_R below) so placement, heading and keep-out
# match the data: Rise, Navy Region SW HQ (two mirrored curved bars stepping 74/71/30 m), Advanced Equities Plaza, Vida, Core, Carter & Keep Courthouse (+ its 37 m podium),
# CityFront Terrace, AT&T, Ralphs (tower on a podium + the twin 56 m south), Koll Center, MCC (triangle). The Westin is part of Emerald Plaza (emerald.py), not a box here.
# Meridian Condominiums (B01) is skipped: condo_cluster.py already models it. Every hero's total height stays inside the real (OSM) height; facade detail (piers, ledges, window ribbons)
# is on the bay-facing (SW) walls only. Self-contained (_hx_* helpers); hero heading = the building's own axis so the keep-out is tight.

_HX_L0, _HX_O0 = 32.709, -117.182                                    # venue frame origin (venues.json)
_HX_ML = 6371000.0 * math.pi / 180; _HX_MO = _HX_ML * math.cos(math.radians(_HX_L0))
_HX_WD = (-0.7071, -0.7071)                                          # toward the bay in the current hero's local frame; set by _hx_new

_HX_R = {   # OSM footprints (venue E/N m, from Resources/Skylines/sandiego.bytes) of the buildings these heroes replace; key: osm id in the comment
    "rise": [(920.5, 612.3), (1002.3, 612.3), (1002.8, 575.1), (991.3, 575.6), (991.3, 563.1), (921.0, 563.1)],   # 4293, 93 m
    "aep": [(1244.8, 683.5), (1226.7, 683.0), (1220.7, 700.6), (1220.2, 715.7), (1232.7, 719.7), (1251.8, 719.7), (1275.4, 716.7), (1275.4, 703.6), (1271.9, 683.5)],   # 4315, 126 m
    "vida": [(918.5, 335.7), (921.0, 355.8), (920.5, 376.9), (999.3, 376.4), (999.3, 359.3), (1002.8, 359.3), (1003.3, 335.2)],   # 5657, 37 m
    "core": [(904.0, 416.5), (892.9, 416.5), (892.9, 412.5), (860.8, 413.0), (860.8, 439.1), (859.8, 439.1), (859.8, 484.3), (907.5, 484.3), (907.5, 439.1), (904.5, 439.1)],   # 5651, 26 m
    "court": [(1484.2, 720.2), (1488.2, 720.2), (1488.2, 715.7), (1491.7, 715.7), (1491.7, 719.2), (1493.2, 719.2), (1493.2, 666.0), (1498.2, 666.0), (1498.7, 650.9), (1493.7, 650.9), (1493.7, 644.4), (1490.2, 644.4), (1490.2, 633.4), (1485.7, 633.4), (1485.7, 640.4), (1476.6, 640.4), (1476.6, 638.9), (1478.6, 638.9), (1478.6, 637.9), (1470.1, 637.9), (1469.6, 671.0), (1465.6, 671.0), (1465.1, 729.2), (1469.1, 729.2), (1469.1, 728.2), (1471.6, 728.2), (1471.6, 724.7), (1484.2, 725.2)],   # 4298, 102 m
    "court_pod": [(1465.6, 724.7), (1465.1, 729.2), (1469.1, 729.2), (1469.1, 728.2), (1471.6, 728.2), (1471.6, 724.7), (1484.2, 725.2), (1484.2, 720.2), (1488.2, 720.2), (1488.2, 715.7), (1491.7, 715.7), (1491.7, 719.2), (1493.2, 719.2), (1493.2, 666.0), (1498.2, 666.0), (1498.2, 654.4), (1505.2, 654.4), (1504.2, 644.4), (1508.3, 644.4), (1508.3, 646.9), (1508.8, 646.9), (1509.3, 642.4), (1511.8, 643.4), (1513.3, 628.8), (1512.3, 625.3), (1510.8, 623.8), (1507.8, 622.8), (1505.2, 621.8), (1497.2, 621.8), (1486.7, 625.3), (1487.2, 626.8), (1488.7, 625.8), (1490.2, 633.4), (1485.7, 633.4), (1485.7, 640.4), (1476.6, 640.4), (1476.6, 638.9), (1478.6, 638.9), (1478.6, 637.9), (1470.1, 637.9), (1469.6, 671.0), (1465.6, 671.0)],   # 3168, 38 m
    "cityfront": [(1383.8, 255.9), (1395.8, 255.9), (1395.8, 253.9), (1422.4, 253.9), (1422.4, 255.9), (1436.0, 255.9), (1436.0, 252.9), (1440.5, 247.4), (1443.5, 246.9), (1445.0, 248.9), (1454.1, 248.9), (1456.1, 247.4), (1458.1, 247.4), (1464.1, 252.9), (1464.1, 255.9), (1477.1, 255.4), (1477.1, 253.9), (1498.2, 253.9), (1498.7, 259.9), (1521.8, 259.9), (1521.3, 208.8), (1498.7, 209.3), (1499.2, 242.9), (1474.6, 243.4), (1474.6, 201.2), (1476.6, 201.2), (1476.1, 189.7), (1463.1, 189.7), (1463.1, 193.2), (1456.6, 193.2), (1452.5, 197.2), (1452.5, 202.7), (1454.6, 204.7), (1454.6, 221.3), (1450.5, 225.3), (1441.0, 225.3), (1439.5, 223.8), (1434.0, 223.3), (1430.0, 227.3), (1430.5, 233.3), (1398.8, 233.3), (1396.8, 231.8), (1391.3, 231.8), (1387.3, 235.9), (1387.3, 241.9), (1383.3, 241.9)],   # 5659, 44 m
    "att": [(1672.9, 703.1), (1679.9, 695.6), (1680.9, 667.5), (1655.8, 640.9), (1646.3, 641.4), (1637.8, 650.4), (1637.3, 676.0), (1662.8, 702.1)],   # 4300, 107 m
    "koll": [(1305.5, 691.6), (1309.5, 691.6), (1309.5, 694.1), (1333.6, 718.2), (1335.6, 718.2), (1336.1, 721.2), (1359.2, 721.7), (1359.2, 698.1), (1355.7, 698.1), (1355.7, 695.6), (1331.6, 671.5), (1329.6, 671.5), (1329.6, 668.5), (1306.0, 668.5)],   # 4272, 78 m
    "navS74": [(932.1, 445.6), (950.6, 443.6), (964.2, 444.1), (978.7, 445.6), (978.7, 441.1), (960.2, 439.1), (939.1, 439.6), (931.6, 440.6)],   # 5670, 74 m
    "navS71": [(936.1, 440.1), (953.2, 439.1), (970.2, 440.1), (977.2, 441.1), (977.2, 436.6), (957.2, 434.6), (940.1, 435.1), (936.6, 435.6)],   # 5667, 71 m
    "navS30": [(940.6, 430.6), (940.1, 435.1), (957.2, 434.6), (975.7, 436.1), (975.7, 431.1), (960.2, 429.1)],   # 5653, 30 m
    "navN74": [(931.6, 464.2), (931.6, 469.2), (936.6, 469.7), (953.7, 469.7), (978.7, 466.7), (978.7, 462.2)],   # 5671, 74 m
    "navN71": [(936.6, 469.7), (936.6, 474.3), (941.1, 474.8), (962.2, 474.3), (977.7, 471.7), (977.2, 466.7), (953.7, 469.7)],   # 5668, 71 m
    "navN30": [(940.6, 474.8), (941.1, 478.8), (946.6, 479.3), (960.7, 479.8), (976.2, 477.3), (975.7, 471.7), (962.2, 474.3)],   # 5654, 30 m
    "ralphs_pod": [(1630.2, 362.3), (1629.7, 381.4), (1688.4, 381.9), (1688.9, 370.4), (1685.9, 370.4), (1686.4, 349.8), (1666.9, 349.8), (1666.9, 353.3), (1653.3, 352.8), (1653.3, 353.8), (1649.8, 353.3), (1649.8, 369.4), (1641.8, 368.9), (1641.3, 362.3)],   # 5616, 8 m
    "ralphs_tw": [(1649.3, 381.4), (1677.4, 381.9), (1677.4, 380.9), (1681.9, 380.9), (1681.9, 377.9), (1683.9, 377.9), (1683.9, 375.9), (1684.9, 375.9), (1684.9, 373.4), (1685.9, 373.4), (1686.4, 349.8), (1666.9, 349.8), (1666.9, 353.3), (1653.3, 352.8), (1653.3, 353.8), (1649.8, 353.3)],   # 5666, 70 m
    "ralphs_core": [(1652.8, 377.9), (1683.9, 377.9), (1683.4, 357.3), (1653.3, 356.8)],   # 5675, 81 m
    "twin_pod": [(1630.2, 329.2), (1641.3, 329.2), (1641.8, 327.2), (1658.8, 327.2), (1658.8, 326.2), (1662.8, 326.2), (1662.8, 323.7), (1664.4, 323.7), (1664.4, 322.2), (1666.9, 322.2), (1666.9, 295.1), (1651.3, 295.1), (1651.3, 291.1), (1630.2, 291.1)],   # 5614, 8 m
    "twin_tw": [(1630.2, 326.7), (1658.8, 327.2), (1658.8, 326.2), (1662.8, 326.2), (1662.8, 323.7), (1664.4, 323.7), (1664.4, 322.2), (1666.9, 322.2), (1666.9, 295.1), (1651.3, 295.1), (1651.3, 295.6), (1647.8, 295.6), (1647.8, 299.1), (1635.2, 299.1), (1634.7, 299.6), (1630.2, 300.1)],   # 5665, 70 m
    "twin_core": [(1635.2, 322.2), (1663.9, 322.7), (1663.9, 304.1), (1635.2, 304.1)],   # 5674, 81 m
}

def _hx_dir(b): b = math.radians(b); return (math.sin(b), math.cos(b))

def _hx_vrect(E, N, axis, hx, hy):
    """Venue-frame (E, N) ring of a rect(hx, hy) centred at (E, N) with its x axis along compass bearing `axis`."""
    u, v = _hx_dir(axis), _hx_dir(axis - 90.0)
    return [(E + x * u[0] + y * v[0], N + x * u[1] + y * v[1]) for x, y in rect(hx, hy)]

def _hx_new(name, axis, parts, pad=1.5):
    """parts: rings in venue E/N. The hero's heading is `axis` (the building's own axis), its anchor the centre of the union bbox in that frame, the keep-out that bbox + pad.
    Returns the hero and the parts as CCW rings in the hero's local frame (x along axis, y left). Also sets the bay direction (_HX_WD) for that frame."""
    global _HX_WD
    u, v = _hx_dir(axis), _hx_dir(axis - 90.0); o = parts[0][0]
    loc = lambda p: ((p[0] - o[0]) * u[0] + (p[1] - o[1]) * u[1], (p[0] - o[0]) * v[0] + (p[1] - o[1]) * v[1])
    L = [[loc(p) for p in r] for r in parts]
    xs = [p[0] for r in L for p in r]; ys = [p[1] for r in L for p in r]
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    E, N = o[0] + cx * u[0] + cy * v[0], o[1] + cx * u[1] + cy * v[1]
    h = Hero(name, _HX_L0 + N / _HX_ML, _HX_O0 + E / _HX_MO, axis, (max(xs) - min(xs)) / 2 + pad, (max(ys) - min(ys)) / 2 + pad)
    W = _hx_dir(225.0); _HX_WD = (W[0] * u[0] + W[1] * u[1], W[0] * v[0] + W[1] * v[1])
    return h, [ccw([(x - cx, y - cy) for x, y in r]) for r in L]

def _hx_off(ring, d):
    """Offset a ring outward by d (negative = inset), mitred."""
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

def _hx_edges(ring, thr=-0.1, minlen=2.0):
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < minlen: continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if n[0] * _HX_WD[0] + n[1] * _HX_WD[1] < thr: continue
        out.append((a, b, L, t, n, i))
    return out

def _hx_hash(*v):
    x = 2166136261
    for i in v: x = ((x ^ (int(round(i * 7)) & 0xffff)) * 16777619) & 0xffffffff
    return (x >> 8) & 0xffff

def _hx_inside(ring, p):
    c = False
    for i in range(len(ring)):
        a, b = ring[i], ring[i - 1]
        if (a[1] > p[1]) != (b[1] > p[1]) and p[0] < (b[0] - a[0]) * (p[1] - a[1]) / (b[1] - a[1]) + a[0]: c = not c
    return c

def _hx_pole(ring):
    """A point inside the ring (centroid when it is inside, else the first of a bbox grid that is)."""
    c = centroid(ring)
    if _hx_inside(ring, c): return c
    xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
    for f in (0.5, 0.35, 0.65, 0.2, 0.8):
        for g in (0.5, 0.35, 0.65, 0.2, 0.8):
            p = (min(xs) + (max(xs) - min(xs)) * f, min(ys) + (max(ys) - min(ys)) * g)
            if _hx_inside(ring, p): return p
    return c

def _hx_piers(h, g, ring, z0, z1, bay, w, d, thr=-0.1, margin=0.2):
    for a, b, L, t, n, i in _hx_edges(ring, thr, 3.0):
        nb = max(1, int(round((L - 2 * margin) / bay)))
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for k in range(nb + 1):
            u = margin + (L - 2 * margin) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
            h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
            h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _hx_ledges(h, g, ring, z0, z1, every, thick, d, thr=-0.1):
    r = ccw(ring); off = _hx_off(r, d); n_ = len(r)
    for a, b, L, t, n, i in _hx_edges(r, thr, 3.0):
        oa, ob = off[i], off[(i + 1) % n_]
        z = z0 + every
        while z < z1 - 0.5:
            h.quad(g, (oa[0], oa[1], z), (ob[0], ob[1], z), (ob[0], ob[1], z + thick), (oa[0], oa[1], z + thick))
            h.quad(g, (a[0], a[1], z), (b[0], b[1], z), (ob[0], ob[1], z), (oa[0], oa[1], z))
            z += every

def _hx_ribbon(h, ring, z0, z1, fl, tones, seg, thr=-0.1, sill=0.9, head=0.8, inset=0.06):
    """Per floor, per `seg`-metre run on bay-facing walls: one window-band quad, tone seeded (tones = list of (group, weight))."""
    tot = sum(w for _, w in tones)
    for a, b, L, t, n, i in _hx_edges(ring, thr, 3.0):
        ns = max(1, int(round((L - 0.6) / (seg * 1.7))))
        P = lambda u, z: (a[0] + t[0] * u + n[0] * inset, a[1] + t[1] * u + n[1] * inset, z)
        z = z0
        while z + fl <= z1 + 1e-6:
            for k in range(ns):
                u0 = 0.3 + (L - 0.6) * k / ns; u1 = 0.3 + (L - 0.6) * (k + 1) / ns - 0.15
                r = _hx_hash(a[0] + u0, a[1], z) % tot; g = tones[-1][0]; acc = 0
                for gg, w in tones:
                    acc += w
                    if r < acc: g = gg; break
                h.quad(g, P(u0, z + sill), P(u1, z + sill), P(u1, z + fl - head), P(u0, z + fl - head))
            z += fl

_HX_RH = 1.8   # height of the rooftop plant above a roof cap

def _hx_mass(h, ring, H, base=0.0, lobby=7.0, fl=3.6, body="glass", ribbon=None, bay=3.2, pw=0.45, pd=0.35, pier="paint", led=None, seg=4.0, cornice="stone",
             crown_gap=1.0, thr=-0.1, ledge_every=1):
    """(lobby +) cornice + shaft + crown cornice, the top at exactly H; returns H. ribbon = tone list or None (body is already the window). base = z the mass stands on (0 = ground, skirt to SK)."""
    z0 = base
    if lobby > 0:
        h.prism("darkglass", ring, z0 if base > 0 else SK, z0 + lobby, top=False)
        _hx_piers(h, "stone", ring, z0, z0 + lobby, 4.5, 0.8, 0.45, thr)
        h.prism(cornice, _hx_off(ring, 0.5), z0 + lobby, z0 + lobby + 0.8, top=False)
        z0 += lobby + 0.8
    hs = H - crown_gap
    h.prism(body, ring, z0 if (lobby > 0 or base > 0) else SK, hs, top=False)
    if ribbon: _hx_ribbon(h, ring, z0, hs, fl, ribbon, seg, thr)
    if pw > 0: _hx_piers(h, pier, ring, z0, hs, bay, pw, pd, thr)
    if led: _hx_ledges(h, led[0], ring, z0, hs, fl * ledge_every, led[1], led[2], thr)
    h.prism(cornice, _hx_off(ring, 0.5), hs, H, top=False)
    return H

def _hx_roof(h, ring, z, plant=True):
    """Roof cap at z + rooftop plant, all within _HX_RH above it (no masts: the total height stays the real one)."""
    h.prism("roof", ring, z - 0.01, z, top=True)
    xs = [p[0] for p in ring]; ys = [p[1] for p in ring]; bx, by = max(xs) - min(xs), max(ys) - min(ys)
    c = _hx_pole(ring)
    if plant: h.obox("metal", c[0], c[1], 0.0, min(bx * 0.18, 6.0), min(by * 0.14, 3.5), z, z + _HX_RH)
    h.obox("concrete", c[0] + min(bx * 0.25, 9.0), c[1] - min(by * 0.1, 3.0), 0.0, 1.4, 1.2, z, z + 1.3)

def _hx_cap(h, ring, z, hgt, g="metal", plant=True):
    """A mechanical screen of height hgt on a roof, then the roof cap + plant on top (total hgt + _HX_RH)."""
    h.prism(g, ring, z, z + hgt, top=False)
    _hx_roof(h, ring, z + hgt, plant)

def _hx_tier(h, ring, z, hgt, g, pg="paint", piers=True, bay=3.6, w=0.5, d=0.35):
    """A setback tier (walls + its own flat top), piers on the bay-facing walls only."""
    h.prism(g, ring, z, z + hgt, top_g="roof")
    if piers: _hx_piers(h, pg, ring, z, z + hgt, bay, w, d)

# ---------------------------------------------------------------------------------------------------------------------------------------------------------------
def _hx_rise():
    # Rise: blue curtain-wall slab, the OSM 82x49 ring (notched NE corner), 93 m all in
    h, (s,) = _hx_new("Rise (Navy Broadway)", 90.0, [_HX_R["rise"]])
    s = _hx_off(s, -0.4)
    z = _hx_mass(h, s, 93.0 - 8.5, lobby=8.0, fl=3.6, body="glass", ribbon=[("glass", 8), ("darkglass", 3), ("window", 1)], bay=3.0, pw=0.4, pd=0.3, pier="paint", led=("paint", 0.35, 0.25), seg=6.0, ledge_every=2)
    r1 = _hx_off(s, -3.5); _hx_tier(h, r1, z, 4.5, "glass", bay=3.0, w=0.4, d=0.3)
    _hx_cap(h, _hx_off(s, -12.0), z + 4.5, 2.2)                                    # screen + roof + plant: 93.0

def _hx_navy():
    # Navy Region Southwest HQ: two mirrored east-west curved bars, each three butted strips stepping 74 / 71 / 30 m outward from the court (OSM 5670/5667/5653 south, 5671/5668/5654 north)
    h, ps = _hx_new("Navy Region Southwest HQ", 90.0, [_HX_R[k] for k in ("navS74", "navS71", "navS30", "navN74", "navN71", "navN30")])
    spec = [(74.0, 5.0), (71.0, 0.0), (30.0, 5.0), (74.0, 5.0), (71.0, 0.0), (30.0, 5.0)]
    for k, (p, (H, lob)) in enumerate(zip(ps, spec)):
        p = _hx_off(p, -0.15 * (k % 3))                                              # butted strips: keep their shared walls apart
        z = _hx_mass(h, p, H - _HX_RH, lobby=lob, fl=3.8 if H > 50 else 3.4, body="concrete", ribbon=[("darkglass", 6), ("window", 3)], bay=3.0, pw=0.7, pd=0.4, pier="stone",
                     led=("paint", 0.3, 0.3) if H > 50 else None, seg=2.7, crown_gap=1.2, cornice="stone")
        _hx_roof(h, p, z, plant=(H > 50))

def _hx_aep():
    # OSM 3156 (17 m) and 3158 (15 m), the low blocks abutting the west side, lose 20-41% of their footprint to a tower-only keep-out and were deleted at runtime without a
    # replacement: they join the keep-out (bbox) here and are rebuilt as plain bay-glazed blocks.
    h, (r, b1, b2) = _hx_new("Advanced Equities Plaza", 89.0, [_HX_R["aep"], [(1211.6, 712.6), (1220.2, 715.7), (1220.7, 700.6), (1212.6, 699.6)], [(1212.1, 683.0), (1212.6, 699.6), (1220.7, 700.6), (1226.7, 683.0)]])
    for _lr, _hh in ((b1, 16.6), (b2, 14.8)):
        h.prism("precast", _lr, SK, _hh, top_g="roof")
        for a, b, L, t, n, i in _hx_edges(_lr, thr=0.2, minlen=3.0):
            for zz in (4.0, 8.5, 13.0):
                if zz < _hh - 1.0:
                    h.quad("darkglass", (a[0] + n[0] * 0.05 + t[0] * 0.8, a[1] + n[1] * 0.05 + t[1] * 0.8, zz), (b[0] + n[0] * 0.05 - t[0] * 0.8, b[1] + n[1] * 0.05 - t[1] * 0.8, zz), (b[0] + n[0] * 0.05 - t[0] * 0.8, b[1] + n[1] * 0.05 - t[1] * 0.8, zz + 2.0), (a[0] + n[0] * 0.05 + t[0] * 0.8, a[1] + n[1] * 0.05 + t[1] * 0.8, zz + 2.0))
    r = _hx_off(r, -0.4)
    z = _hx_mass(h, r, 126.0 - 13.6, lobby=10.0, fl=3.8, body="darkglass", ribbon=[("glass", 6), ("darkglass", 5)], bay=4.2, pw=1.0, pd=0.55, pier="stone", led=("stone", 0.5, 0.4), seg=4.2, crown_gap=1.5, ledge_every=3)
    c = centroid(r)
    r1 = scale(r, 0.86, c); _hx_tier(h, r1, z, 5.0, "darkglass", "stone", bay=4.2, w=0.9, d=0.4)
    z += 5.0; h.prism("stone", _hx_off(r1, 0.4), z, z + 0.8, top=False); z += 0.8
    _hx_cap(h, scale(r, 0.62, c), z, 6.0, "stone")                                  # 126.0

def _hx_vida():
    h, (r,) = _hx_new("Vida", 90.0, [_HX_R["vida"]])
    r = _hx_off(r, -0.4)
    z = _hx_mass(h, r, 37.0 - 3.2 - _HX_RH, lobby=5.5, fl=3.0, body="stucco", ribbon=[("window", 5), ("darkglass", 3), ("glass", 3)], bay=4.0, pw=0.5, pd=0.4, pier="paint", led=("paint", 0.4, 0.6), seg=4.0, crown_gap=0.9)
    r1 = _hx_off(r, -3.0); _hx_tier(h, r1, z, 3.2, "stucco", bay=4.0, w=0.4, d=0.3)
    _hx_roof(h, r1, z + 3.2)                                                        # 37.0

def _hx_core():
    h, (r,) = _hx_new("Core", 0.0, [_HX_R["core"]], pad=0.5)
    r = _hx_off(r, -0.4)
    z = _hx_mass(h, r, 26.0 - 2.0 - _HX_RH, lobby=6.0, fl=3.8, body="glass", ribbon=[("glass", 6), ("darkglass", 3)], bay=2.4, pw=0.3, pd=0.2, pier="paint", led=("darkglass", 0.9, 0.12), seg=4.8, cornice="paint", crown_gap=1.0)
    r1 = _hx_off(r, -2.5); h.prism("paint", r1, z, z + 2.0, top=False)
    _hx_roof(h, r1, z + 2.0)                                                        # 26.0

def _hx_courthouse():
    # Carter & Keep Courthouse: the 102 m tower (OSM 4298, axis 175) standing in its 37.5 m podium (OSM 3168, with the rotunda lobe to the south)
    h, (t, pod) = _hx_new("Carter & Keep Courthouse", 175.0, [_HX_R["court"], _HX_R["court_pod"]])
    pod = _hx_off(pod, -0.3); t = _hx_off(t, -0.9)
    zp = _hx_mass(h, pod, 37.5, lobby=7.0, fl=4.2, body="stone", ribbon=[("darkglass", 6), ("window", 2)], bay=4.2, pw=0.8, pd=0.5, pier="precast", seg=2.8, crown_gap=1.0, cornice="precast")
    h.prism("roof", pod, zp - 0.01, zp, top=True)                                   # the tower stands inside the podium outline, so it starts on the podium roof
    z = _hx_mass(h, t, 102.0 - 5.0 - _HX_RH, base=zp, lobby=0.0, fl=4.2, body="precast", ribbon=[("darkglass", 6), ("window", 2)], bay=4.2, pw=1.3, pd=0.6, pier="stone", led=("stone", 0.6, 0.35), seg=2.8, crown_gap=1.4, cornice="stone", ledge_every=4)
    r1 = _hx_off(t, -3.0); _hx_tier(h, r1, z, 5.0, "stone", "precast", bay=4.2, w=0.9, d=0.4)
    _hx_roof(h, r1, z + 5.0)                                                        # 102.0

def _hx_cityfront():
    # CityFront Terrace: the true OSM outline (a courtyard / L-U shape, 44 m); stucco with terracotta cornice
    h, (r,) = _hx_new("CityFront Terrace", 88.0, [_HX_R["cityfront"]])
    r = _hx_off(r, -0.3)
    z = _hx_mass(h, r, 44.0 - 0.8 - _HX_RH, lobby=5.0, fl=3.0, body="stucco", ribbon=[("window", 5), ("darkglass", 3), ("glass", 2)], bay=4.2, pw=0.5, pd=0.4, pier="paint", led=("paint", 0.4, 0.8), seg=4.2, crown_gap=0.9, cornice="terracotta")
    h.prism("terracotta", _hx_off(r, 0.4), z, z + 0.8, top=False)
    _hx_roof(h, r, z + 0.8)                                                         # 44.0

def _hx_att():
    h, (r,) = _hx_new("AT&T / Pacific Bell Building", 44.0, [_HX_R["att"]])
    r = _hx_off(r, -0.4)
    z = _hx_mass(h, r, 107.0 - 4.5 - 2.2 - _HX_RH, lobby=8.0, fl=3.9, body="glass", ribbon=[("glass", 5), ("darkglass", 4)], bay=3.6, pw=1.3, pd=0.7, pier="precast", led=("precast", 0.9, 0.5), seg=3.6, crown_gap=1.6, cornice="precast", ledge_every=2)
    c = centroid(r); _hx_tier(h, scale(r, 0.78, c), z, 4.5, "precast", "stone", bay=3.6, w=0.9, d=0.4)
    z += 4.5; _hx_cap(h, scale(r, 0.6, c), z, 2.2, "metal", plant=False)            # 107.0

def _hx_ralphs_tower(h, tw, core, base, H, Hc, lob):
    z = _hx_mass(h, tw, H, base=base, lobby=lob, fl=3.1, body="precast", ribbon=[("window", 5), ("darkglass", 3), ("glass", 3)], bay=3.8, pw=0.5, pd=0.4, pier="paint", led=("paint", 0.4, 0.6), seg=3.8, crown_gap=0.9)
    h.prism("roof", tw, z - 0.01, z, top=True)
    zz = _hx_mass(h, core, Hc - _HX_RH, base=z, lobby=0.0, fl=3.1, body="precast", ribbon=[("window", 5), ("darkglass", 3)], bay=3.8, pw=0.5, pd=0.4, pier="paint", seg=3.8, crown_gap=0.8)
    _hx_roof(h, core, zz)

def _hx_ralphs_pod(h, pod):
    pod = _hx_off(pod, -0.3)
    z = _hx_mass(h, pod, 8.0, lobby=4.0, fl=3.2, body="concrete", ribbon=[("window", 5), ("darkglass", 3)], bay=4.0, pw=0.4, pd=0.3, pier="paint", seg=4.0, crown_gap=0.8, cornice="stone")
    h.prism("roof", pod, z - 0.01, z, top=True)

def _hx_ralphs():
    # Ralphs: one tower (37x32 to 70 m, 31x21 core to 81 m) on a 59x32 podium at 8 m (OSM 5616 / 5666 / 5675), plus the twin 56 m south (OSM 5614 podium / 5665 / 5674)
    h, (pod, tw, core) = _hx_new("Ralphs podium towers", 90.0, [_HX_R["ralphs_pod"], _HX_R["ralphs_tw"], _HX_R["ralphs_core"]])
    _hx_ralphs_pod(h, pod)
    _hx_ralphs_tower(h, _hx_off(tw, -1.0), _hx_off(core, -0.4), 8.0, 70.0, 81.0, 0.0)
    h2, (pod2, tw2, core2) = _hx_new("Ralphs twin tower", 90.0, [_HX_R["twin_pod"], _HX_R["twin_tw"], _HX_R["twin_core"]])
    _hx_ralphs_pod(h2, pod2)
    _hx_ralphs_tower(h2, _hx_off(tw2, -1.0), _hx_off(core2, -0.4), 8.0, 70.0, 81.0, 0.0)

def _hx_koll():
    h, (r,) = _hx_new("Koll Center", 46.0, [_HX_R["koll"]])
    r = _hx_off(r, -0.4)
    z = _hx_mass(h, r, 78.0 - 2.2 - _HX_RH, lobby=8.0, fl=3.8, body="glass", ribbon=[("glass", 6), ("darkglass", 3)], bay=3.8, pw=0.8, pd=0.45, pier="stone", led=("stone", 0.7, 0.4), seg=3.8, crown_gap=1.2, ledge_every=2)
    _hx_cap(h, _hx_off(r, -6.0), z, 2.2, "metal", plant=False)                       # 78.0

def _hx_mcc():
    # Metropolitan Correctional Center: a triangular tower, 77 m, narrow slit windows; sits in the OSM 31x30 box (E1490 N548)
    cx, cy = 1490.2, 547.8
    h, (t,) = _hx_new("Metropolitan Correctional Center", 90.0, [[(cx - 15.2, cy - 14.2), (cx + 15.2, cy - 14.2), (cx, cy + 14.2)]], pad=1.0)
    h.prism("stone", t, SK, 77.0 - 3.0 - _HX_RH, top=False)
    for a, b, L, tt, n, i in _hx_edges(t, -0.2, 4.0):                                # slit windows on the bay-facing walls only
        ns = max(2, int(L / 2.6))
        for k in range(ns):
            u = 1.2 + (L - 2.4) * k / (ns - 1)
            for z in range(6, 70, 9):
                P = lambda uu, zz: (a[0] + tt[0] * uu + n[0] * 0.06, a[1] + tt[1] * uu + n[1] * 0.06, zz)
                h.quad("darkglass", P(u - 0.25, z), P(u + 0.25, z), P(u + 0.25, z + 6.5), P(u - 0.25, z + 6.5))
    for z in range(18, 72, 18): h.prism("concrete", _hx_off(t, 0.3), z, z + 0.5, top=False)
    zc = 77.0 - 3.0 - _HX_RH
    h.prism("concrete", _hx_off(t, 0.5), zc, zc + 3.0, top=False)
    _hx_roof(h, scale(t, 0.55, centroid(t)), 77.0 - _HX_RH, plant=False)             # 77.0

for _f in (_hx_rise, _hx_navy, _hx_aep, _hx_vida, _hx_core, _hx_courthouse, _hx_cityfront, _hx_att, _hx_ralphs, _hx_koll, _hx_mcc): _f()

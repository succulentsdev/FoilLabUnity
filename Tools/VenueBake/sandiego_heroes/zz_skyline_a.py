# zz_skyline_a.py: bespoke West-downtown mid-skyline heroes replacing the generic hero_A_b01_b08.py boxes (same names, anchors, heights, keep-outs).
#   Advanced Equities Plaza (655 W Broadway, now First Allied Plaza), Koll Center (501 W Broadway), Rise (Navy Broadway), Vida, Carter & Keep US Courthouse
#   (Richard Meier, 2013), AT&T / Pacific Bell Building (101 W Broadway), CityFront Terrace.
# Placement: _zzA_new repeats hero_A's anchor maths (OSM ring union bbox centre, building axis as heading), so the registration and keep-out are unchanged; the geometry
# itself is drawn on cleaned footprints. Detail is on the bay (SW) faces only. Self-contained: only Hero + the main script's ring helpers (ccw/scale/centroid/SK).

_zzA_L0, _zzA_O0 = 32.709, -117.182
_zzA_ML = 6371000.0 * math.pi / 180; _zzA_MO = _zzA_ML * math.cos(math.radians(_zzA_L0))
_zzA_BD = (-0.707, -0.707)   # toward the bay, in the current hero's local frame

_ZZA_REPLACE = ("Advanced Equities Plaza", "Koll Center", "Rise (Navy Broadway)", "Vida", "Carter & Keep Courthouse", "AT&T / Pacific Bell Building", "CityFront Terrace")
heroes[:] = [_h for _h in heroes if _h.name not in _ZZA_REPLACE]

_ZZA_R = {   # OSM footprints (venue E/N) of the buildings replaced: used only to register the hero and size its keep-out
    "rise": [(920.5, 612.3), (1002.3, 612.3), (1002.8, 575.1), (991.3, 575.6), (991.3, 563.1), (921.0, 563.1)],
    "aep": [(1244.8, 683.5), (1226.7, 683.0), (1220.7, 700.6), (1220.2, 715.7), (1232.7, 719.7), (1251.8, 719.7), (1275.4, 716.7), (1275.4, 703.6), (1271.9, 683.5)],
    "aep_b1": [(1211.6, 712.6), (1220.2, 715.7), (1220.7, 700.6), (1212.6, 699.6)],
    "aep_b2": [(1212.1, 683.0), (1212.6, 699.6), (1220.7, 700.6), (1226.7, 683.0)],
    "vida": [(918.5, 335.7), (921.0, 355.8), (920.5, 376.9), (999.3, 376.4), (999.3, 359.3), (1002.8, 359.3), (1003.3, 335.2)],
    "court": [(1484.2, 720.2), (1488.2, 720.2), (1488.2, 715.7), (1491.7, 715.7), (1491.7, 719.2), (1493.2, 719.2), (1493.2, 666.0), (1498.2, 666.0), (1498.7, 650.9), (1493.7, 650.9), (1493.7, 644.4), (1490.2, 644.4), (1490.2, 633.4), (1485.7, 633.4), (1485.7, 640.4), (1476.6, 640.4), (1476.6, 638.9), (1478.6, 638.9), (1478.6, 637.9), (1470.1, 637.9), (1469.6, 671.0), (1465.6, 671.0), (1465.1, 729.2), (1469.1, 729.2), (1469.1, 728.2), (1471.6, 728.2), (1471.6, 724.7), (1484.2, 725.2)],
    "court_pod": [(1465.6, 724.7), (1465.1, 729.2), (1469.1, 729.2), (1469.1, 728.2), (1471.6, 728.2), (1471.6, 724.7), (1484.2, 725.2), (1484.2, 720.2), (1488.2, 720.2), (1488.2, 715.7), (1491.7, 715.7), (1491.7, 719.2), (1493.2, 719.2), (1493.2, 666.0), (1498.2, 666.0), (1498.2, 654.4), (1505.2, 654.4), (1504.2, 644.4), (1508.3, 644.4), (1508.3, 646.9), (1508.8, 646.9), (1509.3, 642.4), (1511.8, 643.4), (1513.3, 628.8), (1512.3, 625.3), (1510.8, 623.8), (1507.8, 622.8), (1505.2, 621.8), (1497.2, 621.8), (1486.7, 625.3), (1487.2, 626.8), (1488.7, 625.8), (1490.2, 633.4), (1485.7, 633.4), (1485.7, 640.4), (1476.6, 640.4), (1476.6, 638.9), (1478.6, 638.9), (1478.6, 637.9), (1470.1, 637.9), (1469.6, 671.0), (1465.6, 671.0)],
    "cityfront": [(1383.8, 255.9), (1395.8, 255.9), (1395.8, 253.9), (1422.4, 253.9), (1422.4, 255.9), (1436.0, 255.9), (1436.0, 252.9), (1440.5, 247.4), (1443.5, 246.9), (1445.0, 248.9), (1454.1, 248.9), (1456.1, 247.4), (1458.1, 247.4), (1464.1, 252.9), (1464.1, 255.9), (1477.1, 255.4), (1477.1, 253.9), (1498.2, 253.9), (1498.7, 259.9), (1521.8, 259.9), (1521.3, 208.8), (1498.7, 209.3), (1499.2, 242.9), (1474.6, 243.4), (1474.6, 201.2), (1476.6, 201.2), (1476.1, 189.7), (1463.1, 189.7), (1463.1, 193.2), (1456.6, 193.2), (1452.5, 197.2), (1452.5, 202.7), (1454.6, 204.7), (1454.6, 221.3), (1450.5, 225.3), (1441.0, 225.3), (1439.5, 223.8), (1434.0, 223.3), (1430.0, 227.3), (1430.5, 233.3), (1398.8, 233.3), (1396.8, 231.8), (1391.3, 231.8), (1387.3, 235.9), (1387.3, 241.9), (1383.3, 241.9)],
    "att": [(1672.9, 703.1), (1679.9, 695.6), (1680.9, 667.5), (1655.8, 640.9), (1646.3, 641.4), (1637.8, 650.4), (1637.3, 676.0), (1662.8, 702.1)],
    "koll": [(1305.5, 691.6), (1309.5, 691.6), (1309.5, 694.1), (1333.6, 718.2), (1335.6, 718.2), (1336.1, 721.2), (1359.2, 721.7), (1359.2, 698.1), (1355.7, 698.1), (1355.7, 695.6), (1331.6, 671.5), (1329.6, 671.5), (1329.6, 668.5), (1306.0, 668.5)],
}

def _zzA_dir(b): b = math.radians(b); return (math.sin(b), math.cos(b))

def _zzA_new(name, axis, parts, pad=1.5):
    """Hero registered exactly like hero_A's _hx_new (heading = building axis, anchor = bbox centre of the OSM rings in that frame, keep-out = bbox + pad). Sets the bay direction."""
    global _zzA_BD
    u, v = _zzA_dir(axis), _zzA_dir(axis - 90.0); o = parts[0][0]
    loc = lambda p: ((p[0] - o[0]) * u[0] + (p[1] - o[1]) * u[1], (p[0] - o[0]) * v[0] + (p[1] - o[1]) * v[1])
    L = [[loc(p) for p in r] for r in parts]
    xs = [p[0] for r in L for p in r]; ys = [p[1] for r in L for p in r]
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    E, N = o[0] + cx * u[0] + cy * v[0], o[1] + cx * u[1] + cy * v[1]
    h = Hero(name, _zzA_L0 + N / _zzA_ML, _zzA_O0 + E / _zzA_MO, axis, (max(xs) - min(xs)) / 2 + pad, (max(ys) - min(ys)) / 2 + pad)
    W = _zzA_dir(225.0); _zzA_BD = (W[0] * u[0] + W[1] * u[1], W[0] * v[0] + W[1] * v[1])
    return h

def _zzA_off(ring, d):
    """Mitred offset of a ring by d (outward positive)."""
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

def _zzA_fillet(ring, r, n=5, which=None):
    """Round the corners (all, or the listed indices of the CCW ring) with quadratic arcs."""
    ring = ccw(ring); N = len(ring); out = []
    for i, p in enumerate(ring):
        if which is not None and i not in which: out.append(p); continue
        a, b = ring[i - 1], ring[(i + 1) % N]
        da, db = math.hypot(a[0] - p[0], a[1] - p[1]), math.hypot(b[0] - p[0], b[1] - p[1])
        rr = min(r, da * 0.45, db * 0.45)
        p1 = (p[0] + (a[0] - p[0]) / da * rr, p[1] + (a[1] - p[1]) / da * rr); p2 = (p[0] + (b[0] - p[0]) / db * rr, p[1] + (b[1] - p[1]) / db * rr)
        for k in range(n + 1):
            t = k / n; s = 1 - t
            out.append((s * s * p1[0] + 2 * s * t * p[0] + t * t * p2[0], s * s * p1[1] + 2 * s * t * p[1] + t * t * p2[1]))
    return out

def _zzA_edges(ring, thr=-0.15, minlen=2.0):
    """Bay-facing edges of a CCW ring: (a, b, L, t, n)."""
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < minlen: continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if n[0] * _zzA_BD[0] + n[1] * _zzA_BD[1] < thr: continue
        out.append((a, b, L, t, n))
    return out

def _zzA_cbox(h, g, p, skip=()):
    """Convex 8-corner solid (p[0:4] bottom ring, p[4:8] top ring over the same corners); faces wound outward. skip names: back front left right bottom top."""
    c = [sum(q[k] for q in p) / 8 for k in range(3)]
    faces = {"bottom": (0, 1, 2, 3), "top": (4, 5, 6, 7), "back": (0, 1, 5, 4), "front": (3, 2, 6, 7), "left": (0, 3, 7, 4), "right": (1, 2, 6, 5)}
    for nm, ix in faces.items():
        if nm in skip: continue
        f = [p[i] for i in ix]; n = [0.0, 0.0, 0.0]
        for i in range(4):
            a, b = f[i], f[(i + 1) % 4]
            n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
        m = [sum(q[k] for q in f) / 4 for k in range(3)]
        h.poly(g, f if sum(n[k] * (m[k] - c[k]) for k in range(3)) >= 0 else f[::-1])

def _zzA_wbox(h, g, E, u0, u1, d0, d1, z0, z1, skip=("back",), z1b=None):
    """Box proud of an edge frame E = (a, t, n): u along the edge, d outward (d0..d1), z0..z1 (z1b = top height at u1, for a sloped top)."""
    a, t, n = E; z1b = z1 if z1b is None else z1b
    P = lambda u, d, z: (a[0] + t[0] * u + n[0] * d, a[1] + t[1] * u + n[1] * d, z)
    _zzA_cbox(h, g, [P(u0, d0, z0), P(u1, d0, z0), P(u1, d1, z0), P(u0, d1, z0), P(u0, d0, z1), P(u1, d0, z1b), P(u1, d1, z1b), P(u0, d1, z1)], skip)

def _zzA_fins(h, g, ring, z0, z1, pitch, w, d, thr=-0.15, margin=0.4, minlen=3.0, skip=("back", "bottom")):
    for a, b, L, t, n in _zzA_edges(ring, thr, minlen):
        nb = max(1, int(round((L - 2 * margin) / pitch)))
        for k in range(nb + 1):
            u = margin + (L - 2 * margin) * k / nb
            _zzA_wbox(h, g, (a, t, n), u - w / 2, u + w / 2, 0.0, d, z0, z1, skip)

def _zzA_bands(h, g, ring, z0, z1, every, hgt, d, thr=-0.15, skip=("back",), first=0.0):
    z = z0 + first
    while z + hgt <= z1 + 1e-6:
        for a, b, L, t, n in _zzA_edges(ring, thr, 3.0): _zzA_wbox(h, g, (a, t, n), 0.0, L, 0.0, d, z, z + hgt, skip)
        z += every

def _zzA_mull(h, ring, z0, z1, pitch, thr=-0.15, g="metal", w=0.2, d=0.16): _zzA_fins(h, g, ring, z0, z1, pitch, w, d, thr, margin=0.5, minlen=3.0)

def _zzA_post(h, g, p, r, z0, z1, ang=0.0): h.obox(g, p[0], p[1], ang, r, r, z0, z1)

def _zzA_hash(*v):
    x = 2166136261
    for i in v: x = ((x ^ (int(round(i * 7)) & 0xffff)) * 16777619) & 0xffffffff
    return (x >> 8) & 0xffff

def _zzA_roof(h, ring, z, plant=1.8, k=0.18):
    """Roof cap at z + a mechanical box; stays within `plant` above z."""
    h.prism("roof", ring, z - 0.02, z, top=True)
    if plant > 0:
        c = centroid(ring); xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
        h.obox("metal", c[0], c[1], 0.0, min((max(xs) - min(xs)) * k, 7.0), min((max(ys) - min(ys)) * k * 0.8, 4.0), z, z + plant)

def _zzA_slab(h, g, ring, z0, z1, top=True):
    """A flat ledge: the ring extruded, capped both sides (a cornice or canopy)."""
    h.prism(g, ring, z0, z1, top=top, bottom=True)

# ---------------------------------------------------------------------------------------------------------------------------------------------------------------
def _zzA_rise():
    # Rise (Navy Broadway block): modelled as a 93 m blue-green glass slab on a darkglass base, rounded bay corner, floor-by-floor metal spandrels with deep vertical fins on the bay faces,
    # two setbacks and an open crown frame (identity uncertain: a new Manchester Pacific Gateway-era office/residential tower, so a believable design).
    h = _zzA_new("Rise (Navy Broadway)", 90.0, [_ZZA_R["rise"]])
    base = [(-40.6, -24.6), (29.6, -24.6), (29.6, -12.3), (41.0, -12.3), (41.0, 24.6), (-41.0, 24.6)]
    r0 = _zzA_fillet(base, 9.0, 6, which=(0,))
    r0 = _zzA_off(r0, -0.3)
    # podium: 8 m darkglass base with stone piers and a deep slab
    h.prism("darkglass", r0, SK, 8.0, top=False)
    _zzA_fins(h, "stone", r0, 0.0, 8.0, 5.0, 1.0, 0.7)
    _zzA_slab(h, "concrete", _zzA_off(r0, 0.9), 8.0, 9.2)
    z = 9.2
    # shaft 1: full plan to 62 m, 3.7 m floors
    h.prism("glass", r0, z, 62.0, top=False)
    _zzA_bands(h, "metal", r0, z, 62.0, 3.7, 0.55, 0.22, first=2.6)
    _zzA_fins(h, "metal", r0, z, 62.0, 6.0, 0.35, 0.55)
    _zzA_mull(h, r0, z, 62.0, 2.0)
    _zzA_slab(h, "concrete", _zzA_off(r0, 0.5), 62.0, 62.8)
    # shaft 2: inset 5 m on the bay sides (a broad tier)
    t1 = _zzA_off(r0, -5.0)
    h.prism("glass", t1, 62.8, 82.0, top=False)
    _zzA_bands(h, "metal", t1, 62.8, 82.0, 3.7, 0.55, 0.22, first=2.0)
    _zzA_fins(h, "metal", t1, 62.8, 82.0, 6.0, 0.35, 0.55)
    _zzA_mull(h, t1, 62.8, 82.0, 2.0)
    _zzA_slab(h, "concrete", _zzA_off(t1, 0.5), 82.0, 82.8)
    # crown: darkglass mechanical floor in a metal frame, open fins, flat roof
    t2 = _zzA_off(r0, -10.5)
    h.prism("darkglass", t2, 82.8, 91.0, top=False)
    _zzA_fins(h, "metal", t2, 82.8, 91.0, 3.2, 0.5, 0.9)
    _zzA_slab(h, "metal", _zzA_off(t2, 0.7), 91.0, 92.2)
    _zzA_roof(h, _zzA_off(t2, 0.7), 93.0, plant=0.8)
    h.prism("roof", _zzA_off(t2, 0.7), 92.2, 93.0, top=True)

def _zzA_aep():
    # 655 W Broadway, 23 floors / 126 m (Carrier Johnson, 2005, later First Allied Plaza): postmodern tower. Tall stone arcade base, glass shaft framed by precast corner piers and
    # belt courses, then a stepped crown with a hip-roofed lantern. The two low west blocks (OSM 3156/3158) are rebuilt as bay-glazed blocks as before.
    h = _zzA_new("Advanced Equities Plaza", 89.0, [_ZZA_R["aep"], _ZZA_R["aep_b1"], _ZZA_R["aep_b2"]])
    plan = [(-17.3, -18.2), (27.9, -18.4), (31.7, 1.6), (31.9, 14.7), (8.4, 18.1), (-10.7, 18.4), (-23.3, 14.7), (-23.0, -0.4)]
    # the two low west blocks, in this hero frame
    for lr, hh in (([(-31.9, 11.7), (-23.3, 14.7), (-23.0, -0.4), (-31.1, -1.3)], 16.6), ([(-31.9, -17.9), (-31.1, -1.3), (-23.0, -0.4), (-17.3, -18.2)], 14.8)):
        h.prism("precast", lr, SK, hh, top_g="roof")
        for a, b, L, t, n in _zzA_edges(lr, 0.2, 3.0):
            for zz in (4.0, 8.5, 12.8):
                if zz < hh - 1.0: _zzA_wbox(h, "darkglass", (a, t, n), 0.8, L - 0.8, 0.0, 0.08, zz, zz + 2.0, ("back", "bottom", "top", "left", "right"))
    r = _zzA_off(plan, -0.3)
    # base: 8 m stone arcade, darkglass loggia + squat piers, heavy cornice
    h.prism("stone", r, SK, 10.0, top=False)
    for a, b, L, t, n in _zzA_edges(r, -0.15, 3.0):
        nb = max(1, int(round((L - 1.0) / 4.4)))
        for k in range(nb):
            u0 = 0.5 + (L - 1.0) * k / nb + 0.7; u1 = 0.5 + (L - 1.0) * (k + 1) / nb - 0.7
            _zzA_wbox(h, "darkglass", (a, t, n), u0, u1, 0.0, 0.1, 0.0, 7.4, ("back", "bottom", "left", "right", "top"))
    _zzA_slab(h, "precast", _zzA_off(r, 0.9), 10.0, 11.4)
    z = 11.4
    # shaft: glass between precast corner piers and 3 belt courses
    h.prism("glass", r, z, 98.0, top=False)
    _zzA_fins(h, "precast", r, z, 98.0, 8.8, 1.2, 0.8)
    for zb in (36.0, 62.0, 86.0):
        _zzA_slab(h, "precast", _zzA_off(r, 0.55), zb, zb + 1.6)
    _zzA_mull(h, r, z, 98.0, 2.2)
    _zzA_bands(h, "darkglass", r, z, 98.0, 4.1, 0.9, 0.1, first=3.0)
    for i, p in enumerate(r):
        if p[0] * _zzA_BD[0] + p[1] * _zzA_BD[1] > -4.0:
            _zzA_post(h, "precast", (p[0] - 0.0, p[1] - 0.0), 1.5, z, 98.0)
    # setback crown
    c = centroid(r); r1 = scale(r, 0.84, c)
    _zzA_slab(h, "precast", _zzA_off(r, 0.6), 98.0, 99.4)
    h.prism("precast", r1, 99.4, 110.0, top=False)
    _zzA_fins(h, "stone", r1, 99.4, 110.0, 4.8, 0.9, 0.5)
    h.prism("darkglass", scale(r, 0.835, c), 103.0, 109.0, top=False)
    _zzA_slab(h, "stone", _zzA_off(r1, 0.5), 110.0, 111.4)
    r2 = scale(r, 0.58, c)
    h.prism("glass", r2, 111.4, 119.0, top=False)
    _zzA_fins(h, "metal", r2, 111.4, 119.0, 4.0, 0.5, 0.4)
    _zzA_slab(h, "metal", _zzA_off(r2, 0.5), 119.0, 119.8)
    h.pyramid("steel", scale(r2, 1.0, c), 119.8, 126.0)

def _zzA_vida():
    # Vida: 37 m (about 10 floors) residential/hotel mid-rise on Pacific Hwy side of the Navy Broadway blocks (design assumed): warm stucco, a two-storey stone-and-glass base,
    # a stagger of balconies (white slabs + dark glass rails) on the bay faces, a recessed top floor and a rooftop pergola.
    h = _zzA_new("Vida", 90.0, [_ZZA_R["vida"]])
    ring = _zzA_off([(-42.2, -20.5), (42.2, -20.5), (42.2, 3.3), (38.4, 3.3), (38.4, 20.5), (-40.4, 20.5)], -0.3)
    h.prism("darkglass", ring, SK, 5.6, top=False)
    _zzA_fins(h, "stone", ring, 0.0, 5.6, 4.2, 0.9, 0.5)
    _zzA_slab(h, "stone", _zzA_off(ring, 0.5), 5.6, 6.6)
    h.prism("stucco", ring, 6.6, 32.0, top=False)
    fl = 3.2
    for a, b, L, t, n in _zzA_edges(ring, -0.15, 5.0):
        nb = max(1, int(round((L - 2.0) / 4.2)))
        for fi in range(8):
            zf = 6.6 + fi * fl
            for k in range(nb):
                if (_zzA_hash(a[0], k, fi) % 9) == 0 and fi > 0: continue
                u0 = 1.0 + (L - 2.0) * k / nb + 0.35; u1 = 1.0 + (L - 2.0) * (k + 1) / nb - 0.35
                _zzA_wbox(h, "darkglass", (a, t, n), u0 + 0.3, u1 - 0.3, 0.0, 0.07, zf + 0.5, zf + fl - 0.3, ("back", "bottom", "left", "right", "top"))   # glazing behind
                _zzA_wbox(h, "paint", (a, t, n), u0, u1, 0.0, 1.5, zf + 0.0, zf + 0.22, ("back",))                                               # slab
                _zzA_wbox(h, "darkglass", (a, t, n), u0, u1, 1.4, 1.5, zf + 0.22, zf + 1.2, ("back", "bottom", "top"))                           # rail front
    _zzA_slab(h, "paint", _zzA_off(ring, 0.5), 32.0, 33.0)
    t1 = _zzA_off(ring, -3.0)
    h.prism("glass", t1, 33.0, 36.0, top=False)
    _zzA_fins(h, "paint", t1, 33.0, 36.0, 4.2, 0.35, 0.25)
    _zzA_slab(h, "paint", _zzA_off(t1, 0.8), 36.0, 36.6)
    _zzA_roof(h, _zzA_off(t1, 0.8), 36.6, plant=0.4)
    for a, b, L, t, n in _zzA_edges(t1, -0.15, 5.0):   # rooftop pergola posts
        for k in range(4): h.obox("metal", a[0] + t[0] * (L * (k + 1) / 5), a[1] + t[1] * (L * (k + 1) / 5), 0.0, 0.2, 0.2, 36.6, 37.0)

def _zzA_courthouse():
    # James M. Carter and Judith N. Keep US Courthouse (Richard Meier & Partners, 2013, 16 floors): a long cream terracotta-and-glass slab tower above a transparent glass base
    # that is capped by a huge flat cantilevered canopy on slim columns. The tower's glass is shaded by layered precast/terracotta louvers (horizontal blades + vertical fins) on
    # the bay (west + south-end) faces and the south end is a solid terracotta stair wall. The stepped heights (102 m west block, lower east wing) are assumed.
    h = _zzA_new("Carter & Keep Courthouse", 175.0, [_ZZA_R["court"], _ZZA_R["court_pod"]])
    pod = [(-55.0, -17.3), (3.0, -21.9), (36.1, -20.3), (35.0, -4.6), (49.8, -2.8), (50.1, -4.9), (54.5, 5.3), (55.0, 13.0), (54.0, 19.0), (49.0, 21.9), (34.3, 21.7), (35.0, 19.0), (22.8, 16.1), (22.2, 9.1), (10.6, 10.1), (10.2, 5.1), (-42.8, 9.8), (-43.0, 8.3), (-49.6, 1.3)]
    pod = _zzA_off(pod, -0.4)
    gl = _zzA_off(pod, -6.0)                         # the glass base, set back under the canopy
    ZC = 16.0
    h.prism("glass", gl, SK, ZC, top=False)
    _zzA_bands(h, "metal", gl, 0.0, ZC, 4.0, 0.35, 0.18, thr=-0.3, first=3.5)
    _zzA_fins(h, "metal", gl, 0.0, ZC, 3.0, 0.3, 0.3, thr=-0.3)
    # canopy: thick roof slab out to the OSM podium edge + slim steel columns along the bay edges
    _zzA_slab(h, "paint", pod, ZC, ZC + 1.2)
    _zzA_slab(h, "darkglass", _zzA_off(pod, -0.2), ZC - 0.7, ZC)
    h.prism("roof", pod, ZC + 1.15, ZC + 1.2, top=True)
    for a, b, L, t, n in _zzA_edges(pod, 0.0, 6.0):
        nb = max(1, int(round(L / 8.0)))
        for k in range(nb + 1):
            u = 1.2 + (L - 2.4) * k / nb
            _zzA_post(h, "steel", (a[0] + t[0] * u - n[0] * 1.3, a[1] + t[1] * u - n[1] * 1.3), 0.32, 0.0, ZC)
    # tower: west block to 102 m and a lower east wing to 84 m, on the podium roof
    zt = ZC + 1.2
    tw = [(-50.0, -16.5), (14.0, -16.5), (14.0, 7.0), (-50.0, 7.0)]
    te = [(14.0, -16.5), (34.0, -16.5), (34.0, 7.0), (14.0, 7.0)]
    for ring, H in ((tw, 102.0), (te, 84.0)):
        ring = _zzA_off(ring, -0.0)
        zr = H - 3.0
        h.prism("glass", ring, zt, zr, top=False)
        _zzA_bands(h, "precast", ring, zt, zr, 4.2, 0.9, 1.0, first=3.0)             # terracotta louver blades, one per floor
        _zzA_fins(h, "precast", ring, zt, zr, 4.2, 0.4, 0.9)                           # vertical terracotta fins
        _zzA_mull(h, ring, zt, zr, 1.4)
        # crown: a flat cantilevered roof slab + dark mechanical band
        h.prism("darkglass", _zzA_off(ring, -0.5), zr, H - 1.0, top=False)
        _zzA_slab(h, "precast", _zzA_off(ring, 1.4), H - 1.0, H)
        h.prism("roof", _zzA_off(ring, 1.4), H - 0.05, H, top=True)
    # the solid terracotta stair wall at the south end of the east wing
    h.box("precast", 26.0, 34.4, -17.0, 7.4, zt, 84.0, top=True)

def _zzA_att():
    # AT&T / Pacific Bell Building, 101 W Broadway (1982, 20 floors): a dark blue-grey glass tower on an elongated chamfered-octagon plan, light precast pilasters running the
    # full height of the faces and a stepped crown with a metal-louvered mechanical floor (the exact crown is assumed: reads as the stepped dark tower on the skyline).
    h = _zzA_new("AT&T / Pacific Bell Building", 44.0, [_ZZA_R["att"]])
    ring = _zzA_off([(31.4, 12.1), (30.9, 1.8), (11.4, -18.4), (-25.2, -18.8), (-31.4, -11.7), (-30.9, 0.7), (-12.8, 18.8), (23.7, 18.6)], -0.4)
    h.prism("darkglass", ring, SK, 9.0, top=False)
    _zzA_fins(h, "precast", ring, 0.0, 9.0, 5.2, 1.5, 0.8, thr=-0.4)
    _zzA_slab(h, "precast", _zzA_off(ring, 0.7), 9.0, 10.4)
    z = 10.4
    h.prism("glass", ring, z, 88.0, top=False)
    _zzA_fins(h, "precast", ring, z, 88.0, 7.2, 1.3, 0.8, thr=-0.4)
    _zzA_bands(h, "metal", ring, z, 88.0, 3.9, 0.5, 0.2, thr=-0.4, first=2.9)
    _zzA_mull(h, ring, z, 88.0, 2.4, thr=-0.4)
    for zb in (46.0,): _zzA_slab(h, "precast", _zzA_off(ring, 0.4), zb, zb + 1.0)
    _zzA_slab(h, "precast", _zzA_off(ring, 0.7), 88.0, 89.4)
    c = centroid(ring); r1 = scale(ring, 0.86, c)
    h.prism("glass", r1, 89.4, 99.0, top=False)
    _zzA_fins(h, "precast", r1, 89.4, 99.0, 7.2, 1.2, 0.7, thr=-0.4)
    _zzA_mull(h, r1, 89.4, 99.0, 2.4, thr=-0.4)
    _zzA_slab(h, "precast", _zzA_off(r1, 0.5), 99.0, 100.0)
    r2 = scale(ring, 0.66, c)
    h.prism("metal", r2, 100.0, 105.0, top=False)
    _zzA_fins(h, "concrete", r2, 100.0, 105.0, 2.2, 0.4, 0.3, thr=-0.4)
    _zzA_slab(h, "precast", _zzA_off(r2, 0.4), 105.0, 106.0)
    _zzA_roof(h, _zzA_off(r2, 0.4), 107.0, plant=0.0)
    h.prism("roof", _zzA_off(r2, 0.4), 106.0, 107.0, top=True)

def _zzA_koll():
    # Koll Center, 501 W Broadway (1989, 21 floors / 78 m): an elongated hexagonal plan with 45-degree ends, banded precast and dark glass with strong corner piers, belt
    # courses and a stepped pyramidal glass crown (crown assumed).
    h = _zzA_new("Koll Center", 46.0, [_ZZA_R["koll"]])
    ring = _zzA_off([(-37.6, 0.0), (-20.6, -16.4), (20.6, -16.4), (37.6, 0.5), (20.6, 16.5), (-20.6, 16.5)], -0.4)
    h.prism("darkglass", ring, SK, 8.0, top=False)
    _zzA_fins(h, "precast", ring, 0.0, 8.0, 5.0, 1.2, 0.7, thr=-0.4)
    _zzA_slab(h, "precast", _zzA_off(ring, 0.7), 8.0, 9.2)
    z = 9.2
    h.prism("glass", ring, z, 64.0, top=False)
    _zzA_bands(h, "precast", ring, z, 64.0, 3.7, 0.9, 0.35, thr=-0.4, first=2.7)
    _zzA_fins(h, "precast", ring, z, 64.0, 7.4, 0.9, 0.7, thr=-0.4)
    for i, p in enumerate(ring):
        _zzA_post(h, "precast", p, 1.2, z, 64.0)
    _zzA_mull(h, ring, z, 64.0, 2.5, thr=-0.4)
    for zb in (30.0,): _zzA_slab(h, "precast", _zzA_off(ring, 0.5), zb, zb + 1.1)
    _zzA_slab(h, "precast", _zzA_off(ring, 0.8), 64.0, 65.4)
    c = centroid(ring); r1 = scale(ring, 0.82, c)
    h.prism("glass", r1, 65.4, 69.6, top=False)
    _zzA_fins(h, "precast", r1, 65.4, 69.6, 5.0, 0.9, 0.6, thr=-0.4)
    _zzA_slab(h, "precast", _zzA_off(r1, 0.5), 69.6, 70.6)
    r2 = scale(ring, 0.62, c)
    h.prism("darkglass", r2, 70.6, 72.4, top=False)
    _zzA_fins(h, "metal", r2, 70.6, 72.4, 2.5, 0.4, 0.3, thr=-0.4)
    h.pyramid("glass", scale(r2, 1.04, c), 72.4, 78.0)

def _zzA_cityfront():
    # CityFront Terrace: Mediterranean-revival condo complex on a courtyard U/L plan (44 m): cream stucco, arcaded base, balcony runs with white rails on the bay faces,
    # a stepped upper tier and a terracotta-tile hip roof band around the top.
    h = _zzA_new("CityFront Terrace", 88.0, [_ZZA_R["cityfront"]])
    plan = [(-68.5, 34.7), (-56.5, 34.3), (-56.6, 32.3), (-30.0, 31.3), (-30.0, 33.3), (-16.4, 32.9), (-16.5, 29.9), (-12.2, 24.2), (-9.2, 23.6), (-7.6, 25.6), (1.5, 25.2), (3.4, 23.7), (5.4, 23.6), (11.6, 28.9), (11.7, 31.9), (24.7, 30.9), (24.6, 29.4), (45.7, 28.7), (46.4, 34.7), (69.5, 33.9), (67.2, -17.2), (44.7, -15.9), (46.3, 17.7), (21.8, 19.0), (20.3, -23.1), (22.3, -23.2), (21.4, -34.7), (8.4, -34.2), (8.5, -30.7), (2.0, -30.5), (-1.9, -26.4), (-1.7, -20.9), (0.4, -18.9), (1.0, -2.4), (-2.9, 1.8), (-12.4, 2.1), (-14.0, 0.7), (-19.5, 0.4), (-23.4, 4.5), (-22.7, 10.5), (-54.3, 11.6), (-56.4, 10.2), (-61.9, 10.3), (-65.7, 14.6), (-65.5, 20.6), (-69.5, 20.7)]
    r = _zzA_off(plan, -0.4)
    # arcaded base 6 m
    h.prism("stucco", r, SK, 6.5, top=False)
    for a, b, L, t, n in _zzA_edges(r, -0.15, 5.0):
        nb = max(1, int(round((L - 1.5) / 4.6)))
        for k in range(nb):
            u0 = 0.75 + (L - 1.5) * k / nb + 0.8; u1 = 0.75 + (L - 1.5) * (k + 1) / nb - 0.8
            _zzA_wbox(h, "darkglass", (a, t, n), u0, u1, 0.0, 0.1, 0.0, 4.6, ("back", "bottom", "left", "right", "top"))
    _zzA_slab(h, "paint", _zzA_off(r, 0.5), 6.5, 7.2)
    # body: stucco, balcony runs on the bay faces
    fl = 3.2; zt = 36.0
    h.prism("stucco", r, 7.2, zt, top=False)
    for a, b, L, t, n in _zzA_edges(r, 0.0, 6.0):
        nb = max(1, int(round((L - 1.4) / 4.4)))
        for fi in range(9):
            zf = 7.2 + fi * fl
            for k in range(nb):
                u0 = 0.7 + (L - 1.4) * k / nb; u1 = 0.7 + (L - 1.4) * (k + 1) / nb
                _zzA_wbox(h, "window", (a, t, n), u0 + 0.9, u1 - 0.9, 0.0, 0.07, zf + 0.6, zf + fl - 0.4, ("back", "bottom", "left", "right", "top"))
                if (_zzA_hash(a[0], k, fi) % 3) != 0:
                    _zzA_wbox(h, "paint", (a, t, n), u0 + 0.5, u1 - 0.5, 0.0, 1.3, zf + 0.0, zf + 0.2, ("back",))
                    _zzA_wbox(h, "paint", (a, t, n), u0 + 0.5, u1 - 0.5, 1.22, 1.3, zf + 0.2, zf + 1.1, ("back", "bottom"))
    _zzA_slab(h, "terracotta", _zzA_off(r, 0.5), zt, zt + 0.8)
    # upper tier + terracotta hip roof band
    r1 = _zzA_off(r, -3.5)
    h.prism("stucco", r1, zt + 0.8, 41.4, top=False)
    for a, b, L, t, n in _zzA_edges(r1, 0.0, 6.0):
        nb = max(1, int(round((L - 1.4) / 4.4)))
        for k in range(nb):
            u0 = 0.7 + (L - 1.4) * k / nb; u1 = 0.7 + (L - 1.4) * (k + 1) / nb
            _zzA_wbox(h, "window", (a, t, n), u0 + 0.9, u1 - 0.9, 0.0, 0.07, zt + 1.4, zt + 4.4, ("back", "bottom", "left", "right", "top"))
    eave = _zzA_off(r1, 0.9); rid = _zzA_off(r1, -4.5)
    ne = len(eave)
    ze = 41.4
    ev, rv = ccw(eave), ccw(rid)
    for i in range(len(ev)):
        j = (i + 1) % len(ev)
        h.poly("terracotta", [(ev[i][0], ev[i][1], ze), (ev[j][0], ev[j][1], ze), (rv[j][0], rv[j][1], 43.6), (rv[i][0], rv[i][1], 43.6)])
    h.cap("roof", rv, 43.6, True)
    h.obox("metal", 0.0, 0.0, 0.0, 3.0, 2.0, 43.6, 44.0)

_zzA_rise(); _zzA_aep(); _zzA_vida(); _zzA_courthouse(); _zzA_att(); _zzA_koll(); _zzA_cityfront()

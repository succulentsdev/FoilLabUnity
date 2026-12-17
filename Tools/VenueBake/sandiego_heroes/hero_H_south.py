# hero_H_south.py: SEGMENT H, South Bay / east-shore remainder seen from the water. Self-contained (private _hs_* helpers); exec'd into blender_sandiego_heroes.py.
# Footprints are the OSM ways in Resources/Skylines/sandiego.bytes (FLSK), simplified to <= ~14 vertices and expressed in each hero's own frame (x along the long axis,
# heading = compass bearing of x, keep-out = ring bbox + 1.5 m so the runtime clears only the OSM box each one replaces). Water-facing walls only get detail; land-side walls are one plain quad.
#   * Naval Base San Diego south shops (west-facing, across from Coronado): Bldg 3304 (220x197 m saw-tooth shop), 3581 (279 m long multi-span shed), 322, 66, 3483, 3418, 116,
#     56, 55/76 (pier-root sheds), 3300. Ribbed-metal / precast walls on a concrete kick plate, clerestory band, roll-up doors, parapet; roofs are saw-tooth bays (glazed faces to the
#     water), multi-span low gables with skylight strips, or flat membrane with rooftop units.
#   * Chula Vista Convention Center (OSM 31,000 m2, swallowed by the Gaylord keep-out): precast hall with a glazed pre-function frontage + canopy on the NW/W runs, raised hall roof, plant.
#   * Loews Coronado Bay Resort (Silver Strand, faces east to the bay): stucco main block with a terracotta mansard, six gabled terracotta wings, punched window bays on the bay side.
#   * Barrio Logan tank farm (12 tanks, 32.693 N -117.141 E): banded shells, foundation ring, wind girder, cone roof, helical stair, vent. Tenth Ave silo battery (32.7 N -117.154 E): 11 slim
#     bins + 2 large bins, two paint bands, cone roofs, head houses, top gallery.
# Guesses (no survey, no height data): all heights, wall colours, roof forms, tank / silo heights, Loews storey count and the CVCC hall height.
import math as _m
import random as _r

_HS_N, _HS_E = 111195.0, 93541.0          # metres per degree lat / lon at 32.7 N

def _hs_ll(lat, lon, de, dn): return lat + dn / _HS_N, lon + de / _HS_E

def _hs_poly(h, g, pts, want):
    n = [0.0, 0.0, 0.0]
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
    h.poly(g, pts if sum(n[i] * want[i] for i in range(3)) >= 0 else pts[::-1])

def _hs_xs(ring, y):
    xs = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        if (a[1] <= y) != (b[1] <= y): xs.append(a[0] + (y - a[1]) * (b[0] - a[0]) / (b[1] - a[1]))
    xs.sort(); return xs

def _hs_spans(ring, y0, y1, inset=1.0, minw=6.0):
    def iv(y):
        xs = _hs_xs(ring, y); return [(xs[i], xs[i + 1]) for i in range(0, len(xs) - 1, 2)]
    res = []
    for s0, e0 in iv(y0 + 0.05):
        for s1, e1 in iv(y1 - 0.05):
            for s2, e2 in iv((y0 + y1) / 2):
                lo, hi = max(s0, s1, s2), min(e0, e1, e2)
                if hi - lo > minw: res.append((lo + inset, hi - inset))
    return res

def _hs_fill(h, g, ring, z):
    """Upward-facing cap by scanline trapezoids (robust for concave / touching rings where ear clipping gives up)."""
    ys = sorted(set(round(p[1], 4) for p in ring)); n = len(ring)
    for ya, yb in zip(ys, ys[1:]):
        if yb - ya < 1e-3: continue
        ym = (ya + yb) / 2; es = []
        for i in range(n):
            a, b = ring[i], ring[(i + 1) % n]
            if (a[1] <= ym) != (b[1] <= ym):
                xm = a[0] + (ym - a[1]) * (b[0] - a[0]) / (b[1] - a[1])
                xa = a[0] + (ya - a[1]) * (b[0] - a[0]) / (b[1] - a[1]); xb = a[0] + (yb - a[1]) * (b[0] - a[0]) / (b[1] - a[1])
                es.append((xm, xa, xb))
        es.sort()
        for i in range(0, len(es) - 1, 2):
            (_, la, lb), (_, ra, rb) = es[i], es[i + 1]
            h.poly(g, [(la, ya, z), (ra, ya, z), (rb, yb, z), (lb, yb, z)], (0.0, 0.0, 1.0))

def _hs_prism(h, g, ring, z0, z1, top_g):
    h.prism(g, ring, z0, z1, top=False); _hs_fill(h, top_g, ccw(ring), z1)

def _hs_inside(ring, x, y):
    c = False
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        if (a[1] > y) != (b[1] > y) and x < a[0] + (y - a[1]) * (b[0] - a[0]) / (b[1] - a[1]): c = not c
    return c

def _hs_rect(ring):
    """Minimum-area oriented rectangle: (cx, cy, theta of the long axis, half long, half short)."""
    best = None
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        t = _m.atan2(b[1] - a[1], b[0] - a[0]); c, s = _m.cos(t), _m.sin(t)
        u = [p[0] * c + p[1] * s for p in ring]; v = [-p[0] * s + p[1] * c for p in ring]
        w, d = max(u) - min(u), max(v) - min(v)
        if best is None or w * d < best[0]: best = (w * d, t, (max(u) + min(u)) / 2, (max(v) + min(v)) / 2, w / 2, d / 2)
    _, t, cu, cv, hu, hv = best
    if hv > hu: t += _m.pi / 2; cu, cv, hu, hv = cv, -cu, hv, hu
    c, s = _m.cos(t), _m.sin(t)
    return (cu * c - cv * s, cu * s + cv * c, t, hu, hv)

def _hs_wall(h, p, q, H, mat, water, style, rng):
    L = _m.hypot(q[0] - p[0], q[1] - p[1])
    tx, ty = (q[0] - p[0]) / L, (q[1] - p[1]) / L; nx, ny = ty, -tx
    pt = lambda u, d: (p[0] + tx * u + nx * d, p[1] + ty * u + ny * d)
    out = (nx, ny, 0.0)
    def front(g, u0, u1, z0, z1, d):
        A, B = pt(u0, d), pt(u1, d); _hs_poly(h, g, [(A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1)], out)
    def slab(g, u0, u1, z0, z1, d):                       # proud band: face + soffit
        A, B, C, D = pt(u0, d), pt(u1, d), pt(u1, 0.0), pt(u0, 0.0)
        _hs_poly(h, g, [(A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1)], out)
        _hs_poly(h, g, [(D[0], D[1], z0), (C[0], C[1], z0), (B[0], B[1], z0), (A[0], A[1], z0)], (0, 0, -1))
    front(mat, 0.0, L, SK, H, 0.0)
    if not water or L < 8.0: return
    if style == "hall":                                    # glazed pre-function frontage under a canopy, precast above with reveals
        zg = 12.5
        front("glass", 0.0, L, 0.5, zg, 0.06)
        nm = max(2, int(L // 3.6))
        for j in range(1, nm): front("metal", L * j / nm - 0.08, L * j / nm + 0.08, 0.5, zg, 0.1)
        front("metal", 0.0, L, 4.0, 4.2, 0.1); front("metal", 0.0, L, zg - 2.2, zg - 2.0, 0.1)
        for j in range(1, max(2, int(L // 10))): front("stone", L * j / max(2, int(L // 10)) - 0.45, L * j / max(2, int(L // 10)) + 0.45, SK, zg - 0.4, 0.7)
        slab("concrete", 0.0, L, zg, zg + 0.6, 2.6)
        front("stone", 0.0, L, SK, 0.5, 0.15)
        for k in range(1, 4): front("steel", 0.0, L, zg + 0.6 + k * (H - zg - 1.0) / 4 - 0.06, zg + 0.6 + k * (H - zg - 1.0) / 4 + 0.06, 0.08)
        front("concrete", 0.0, L, H - 0.9, H, 0.2)
        return
    if style == "stucco":                                  # punched windows on stucco, terracotta-ish trim handled by the caller
        fl = max(2, int(H // 3.6)); pitch = (H - 1.0) / fl; nb = max(2, int(L // 3.8)); bw = L / nb
        for k in range(fl):
            zf = 0.8 + pitch * k
            for b in range(nb):
                if rng.random() < 0.12: continue
                u = (b + 0.5) * bw
                front("darkglass", u - 0.7, u + 0.7, zf + 0.9, zf + 2.5, 0.06)
                front("paint", u - 0.95, u + 0.95, zf + 0.75, zf + 0.9, 0.09)
            if k:
                front("paint", 0.0, L, zf - 0.12, zf + 0.12, 0.1)
        front("concrete", 0.0, L, 0.0, 1.0, 0.1)
        return
    if style == "flat":                                    # ribbon windows between precast piers
        fl = max(2, int(H // 4.2)); pitch = (H - 1.4) / fl; nb = max(3, int(L // 4.0)); bw = L / nb
        front("concrete", 0.0, L, 0.0, 1.1, 0.1)
        for k in range(fl):
            zf = 1.1 + pitch * k
            for b in range(nb):
                if rng.random() < 0.08: continue
                front("window", b * bw + 0.5, (b + 1) * bw - 0.1, zf + 0.9, zf + pitch - 0.9, 0.06)
            front("concrete", 0.0, L, zf + pitch - 0.45, zf + pitch - 0.1, 0.14)
        for b in range(1, nb): front("concrete", b * bw - 0.25, b * bw + 0.25, 1.1, H - 1.0, 0.2)
        front("concrete", 0.0, L, H - 1.0, H, 0.2)
        return
    # shed / saw / gable: ribbed metal on a kick plate, seeded panel tones, seams, clerestory band, roll-up doors, parapet
    front("concrete", 0.0, L, SK, 1.2, 0.09)
    npan = max(3, int(L // 7.0)); pw = L / npan
    for k in range(npan):
        r = rng.random()
        if r < 0.25: front("paint", pw * k + 0.1, pw * (k + 1) - 0.1, 1.2, H - 3.4, 0.05)
        elif r < 0.38: front("concrete", pw * k + 0.1, pw * (k + 1) - 0.1, 1.2, H - 3.4, 0.05)
    ns = int(L // 4.0)
    for k in range(1, ns): front("steel", L * k / ns - 0.06, L * k / ns + 0.06, 1.2, H - 1.2, 0.11)
    front("window", 0.0, L, H - 3.2, H - 1.6, 0.07)                           # clerestory band
    for k in range(1, max(2, int(L // 6))):
        u = L * k / max(2, int(L // 6)); front("steel", u - 0.1, u + 0.1, H - 3.3, H - 1.5, 0.12)
    nd = max(2, int(L // 20.0)); dw = L / nd
    for k in range(nd):
        xc = dw * (k + 0.5); w2 = 2.3 + (0.4 if k % 3 == 0 else 0.0); z0 = 0.3
        if H - 3.6 < z0 + 4.6: continue
        front("metal", xc - w2, xc + w2, z0, z0 + 4.3, 0.12)
        front("concrete", xc - w2 - 0.3, xc + w2 + 0.3, z0 + 4.3, z0 + 4.65, 0.14)
        front("steel", xc - w2, xc + w2, z0 + 2.2, z0 + 2.3, 0.14)
    front("concrete", 0.0, L, H - 0.9, H + 0.8, 0.14)                          # parapet / fascia

def _hs_building(name, lat, lon, hd, ring, H, style, mat, roofmat, wdir, seed, thr=0.3, pitch=None, rise=None, skylights=True, huge=0.0):
    ring = ccw(ring); n = len(ring); rng = _r.Random(seed)
    kx = max(abs(p[0]) for p in ring) + 1.5; ky = max(abs(p[1]) for p in ring) + 1.5
    h = Hero(name, lat, lon, hd, kx, ky)
    hr = _m.radians(hd)
    wl = (wdir[0] * _m.sin(hr) + wdir[1] * _m.cos(hr), -wdir[0] * _m.cos(hr) + wdir[1] * _m.sin(hr))
    s = 1.0 if wl[1] >= 0 else -1.0
    wstyle = "hall" if style == "hall" else ("flat" if style == "flat" else "shed")
    for i in range(n):
        p, q = ring[i], ring[(i + 1) % n]; L = _m.hypot(q[0] - p[0], q[1] - p[1])
        if L < 0.5: continue
        nrm = ((q[1] - p[1]) / L, -(q[0] - p[0]) / L)
        _hs_wall(h, p, q, H, mat, nrm[0] * wl[0] + nrm[1] * wl[1] > thr, wstyle, rng)
    _hs_fill(h, "roof", ring, H)
    ymin = min(p[1] for p in ring); ymax = max(p[1] for p in ring)
    if style in ("saw", "gable"):
        depth = ymax - ymin - 2.4
        P = pitch or (9.0 if style == "saw" else 18.0)
        cnt = max(1, int(round(depth / P))); Pr = depth / cnt
        rz = rise or (2.6 if style == "saw" else min(4.8, Pr * 0.13))
        for k in range(cnt):
            y0 = ymin + 1.2 + k * Pr; y1 = y0 + Pr
            for x0, x1 in _hs_spans(ring, y0, y1, 1.0):
                rm = roofmat if (k + int(x0)) % 5 else ("steel" if roofmat == "roof" else "roof")
                if style == "saw":
                    yl, yh = (y0, y1) if s > 0 else (y1, y0)
                    _hs_poly(h, rm, [(x0, yl, H), (x1, yl, H), (x1, yh, H + rz), (x0, yh, H + rz)], (0, 0, 1))
                    _hs_poly(h, "window", [(x0, yh, H), (x1, yh, H), (x1, yh, H + rz), (x0, yh, H + rz)], (0, s, 0))
                    _hs_poly(h, "steel", [(x0, yl, H), (x0, yh, H), (x0, yh, H + rz)], (-1, 0, 0))
                    _hs_poly(h, "steel", [(x1, yl, H), (x1, yh, H), (x1, yh, H + rz)], (1, 0, 0))
                else:
                    ym = (y0 + y1) / 2
                    _hs_poly(h, rm, [(x0, y0, H), (x1, y0, H), (x1, ym, H + rz), (x0, ym, H + rz)], (0, 0, 1))
                    _hs_poly(h, rm, [(x0, y1, H), (x1, y1, H), (x1, ym, H + rz), (x0, ym, H + rz)], (0, 0, 1))
                    _hs_poly(h, "precast", [(x0, y0, H), (x0, y1, H), (x0, ym, H + rz)], (-1, 0, 0))
                    _hs_poly(h, "precast", [(x1, y0, H), (x1, y1, H), (x1, ym, H + rz)], (1, 0, 0))
                    if skylights and x1 - x0 > 14:
                        ys = y0 if s > 0 else y1; yc = ym
                        a, b2 = (ys + (yc - ys) * 0.3, ys + (yc - ys) * 0.75)
                        za, zb = H + rz * 0.3, H + rz * 0.75
                        for xa in (x0 + (x1 - x0) * 0.2, x0 + (x1 - x0) * 0.6):
                            _hs_poly(h, "glass", [(xa, a, za + 0.05), (xa + (x1 - x0) * 0.18, a, za + 0.05), (xa + (x1 - x0) * 0.18, b2, zb + 0.05), (xa, b2, zb + 0.05)], (0, 0, 1))
    else:                                                  # flat membrane: rooftop units + a plant screen
        cx = sum(p[0] for p in ring) / n; cy = sum(p[1] for p in ring) / n
        for _ in range(7 if huge == 0 else 12):
            for _t in range(20):
                x = rng.uniform(-kx, kx); y = rng.uniform(ymin, ymax)
                if all(_hs_inside(ring, x + dx, y + dy) for dx in (-5, 5) for dy in (-4, 4)):
                    w = rng.uniform(1.6, 3.0); l = rng.uniform(2.5, 5.0)
                    h.box("metal" if rng.random() < 0.6 else "steel", x - l, x + l, y - w, y + w, H, H + rng.uniform(1.2, 2.4)); break
    if style == "hall":                                    # raised hall roof + plant
        c = centroid(ring)
        _hs_prism(h, "precast", scale(ring, 0.70, c), H, H + 5.5, "roof")
        _hs_prism(h, "concrete", scale(ring, 0.71, c), H + 5.5, H + 6.2, "roof")
        for k in range(4): h.box("metal", c[0] - 30 + k * 18, c[0] - 24 + k * 18, c[1] - 6, c[1] + 2, H + 6.2, H + 8.0)
    return h

# ---- Naval Base San Diego south shops (west faces the bay) -------------------------------------------------------------------------------------------
_HS_NB = (-0.95, 0.15)
_hs_building("NavBase Bldg 3304 saw-tooth shop", 32.676898, -117.119640, 144.2,
    [(41.0, -43.0), (-27.1, -42.2), (-27.6, -78.9), (-45.9, -78.7), (-46.0, -98.4), (-108.9, -98.2), (-110.1, 95.1), (-96.3, 94.4), (-95.9, 98.4), (31.8, 96.1), (48.3, 94.1),
     (48.3, 98.4), (75.3, 98.1), (75.0, 82.3), (81.1, 82.2), (81.3, 63.5), (110.1, 63.1), (110.0, 52.6), (95.6, 32.8), (79.8, 33.1), (79.1, 23.6), (89.1, 23.6)],
    14.0, "saw", "precast", "roof", _HS_NB, 3304)
_hs_building("NavBase Bldg 3581 long shed", 32.675043, -117.117760, 147.7,
    [(30.8, -21.3), (-133.1, -35.4), (-139.6, 43.5), (-92.1, 47.4), (-93.4, 61.2), (-54.5, 64.6), (-53.1, 48.9), (132.6, 64.6), (139.6, -18.3), (128.9, -19.2), (132.2, -56.3), (34.4, -64.6)],
    12.5, "gable", "steel", "steel", _HS_NB, 3581)
_hs_building("NavBase Bldg 322", 32.677808, -117.118840, 145.3, [(70.4, -22.4), (-70.2, -22.7), (-70.5, 22.7), (70.5, 22.7)], 13.0, "gable", "paint", "roof", _HS_NB, 322, pitch=45.0, rise=4.4)
_hs_building("NavBase Bldg 66", 32.675153, -117.118902, 144.9, [(-67.2, -32.7), (-67.2, 32.9), (67.2, 32.9), (67.1, -5.7), (-29.4, -5.9), (-29.4, -32.9)], 11.0, "flat", "precast", "roof", _HS_NB, 66)
_hs_building("NavBase Bldg 3483", 32.673908, -117.118338, 323.3,
    [(52.7, 27.3), (52.4, 17.6), (38.0, 17.6), (38.0, -14.3), (57.4, -14.3), (57.2, -27.3), (25.9, -27.2), (25.9, -22.2), (-13.1, -22.5), (-13.2, -7.5), (-40.5, -7.2), (-40.8, -17.6), (-57.2, -17.9), (-57.4, 27.3)],
    10.0, "saw", "steel", "steel", _HS_NB, 3483, pitch=10.0)
_hs_building("NavBase Bldg 3418", 32.682143, -117.124740, 324.6, [(77.5, -15.7), (-77.6, -15.7), (-77.5, 15.7), (77.6, 15.7)], 11.0, "gable", "steel", "roof", _HS_NB, 3418, pitch=31.0, rise=3.6)
_hs_building("NavBase Bldg 116", 32.681088, -117.121465, 293.5, [(55.3, 19.3), (54.7, -18.2), (-54.9, -19.3), (-55.3, 19.3)], 12.0, "flat", "paint", "roof", _HS_NB, 116)
_hs_building("NavBase Bldg 56", 32.686675, -117.128313, 325.0,
    [(43.8, -18.4), (19.5, -18.0), (19.5, -25.9), (-8.2, -26.1), (-8.6, -19.7), (-43.3, -19.4), (-43.4, 12.0), (-59.3, 12.1), (-59.3, 26.1), (58.9, 26.1), (59.3, 11.8), (43.9, 11.6)],
    11.0, "gable", "precast", "steel", _HS_NB, 56, pitch=19.0)
_hs_building("NavBase Bldg 55", 32.686260, -117.131316, 318.7,
    [(49.5, 29.5), (49.3, -1.8), (30.5, -2.0), (30.5, 4.1), (24.0, 4.4), (23.9, -15.6), (31.0, -15.8), (30.9, -30.4), (-49.5, -30.6), (-49.5, 30.2), (-33.1, 30.6), (-33.0, 23.1), (30.7, 23.3), (30.2, 29.7)],
    9.0, "saw", "paint", "roof", (-0.85, -0.2), 55, pitch=10.0)
_hs_building("NavBase Bldg 76", 32.685488, -117.130566, 319.8,
    [(-46.8, 31.5), (-35.0, 31.4), (-35.1, 19.7), (31.2, 19.6), (31.0, 26.3), (46.3, 26.6), (46.7, -4.0), (31.0, -3.9), (30.9, 2.1), (5.2, 2.1), (5.4, -17.1), (46.8, -17.2), (46.6, -31.5), (-46.8, -31.5)],
    10.0, "flat", "concrete", "roof", (-0.85, -0.2), 76)
_hs_building("NavBase Bldg 3300", 32.680607, -117.115410, 129.0,
    [(-32.1, -25.8), (-32.1, -12.2), (-37.7, -7.7), (-50.6, -7.8), (-50.8, 10.8), (-60.7, 11.1), (-61.0, 25.8), (33.3, 25.8), (33.3, -14.9), (38.5, -19.7), (61.0, -19.6), (60.7, -25.7)],
    13.0, "gable", "steel", "roof", _HS_NB, 3300, pitch=26.0)

# ---- Chula Vista Convention Center ----------------------------------------------------------------------------------------------------------------
_hs_building("Chula Vista Convention Center", 32.628924, -117.103358, 322.6,
    [(93.8, 89.9), (95.3, 89.4), (95.8, 91.6), (128.5, 79.8), (127.5, 76.8), (133.9, 74.4), (124.6, 47.4), (132.9, 44.2), (127.3, 29.5), (119.1, 32.0), (110.5, 7.6), (118.8, 4.4), (101.6, -43.7),
     (93.0, -40.9), (89.5, -52.1), (103.4, -57.1), (100.8, -64.6), (71.9, -54.5), (68.4, -63.9), (69.6, -64.8), (67.3, -71.2), (54.9, -66.7), (63.2, -43.4), (1.6, -21.5), (-1.3, -29.4), (28.3, -39.4),
     (21.2, -58.6), (-12.2, -46.9), (-14.7, -52.6), (-24.4, -49.6), (-36.7, -83.8), (-40.8, -82.6), (-43.9, -91.6), (-132.9, -60.7), (-128.6, -47.6), (-133.9, -45.5), (-85.8, 91.6), (12.6, 57.3),
     (17.1, 71.5), (26.2, 76.0), (81.9, 56.1)],
    20.0, "hall", "precast", "roof", (-0.7, 0.7), 1031, thr=0.3, huge=1)

# ---- Loews Coronado Bay Resort (faces east to the bay) ----------------------------------------------------------------------------------------------
def _hs_loews():
    lat0, lon0 = 32.6314, -117.1349
    main = [(27.4, 16.3), (26.6, 20.6), (7.2, 18.2), (-7.3, 30.6), (-12.4, 29.6), (-15.6, 31.9), (-21.5, 33.7), (-26.7, 33.5), (-34.1, 30.8), (-38.6, 26.1), (-43.9, 25.4), (-53.9, 12.4), (-57.9, 11.8),
            (-57.7, 8.5), (-62.4, 3.7), (-59.7, -19.5), (-56.1, -23.4), (-51.4, -26.0), (-34.6, -25.4), (-30.2, -28.0), (-23.9, -29.6), (-13.9, -28.8), (-8.8, -25.8), (-3.4, -21.0), (1.9, -24.5), (7.8, -26.8),
            (17.4, -28.3), (26.0, -27.6), (34.6, -25.2), (41.7, -20.1), (47.0, -14.6), (49.0, -12.1), (48.4, -9.7), (47.6, -6.1), (49.8, -1.4), (48.3, 9.0), (45.5, 13.7), (44.8, 17.5)]
    wings = [
        [(86.1, 54.8), (92.3, 53.8), (99.9, 54.5), (107.7, 58.8), (111.0, 63.8), (107.1, 73.7), (102.5, 78.1), (92.2, 105.5), (95.2, 109.3), (93.0, 114.5), (87.9, 115.1), (79.1, 111.4), (70.1, 107.2), (66.1, 104.0), (68.2, 98.2), (73.3, 97.3), (83.6, 71.4), (82.1, 67.4), (83.2, 63.8)],
        [(66.6, 29.8), (72.3, 32.4), (78.2, 37.4), (82.2, 45.3), (82.0, 51.3), (73.9, 56.8), (67.0, 58.3), (43.2, 75.3), (43.5, 79.6), (38.6, 83.3), (34.6, 81.2), (28.6, 74.2), (22.8, 64.9), (21.3, 61.2), (26.4, 56.9), (31.0, 57.9), (55.2, 42.1), (60.4, 34.6)],
        [(65.8, 10.9), (69.5, -20.5), (114.4, -15.2), (110.8, 16.2)],
        [(170.2, 33.5), (168.3, 27.5), (168.0, 19.9), (171.2, 11.5), (175.7, 7.6), (190.3, 11.2), (227.6, 21.8), (230.5, 18.2), (236.4, 19.5), (238.0, 24.3), (233.9, 44.1), (230.5, 47.6), (224.1, 46.5), (223.1, 41.9), (187.0, 33.7), (182.9, 35.8), (178.8, 35.1)],
        [(148.2, 58.6), (149.7, 52.4), (153.4, 45.8), (160.5, 40.3), (166.4, 39.3), (173.0, 45.2), (176.9, 50.0), (176.1, 52.8), (197.0, 73.2), (201.7, 72.0), (205.6, 76.1), (204.1, 81.0), (197.2, 87.6), (189.8, 94.2), (185.2, 96.6), (180.8, 92.3), (182.0, 87.2), (162.4, 67.5), (154.5, 64.1)],
        [(116.4, 66.0), (121.1, 61.7), (127.9, 58.2), (136.8, 57.6), (142.3, 60.1), (144.1, 69.4), (145.1, 74.9), (142.8, 76.7), (151.4, 117.3), (156.6, 119.9), (157.3, 125.2), (153.5, 128.3), (143.8, 130.4), (134.2, 132.3), (129.4, 130.8), (128.1, 125.0), (131.6, 121.8), (123.3, 81.3), (119.8, 78.6)]]
    allp = main + [p for w in wings for p in w]
    x0, x1 = min(p[0] for p in allp), max(p[0] for p in allp); y0, y1 = min(p[1] for p in allp), max(p[1] for p in allp)
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    lat, lon = _hs_ll(lat0, lon0, cx, cy)
    h = Hero("Loews Coronado Bay Resort", lat, lon, 90.0, (x1 - x0) / 2 + 1.5, (y1 - y0) / 2 + 1.5)
    rng = _r.Random(77)
    ew = (0.85, 0.45)                                        # the bay is east / north-east of the Strand
    def shift(r): return [(x - cx, y - cy) for x, y in r]
    def walls(ring, H, water_fn):
        ring = ccw(ring)
        for i in range(len(ring)):
            p, q = ring[i], ring[(i + 1) % len(ring)]; L = _m.hypot(q[0] - p[0], q[1] - p[1])
            if L < 0.5: continue
            nrm = ((q[1] - p[1]) / L, -(q[0] - p[0]) / L)
            _hs_wall(h, p, q, H, "stucco", nrm[0] * ew[0] + nrm[1] * ew[1] > 0.3 and L > 9, "stucco", rng)
    # main block: stucco, terracotta mansard around the roof edge, flat core, a glazed lobby bay with a campanile-style tower on the bay side
    mr = ccw(shift(main)); Hm = 17.0
    walls(mr, Hm, None)
    c = centroid(mr)
    _hs_fill(h, "roof", mr, Hm)
    inner = scale(mr, 0.90, c)
    for i in range(len(mr)):
        a, b, a2, b2 = mr[i], mr[(i + 1) % len(mr)], inner[i], inner[(i + 1) % len(mr)]
        h.quad("terracotta", (a[0], a[1], Hm), (b[0], b[1], Hm), (b2[0], b2[1], Hm + 3.0), (a2[0], a2[1], Hm + 3.0))
    _hs_fill(h, "roof", inner, Hm + 3.0)
    h.obox("stucco", c[0] + 18.0, c[1] - 4.0, 0.0, 5.0, 5.0, Hm, Hm + 11.0)
    h.pyramid("terracotta", rect(6.0, 6.0, c[0] + 18.0, c[1] - 4.0), Hm + 11.0, Hm + 17.0)
    h.obox("metal", c[0] - 12.0, c[1] + 2.0, 0.0, 3.5, 2.5, Hm + 3.0, Hm + 4.8)
    # six gabled wings
    for w in wings:
        wr = ccw(shift(w)); Hw = 14.0
        walls(wr, Hw, None)
        cx2, cy2, th, hu, hv = _hs_rect(wr)
        cs, sn = _m.cos(th), _m.sin(th)
        R = lambda u, v, z: (cx2 + u * cs - v * sn, cy2 + u * sn + v * cs, z)
        _hs_fill(h, "roof", wr, Hw)
        ov = 0.7; rz = hv * 0.55
        A, B, C, D = R(-hu - ov, -hv - ov, Hw), R(hu + ov, -hv - ov, Hw), R(hu + ov, hv + ov, Hw), R(-hu - ov, hv + ov, Hw)
        R0, R1 = R(-hu - ov, 0, Hw + rz), R(hu + ov, 0, Hw + rz)
        _hs_poly(h, "terracotta", [A, B, R1, R0], (0, 0, 1)); _hs_poly(h, "terracotta", [C, D, R0, R1], (0, 0, 1))
        _hs_poly(h, "stucco", [B, C, R1], (cs, sn, 0)); _hs_poly(h, "stucco", [D, A, R0], (-cs, -sn, 0))
_hs_loews()

# ---- Barrio Logan tank farm -------------------------------------------------------------------------------------------------------------------------
def _hs_cluster_origin(items):
    la = [t[0] for t in items]; lo = [t[1] for t in items]
    lat, lon = (min(la) + max(la)) / 2, (min(lo) + max(lo)) / 2
    rel = [((t[1] - lon) * _HS_E, (t[0] - lat) * _HS_N) + tuple(t[2:]) for t in items]
    kx = max(abs(r[0]) + r[2] for r in rel) + 1.5; ky = max(abs(r[1]) + r[2] for r in rel) + 1.5
    return lat, lon, rel, kx, ky

def _hs_tanks():
    T = [(32.693385, -117.142065, 12.5), (32.693653, -117.141887, 18.6), (32.693548, -117.142284, 13.0), (32.693846, -117.142222, 18.5), (32.694131, -117.141978, 12.0), (32.692783, -117.140779, 15.3),
         (32.692576, -117.140511, 16.3), (32.692502, -117.140293, 5.4), (32.692697, -117.141130, 15.3), (32.692729, -117.141422, 9.5), (32.692855, -117.141292, 6.4), (32.692980, -117.141150, 11.2)]
    lat, lon, rel, kx, ky = _hs_cluster_origin(T)
    h = Hero("Barrio Logan tank farm", lat, lon, 90.0, kx, ky)
    rng = _r.Random(693)
    for i, (x, y, r) in enumerate(rel):
        Ht = 14.5 if r > 15 else (12.0 if r > 11 else 8.5)
        mat = "paint" if i % 3 else "concrete"
        nsd = 16 if r > 10 else 10
        ring = ngon(x, y, r, nsd, rng.uniform(0, 1))
        h.prism("concrete", scale(ring, 1.025, (x, y)), SK, 0.7, top_g="concrete")       # foundation ring
        h.prism(mat, ring, 0.7, Ht, top=False)
        if r > 10: h.prism("steel", scale(ring, 1.012, (x, y)), Ht * 0.45, Ht * 0.45 + 0.28, top=False)   # mid weld band
        h.prism("steel", scale(ring, 1.03, (x, y)), Ht - 1.3, Ht - 0.9, top_g="steel")   # wind girder
        h.pyramid("roof", ring, Ht, Ht + r * 0.07)                                         # shallow cone roof
        h.box("steel", x - 0.7, x + 0.7, y - 0.7, y + 0.7, Ht + r * 0.07, Ht + r * 0.07 + 0.8)  # roof vent
        a0 = rng.uniform(0, 6.28); nst = 8
        for k in range(nst):                                                               # helical stair stringer
            a, b = a0 + k * 0.5, a0 + (k + 1) * 0.5
            za, zb = 0.7 + (Ht - 0.7) * k / nst, 0.7 + (Ht - 0.7) * (k + 1) / nst
            pa, pb = (x + (r + 0.35) * _m.cos(a), y + (r + 0.35) * _m.sin(a)), (x + (r + 0.35) * _m.cos(b), y + (r + 0.35) * _m.sin(b))
            _hs_poly(h, "steel", [(pa[0], pa[1], za), (pb[0], pb[1], zb), (pb[0], pb[1], zb + 0.9), (pa[0], pa[1], za + 0.9)], (_m.cos((a + b) / 2), _m.sin((a + b) / 2), 0.0))
_hs_tanks()

# ---- Tenth Ave silo battery -----------------------------------------------------------------------------------------------------------------------------
def _hs_silos():
    S = [(32.700189, -117.153819, 10.9), (32.699995, -117.153658, 11.0), (32.700170, -117.154069, 4.9), (32.700113, -117.154164, 4.9), (32.700034, -117.154098, 4.9), (32.700092, -117.154003, 4.9),
         (32.699955, -117.154037, 4.9), (32.700012, -117.153942, 4.9), (32.699874, -117.153971, 4.9), (32.699931, -117.153877, 4.9), (32.699798, -117.153905, 4.9), (32.699856, -117.153810, 4.9),
         (32.699717, -117.153840, 4.9)]
    lat, lon, rel, kx, ky = _hs_cluster_origin(S)
    h = Hero("Tenth Ave silo battery", lat, lon, 90.0, kx, ky + 8.0)
    tops = []
    for x, y, r in rel:
        big = r > 8; Ht = 27.0 if big else 31.0
        ring = ngon(x, y, r, 14 if big else 10)
        h.prism("concrete", ring, SK, Ht, top=False)
        for z in ((Ht * 0.35, Ht * 0.7) if big else (Ht * 0.5, Ht * 0.85)):
            h.prism("paint", scale(ring, 1.015, (x, y)), z, z + 1.1, top=False)
        h.prism("steel", scale(ring, 1.04, (x, y)), Ht, Ht + 0.4, top_g="steel")
        h.pyramid("steel", ring, Ht + 0.4, Ht + 0.4 + r * 0.45)
        tops.append((x, y, Ht + 0.4 + r * 0.45))
    xs = [t[0] for t in tops]; ys = [t[1] for t in tops]
    h.obox("paint", (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, _m.atan2(ys[-1] - ys[2], xs[-1] - xs[2]), _m.hypot(xs[-1] - xs[2], ys[-1] - ys[2]) / 2 + 2.0, 1.6, 33.0, 36.0)   # top gallery over the bin row
    h.obox("concrete", tops[1][0], tops[1][1] - 14.0, 0.0, 4.0, 3.5, 28.0, 36.5)                                                                                                         # elevator head house
_hs_silos()

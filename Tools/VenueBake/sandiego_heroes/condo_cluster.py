# condo_cluster.py: the mid-skyline condo towers beside the Marriott / Seaport side of downtown San Diego, each a hero with its real crown and a cream/white palette
# (they were OSM2World flat-topped extrusions in one tan): Park Place (88 m, 700 W Harbor Dr), Meridian Condominiums (114 m, 700 Front St), Horizons Tower North and
# South (88 m, 555 Front St / 510 1st Ave) and Pinnacle Tower II (97 m, the OSM name of the Pinnacle Museum / Marina tower pair on Island Ave). Footprints, heights and
# anchors are the OSM extrusions in Resources/Skylines/sandiego.bytes (rings in metres east/north of the footprint bbox centre, heading 90); the keep-out is the
# bbox + 3 m so the OSM mesh/box under each is cleared. exec'd after downtown_infill.py (uses _bq_dir/_bq_edges/_bq_piers/_di_off from it).
# Far-field read (150-800 m, water-facing sides only): dark glazed lobby + stone cornice, a cream shaft (stucco/precast groups, so tints stay a runtime choice), a poured
# balcony slab at every floor (paint = white), a dark glass ribbon behind it, full-height balcony party-wall fins, then a setback crown with its own details and roof clutter.
# Crowns are from memory of the skyline (not surveyed): Park Place = two setbacks + open pergola frame; Meridian = stepped tiers under a hipped cap; Horizons = Mediterranean
# terracotta hip roofs on a lantern; Pinnacle = white screen-wall crown with corner posts. Budget: ~3,000 tris total for the five.

# condo_cluster.py loads BEFORE downtown_infill.py (alphabetical), so the facade helpers are private copies (_cc_*), not the _bq_* ones.
def _cc_off(ring, d):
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

def _cc_dir(h, bearing=225.0):
    b = math.radians(bearing); wx, wy = math.sin(b), math.cos(b); r = math.radians(h.heading)
    ex = (math.sin(r), math.cos(r)); ey = (-math.cos(r), math.sin(r))
    return (wx * ex[0] + wy * ex[1], wx * ey[0] + wy * ey[1])

def _cc_edges(ring, wdir=None, thr=-0.1, minlen=0.0):
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < max(minlen, 1e-6): continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if wdir and n[0] * wdir[0] + n[1] * wdir[1] < thr: continue
        out.append((a, b, L, t, n, i))
    return out

def _cc_fin(h, g, a, t, n, u0, u1, d, z0, z1):
    P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
    h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
    h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
    h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _cc_piers(h, g, ring, z0, z1, bay, w, d, wdir=None, thr=-0.1, minlen=3.0, margin=0.0):
    for a, b, L, t, n, i in _cc_edges(ring, wdir, thr, minlen):
        nb = max(1, int(round((L - 2 * margin) / bay)))
        for k in range(nb + 1):
            u = margin + (L - 2 * margin) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            _cc_fin(h, g, a, t, n, u0, u1, d, z0, z1)

def _cc_mast(h, x, y, z, hh, arms=2.2):
    h.beam("metal", (x, y, z), (x, y, z + hh), 0.2)
    for k, f in enumerate((0.55, 0.8)):
        h.box("metal", x - arms * (1 - 0.3 * k), x + arms * (1 - 0.3 * k), y - 0.12, y + 0.12, z + hh * f, z + hh * f + 0.2, top=False)

def _cc_water_edges(ring, wd, thr=0.15, minlen=6.0):
    return _cc_edges(ring, wd, thr, minlen)

def _cc_hash(*v):
    x = 2166136261
    for i in v: x = ((x ^ (int(round(i * 7)) & 0xffff)) * 16777619) & 0xffffffff
    return (x >> 8) & 0xffff

def _cc_balconies(h, ring, wd, z0, z1, fl, every, slab, ribbon, bay, fin_w, fin_d, ledge_d=0.55, thr=0.15, minlen=6.0):
    """Per water-facing edge: slab edge every `every` floors, a dark ribbon behind it, then full-height fins every ~bay m."""
    off = _cc_off(ring, ledge_d); n_ = len(ring)
    for a, b, L, t, n, i in _cc_water_edges(ring, wd, thr, minlen):
        oa, ob = off[i], off[(i + 1) % n_]
        P = lambda u, d, z: (a[0] + t[0] * u + n[0] * d, a[1] + t[1] * u + n[1] * d, z)
        z = z0 + fl * every
        while z < z1 - 0.2:
            h.quad(slab, (oa[0], oa[1], z - 0.4), (ob[0], ob[1], z - 0.4), (ob[0], ob[1], z), (oa[0], oa[1], z))     # slab front
            h.quad(slab, (a[0], a[1], z - 0.4), (b[0], b[1], z - 0.4), (ob[0], ob[1], z - 0.4), (oa[0], oa[1], z - 0.4))   # underside
            if ribbon:
                zb = z - fl * every + 0.9
                if bay > 0:                                                              # one pane per bay: seeded glass / dark / warm / drawn-blind tones
                    nb = max(1, int(round((L - 0.4) / bay)))
                    for k in range(nb):
                        u0 = 0.2 + (L - 0.4) * k / nb + fin_w / 2 + 0.2; u1 = 0.2 + (L - 0.4) * (k + 1) / nb - fin_w / 2 - 0.2
                        r = _cc_hash(a[0] + u0, a[1], zb) % 20
                        g = ribbon if r < 11 else ("darkglass" if r < 15 else ("window" if r < 19 else slab))
                        h.quad(g, P(u0, 0.07, zb), P(u1, 0.07, zb), P(u1, 0.07, z - 0.5), P(u0, 0.07, z - 0.5))
                else:
                    h.quad(ribbon, P(0.7, 0.07, zb), P(L - 0.7, 0.07, zb), P(L - 0.7, 0.07, z - 0.5), P(0.7, 0.07, z - 0.5))
            z += fl * every
    if bay > 0:
        _cc_piers(h, slab, ring, z0, z1, bay, fin_w, fin_d, wd, thr, minlen, margin=0.2)

def _cc_clutter(h, ring, top, m, plant=True):
    c = centroid(ring)
    if plant: h.obox("concrete", c[0], c[1], 0.0, m * 0.16, m * 0.12, top, top + 3.0)
    h.obox("metal", c[0] + m * 0.2, c[1] - m * 0.1, 0.0, 1.6, 1.2, top, top + 2.2)
    h.obox("roof", c[0] - m * 0.2, c[1] + m * 0.1, 0.0, 1.4, 1.0, top, top + 1.8)
    _cc_mast(h, c[0] + m * 0.2, c[1] - m * 0.1, top + 2.2, 6.5, 1.8)

def _cc_acent(r):
    a = 0.0; cx = cy = 0.0
    for i in range(len(r)):
        p, q = r[i], r[(i + 1) % len(r)]; k = p[0] * q[1] - q[0] * p[1]; a += k; cx += (p[0] + q[0]) * k; cy += (p[1] + q[1]) * k
    return (cx / (3 * a), cy / (3 * a)) if abs(a) > 1e-9 else centroid(r)

def _cc_hull(pts):
    pts = sorted(set(pts)); cr = lambda o, a, b: (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0]); lo = []; up = []
    for p in pts:
        while len(lo) > 1 and cr(lo[-2], lo[-1], p) <= 0: lo.pop()
        lo.append(p)
    for p in reversed(pts):
        while len(up) > 1 and cr(up[-2], up[-1], p) <= 0: up.pop()
        up.append(p)
    return lo[:-1] + up[:-1]

def _cc_hero(name, lat, lon, ring, H, style, body="stucco", seed=1, pods=(), minlen=6.0):
    xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(lat))
    ring = ccw([(x - cx, y - cy) for x, y in ring])
    h = Hero(name, lat + cy / mlat, lon + cx / mlon, 90.0, (max(xs) - min(xs)) / 2 + 3.0, (max(ys) - min(ys)) / 2 + 3.0)
    wd = _cc_dir(h); c = _cc_acent(ring) if style == "meridian" else centroid(ring); m = min(max(xs) - min(xs), max(ys) - min(ys))
    fl = 3.05; pod = 6.0
    for pr, ph in pods:                                                                      # low OSM podium / garage ring the keep-out also clears (inset 0.4 so its walls never share the tower's)
        pr = _cc_off(ccw([(x - cx, y - cy) for x, y in pr]), -0.4)
        h.prism("precast", pr, SK, ph, top_g="roof")
        _cc_balconies(h, pr, wd, 0.0, ph, 3.3, 1, "concrete", "darkglass", 0, 0.4, 0.3, thr=0.15, minlen=6.0)
        h.prism("stone", _cc_off(pr, 0.3), ph, ph + 0.7, top=False)
    hs = H - {"park": 17.0, "meridian": 15.0, "horizons": 14.0, "pinnacle": 8.0}[style]       # top of the typical floors
    h.prism("darkglass", ring, SK, pod, top=False)                                           # lobby / garage storey
    _cc_piers(h, "stone", ring, 0.0, pod, 4.2, 0.8, 0.45, wd, 0.15, 6.0, margin=0.2)         # lobby pilasters
    h.prism("stone", _cc_off(ring, 0.6), pod, pod + 0.9, top=False)                          # podium cornice
    h.prism(body, ring, pod + 0.9, hs, top=False)                                            # cream shaft
    if style == "pinnacle":
        _cc_balconies(h, ring, wd, pod + 0.9, hs, fl, 2, "paint", "glass", 0, 0, 0, 0.5, 0.15, 6.0)
        _cc_piers(h, "paint", ring, pod + 0.9, hs, 4.2, 0.45, 0.4, wd, 0.15, 6.0, margin=0.2)
    else:
        _cc_balconies(h, ring, wd, pod + 0.9, hs, fl, 1, "paint", "glass", 5.2 if style != "meridian" else 4.6, 0.4, 0.5, minlen=minlen)
    h.prism("stone", _cc_off(ring, 0.6), hs, hs + 1.0, top=False)                            # crown cornice
    z = hs + 1.0
    if style == "park":                                                                      # two setbacks, then an open pergola frame
        r1 = scale(ring, 0.84, c); r2 = scale(ring, 0.62, c)
        h.prism(body, r1, z, z + 6.5, top_g="roof"); _cc_piers(h, "paint", r1, z, z + 6.5, 4.5, 0.4, 0.35, wd, 0.15, 5.0)
        h.prism("stone", _cc_off(r1, 0.4), z + 6.5, z + 7.2, top=False)
        z += 7.2; h.prism(body, r2, z, z + 5.0, top_g="roof"); z += 5.0
        for p in r2: h.box("paint", p[0] * 0.92 - 0.35, p[0] * 0.92 + 0.35, p[1] * 0.92 - 0.35, p[1] * 0.92 + 0.35, z, z + 4.0)
        xr = max(abs(p[0]) for p in r2) * 0.92; yr = max(abs(p[1]) for p in r2) * 0.92
        h.box("paint", -xr, xr, -yr * 0.1 - 0.2, -yr * 0.1 + 0.2, z + 4.0, z + 4.5); h.box("paint", c[0] - 0.2, c[0] + 0.2, -yr, yr, z + 4.0, z + 4.5)
        _cc_clutter(h, r2, z, m)
    elif style == "meridian":                                                                # stepped tiers under a hipped cap
        r1 = scale(ring, 0.86, c); r2 = scale(_cc_hull(ring), 0.62, c)                       # the stepped (staircase) plan keeps its notches in tier 1; the hip cap sits on its convex hull
        h.prism(body, r1, z, z + 5.5, top_g="roof"); _cc_piers(h, "paint", r1, z, z + 5.5, 4.6, 0.45, 0.35, wd, 0.15, 6.0)
        h.prism("stone", _cc_off(r1, 0.4), z + 5.5, z + 6.2, top=False); z += 6.2
        h.prism(body, r2, z, z + 3.5, top=False); h.pyramid("stone", _cc_off(r2, 0.6), z + 3.5, z + 10.5, apex=c)
        for p in r2: h.box("paint", p[0] - 0.3, p[0] + 0.3, p[1] - 0.3, p[1] + 0.3, z + 3.5, z + 6.0)   # corner finials
        _cc_clutter(h, r2, z + 10.5 - 0.01, m * 0.4, plant=False)
    elif style == "horizons":                                                                # Mediterranean: terracotta hip roof on a lantern
        r1 = scale(ring, 0.8, c)
        h.prism(body, r1, z, z + 4.5, top=False); _cc_piers(h, "paint", r1, z, z + 4.5, 5.0, 0.4, 0.3, wd, 0.15, 5.0)
        h.pyramid("terracotta", _cc_off(r1, 0.9), z + 4.5, z + 4.5 + 6.0)
        h.obox("stucco", c[0], c[1], 0.0, 1.6, 1.6, z + 10.5 - 0.01, z + 13.0); h.pyramid("terracotta", rect(2.0, 2.0, c[0], c[1]), z + 13.0, z + 15.5)
        h.beam("metal", (c[0], c[1], z + 15.5), (c[0], c[1], z + 19.0), 0.1)
    else:                                                                                    # pinnacle: white screen-wall crown with corner posts
        r1 = scale(ring, 0.9, c)
        h.prism("paint", r1, z, z + 2.0, top_g="roof"); _cc_piers(h, "paint", r1, z, z + 2.0, 4.2, 0.45, 0.3, wd, 0.15, 6.0)
        for p in r1: h.box("paint", p[0] * 0.97 - 0.5, p[0] * 0.97 + 0.5, p[1] * 0.97 - 0.5, p[1] * 0.97 + 0.5, z + 2.0, z + 6.5)
        h.prism("paint", scale(r1, 0.98, c), z + 6.5, z + 7.0, top=False)
        _cc_clutter(h, r1, z + 2.0, m)
    return h

# ---- footprints: OSM extrusions (Resources/Skylines/sandiego.bytes idx 5676, 4303, 5678, 5677, 23049), metres east/north of the footprint centroid ----------------------
_cc_hero("Park Place", 32.711803, -117.169450,
         [(-27.5, -4.2), (1.6, 25.9), (10.1, 17.9), (10.1, 8.4), (13.1, 7.4), (13.6, 4.3), (8.6, -0.2), (11.1, -3.2), (0.1, -15.2), (-9.5, -15.2), (-11.5, -13.2), (-20.0, -12.7)], 88.0, "park", "stucco")
# Meridian = OSM 4303 (61x13 strip) + 5683 (61x50 stepped wedge, same 114 m) merged into one plan; OSM 5479 (33 m, 62x79) is its garage podium. Keep-out = plan bbox + 3 (67x68).
_cc_hero("Meridian Condominiums", 32.713417, -117.165180,
         [(-22.8, 5.7), (27.4, 5.2), (27.4, 0.7), (32.9, 0.7), (32.4, -50.0), (27.4, -50.0), (27.4, -56.5), (20.4, -56.5), (20.4, -50.5), (14.8, -50.5), (14.8, -45.0), (8.8, -45.0),
          (8.3, -38.5), (2.8, -38.5), (2.8, -32.5), (-3.2, -32.5), (-3.2, -26.4), (-9.2, -26.4), (-9.2, -20.4), (-15.3, -20.4), (-15.3, -13.9), (-22.3, -13.9), (-22.3, -7.4),
          (-27.8, -7.4), (-27.8, -2.3), (-22.3, -2.3)], 114.0, "meridian", "precast",
         pods=[([(-28.8, -6.9), (32.9, -6.9), (32.4, -81.1), (28.9, -81.1), (28.9, -85.7), (-24.3, -85.7), (-24.3, -80.1), (-28.8, -80.1)], 33.0)], minlen=5.0)
_cc_hero("Horizons Tower North", 32.711130, -117.164410, [(-13.3, -13.3), (-13.3, 13.3), (13.3, 13.3), (13.3, -13.3)], 88.0, "horizons", "stucco")
_cc_hero("Horizons Tower South", 32.710712, -117.164060, [(-12.4, 15.8), (11.7, 16.3), (12.7, -15.8), (-11.9, -16.3)], 88.0, "horizons", "stucco")
_cc_hero("Pinnacle Tower II", 32.715454, -117.154420, [(-10.5, 16.2), (11.0, 16.2), (10.5, -16.4), (-11.0, -15.9)], 97.0, "pinnacle", "precast")

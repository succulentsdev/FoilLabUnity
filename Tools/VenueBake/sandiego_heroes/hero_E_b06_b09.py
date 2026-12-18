# hero_E_b06_b09.py: batch B06 (Coronado / Harbor Island / airport shore) and B09 (East Village) of Shots/MapAudit/unmodeled/list.json, ten blocks that were OSM2World flat tan extrusions.
# B06: Andrew Mills Hall (NAB Coronado barracks, 26 m), the 47 m Pacific Hwy office block OSM 2501 (formerly mislabelled Neyensch Printers), the unnamed 46 m office slab north of it.
# B09: Icon (78 m), Strata (85 m), NBC San Diego (93 m), the unnamed 55 m L-block on Park Blvd, Tower 180 (107 m).
# Footprints are the OSM extrusions in Resources/Skylines/sandiego.bytes (rings in metres east/north of the list.json lat/lon), rotated into each hero's own frame (x along the building's
# bearing) and re-centred on the bbox, so keep-outs are the footprint bbox + 1.5 m and the runtime drops only the OSM block each one replaces. Self-contained: private _eh_* helpers.
# Far-field read (150-1000 m, bay side only): glazed lobby + stone cornice, a shaft in the group that carries the real colour (stucco / precast / glass), a poured slab or belt course per
# floor(s), glass ribbons, vertical piers, then a distinct crown per tower. Heights/crowns not surveyed; Icon/Strata/Tower 180 read as cream condo slabs, NBC/OSM 2501/46 m as offices.
# Budget: ~9,000 tris total.

def _eh_off(ring, d):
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

def _eh_dir(heading, bearing):
    b = math.radians(bearing); wx, wy = math.sin(b), math.cos(b); r = math.radians(heading)
    ex = (math.sin(r), math.cos(r)); ey = (-math.cos(r), math.sin(r))
    return (wx * ex[0] + wy * ex[1], wx * ey[0] + wy * ey[1])

def _eh_edges(ring, wdir=None, thr=-0.1, minlen=0.0):
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < max(minlen, 1e-6): continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if wdir and n[0] * wdir[0] + n[1] * wdir[1] < thr: continue
        out.append((a, b, L, t, n, i))
    return out

def _eh_fin(h, g, a, t, n, u0, u1, d, z0, z1):
    P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
    h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
    h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
    h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _eh_piers(h, g, ring, z0, z1, bay, w, d, wdir=None, thr=-0.1, minlen=3.0, margin=0.0):
    for a, b, L, t, n, i in _eh_edges(ring, wdir, thr, minlen):
        nb = max(1, int(round((L - 2 * margin) / bay)))
        for k in range(nb + 1):
            u = margin + (L - 2 * margin) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            _eh_fin(h, g, a, t, n, u0, u1, d, z0, z1)

def _eh_hash(*v):
    x = 2166136261
    for i in v: x = ((x ^ (int(round(i * 7)) & 0xffff)) * 16777619) & 0xffffffff
    return (x >> 8) & 0xffff

def _eh_slabs(h, ring, wd, z0, z1, step, g, d=0.55, hgt=0.45, thr=-0.1, minlen=4.0):
    """Floor-edge slab / belt course on the visible edges: front + underside strips only (no caps)."""
    off = _eh_off(ring, d); n_ = len(ring)
    for a, b, L, t, n, i in _eh_edges(ring, wd, thr, minlen):
        oa, ob = off[i], off[(i + 1) % n_]
        z = z0 + step
        while z < z1 - 0.2:
            h.quad(g, (oa[0], oa[1], z - hgt), (ob[0], ob[1], z - hgt), (ob[0], ob[1], z), (oa[0], oa[1], z))
            h.quad(g, (a[0], a[1], z - hgt), (b[0], b[1], z - hgt), (ob[0], ob[1], z - hgt), (oa[0], oa[1], z - hgt))
            z += step

def _eh_ribbons(h, ring, wd, z0, z1, step, hgt, g, bay=0, thr=-0.1, minlen=4.0, off=0.07, mix=False, margin=0.6):
    """Window ribbon per storey on visible edges; with bay > 0 each bay is its own pane (seeded glass/dark/warm/blind tones, so the face is not uniform)."""
    for a, b, L, t, n, i in _eh_edges(ring, wd, thr, minlen):
        P = lambda u, z: (a[0] + t[0] * u + n[0] * off, a[1] + t[1] * u + n[1] * off, z)
        z = z0
        while z + step <= z1 + 0.01:
            zb, zt = z + step - hgt - 0.6, z + step - 0.6
            if bay > 0:
                nb = max(1, int(round((L - 2 * margin) / bay)))
                for k in range(nb):
                    u0 = margin + (L - 2 * margin) * k / nb + 0.25; u1 = margin + (L - 2 * margin) * (k + 1) / nb - 0.25
                    r = _eh_hash(a[0] + u0, a[1], zb) % 20 if mix else 0
                    gg = g if r < 11 else ("darkglass" if r < 15 else ("window" if r < 19 else "paint"))
                    h.quad(gg, P(u0, zb), P(u1, zb), P(u1, zt), P(u0, zt))
            else:
                h.quad(g, P(margin, zb), P(L - margin, zb), P(L - margin, zt), P(margin, zt))
            z += step

def _eh_balc(h, ring, wd, z0, z1, fl, every, slab, ribbon, bay, fin_w, fin_d, thr=-0.1, minlen=5.0, ledge=0.55):
    _eh_slabs(h, ring, wd, z0, z1, fl * every, slab, ledge, 0.4, thr, minlen)
    _eh_ribbons(h, ring, wd, z0, z1, fl * every, fl * every - 1.3, ribbon, bay, thr, minlen, 0.07, mix=True, margin=0.5)
    if bay > 0: _eh_piers(h, slab, ring, z0, z1, bay, fin_w, fin_d, wd, thr, minlen, margin=0.2)

def _eh_clutter(h, ring, top, k=1.0):
    c = centroid(ring); m = min(max(p[0] for p in ring) - min(p[0] for p in ring), max(p[1] for p in ring) - min(p[1] for p in ring)) * k
    h.obox("concrete", c[0], c[1], 0.0, m * 0.18, m * 0.14, top, top + 3.2)
    h.obox("metal", c[0] + m * 0.22, c[1] - m * 0.1, 0.0, 1.8, 1.3, top, top + 2.2)
    h.obox("roof", c[0] - m * 0.24, c[1] + m * 0.12, 0.0, 1.4, 1.0, top, top + 1.8)
    h.beam("metal", (c[0] + m * 0.22, c[1] - m * 0.1, top + 2.2), (c[0] + m * 0.22, c[1] - m * 0.1, top + 8.5), 0.12)
    h.box("metal", c[0] + m * 0.22 - 2.0, c[0] + m * 0.22 + 2.0, c[1] - m * 0.1 - 0.1, c[1] - m * 0.1 + 0.1, top + 6.0, top + 6.2, top=False)

def _eh_inset(ring, d): return _eh_off(ring, -d)

def _eh_rect_of(ring, d=0.0):
    xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
    return rect((max(xs) - min(xs)) / 2 - d, (max(ys) - min(ys)) / 2 - d, (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2)

def _eh_hero(name, lat, lon, head, ring_enu, pad=1.5):
    """ring_enu: metres east/north of (lat, lon). Rotate into the heading frame, recentre on the bbox, return (hero, local ring)."""
    r = math.radians(head); s, c = math.sin(r), math.cos(r)
    loc = [(e * s + n * c, -e * c + n * s) for e, n in ring_enu]
    xs = [p[0] for p in loc]; ys = [p[1] for p in loc]
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    ce, cn = cx * s - cy * c, cx * c + cy * s
    mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(lat))
    h = Hero(name, lat + cn / mlat, lon + ce / mlon, float(head), (max(xs) - min(xs)) / 2 + pad, (max(ys) - min(ys)) / 2 + pad)
    return h, ccw([(x - cx, y - cy) for x, y in loc])

def _eh_tower(h, ring, H, wd, body, pod, fl, bal=0, bay=4.4, slab="paint", ribbon="glass", belt=0, belt_g="stone", pier=None, crown="stepped", crown_ring=None,
              lobby="darkglass", fin_d=0.45, trim="stone", ledge=0.55, seed=1):
    """Podium (lobby storey + pilasters + cornice), shaft in `body`, balcony slabs / belt courses / piers, then a crown."""
    hs = H - {"stepped": 15.0, "screen": 9.0, "parapet": 5.0, "trellis": 15.0, "lantern": 17.0}[crown]
    h.prism(lobby, ring, SK, pod, top=False)
    _eh_piers(h, trim, ring, 0.0, pod, 4.2, 0.8, 0.45, wd, -0.1, 5.0, margin=0.2)
    h.prism(trim, _eh_off(ring, 0.6), pod, pod + 0.9, top=False)
    h.prism(body, ring, pod + 0.9, hs, top=False)
    z0 = pod + 0.9
    if bal: _eh_balc(h, ring, wd, z0, hs, fl, bal, slab, ribbon, bay, 0.4, fin_d, ledge=ledge)
    if belt:
        _eh_slabs(h, ring, wd, z0, hs, fl * belt, belt_g, 0.45, 0.7)
        if not bal: _eh_ribbons(h, ring, wd, z0, hs, fl * belt, fl * belt - 1.6, ribbon, 0, -0.1, 5.0, 0.07)
    if pier: _eh_piers(h, pier, ring, z0, hs, bay, 0.6, 0.5, wd, -0.1, 5.0, margin=0.15)
    h.prism(trim, _eh_off(ring, 0.6), hs, hs + 1.0, top=False)
    z = hs + 1.0
    cr = crown_ring if crown_ring else _eh_inset(ring, 2.4)
    if crown == "stepped":
        r2 = _eh_rect_of(cr, 2.5) if crown_ring else _eh_inset(cr, 2.6)
        h.prism(body, cr, z, z + 6.0, top_g="roof"); _eh_piers(h, "paint", cr, z, z + 6.0, 4.5, 0.4, 0.35, wd, -0.1, 4.0)
        h.prism(trim, _eh_off(cr, 0.4), z + 6.0, z + 6.7, top=False); z += 6.7
        h.prism(body, r2, z, z + 4.0, top_g="roof")
        for p in r2: h.box("paint", p[0] * 0.96 - 0.3, p[0] * 0.96 + 0.3, p[1] * 0.96 - 0.3, p[1] * 0.96 + 0.3, z + 4.0, z + 6.0)
        _eh_clutter(h, r2, z + 4.0, 0.9)
    elif crown == "screen":
        h.prism(body, cr, z, z + 5.0, top_g="roof"); _eh_piers(h, "metal", cr, z, z + 5.0, 2.2, 0.35, 0.3, wd, -0.1, 4.0, margin=0.1)
        h.prism(trim, _eh_off(cr, 0.35), z + 5.0, z + 5.6, top=False)
        r2 = _eh_rect_of(cr, 5.0); h.prism("concrete", r2, z + 5.0, z + 8.0, top_g="roof")
        _eh_clutter(h, r2, z + 8.0, 0.8)
    elif crown == "parapet":
        h.prism("paint", cr, z, z + 2.2, top_g="roof"); _eh_piers(h, "paint", cr, z, z + 2.2, 5.0, 0.5, 0.3, wd, -0.1, 4.0)
        _eh_clutter(h, cr, z + 2.2, 1.0)
    elif crown == "trellis":
        r1 = _eh_rect_of(cr, 1.0) if crown_ring else cr
        h.prism(body, r1, z, z + 6.0, top_g="roof"); _eh_piers(h, "paint", r1, z, z + 6.0, 4.5, 0.4, 0.35, wd, -0.1, 4.0)
        z += 6.0; r2 = _eh_rect_of(r1, 3.5)
        h.prism(body, r2, z, z + 5.0, top_g="roof"); z += 5.0
        xr = max(abs(p[0]) for p in r2); yr = max(abs(p[1]) for p in r2); cc = centroid(r2)
        for sx in (-1, 1):
            for sy in (-1, 1): h.box("paint", cc[0] + sx * xr * 0.94 - 0.3, cc[0] + sx * xr * 0.94 + 0.3, cc[1] + sy * yr * 0.94 - 0.3, cc[1] + sy * yr * 0.94 + 0.3, z, z + 4.0)
        h.box("paint", cc[0] - xr, cc[0] + xr, cc[1] - 0.2, cc[1] + 0.2, z + 4.0, z + 4.5); h.box("paint", cc[0] - 0.2, cc[0] + 0.2, cc[1] - yr, cc[1] + yr, z + 4.0, z + 4.5)
        _eh_clutter(h, r2, z, 0.6)
    elif crown == "lantern":
        r1 = _eh_rect_of(cr, 0.8) if crown_ring else cr
        h.prism(body, r1, z, z + 5.0, top_g="roof"); z += 5.0
        r2 = _eh_rect_of(r1, 4.0)
        h.prism("glass", r2, z, z + 7.0, top_g="roof"); _eh_piers(h, "metal", r2, z, z + 7.0, 3.0, 0.3, 0.25, wd, -0.1, 3.0)
        h.prism(trim, _eh_off(r2, 0.4), z + 7.0, z + 7.7, top=False)
        cc = centroid(r2); h.beam("metal", (cc[0], cc[1], z + 7.7), (cc[0], cc[1], z + 18.0), 0.14)
        h.obox("concrete", cc[0] - 5.0, cc[1], 0.0, 2.0, 1.6, z + 7.7, z + 10.5)
    return h

BAY = 225.0     # compass bearing the bay faces are judged against (downtown: bay lies west/south-west)

# ======================= B09 East Village =====================================================================================================================================
# Icon Condominiums: 25-storey cream condo slab, balcony slab at every floor, dark lobby, stepped crown.
_h, _r = _eh_hero("Icon", 32.708935, -117.15532, 178,
                  [(0.8, -17.9), (-9.8, -17.9), (-10.8, 17.7), (9.8, 17.7), (10.8, -17.4)])
_eh_tower(_h, _r, 78.0, _eh_dir(_h.heading, BAY), "stucco", 6.0, 3.05, bal=1, bay=4.4, slab="paint", ribbon="glass", crown="stepped")

# Strata: 26-storey tan stucco tower, chamfered NE end, dense balconies with grey fins, rooftop trellis. Crown uses the bbox rect (the footprint has 1-2 m notches).
_h, _r = _eh_hero("Strata", 32.711147, -117.155879, 179,
                  [(-8.2, -24.5), (-9.2, -2.4), (-11.2, -2.9), (-11.7, 17.7), (-2.1, 18.2), (-2.6, 26.7), (1.9, 25.7), (5.9, 22.7), (9.4, 18.2), (11.4, 13.2), (11.9, 4.7), (8.4, -1.9), (8.9, -24.5)])
_eh_tower(_h, _r, 85.0, _eh_dir(_h.heading, BAY), "stucco", 6.0, 3.05, bal=1, bay=4.0, slab="concrete", ribbon="darkglass", crown="trellis", crown_ring=_eh_rect_of(_r, 3.0), fin_d=0.5)

# NBC San Diego (office tower at 225 Broadway side): glass curtain wall with precast corner piers and stone belts every third floor, louvered double crown.
_h, _r = _eh_hero("NBC San Diego", 32.715272, -117.162464, 0,
                  [(-15.9, 24.3), (15.7, 24.3), (15.7, -24.4), (-15.4, -24.4)])
_eh_tower(_h, _r, 93.0, _eh_dir(_h.heading, BAY), "glass", 8.0, 4.1, belt=3, belt_g="stone", pier="precast", crown="screen", lobby="darkglass", trim="stone")
for _sx in (-1, 1):                                                                                        # full-height precast corner towers
    for _sy in (-1, 1):
        _h.box("precast", min(_sx * 15.8, _sx * 13.2), max(_sx * 15.8, _sx * 13.2) + (0.3 if _sx > 0 else 0), min(_sy * 24.4, _sy * 21.8), max(_sy * 24.4, _sy * 21.8), 8.9, 84.0)

# unnamed 55 m block on Park Blvd: L-shaped precast hotel/office, stone belt every 2 floors, parapet crown.
_h, _r = _eh_hero("East Village L-block (Park Blvd)", 32.709936, -117.157697, 179,
                  [(15.4, 32.4), (16.4, -31.3), (-12.7, -31.8), (-13.2, -18.3), (-17.2, -18.3), (-17.7, 25.4), (-7.7, 25.4), (-7.7, 31.9)])
_eh_tower(_h, _r, 55.0, _eh_dir(_h.heading, BAY), "precast", 5.0, 3.6, belt=2, belt_g="paint", ribbon="darkglass", bay=0, crown="parapet", lobby="glass", trim="stone")
_h.box("stone", -17.0, -8.0, -31.0, -20.0, 5.0, 8.2)                                                         # entry canopy block on the SW corner stub

# Tower 180: 33-storey tan residential tower with floor-by-floor balconies, glass lantern crown and mast.
_h, _r = _eh_hero("Tower 180", 32.716062, -117.163185, 179,
                  [(14.9, -19.4), (-14.2, -19.9), (-14.7, 16.7), (-16.7, 17.2), (-16.7, 19.2), (14.4, 19.7)])
_eh_tower(_h, _r, 107.0, _eh_dir(_h.heading, BAY), "precast", 7.0, 3.05, bal=1, bay=4.6, slab="paint", ribbon="glass", crown="lantern", crown_ring=_eh_rect_of(_r, 2.0), fin_d=0.5)

# ======================= B06 Coronado / Harbor Island =========================================================================================================================
# Andrew Mills Hall (NAB Coronado barracks): the real OSM ring is a rectilinear C of low wings; pale stucco, storey ribbons, terracotta parapet cap.
_h, _r = _eh_hero("Andrew Mills Hall", 32.703702, -117.188749, 116,
                  [(-27.0, 67.1), (30.2, 39.0), (25.2, 28.9), (14.1, 34.5), (-3.4, -1.7), (-0.4, -3.2), (-3.9, -10.7), (-6.4, -9.2), (-15.0, -26.3), (-5.4, -31.3), (-2.4, -24.8),
                   (53.3, -51.9), (50.3, -57.9), (52.8, -59.4), (51.3, -62.9), (47.3, -60.9), (45.3, -65.4), (-39.1, -24.3), (-35.6, -16.2), (-32.0, -18.3), (-2.4, 42.5),
                   (-6.9, 44.5), (-10.5, 38.0), (-31.0, 48.0), (-28.0, 54.0), (-30.5, 55.0), (-29.0, 58.0), (-31.0, 59.0)])
_wd = _eh_dir(_h.heading, 45.0)                      # Glorietta / Coronado Bay side: north-east
_H = 26.0; _fl = 4.3
_h.prism("darkglass", _r, SK, 3.0, top=False)
_h.prism("stucco", _r, 3.0, _H, top_g="roof")
_eh_slabs(_h, _r, _wd, 3.0, _H, _fl, "paint", 0.35, 0.5, thr=-0.2, minlen=5.0)
_eh_ribbons(_h, _r, _wd, 3.0, _H, _fl, 1.8, "window", 3.8, -0.2, 5.0, 0.07, mix=True, margin=0.8)
_eh_piers(_h, "paint", _r, 3.0, _H, 7.6, 0.5, 0.3, _wd, -0.2, 10.0, margin=0.3)
_h.prism("terracotta", _eh_off(_r, 0.5), _H, _H + 1.1, top=False)                                            # tile coping
_h.prism("stucco", _eh_inset(_r, 0.6), _H + 1.1, _H + 1.7, top_g="roof")
for _k, (_x, _y) in enumerate(((2.5, 20.0), (-37.0, 33.0), (42.0, -31.0), (-10.0, -34.0))):                    # stair / mech penthouses
    _h.obox("stucco", _x, _y, 0.0, 3.2, 2.6, _H + 1.0, _H + 4.4); _h.obox("roof", _x, _y, 0.0, 3.3, 2.7, _H + 4.4, _H + 4.8)
_eh_clutter(_h, rect(7.0, 5.0, 25.0, -31.0), _H + 1.7, 0.6)

# OSM 2501 (47 m, 4-sided plan; the OSM way 451435832 here carries a Neyensch Printers tag but the Neyensch hero is OSM 2902 in hero_K_last6.py): industrial-office block, grey precast with continuous darkglass ribbons, loading podium, stack + roof plant.
_h, _r = _eh_hero("Pacific Hwy printing-works office block (OSM 2501)", 32.732181, -117.17337, 70,
                  [(-33.5, 9.3), (18.7, 28.4), (32.8, -9.2), (-17.4, -28.8)])
_wd = _eh_dir(_h.heading, 225.0)
_H = 47.0
_h.prism("concrete", _r, SK, 9.0, top=False)                                                                  # solid printing-hall base
_eh_piers(_h, "stone", _r, 0.0, 9.0, 6.0, 0.7, 0.4, _wd, -0.1, 6.0, margin=0.3)
_h.prism("precast", _r, 9.0, _H, top=False)
_eh_ribbons(_h, _r, _wd, 9.0, _H, 4.2, 2.0, "darkglass", 0, -0.1, 6.0, 0.07, margin=0.8)
_eh_slabs(_h, _r, _wd, 9.0, _H, 4.2, "concrete", 0.4, 0.55, thr=-0.1, minlen=6.0)
_h.prism("concrete", _eh_off(_r, 0.5), _H, _H + 1.2, top_g="roof")
_cr = _eh_inset(_r, 2.2)
_h.prism("precast", _cr, _H + 1.2, _H + 5.5, top_g="roof"); _eh_piers(_h, "metal", _cr, _H + 1.2, _H + 5.5, 2.4, 0.3, 0.25, _wd, -0.1, 4.0)
_eh_clutter(_h, _eh_inset(_cr, 6.0), _H + 5.5, 1.0)
_h.obox("concrete", 0.0, 0.0, 0.0, 1.4, 1.4, _H + 1.2, _H + 17.0)                                              # exhaust stack
for _sx in (-1, 1): _h.obox("concrete", _sx * 24.0, 6.0 * _sx - 3.0, 0.0, 5.0, 3.5, 9.0, 12.5)                    # dock bays

# unnamed 46 m office slab north of Neyensch: long glass-and-precast slab with end cores (concrete) and a plant crown.
_h, _r = _eh_hero("Harbor Island north office slab", 32.733734, -117.176766, 145,
                  [(-9.4, 37.4), (31.8, -21.3), (9.2, -37.4), (-31.4, 20.8), (-23.4, 26.8), (-23.9, 27.3)])
_eh_tower(_h, _r, 45.7, _eh_dir(_h.heading, 225.0), "glass", 5.0, 3.9, belt=1, belt_g="precast", ribbon="glass", bay=0, crown="screen", lobby="darkglass", trim="concrete")
_xs = [p[0] for p in _r]; _ys = [p[1] for p in _r]
for _x0, _x1 in ((min(_xs), min(_xs) + 4.0), (max(_xs) - 4.0, max(_xs))):
    _h.box("concrete", _x0, _x1, -4.5, 4.5, 5.9, 37.7)

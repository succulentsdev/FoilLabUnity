# downtown_infill.py: the tall downtown San Diego towers behind the waterfront row that were still flat OSM extrusions (Pacific Hwy / Broadway / Ash corridor and
# the stepped tower beside the Marriott), each a new hero from its OSM footprint (Resources/Skylines/sandiego.bytes, anchor = footprint centroid lat/lon, rings in
# metres east/north of it, heading 90). Far-field read only (150 m+): a dark glazed lobby storey and a stone cornice, the shaft in one material zone (precast with
# punched windows, or glass curtain) split by two pale mechanical-floor bands, pale corner piers on the plan's corners, then a setback crown, a lantern ring and a
# roof plant block. The keep-out box is the footprint bbox + 4 m so the flat OSM box is cleared. Heights are the OSM heights (real m). Names are by location only:
# the OSM footprints carry no names, so no building identification is claimed. Quality pass: real recessed-bay facades (deep piers over a dark recessed body, floor ledges, seeded glass tints), water-facing faces only.
# Likely identities by address/height (not from OSM names): Pacific Hwy at Broadway 145 m = Electra (700 W E St, 475 ft); Broadway curved 140 m glass = Pacific Gate (888 W E St, 458 ft);
# Pacific Hwy North/South 128 m = The Grande North/South at Santa Fe Place (420 ft). Ash/Kettner, Hawthorn slab and the stepped tower are not identified.
# This file is exec'd first (alphabetical) and also defines the shared _bq_* facade helpers used by emerald/harborclub/oneamerica/symphony.

def _di_off(ring, d):
    """Offset a CCW ring outward by d metres (miter join, clamped)."""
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


import random as _bq_random

def _bq_dir(h, bearing=225.0):
    """Unit vector (hero-local x,y) pointing from the hero toward the water (compass bearing, the bay lies SW of downtown)."""
    b = math.radians(bearing); wx, wy = math.sin(b), math.cos(b); r = math.radians(h.heading)
    ex = (math.sin(r), math.cos(r)); ey = (-math.cos(r), math.sin(r))
    return (wx * ex[0] + wy * ex[1], wx * ey[0] + wy * ey[1])

def _bq_edges(ring, wdir=None, thr=-0.1, minlen=0.0):
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < max(minlen, 1e-6): continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if wdir and n[0] * wdir[0] + n[1] * wdir[1] < thr: continue
        out.append((a, b, L, t, n, i))
    return out

def _bq_fin(h, g, a, t, n, u0, u1, d, z0, z1):
    """A fin on the wall edge starting at a (tangent t, outward n) from u0 to u1, d proud: front + two sides (6 tris)."""
    P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
    h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
    h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
    h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _bq_piers(h, g, ring, z0, z1, bay, w, d, wdir=None, thr=-0.1, minlen=3.0, margin=0.0, edge_fn=None):
    """Vertical fins every ~bay metres along each (water-facing) edge, ends included."""
    for a, b, L, t, n, i in _bq_edges(ring, wdir, thr, minlen):
        nb = max(1, int(round((L - 2 * margin) / bay)))
        for k in range(nb + 1):
            u = margin + (L - 2 * margin) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            _bq_fin(h, g, a, t, n, u0, u1, d, z0, z1)

def _bq_tint(h, g, ring, z0, z1, bay, pitch, frac, rnd, d=0.06, w=0.5, wdir=None, thr=-0.1, margin=0.0, minlen=3.0):
    """Seeded per-pane tone variation: random cells (one bay wide, `pitch` tall) re-skinned in another group, d proud of the body."""
    for a, b, L, t, n, i in _bq_edges(ring, wdir, thr, minlen):
        nb = max(1, int(round((L - 2 * margin) / bay)))
        for k in range(nb):
            ua = margin + (L - 2 * margin) * k / nb + w / 2 + 0.15; ub = margin + (L - 2 * margin) * (k + 1) / nb - w / 2 - 0.15
            if ub <= ua: continue
            z = z0
            while z + pitch <= z1 + 1e-6:
                if rnd.random() < frac:
                    P = lambda u, zz: (a[0] + t[0] * u + n[0] * d, a[1] + t[1] * u + n[1] * d, zz)
                    h.quad(g, P(ua, z), P(ub, z), P(ub, z + pitch), P(ua, z + pitch))
                z += pitch

def _bq_ledge(h, g, ring, z0, z1, d, wdir=None, thr=-0.1, bottom=True, top=False, minlen=0.0):
    """A horizontal band (spandrel / balcony slab edge) d proud of the wall, mitred at the corners: front (+ underside, + top)."""
    r = ccw(ring); off = _di_off(r, d); n_ = len(r)
    for a, b, L, t, n, i in _bq_edges(r, wdir, thr, minlen):
        oa, ob = off[i], off[(i + 1) % n_]
        h.quad(g, (oa[0], oa[1], z0), (ob[0], ob[1], z0), (ob[0], ob[1], z1), (oa[0], oa[1], z1))
        if bottom: h.quad(g, (a[0], a[1], z0), (b[0], b[1], z0), (ob[0], ob[1], z0), (oa[0], oa[1], z0))
        if top: h.quad(g, (oa[0], oa[1], z1), (ob[0], ob[1], z1), (b[0], b[1], z1), (a[0], a[1], z1))

def _bq_gable(h, g, cx, cy, ang, hx, hy, z0, z1):
    """Triangular (gable) prism: ridge along the local x of a rotated frame, eaves at +-hy, apex at z1."""
    c, s = math.cos(ang), math.sin(ang)
    P = lambda x, y, z: (cx + c * x - s * y, cy + s * x + c * y, z)
    h.quad(g, P(-hx, -hy, z0), P(hx, -hy, z0), P(hx, 0, z1), P(-hx, 0, z1))
    h.quad(g, P(hx, hy, z0), P(-hx, hy, z0), P(-hx, 0, z1), P(hx, 0, z1))
    h.poly(g, [P(hx, -hy, z0), P(hx, hy, z0), P(hx, 0, z1)]); h.poly(g, [P(-hx, hy, z0), P(-hx, -hy, z0), P(-hx, 0, z1)])

def _bq_mast(h, x, y, z, hh, arms=2.2):
    h.beam("metal", (x, y, z), (x, y, z + hh), 0.2)
    for k, f in enumerate((0.55, 0.8)):
        h.box("metal", x - arms * (1 - 0.3 * k), x + arms * (1 - 0.3 * k), y - 0.12, y + 0.12, z + hh * f, z + hh * f + 0.2, top=False)


def _di_hero(name, lat, lon, ring, H, shaft="glass", piers=True, crown=6.0, seed=1, fl=3.5, bay=3.6, led_every=4, crown_style="tier"):
    xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2         # recentre on the bbox so the keep box is tight
    mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(lat))
    ring = ccw([(x - cx, y - cy) for x, y in ring])
    h = Hero(name, lat + cy / mlat, lon + cx / mlon, 90.0, (max(xs) - min(xs)) / 2 + 4.0, (max(ys) - min(ys)) / 2 + 4.0)
    rnd = _bq_random.Random(seed); wd = _bq_dir(h)
    pod = 9.0; hs = H - crown - 3.0; glassy = shaft == "glass"
    # recessed body: dark behind the piers for masonry towers, curtain glass for glass towers
    h.prism("darkglass" if not glassy else "glass", ring, pod + 1.6, hs, top=False)
    h.prism("darkglass", ring, SK, pod, top=False)                       # lobby / retail storey
    _bq_piers(h, "stone", ring, 0.0, pod, 4.5, 0.9, 0.5, wd, -0.1, 5.0) # podium pilasters
    h.prism("stone", _di_off(ring, 0.6), pod, pod + 1.6, top=False)      # podium cornice
    zb = (pod + (hs - pod) * 0.40, pod + (hs - pod) * 0.74)
    pw, pd = (0.5, 0.35) if glassy else (1.0, 0.7)                       # glass towers: slim mullions; masonry: deep piers
    pg = "paint" if glassy else shaft
    runs = ((pod + 1.6, zb[0]), (zb[0] + 1.9, zb[1]), (zb[1] + 1.9, hs))
    _bq_piers(h, pg, ring, pod + 1.6, hs, bay, pw, pd, wd, -0.1, 4.0)
    for ra, rb in runs:
        _bq_tint(h, "glass" if not glassy else "darkglass", ring, ra + 0.4, rb - 0.4, bay, fl * 2, 0.2, rnd, 0.06, pw, wd, -0.1)
        z = ra + fl * led_every * 0.5
        while z < rb - 1.0:                                              # floor ledges (spandrel / balcony slab edges)
            _bq_ledge(h, "paint" if glassy else shaft, ring, z, z + 0.45, 0.3 if glassy else 0.5, wd, -0.1)
            z += fl * led_every
    for z0 in zb: h.prism("stone", _di_off(ring, 0.5), z0, z0 + 1.9, top=False)   # mechanical / amenity bands
    h.prism("stone", _di_off(ring, 0.6), hs, hs + 1.2, top=False)        # crown cornice
    c = centroid(ring); r2 = _di_off(ring, -2.2) if len(ring) <= 10 else scale(ring, 0.86, c)
    h.prism(shaft if not glassy else "glass", r2, hs + 1.2, hs + 1.2 + crown, top_g="roof")         # setback crown tier
    _bq_piers(h, pg, r2, hs + 1.2, hs + 1.2 + crown, bay, pw, pd * 0.7, wd, -0.1, 4.0)
    top = hs + 1.2 + crown
    ex = max(xs) - min(xs); ey = max(ys) - min(ys); m = min(ex, ey)
    if crown_style == "frame":   # open corner frame rising past the roof (Electra-style crown)
        for p in r2[:4]:
            q = (p[0] * 0.9, p[1] * 0.9); h.box("stone", q[0] - 0.7, q[0] + 0.7, q[1] - 0.7, q[1] + 0.7, top, top + 5.5)
        h.box("stone", -m * 0.3, m * 0.3, -m * 0.3, m * 0.3, top + 5.5, top + 6.3)
    elif crown_style == "pyramid":
        h.pyramid("roof", scale(r2, 0.7, c), top, top + 7.0)
    h.obox("concrete", 0.0, 0.0, 0.0, m * 0.18, m * 0.14, top, top + 3.0)   # roof plant
    for k in (-1, 1): h.box("darkglass", k * m * 0.18 - 0.1, k * m * 0.18 + 0.1, -m * 0.14 - 0.05, -m * 0.14 + 0.05, top + 0.6, top + 2.4, top=False)   # louvres
    h.obox("metal", m * 0.14, -m * 0.12, 0.0, 1.8, 1.4, top, top + 3.0)
    _bq_mast(h, m * 0.14, -m * 0.12, top + 3.0, 8.0)
    return h

def _di_stepped(name, lat, lon, tiers):
    """The stepped tower beside the Marriott: OSM tiers (height, ring) smallest footprint tallest; each tier is the slice from the next lower tier's roof up."""
    tiers = sorted(tiers, key=lambda t: t[0])
    allp = [p for _, r in tiers for p in r]; xs = [p[0] for p in allp]; ys = [p[1] for p in allp]
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(lat))
    h = Hero(name, lat + cy / mlat, lon + cx / mlon, 90.0, (max(xs) - min(xs)) / 2 + 4.0, (max(ys) - min(ys)) / 2 + 4.0)
    rnd = _bq_random.Random(11); wd = _bq_dir(h)
    z0 = SK
    for i, (H, r) in enumerate(tiers):
        r = ccw([(x - cx, y - cy) for x, y in r])
        g = "precast" if H < 100 else "glass"
        if z0 == SK:
            h.prism("darkglass", r, SK, 8.0, top=False); _bq_piers(h, "stone", r, 0.0, 8.0, 4.5, 0.9, 0.5, wd, -0.1, 5.0)
            za = 8.0
        else: za = z0
        h.prism("darkglass" if g == "precast" else "glass", r, za, H - 1.4, top=False)
        _bq_piers(h, "precast" if g == "precast" else "paint", r, za, H - 1.4, 3.8, 0.9 if g == "precast" else 0.5, 0.6 if g == "precast" else 0.3, wd, -0.1, 4.0)
        _bq_tint(h, "glass" if g == "precast" else "darkglass", r, za + 0.5, H - 2.0, 3.8, 7.0, 0.3, rnd, 0.06, 0.8, wd, -0.1)
        zz = za + 5.25
        while zz < H - 2.0:
            _bq_ledge(h, "precast" if g == "precast" else "paint", r, zz, zz + 0.45, 0.4, wd, -0.1); zz += 10.5
        h.prism("stone", _di_off(r, 0.4), H - 1.4, H, top=False)                  # a pale parapet band at every step
        h.cap("roof", r, H, True)
        z0 = H
    top = tiers[-1][0]
    h.obox("metal", 0.0, 0.0, 0.0, 2.0, 1.5, top, top + 3.0); _bq_mast(h, 0.0, 0.0, top + 3.0, 7.0)
    return h

# ---- footprints (metres east/north of the OSM centroid, heights from OSM) ------------------------------------------------------------------------------------
def _el_electra(name, lat, lon, ring0, H, seed=3):
    """Electra (700 W E St, 2008, 43 floors, 475 ft): pale glass tower rising from the preserved brick SDG&E base; water-facing (S + W) faces carry recessed
    glazing between slim white mullions, a precast spandrel and slab edge at every floor, a stacked corner-balcony run on the SW corner, one mechanical
    floor, a stone cornice, a setback crown tier and an open corner-frame top. Footprint/anchor/heights unchanged from the OSM footprint (identity: height
    145 m matches; the address is by Kettner/Broadway, the old 'Pacific Hwy' location label was only the OSM-street guess)."""
    xs = [p[0] for p in ring0]; ys = [p[1] for p in ring0]
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(lat))
    ring = ccw([(x - cx, y - cy) for x, y in ring0])
    h = Hero(name, lat + cy / mlat, lon + cx / mlon, 90.0, (max(xs) - min(xs)) / 2 + 4.0, (max(ys) - min(ys)) / 2 + 4.0)
    rnd = _bq_random.Random(seed); wd = _bq_dir(h)
    pod, fl, crown = 9.0, 3.3, 6.0
    hs = H - crown - 3.0
    top = hs + 1.2 + crown
    W = _bq_edges(ring, wd, -0.1, 5.0)                                   # water-facing edges (S and W)
    PT = lambda e, u, o, z: (e[0][0] + e[3][0] * u + e[4][0] * o, e[0][1] + e[3][1] * u + e[4][1] * o, z)
    def wbox(g, e, u0, u1, o0, o1, z0, z1, top_=True, bot=False):
        """Box proud of an edge: front, two ends, top (+bottom)."""
        h.quad(g, PT(e, u0, o1, z0), PT(e, u1, o1, z0), PT(e, u1, o1, z1), PT(e, u0, o1, z1))
        h.quad(g, PT(e, u1, o1, z0), PT(e, u1, o0, z0), PT(e, u1, o0, z1), PT(e, u1, o1, z1))
        h.quad(g, PT(e, u0, o0, z0), PT(e, u0, o1, z0), PT(e, u0, o1, z1), PT(e, u0, o0, z1))
        if top_: h.quad(g, PT(e, u0, o1, z1), PT(e, u1, o1, z1), PT(e, u1, o0, z1), PT(e, u0, o0, z1))
        if bot: h.quad(g, PT(e, u0, o0, z0), PT(e, u1, o0, z0), PT(e, u1, o1, z0), PT(e, u0, o1, z0))
    def wq(g, e, u0, u1, z0, z1, o):
        h.quad(g, PT(e, u0, o, z0), PT(e, u1, o, z0), PT(e, u1, o, z1), PT(e, u0, o, z1))
    # ---- tower body: dark recessed glazing on every side, brick base on the water faces -----------------------------------------------------------------------
    h.prism("darkglass", ring, pod, hs, top=False)                        # (starts on the brick base: the two walls were coplanar and z-fought)
    h.prism("terracotta", ring, SK, pod, top=False)                      # the preserved SDG&E brick base
    for e in W:
        a, b, L, t, n, i = e
        nb = max(2, int(round(L / 4.4)))
        for k in range(nb + 1):                                           # brick pilasters between the arched bays
            u = L * k / nb; wbox("stone", e, max(0.0, u - 0.45), min(L, u + 0.45), 0.0, 0.5, 0.0, pod - 0.6, True)
        for k in range(nb):
            ua, ub = L * k / nb + 0.9, L * (k + 1) / nb - 0.9
            wq("window", e, ua, ub, 1.2, pod - 2.4, 0.08)                 # tall bay window
            wbox("stone", e, ua - 0.25, ub + 0.25, 0.0, 0.4, 0.8, 1.2, True)          # sill
            wbox("stone", e, ua - 0.25, ub + 0.25, 0.0, 0.4, pod - 2.4, pod - 1.7, True, True)   # lintel
            wq("darkglass", e, ua, ub, pod - 1.7, pod - 0.8, 0.06)        # transom
    _bq_ledge(h, "stone", ring, 3.9, 4.3, 0.35, wd, -0.1, True, True)    # brick string course
    h.prism("stone", _di_off(ring, 0.7), pod, pod + 1.6, top=False)       # base cornice
    _bq_ledge(h, "stone", ring, pod + 1.6, pod + 1.9, 0.9, wd, -0.1, False, True)
    z0 = pod + 1.6
    nfl = int((hs - 1.5 - z0) / fl); mech = nfl // 2
    zs = [z0 + k * fl for k in range(nfl)]
    # ---- per-floor spandrel + slab edge, corner balconies --------------------------------------------------------------------------------------------------------
    sw = min(ring, key=lambda p: p[0] + p[1])                             # the SW (bay-facing) corner
    for k, z in enumerate(zs):
        if k == mech: continue
        ed = 0.5 if k % 2 == 0 else 0.42
        sg = "precast" if rnd.random() < 0.8 else "concrete"
        _bq_ledge(h, sg, ring, z + 1.0, z + 1.5, ed, wd, -0.1, True, True)       # slab edge
        _bq_ledge(h, "precast", ring, z + 1.5, z + 2.15, 0.22, wd, -0.1, False, False)   # spandrel panel face
    for k, z in enumerate(zs):                                            # corner balcony run: a few floors skip it (off-grid), alternating depth
        if k == mech or rnd.random() < 0.18: continue
        dxy = 2.6 + 0.4 * (k % 2)
        x0, y0 = sw[0] - 0.9, sw[1] - 0.9
        h.prism("concrete", [(x0, y0), (sw[0] + dxy, y0), (sw[0] + dxy, y0 + 0.3), (x0 + 0.3, y0 + 0.3), (x0 + 0.3, sw[1] + dxy), (x0, sw[1] + dxy)], z + 0.7, z + 1.0, top=True)
        h.quad("glass", (x0, y0, z + 1.0), (sw[0] + dxy, y0, z + 1.0), (sw[0] + dxy, y0, z + 2.1), (x0, y0, z + 2.1))   # glass guard S
        h.quad("glass", (x0, sw[1] + dxy, z + 1.0), (x0, y0, z + 1.0), (x0, y0, z + 2.1), (x0, sw[1] + dxy, z + 2.1))   # glass guard W
        h.beam("metal", (x0, y0, z + 2.1), (sw[0] + dxy, y0, z + 2.1), 0.04); h.beam("metal", (x0, y0, z + 2.1), (x0, sw[1] + dxy, z + 2.1), 0.04)
    # ---- mullions in three runs around the mechanical floor, plus off-grid pilasters ---------------------------------------------------------------------------
    zm0, zm1 = zs[mech], zs[mech] + fl
    for ra, rb in ((z0, zm0), (zm1, hs - 1.5)):
        _bq_piers(h, "paint", ring, ra + 1.0, rb + 1.0, 3.4, 0.4, 0.38, wd, -0.1, 5.0, 0.2)
    for e in W:
        for u in (e[2] * 0.31, e[2] * 0.67):                              # two off-grid deeper pilasters per face, partial height
            wbox("precast", e, u - 0.3, u + 0.3, 0.0, 0.6, z0 + 6.0, hs - 5.0, True)
    # mechanical floor: pale louvred band
    h.prism("stone", _di_off(ring, 0.5), zm0, zm1, top=False)
    for e in W:
        nb = max(3, int(round(e[2] / 2.2)))
        for k in range(nb): wq("metal", e, e[2] * (k + 0.2) / nb, e[2] * (k + 0.8) / nb, zm0 + 0.5, zm1 - 0.5, 0.58)
    # seeded per-pane tone variation
    for ra, rb in ((z0 + 1.4, zm0), (zm1 + 1.4, hs - 1.5)):
        _bq_tint(h, "glass", ring, ra, rb, 3.4, fl, 0.28, rnd, 0.08, 0.4, wd, -0.1)
        _bq_tint(h, "window", ring, ra, rb, 3.4, fl, 0.06, rnd, 0.1, 0.4, wd, -0.1)
        _bq_tint(h, "paint", ring, ra, rb, 3.4, fl, 0.03, rnd, 0.12, 0.4, wd, -0.1)   # a blind / curtain-drawn pane
    # lit non-water faces keep a cheap floor rhythm
    for k, z in enumerate(zs):
        if k != mech and k % 2 == 0:
            r_ = _di_off(ring, 0.25)
            for a, b, L, t, n, i in _bq_edges(ring, None, 2.0, 5.0):
                if n[0] * wd[0] + n[1] * wd[1] >= -0.1: continue
                oa, ob = r_[i], r_[(i + 1) % len(r_)]
                h.quad("precast", (oa[0], oa[1], z + 1.0), (ob[0], ob[1], z + 1.0), (ob[0], ob[1], z + 1.9), (oa[0], oa[1], z + 1.9))
    # ---- crown: cornice, setback tier, open corner frame -------------------------------------------------------------------------------------------------------
    h.prism("stone", _di_off(ring, 0.7), hs - 1.5, hs, top=False)
    _bq_ledge(h, "stone", ring, hs, hs + 0.3, 1.0, wd, -0.1, False, True)
    h.prism("stone", _di_off(ring, 0.45), hs, hs + 1.2, top=True)
    r2 = _di_off(ring, -2.2)
    h.prism("glass", r2, hs + 1.2, top, top_g="roof")
    _bq_piers(h, "paint", r2, hs + 1.2, top, 3.2, 0.35, 0.3, wd, -0.1, 4.0)
    for e in _bq_edges(r2, wd, -0.1, 4.0):
        for k in range(1, 3): _bq_ledge(h, "precast", r2, hs + 1.2 + k * 2.0, hs + 1.2 + k * 2.0 + 0.3, 0.2, wd, -0.1, True, False)
        break
    ctop = top + 5.5
    for p in r2[:4]:
        h.box("stone", p[0] - 0.65, p[0] + 0.65, p[1] - 0.65, p[1] + 0.65, top, ctop)
    for i in range(4):
        p, q = r2[i], r2[(i + 1) % 4]
        h.beam("stone", (p[0], p[1], ctop - 0.3), (q[0], q[1], ctop - 0.3), 0.3)
    m = min(max(xs) - min(xs), max(ys) - min(ys))
    h.obox("concrete", 0.0, 0.0, 0.0, m * 0.18, m * 0.14, top, top + 3.0)
    for kx in (-1, 1): h.box("darkglass", kx * m * 0.18 - 0.1, kx * m * 0.18 + 0.1, -m * 0.14 - 0.05, -m * 0.14 + 0.05, top + 0.6, top + 2.4, top=False)
    h.obox("metal", m * 0.14, -m * 0.12, 0.0, 1.8, 1.4, top, top + 3.0)
    h.box("metal", -m * 0.22, -m * 0.12, m * 0.1, m * 0.2, top, top + 1.4)     # cooling unit
    h.beam("metal", (-m * 0.05, m * 0.05, top), (-m * 0.05, m * 0.05, top + 7.0), 0.15)   # BMU post
    h.beam("metal", (-m * 0.05, m * 0.05, top + 7.0), (m * 0.12, m * 0.05, top + 7.0), 0.1)
    _bq_mast(h, m * 0.14, -m * 0.12, top + 3.0, 8.0)
    return h

_el_electra("Downtown Tower Pacific Hwy at Broadway", 32.715021, -117.169529, [(-17.4, 17.5), (17.7, 17.5), (17.7, -17.6), (-17.9, -17.6)], 145.0, seed=3)   # Electra
_di_hero("Downtown Tower Ash and Kettner", 32.718478, -117.167851,
         [(-1.3, -20.6), (-28.9, -20.6), (-28.9, 25.1), (29.9, 25.1), (30.4, -4.5), (-1.3, -4.5)], 143.0, "glass", seed=5, crown=7.0)
_di_hero("Downtown Slab Kettner and Hawthorn", 32.719399, -117.167167,
         [(17.6, 43.6), (19.1, 40.1), (20.1, -56.2), (-10.0, -56.7), (-17.6, -49.7), (-17.6, 35.6), (-11.6, 43.6)], 136.0, "precast", seed=7, bay=4.2)
# ---- Pacific Gate (888 W E St, KPF, ~41 floors): quality pass. Curtain-wall tower with the KPF vertical painted-metal fins, per-floor slab edges, seeded spandrel/pane tone, balcony slabs with glass rails, mech-floor band, stepped crown. (prefix _pg_)
def _pg_slab(h, g, a, t, n, u0, u1, d, z0, z1):
    """Closed slab box d proud of the wall edge (front, top, bottom, two ends)."""
    P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
    h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
    h.quad(g, P(u0, d, z1), P(u1, d, z1), P(u1, 0, z1), P(u0, 0, z1))
    h.quad(g, P(u0, 0, z0), P(u1, 0, z0), P(u1, d, z0), P(u0, d, z0))
    h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
    h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _pg_hero():
    name, lat, lon, H = "Downtown Tower Broadway curved", 32.715254, -117.170549, 140.0
    ring = [(-19.9, 20.7), (-1.8, 18.2), (20.8, 5.2), (27.8, -5.9), (22.8, -10.9), (21.3, -19.9), (10.8, -19.9), (-9.3, -13.4), (-23.4, -1.3), (-24.4, 7.2), (-17.8, 9.2), (-15.8, 19.7)]
    xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(lat))
    ring = ccw([(x - cx, y - cy) for x, y in ring])
    h = Hero(name, lat + cy / mlat, lon + cx / mlon, 90.0, (max(xs) - min(xs)) / 2 + 4.0, (max(ys) - min(ys)) / 2 + 4.0)
    rnd = _bq_random.Random(9); wd = _bq_dir(h)
    pod, crown, fl, bay = 9.0, 4.0, 3.3, 2.7
    hs = H - crown - 3.0; z0 = pod + 1.6
    zm = (z0 + (hs - z0) * 0.62, z0 + (hs - z0) * 0.62 + 3.3)        # mechanical floor
    # podium: dark glazed lobby/retail, stone pilasters, deep cornice, transom band
    h.prism("darkglass", ring, SK, pod, top=False)
    _bq_piers(h, "stone", ring, 0.0, pod, 4.5, 0.9, 0.5, wd, -0.1, 5.0)
    _bq_ledge(h, "metal", ring, 4.4, 4.7, 0.2, wd, -0.1, True, True)           # retail transom
    h.prism("stone", _di_off(ring, 0.6), pod, pod + 1.6, top=False)
    h.prism("stone", _di_off(ring, 0.25), pod + 1.6, pod + 1.9, top=False)
    # glass curtain-wall body + mechanical band
    h.prism("glass", ring, z0, hs, top=False)
    h.prism("steel", _di_off(ring, 0.12), zm[0], zm[1], top=False)
    _bq_ledge(h, "paint", ring, zm[0] - 0.3, zm[0], 0.4, wd, -0.1, True, True); _bq_ledge(h, "paint", ring, zm[1], zm[1] + 0.3, 0.4, wd, -0.1, True, True)
    # KPF vertical painted-metal fins: every bay full height (stop at the mech band), every 4th one deeper
    for a, b, L, t, n, i in _bq_edges(ring, wd, -0.1, 3.0):
        nb = max(1, int(round(L / bay)))
        for k in range(nb + 1):
            u = L * k / nb; deep = (k % 4 == 0)
            u0, u1 = (u, u + 0.24) if k == 0 else (u - 0.24, u) if k == nb else (u - 0.14, u + 0.14)
            dd = 0.8 if deep else 0.5
            _bq_fin(h, "paint", a, t, n, u0, u1, dd, z0, zm[0] - 0.3)
            _bq_fin(h, "paint", a, t, n, u0, u1, dd, zm[1] + 0.3, hs)
    # floor slab edges every storey (front + underside), skipping the mech floor
    z = z0 + fl
    while z < hs - 0.6:
        if not (zm[0] - 0.4 < z < zm[1] + 0.4):
            _bq_ledge(h, "steel", ring, z, z + 0.38, 0.1, wd, -0.1, True, False)
        z += fl
    # seeded spandrel / pane tone: dark, steel and pale-glass cells (2 floors tall), then a few clear dark panes
    for ra, rb in ((z0 + 0.5, zm[0] - 0.6), (zm[1] + 0.6, hs - 0.5)):
        _bq_tint(h, "darkglass", ring, ra, rb, bay, fl * 2, 0.20, rnd, 0.05, 0.24, wd, -0.1)
        _bq_tint(h, "steel", ring, ra + fl, rb, bay, fl, 0.07, rnd, 0.07, 0.24, wd, -0.1)
    # balconies: slab + dark glass rail on scattered bays, mostly on upper floors, none across the mech band
    for a, b, L, t, n, i in _bq_edges(ring, wd, -0.1, 4.0):
        nb = max(1, int(round(L / bay)))
        for k in range(1, nb - 1):
            for fi in range(3, 38, 3):
                zf = z0 + fl * fi
                if zf > hs - 4.0 or zm[0] - 3.5 < zf < zm[1] + 0.5: continue
                if rnd.random() > 0.2: continue
                u0, u1 = L * k / nb + 0.14, L * (k + 1) / nb - 0.14
                _pg_slab(h, "concrete", a, t, n, u0, u1, 1.5, zf, zf + 0.22)
                P = lambda u, o, zz: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, zz)
                h.quad("darkglass", P(u0, 1.5, zf + 0.22), P(u1, 1.5, zf + 0.22), P(u1, 1.5, zf + 1.25), P(u0, 1.5, zf + 1.25))
    # crown: parapet + cornice, setback glass tier with fins, rooftop plant, screen wall, mast
    h.prism("stone", _di_off(ring, 0.5), hs, hs + 1.2, top=False)
    c = centroid(ring); r2 = scale(ring, 0.86, c)
    h.prism("glass", r2, hs + 1.2, hs + 1.2 + crown, top_g="roof")
    for a, b, L, t, n, i in _bq_edges(r2, wd, -0.1, 3.0):
        nb = max(1, int(round(L / bay)))
        for k in range(nb + 1):
            u = L * k / nb; u0, u1 = (u, u + 0.22) if k == 0 else (u - 0.22, u) if k == nb else (u - 0.11, u + 0.11)
            _bq_fin(h, "paint", a, t, n, u0, u1, 0.5, hs + 1.2, hs + 1.2 + crown + 0.8)
    top = hs + 1.2 + crown
    _bq_ledge(h, "paint", r2, top - 0.2, top + 0.8, 0.3, wd, -0.1, False, True)
    m = 40.0
    h.obox("concrete", 2.0, 0.0, 0.0, m * 0.18, m * 0.12, top, top + 3.0)
    h.obox("metal", 2.0, 0.0, 0.0, m * 0.18 + 0.1, m * 0.12 + 0.1, top + 2.2, top + 3.1, top=False)
    h.obox("metal", -8.0, -5.0, 0.0, 2.2, 1.6, top, top + 2.6)
    for k in (-1, 1): h.box("darkglass", 2.0 + k * 3.0 - 0.1, 2.0 + k * 3.0 + 0.1, -m * 0.12 - 0.15, -m * 0.12 - 0.05, top + 0.5, top + 2.4, top=False)
    _bq_mast(h, -8.0, -5.0, top + 2.6, 9.0)
    return h
_pg_hero()
# ---- The Grande North / South (Pacific Hwy): pale blue-green glass twins, 3.3 m floors, cream spandrels + balcony slabs, a mechanical band, a colonnaded crown drum and a rounded cap ----
def _gr_smooth(ring, sub, k):
    """Hexagon ring subdivided `sub` per edge and blended k toward its mean circle (a rounded plan for the dome)."""
    c = centroid(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        for j in range(sub): t = j / sub; out.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
    R = sum(math.hypot(p[0] - c[0], p[1] - c[1]) for p in out) / len(out)
    res = []
    for p in out:
        d = math.hypot(p[0] - c[0], p[1] - c[1]) or 1.0; q = (c[0] + (p[0] - c[0]) * R / d, c[1] + (p[1] - c[1]) * R / d)
        res.append((p[0] + (q[0] - p[0]) * k, p[1] + (q[1] - p[1]) * k))
    return res

def _gr_loft(h, g, ra, za, rb, zb):
    n = len(ra)
    for i in range(n):
        j = (i + 1) % n
        h.quad(g, (ra[i][0], ra[i][1], za), (ra[j][0], ra[j][1], za), (rb[j][0], rb[j][1], zb), (rb[i][0], rb[i][1], zb))

def _gr_tower(name, lat, lon, ring, H, seed):
    xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(lat))
    ring = ccw([(x - cx, y - cy) for x, y in ring])
    h = Hero(name, lat + cy / mlat, lon + cx / mlon, 90.0, (max(xs) - min(xs)) / 2 + 4.0, (max(ys) - min(ys)) / 2 + 4.0)
    rnd = _bq_random.Random(seed); wd = _bq_dir(h); thr = -0.45
    fl = 3.3; pod = 9.0; hs = H - 21.0; c = centroid(ring)
    body = _di_off(ring, -0.4)                                          # recessed window wall (reveals 0.4 m behind the spandrels)
    # ---- podium: dark glazed lobby / retail storey between stone pilasters, canopy, cornice, planter plinth
    h.prism("darkglass", ring, SK, pod, top=False)
    _bq_piers(h, "stone", ring, 0.0, pod, 4.1, 0.9, 0.55, wd, thr, 4.0)
    _bq_ledge(h, "metal", ring, 4.6, 4.9, 1.4, wd, thr, top=True)       # shop canopy
    _bq_ledge(h, "stone", ring, 0.0, 0.7, 0.35, wd, thr)                # plinth
    _bq_ledge(h, "metal", ring, 3.0, 3.15, 0.08, wd, thr, bottom=False) # storefront transom
    _bq_ledge(h, "metal", ring, 7.2, 7.35, 0.08, wd, thr, bottom=False)
    for e in _bq_edges(ring, wd, thr, 4.0):                              # canopy hangers
        a, b, L, t, n, ei = e
        nh = max(1, int(round(L / 4.1)))
        for k in range(1, nh): _bq_fin(h, "metal", a, t, n, L * k / nh - 0.05, L * k / nh + 0.05, 1.35, 0.7, 4.6)
    _bq_ledge(h, "stone", ring, pod - 0.9, pod, 0.5, wd, thr, top=True) # podium cornice
    h.prism("stone", _di_off(ring, 0.5), pod, pod + 1.0, top=False)
    # ---- shaft: glass body, spandrel band + a balcony slab edge on every floor, mullions and deeper pilasters off the strict grid
    z0 = pod + 1.0
    h.prism("glass", body, z0, hs, top=False)
    nfl = int((hs - z0) / fl); zt = z0 + nfl * fl
    mech = nfl // 2 + 1                                                 # mechanical floors (louvred, no glazing)
    for e in _bq_edges(ring, wd, thr, 3.0):
        a, b, L, t, n, ei = e
        nb = max(1, int(round(L / 3.3)))
        for k in range(nb + 1):
            u = L * k / nb; deep = (k % 3 == 0) or k == nb
            w, d = (0.7, 0.6) if deep else (0.22, 0.3)
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            _bq_fin(h, "precast" if deep else "paint", a, t, n, u0, u1, d, z0, zt)
        # an off-grid stone pilaster pair on each long face
        if L > 18.0:
            for uu in (L * 0.31 + rnd.random(), L * 0.69 - rnd.random()): _bq_fin(h, "stone", a, t, n, uu, uu + 0.55, 0.5, z0, zt)
    for f in range(nfl):
        za = z0 + f * fl
        if f in (mech, mech + 1):
            _bq_ledge(h, "metal", ring, za + 0.1, za + fl - 0.1, 0.05, wd, thr, bottom=False, minlen=3.0)   # louvre screen
            continue
        _bq_ledge(h, "paint", ring, za + 2.15, za + fl, 0.12, wd, thr, bottom=False, minlen=3.0)            # spandrel panel
        _bq_ledge(h, "metal", body, za + 0.95, za + 1.03, 0.06, wd, thr, bottom=False, minlen=3.0)          # window transom
        _bq_ledge(h, "paint", ring, za + 0.0, za + 0.12, 0.2, wd, thr, bottom=True, minlen=3.0)             # head / sill line
        if f % 2 == 1:                                                                                       # balcony slab + glass railing
            _bq_ledge(h, "paint", ring, za + 2.0, za + 2.35, 1.15, wd, thr, bottom=True, top=True, minlen=3.0)
            _bq_ledge(h, "glass", ring, za + 2.35, za + 3.3, 1.15, wd, thr, bottom=False, minlen=3.0)
    _bq_tint(h, "darkglass", body, z0 + 0.3, mech * fl + z0, 3.3, fl, 0.22, rnd, 0.05, 0.4, wd, thr, 0.0, 3.0)
    _bq_tint(h, "window", body, z0 + (mech + 2) * fl, zt, 3.3, fl, 0.12, rnd, 0.05, 0.4, wd, thr, 0.0, 3.0)
    for zb in (z0 + mech * fl, z0 + (mech + 2) * fl):                    # mechanical-band cornices
        _bq_ledge(h, "precast", ring, zb - 0.25, zb + 0.25, 0.4, wd, thr, top=True, minlen=3.0)
    _bq_ledge(h, "precast", ring, zt - 0.1, hs, 0.5, wd, thr, top=True, minlen=3.0)
    # ---- crown: cornice, setback colonnade drum around a dark glazed lantern floor, rounded cap with a ribbed band, finial
    h.prism("stone", _di_off(ring, 0.6), hs, hs + 1.2, top=False)
    r2 = _di_off(ring, -1.8); zc0 = hs + 1.2; zc1 = zc0 + 5.6
    h.prism("darkglass", _di_off(r2, -0.45), zc0, zc1, top=False)
    h.prism("paint", r2, zc0, zc0 + 0.5, top=False)
    for p in r2:                                                          # colonnade posts (corners)
        h.box("precast", p[0] - 0.35, p[0] + 0.35, p[1] - 0.35, p[1] + 0.35, zc0, zc1, top=False)
    for i in range(len(r2)):                                              # intermediate posts on each side
        a, b = r2[i], r2[(i + 1) % len(r2)]
        for f in (0.25, 0.5, 0.75):
            q = (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f); h.box("precast", q[0] - 0.18, q[0] + 0.18, q[1] - 0.18, q[1] + 0.18, zc0, zc1, top=False)
    h.prism("stone", _di_off(r2, 0.35), zc1, zc1 + 0.8, top=False)        # drum cornice
    base = _gr_smooth(_di_off(r2, 0.2), 4, 0.6); zd = zc1 + 0.8
    prof = [(1.0, 0.0), (0.985, 0.07), (0.95, 0.16), (0.89, 0.27), (0.80, 0.40), (0.68, 0.54), (0.54, 0.68), (0.38, 0.81), (0.22, 0.92), (0.10, 0.98)]
    rings = [(scale(base, k, c), zd + 8.0 * s) for k, s in prof]
    for i in range(len(rings) - 1): _gr_loft(h, "roof" if i != 1 else "metal", rings[i][0], rings[i][1], rings[i + 1][0], rings[i + 1][1])
    ra, za = rings[-1]; h.pyramid("roof", ra, za, za + 1.2, c)
    h.beam("metal", (c[0], c[1], za + 1.2), (c[0], c[1], za + 5.0), 0.1)  # finial
    h.box("metal", c[0] - 0.8, c[0] + 0.8, c[1] - 0.08, c[1] + 0.08, za + 3.0, za + 3.2, top=False)
    return h

_gr_tower("Downtown Tower Pacific Hwy North", 32.718152, -117.170569,
          [(-17.5, 6.6), (2.6, 15.7), (15.1, 16.2), (15.1, -16.9), (2.1, -15.9), (-17.5, -5.4)], 128.0, 13)   # Grande North
_gr_tower("Downtown Tower Pacific Hwy South", 32.717388, -117.170575,
          [(-17.9, 6.8), (2.7, 15.8), (15.2, 16.3), (15.7, -16.8), (2.2, -16.3), (-17.9, -5.8)], 128.0, 17)   # Grande South
_di_stepped("Downtown Stepped Tower", 32.711150, -117.165277, [
    (74.0, [(-18.2, -21.3), (17.9, -21.3), (17.9, 18.9), (-18.2, 18.9)]),
    (110.0, [(-9.2, 15.9), (9.4, 15.9), (9.4, 10.8), (11.9, 7.8), (11.9, 3.3), (15.9, 3.3), (15.9, -3.7), (13.9, -3.7), (13.9, -18.3), (11.9, -21.3), (-12.2, -21.3), (-14.2, -18.3), (-14.2, -3.2), (-16.2, -3.2), (-16.2, 3.3), (-12.2, 3.3), (-10.7, 7.8), (-9.2, 11.3)]),
    (129.0, [(-6.7, 10.8), (10.4, 10.8), (11.9, 7.8), (11.9, -19.8), (-12.2, -19.8), (-12.2, 7.8), (-10.7, 7.8)]),
    (132.0, [(-6.7, 10.8), (6.4, 10.8), (6.4, -17.8), (-6.2, -18.3)]),
    (136.0, [(-6.7, 10.8), (6.4, 10.8), (6.4, -6.7), (-6.2, -6.7)]),
    (139.0, [(-6.7, 10.8), (6.4, 10.8), (6.4, 4.3), (-6.2, 4.8)])])

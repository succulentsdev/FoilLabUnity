# hero_J_backdrop.py: the BACKDROP behind the waterfront as seen from the bay (1-4 km): second-row downtown towers above the Hyatts/Marriott row, Pacific Hwy mid-rise strip,
# Cortez Hill (El Cortez + Discovery), Bankers Hill / Hillcrest ridge towers, Balboa Park (California Tower + Museum of Man, Spreckels Organ Pavilion, Air & Space rotunda),
# the MTS building and the Harbor Island hotels. Every footprint is the OSM/FLSK polygon (sandiego.bytes) about its centroid (anchor = centroid lat/lon, local x along the
# heading, y to its left), heights are the OSM values, keep-out = footprint bbox + 1.5 m. Only the water-facing walls (bearing _JB_WB) get facade detail (ribbon glazing,
# balcony slabs, piers, spandrels, lobby band); hidden faces are one plain prism. Crowns are from memory of the skyline, not surveyed (see report). Hills: hero z=0 = DEM ground.
# Self-contained (_jb_* helpers), exec'd into blender_sandiego_heroes.py (Hero, ccw, centroid, scale, rect, ngon, SK, math are provided by it).

_JB_D = {
    "emb_block": dict(lat=32.710157, lon=-117.172008, hd=161, H=30, ring=[(-31.9, 16.5), (32.8, 17.6), (32.9, 1.1), (27.2, 1.4), (27.0, -19.2), (-17.0, -18.9), (-16.6, -18.0), (-22.5, -18.1), (-22.8, -14.3), (-30.3, -14.3)]),
    "parkrow": dict(lat=32.714121, lon=-117.168264, hd=90, H=44, ring=[(-75.6, -17.8), (-75.6, 46.4), (63.0, 46.4), (63.0, -59.0), (10.3, -59.0), (9.8, -47.9), (-17.8, -47.9), (-17.8, -35.9), (-50.5, -35.9), (-50.5, -17.8)]),
    "embassyBig": dict(lat=32.711947, lon=-117.170512, hd=1, H=44, ring=[(28.8, 18.3), (29.8, -12.8), (28.9, -17.4), (26.9, -17.4), (28.4, -18.4), (21.5, -25.5), (20.0, -24.0), (20.0, -26.1), (15.5, -27.1), (-15.1, -26.7), (-15.2, -22.2), (-17.7, -24.7), (-22.3, -20.8), (-18.8, -17.7), (-29.3, -17.9), (-29.4, 16.8), (-27.4, 16.8), (-28.5, 18.3), (-21.1, 25.4), (-20.0, 23.9), (-20.1, 26.0), (-15.6, 27.0), (14.6, 26.6), (14.7, 21.5), (17.6, 24.6), (22.2, 20.7), (19.7, 18.1)]),
    "officedep": dict(lat=32.714038, lon=-117.170625, hd=1, H=42, ring=[(-31.1, 22.3), (26.1, 22.8), (26.4, 6.7), (31.9, 6.8), (32.2, -13.3), (26.7, -13.4), (27.0, -28.4), (10.4, -28.7), (10.2, -16.7), (-18.4, -16.7), (-23.8, -25.8), (-30.3, -25.9)]),
    "lp_apts": dict(lat=32.720097, lon=-117.170536, hd=90, H=30, ring=[(-6.6, 16.2), (-0.5, 10.1), (32.1, 10.1), (32.1, -12.9), (-28.6, -12.9), (-28.6, 16.2)]),
    "hampton": dict(lat=32.721276, lon=-117.170524, hd=90, H=37, ring=[(-27.7, 12.6), (-27.7, 20.6), (-29.7, 20.6), (-29.7, 29.1), (-7.1, 30.1), (-7.1, 26.6), (29.0, 26.1), (29.0, 7.6), (-1.6, 7.6), (-1.6, -5.0), (28.5, -5.0), (28.5, -26.6), (-30.2, -26.6), (-30.2, -13.5), (-27.7, -13.5), (-27.7, -6.0), (-9.6, -6.0), (-9.6, 12.6)]),
    "resinn": dict(lat=32.723366, lon=-117.170679, hd=168, H=34, ring=[(-24.6, 7.1), (-32.6, 8.3), (-33.8, 24.4), (-6.0, 24.7), (-6.3, -8.1), (4.8, -8.9), (6.2, 24.2), (34.0, 24.4), (33.6, 6.0), (23.9, 6.0), (22.6, -26.5), (4.2, -26.2), (1.7, -28.3), (-4.9, -27.9), (-7.0, -25.9), (-24.7, -24.7)]),
    "mts": dict(lat=32.7057, lon=-117.153397, hd=64, H=37, ring=[(-29.7, -16.2), (-29.3, 16.5), (29.7, 16.2), (29.3, -16.5)]),
    "unionbank": dict(lat=32.718107, lon=-117.159745, hd=90, H=119, ring=[(-18.9, 12.7), (18.8, 13.2), (18.8, -12.9), (-18.9, -12.9)]),
    "goldeneagle": dict(lat=32.717554, lon=-117.159722, hd=90, H=89, ring=[(31.2, -15.7), (-31.1, -15.7), (-31.1, 15.5), (30.7, 16.0)]),
    "tenfifty": dict(lat=32.718057, lon=-117.155175, hd=89, H=85, ring=[(-31.6, 13.7), (31.6, 13.6), (31.2, -14.0), (-31.6, -13.4)]),
    "alta": dict(lat=32.7112, lon=-117.158777, hd=90, H=76, ring=[(-20.1, -11.3), (-20.1, 11.3), (20.1, 11.3), (20.1, -11.3)]),
    "civic": dict(lat=32.718162, lon=-117.162541, hd=90, H=85, ring=[(21.4, -19.0), (-22.8, -19.0), (-24.3, -17.0), (-24.8, 17.6), (-22.3, 19.1), (23.4, 18.6), (24.9, 17.1), (24.4, -16.5)]),
    "b707": dict(lat=32.715407, lon=-117.157991, hd=180, H=84, ring=[(23.8, -9.3), (-22.4, -9.8), (-22.4, 10.2), (11.8, 10.2), (12.3, 7.2), (23.8, 7.7)]),
    "stanza": dict(lat=32.719291, lon=-117.161737, hd=179, H=81, ring=[(-37.9, 15.1), (37.9, 15.3), (37.9, -15.4), (-38.4, -15.0)]),
    "rey": dict(lat=32.718376, lon=-117.157239, hd=180, H=96, ring=[(-40.9, -11.9), (-41.4, 11.7), (40.9, 12.2), (40.9, -11.9)]),
    "pulse": dict(lat=32.718668, lon=-117.157852, hd=90, H=99, ring=[(-32.9, -9.5), (-32.9, 10.0), (32.9, 9.5), (32.9, -10.0)]),
    "discovery": dict(lat=32.721329, lon=-117.156982, hd=180, H=81, ring=[(-12.8, -35.9), (-12.8, -19.4), (-2.2, -18.9), (-1.7, 2.7), (-45.9, 2.2), (-46.4, 25.3), (28.9, 25.8), (29.4, -34.9)]),
    "eltower": dict(lat=32.720332, lon=-117.157873, hd=135, H=94, ring=[(-8.1, 7.7), (7.9, 8.1), (8.2, -7.9), (-8.1, -7.9)]),
    "westminster": dict(lat=32.723374, lon=-117.1623, hd=0, H=59, ring=[(-16.4, 9.7), (18.2, 10.2), (18.2, -7.4), (14.2, -9.9), (-14.9, -9.9), (-15.4, -8.4), (-19.4, -8.4), (-19.4, 2.2), (-16.4, 3.2)]),
    "brittany": dict(lat=32.731652, lon=-117.165341, hd=99, H=37, ring=[(-12.6, 19.2), (-10.1, 4.9), (25.1, 10.0), (29.7, -12.7), (22.3, -13.9), (21.5, -8.9), (-6.7, -13.9), (-7.2, -10.4), (-19.2, -11.8), (-19.9, -7.3), (-22.4, -7.7), (-26.5, 17.0)]),
    "parklaurel": dict(lat=32.731684, lon=-117.159927, hd=178, H=52, ring=[(-17.8, -10.7), (-17.0, 13.3), (14.6, 13.2), (19.3, 3.5), (19.0, -4.0), (13.2, -13.4), (-15.4, -13.4)]),
    "century": dict(lat=32.742316, lon=-117.163568, hd=0, H=55, ring=[(21.3, 11.5), (21.3, -11.5), (-21.3, -11.5), (-21.3, 11.5)]),
    "hiltonhi": dict(lat=32.725221, lon=-117.209003, hd=143, H=33, ring=[(-9.9, -24.1), (-9.2, -19.0), (-13.4, -7.0), (-18.3, -2.7), (-24.7, -0.4), (-23.8, 8.3), (-21.0, 13.8), (-13.7, 20.2), (-8.9, 17.2), (0.3, 15.3), (13.9, 20.1), (21.0, 16.1), (23.8, 8.9), (24.5, 0.8), (17.4, -2.0), (13.4, -6.5), (10.2, -14.1), (10.7, -23.4), (-3.2, -26.0)]),
    "organ": dict(lat=32.729447, lon=-117.150423, hd=90, H=12, ring=[(-41.8, 19.8), (-35.8, 21.3), (-34.7, 20.3), (-34.2, 15.3), (-35.8, 14.3), (-32.2, 3.2), (-25.7, -2.3), (-17.7, -4.3), (-11.2, -3.3), (-10.7, -0.3), (10.4, 0.2), (11.4, -2.8), (22.5, -2.8), (30.0, 1.7), (33.5, 6.3), (35.0, 21.3), (40.5, 21.8), (41.5, 15.8), (36.5, 1.7), (27.5, -6.3), (11.4, -9.8), (10.9, -12.3), (-10.2, -12.8), (-11.2, -9.8), (-23.7, -7.8), (-33.7, -2.8), (-39.8, 6.8), (-40.8, 13.8), (-42.3, 14.8)]),
    "airspace": dict(lat=32.726238, lon=-117.154389, hd=75, H=28, ring=[(24.3, 38.5), (35.6, 45.9), (40.9, 46.0), (49.7, 42.1), (54.2, 33.6), (53.4, 20.8), (51.2, 16.7), (46.7, 13.3), (42.3, 12.4), (45.6, -0.4), (45.1, -6.0), (37.6, -26.4), (27.9, -37.3), (16.2, -44.0), (5.7, -46.4), (-11.7, -45.4), (-13.8, -49.5), (-16.6, -50.3), (-25.4, -46.4), (-26.6, -48.7), (-33.3, -44.8), (-41.5, -38.4), (-47.2, -30.7), (-52.0, -15.4), (-52.6, -7.9), (-52.3, -1.2), (-46.3, 3.9), (-43.5, 16.1), (-39.0, 25.3), (-30.0, 35.4), (-24.2, 39.6), (-7.1, 45.4), (11.0, 45.2)]),
}

def _jb_off(ring, d):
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

def _jb_wdir(hd, bearing):
    b = math.radians(bearing); wx, wy = math.sin(b), math.cos(b); r = math.radians(hd)
    return (wx * math.sin(r) + wy * math.cos(r), -wx * math.cos(r) + wy * math.sin(r))

def _jb_edges(ring, wd, thr=0.15, minlen=3.0):
    """CCW ring edges whose outward normal faces the water: (a, b, L, tangent, normal, index)."""
    out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < minlen: continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if wd and n[0] * wd[0] + n[1] * wd[1] < thr: continue
        out.append((a, b, L, t, n, i))
    return out

def _jb_ribbon(h, g, ring, z0, z1, fl, wd, d=0.07, minlen=3.0, ins=0.6):
    for a, b, L, t, n, i in _jb_edges(ring, wd, 0.15, minlen):
        P = lambda u, z: (a[0] + t[0] * u + n[0] * d, a[1] + t[1] * u + n[1] * d, z)
        z = z0
        while z + fl <= z1 + 0.01:
            h.quad(g, P(ins, z + 0.9), P(L - ins, z + 0.9), P(L - ins, z + fl - 0.55), P(ins, z + fl - 0.55)); z += fl

def _jb_ledges(h, g, ring, z0, z1, every, dz, d, wd, thr=0.15, minlen=3.0, top=True):
    """Horizontal slab/spandrel lines (front face + upper face) on the water-facing edges only."""
    off = _jb_off(ring, d); n_ = len(ring)
    for a, b, L, t, n, i in _jb_edges(ring, wd, thr, minlen):
        oa, ob = off[i], off[(i + 1) % n_]
        z = z0 + every
        while z < z1 - 0.3:
            h.quad(g, (oa[0], oa[1], z - dz), (ob[0], ob[1], z - dz), (ob[0], ob[1], z), (oa[0], oa[1], z))
            if top: h.quad(g, (oa[0], oa[1], z), (ob[0], ob[1], z), (b[0], b[1], z), (a[0], a[1], z))
            z += every

def _jb_piers(h, g, ring, z0, z1, bay, w, d, wd, minlen=5.0, thr=0.15):
    for a, b, L, t, n, i in _jb_edges(ring, wd, thr, minlen):
        nb = max(1, int(round((L - 0.4) / bay)))
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for k in range(nb + 1):
            u = 0.2 + (L - 0.4) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
            h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))

def _jb_clutter(h, c, top, m, mast=0.0):
    h.obox("concrete", c[0] + m * 0.1, c[1], 0.0, m * 0.18, m * 0.12, top, top + 3.0)
    h.obox("metal", c[0] - m * 0.2, c[1] + m * 0.08, 0.0, 1.5, 1.1, top, top + 2.0)
    if mast > 0: h.beam("metal", (c[0] + m * 0.1, c[1], top + 3.0), (c[0] + m * 0.1, c[1], top + 3.0 + mast), 0.16)

def _jb_crown(h, ring, z, body, kind, wd, m):
    """ring = shaft top. The crown is built above z; every crown ends in a roof cap."""
    c = centroid(ring)
    if kind == "flat":
        h.prism("stone", _jb_off(ring, 0.3), z, z + 1.0, top=True, top_g="roof"); _jb_clutter(h, c, z + 1.0, m)
    elif kind == "screen":
        h.prism("stone", _jb_off(ring, 0.3), z, z + 0.9, top=True, top_g="roof")
        r1 = scale(ring, 0.72, c); h.prism(body, r1, z + 0.9, z + 5.0, top=True, top_g="roof")
        _jb_piers(h, "metal", r1, z + 0.9, z + 5.0, 2.4, 0.3, 0.2, wd, 4.0, -2.0); _jb_clutter(h, c, z + 5.0, m * 0.6, 6.0)
    elif kind == "step":
        h.prism("stone", _jb_off(ring, 0.3), z, z + 0.9, top=True, top_g="roof")
        r1 = scale(ring, 0.84, c); r2 = scale(ring, 0.6, c); z += 0.9
        h.prism(body, r1, z, z + 5.0, top=False); _jb_piers(h, "paint", r1, z, z + 5.0, 4.8, 0.4, 0.25, wd, 5.0)
        h.prism("stone", _jb_off(r1, 0.3), z + 5.0, z + 5.7, top=True, top_g="roof"); z += 5.7
        h.prism(body, r2, z, z + 3.6, top=True, top_g="roof"); _jb_clutter(h, c, z + 3.6, m * 0.4, 7.0)
    elif kind == "hip":
        h.prism("stone", _jb_off(ring, 0.4), z, z + 0.9, top=True, top_g="roof")
        r1 = scale(ring, 0.88, c); h.prism(body, r1, z + 0.9, z + 3.0, top=False)
        h.pyramid("terracotta", _jb_off(r1, 0.8), z + 3.0, z + 3.0 + max(3.0, m * 0.2))
    elif kind == "cap":
        h.prism("stone", _jb_off(ring, 0.25), z, z + 0.9, top=True, top_g="roof")
        r1 = scale(ring, 0.8, c); h.prism("glass", r1, z + 0.9, z + 3.9, top=False)
        xr = max(abs(p[0] - c[0]) for p in r1); h.pyramid("glass", _jb_off(r1, 0.2), z + 3.9, z + 10.0, apex=(c[0] + xr * 0.3, c[1]))
    elif kind == "spire":
        h.prism("stone", _jb_off(ring, 0.3), z, z + 0.9, top=True, top_g="roof")
        r1 = scale(ring, 0.66, c); h.prism(body, r1, z + 0.9, z + 6.0, top=False)
        h.pyramid("metal", _jb_off(r1, 0.3), z + 6.0, z + 14.0)
        h.beam("metal", (c[0], c[1], z + 14.0), (c[0], c[1], z + 24.0), 0.18)
    elif kind == "pergola":
        h.prism("stone", _jb_off(ring, 0.3), z, z + 0.9, top=True, top_g="roof")
        r1 = scale(ring, 0.8, c)
        for p in r1: h.box("paint", p[0] - 0.3, p[0] + 0.3, p[1] - 0.3, p[1] + 0.3, z + 0.9, z + 4.0)
        xr = max(abs(p[0] - c[0]) for p in r1); yr = max(abs(p[1] - c[1]) for p in r1)
        h.box("paint", c[0] - xr, c[0] + xr, c[1] - 0.25, c[1] + 0.25, z + 4.0, z + 4.4); h.box("paint", c[0] - 0.25, c[0] + 0.25, c[1] - yr, c[1] + yr, z + 4.0, z + 4.4)
        _jb_clutter(h, c, z + 0.9, m * 0.5)

_JB_CH = {"flat": 1.0, "screen": 5.0, "step": 10.2, "hip": 3.9, "cap": 10.0, "spire": 15.0, "pergola": 4.4}

def _jb_shaft(h, kind, ring, z0, z1, wd, body, glaze, slab, ribbon, fl, bay, top=False):
    if z1 - z0 < 1.0: return
    if kind == "res":
        h.prism(body, ring, z0, z1, top=top, top_g="roof")
        _jb_ledges(h, slab, ring, z0, z1, fl * 2, 0.4, 0.5, wd, 0.0, 5.0)
        _jb_ribbon(h, ribbon, ring, z0, z1, fl, wd, 0.07, 5.0, 0.8)
        _jb_piers(h, slab, ring, z0, z1, bay, 0.4, 0.3, wd, 5.0)
    elif kind == "glass":
        h.prism(glaze, ring, z0, z1, top=top, top_g="roof")
        _jb_ledges(h, "stone", ring, z0, z1, fl, 1.1, 0.12, wd, 0.15, 4.0, top=False)
        _jb_piers(h, "metal", ring, z0, z1, bay, 0.3, 0.28, wd, 4.0)
    else:
        h.prism(body, ring, z0, z1, top=top, top_g="roof")
        _jb_ribbon(h, ribbon, ring, z0, z1, fl, wd, 0.07, 4.0, 0.9)
        _jb_ledges(h, "stone", ring, z0, z1, fl * 3, 0.5, 0.2, wd, 0.0, 5.0)
        _jb_piers(h, "stone", ring, z0, z1, bay, 0.55, 0.3, wd, 5.0)

def _jb_hero(key, name, wb, kind, body, crown, fl=3.1, bay=6.0, glaze="glass", slab="paint", pod=0.0, podbody=None, step=None, cbody=None, ribbon="window", lobby=True):
    d = _JB_D[key]; ring = ccw(d["ring"]); H = d["H"]
    kx = max(abs(p[0]) for p in ring) + 1.5; ky = max(abs(p[1]) for p in ring) + 1.5
    h = Hero(name, d["lat"], d["lon"], d["hd"], kx, ky); wd = _jb_wdir(d["hd"], wb); c = centroid(ring)
    m = min(max(abs(p[0]) for p in ring) * 2, max(abs(p[1]) for p in ring) * 2)
    gf = min(4.6, H * 0.14) if lobby else 0.0
    if lobby:
        h.prism(body if kind != "glass" else glaze, ring, SK, gf, top=False)
        _jb_ribbon(h, "darkglass", ring, 0.4, gf, gf - 0.4, wd, 0.1, 4.0, 1.0); h.prism("stone", _jb_off(ring, 0.3), gf, gf + 0.7, top=False); z0 = gf + 0.7
    else: z0 = SK
    if pod > 0:
        h.prism(podbody or body, ring, z0, pod, top=True, top_g="roof"); _jb_ribbon(h, "darkglass", ring, z0, pod, 3.4, wd, 0.07, 5.0); z0 = pod
    ztop = H - _JB_CH[crown]; cb = cbody or (body if kind != "glass" else "precast")
    top_ring = ring
    if step:
        zs = max(z0 + 6.0, H * step[0]); r2 = scale(ring, step[1], c)
        _jb_shaft(h, kind, ring, z0, zs, wd, body, glaze, slab, ribbon, fl, bay, top=True)
        _jb_shaft(h, kind, r2, zs, ztop, wd, body, glaze, slab, ribbon, fl, bay); top_ring = r2
    else:
        _jb_shaft(h, kind, ring, z0, ztop, wd, body, glaze, slab, ribbon, fl, bay)
    h.prism("stone", _jb_off(top_ring, 0.5), ztop - 0.9, ztop, top=False)
    _jb_crown(h, top_ring, ztop, cb, crown, wd, m)
    return h

def _jb_loft(h, g, rings, zs, cap=True):
    """Join equal-vertex rings (CCW) at heights zs into a tapering stack of walls; the last ring is capped."""
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]; n = len(a)
        for i in range(n):
            j = (i + 1) % n
            h.quad(g, (a[i][0], a[i][1], zs[k]), (a[j][0], a[j][1], zs[k]), (b[j][0], b[j][1], zs[k + 1]), (b[i][0], b[i][1], zs[k + 1]))
    if cap: h.cap(g, rings[-1], zs[-1], True)

# ---- Pacific Hwy / waterfront mid-rise strip (30-44 m, the 'second row' you see between the Hyatts and Little Italy) --------------------------------------------------
_jb_hero("emb_block", "BD Embarcadero hotel block", 250, "low", "stucco", "hip", fl=3.4, bay=4.5, ribbon="window")
_jb_hero("parkrow", "BD Park Row condominiums", 250, "res", "stucco", "pergola", fl=3.0, bay=5.5, step=(0.55, 0.74))
_jb_hero("embassyBig", "BD Embassy Suites Bay Downtown", 250, "low", "stucco", "hip", fl=3.3, bay=6.0, ribbon="window")
_jb_hero("officedep", "BD Navy Broadway block", 250, "low", "concrete", "screen", fl=3.9, bay=7.0, ribbon="darkglass")
_jb_hero("lp_apts", "BD Pacific Hwy apartments", 250, "res", "stucco", "pergola", fl=3.0, bay=3.6, slab="stone")
_jb_hero("hampton", "BD Hampton Inn Downtown", 250, "low", "precast", "flat", fl=3.2, bay=6.0)
_jb_hero("resinn", "BD Residence Inn Downtown", 250, "res", "stucco", "hip", fl=3.0, bay=5.5)
_jb_hero("mts", "BD MTS Center building", 240, "low", "paint", "screen", fl=3.7, bay=6.5, ribbon="darkglass")
# ---- second-row towers (70-119 m) behind the Hyatt / Marriott row --------------------------------------------------------------------------------------------------
_jb_hero("unionbank", "BD Union Bank Building", 250, "glass", "stone", "screen", fl=3.9, bay=3.6, glaze="darkglass", cbody="concrete")
_jb_hero("goldeneagle", "BD Golden Eagle Plaza", 250, "low", "concrete", "screen", fl=3.7, bay=6.5, ribbon="darkglass")
_jb_hero("tenfifty", "BD Ten Fifty B", 250, "res", "precast", "step", fl=3.0, bay=5.0, slab="paint")
_jb_hero("alta", "BD Alta apartments", 250, "res", "paint", "pergola", fl=3.0, bay=5.0, slab="stone")
_jb_hero("civic", "BD Civic Center Plaza", 250, "low", "stone", "step", fl=3.9, bay=4.5, ribbon="darkglass")
_jb_hero("b707", "BD 707 Broadway", 250, "glass", "stone", "cap", fl=3.9, bay=3.0, glaze="glass")
_jb_hero("stanza", "BD Stanza Little Italy", 250, "res", "stucco", "hip", fl=3.0, bay=5.5, step=(0.62, 0.8))
_jb_hero("rey", "BD The Rey", 250, "res", "precast", "flat", fl=3.0, bay=5.0, slab="concrete")
_jb_hero("pulse", "BD Marriott Vacation Club Pulse", 250, "res", "stucco", "step", fl=3.0, bay=5.0, slab="paint")
# ---- Cortez Hill ---------------------------------------------------------------------------------------------------------------------------------------------------------
_jb_hero("discovery", "BD Discovery at Cortez Hill", 250, "res", "stucco", "hip", fl=3.0, bay=5.5, step=(0.5, 0.7))
_h = _jb_hero("eltower", "BD El Cortez Hotel", 250, "res", "paint", "flat", fl=3.1, bay=4.5, slab="paint", ribbon="darkglass")      # white 1927 tower, the red neon sign on the roof
_c = centroid(ccw(_JB_D["eltower"]["ring"])); _zt = _JB_D["eltower"]["H"]
_h.box("terracotta", _c[0] - 0.3, _c[0] + 0.3, _c[1] - 6.5, _c[1] + 6.5, _zt + 3.0, _zt + 6.6)                 # vertical sign panel
_h.box("paint", _c[0] - 0.5, _c[0] + 0.5, _c[1] - 6.9, _c[1] + 6.9, _zt + 2.9, _zt + 3.2)
# ---- Bankers Hill / Hillcrest ridge ------------------------------------------------------------------------------------------------------------------------
_jb_hero("westminster", "BD Westminster Manor", 250, "res", "paint", "flat", fl=3.1, bay=5.0, slab="stone", lobby=False)
_jb_hero("brittany", "BD Brittany Tower", 250, "res", "stucco", "flat", fl=3.0, bay=5.0, lobby=False)
_jb_hero("parklaurel", "BD Park Laurel", 250, "res", "precast", "pergola", fl=3.0, bay=5.0, lobby=False)
_jb_hero("century", "BD Century Plaza Towers", 245, "res", "stucco", "screen", fl=3.0, bay=3.8, lobby=False)
# ---- Harbor Island ---------------------------------------------------------------------------------------------------------------------------------------------------
_jb_hero("hiltonhi", "BD Hilton Harbor Island", 150, "res", "stucco", "hip", fl=3.1, bay=5.5)

# ---- Balboa Park ----------------------------------------------------------------------------------------------------------------------------------------------------------
def _jb_caltower():
    """California Building / Museum of Man with the 60 m California Tower (1915, Spanish Colonial: square shaft, arcaded belfry, tiled octagonal dome, finial)."""
    h = Hero("BD Balboa Park California Tower", 32.73176, -117.15237, 90.0, 52.0, 24.0)
    wd = _jb_wdir(90.0, 250.0)
    body = rect(36.0, 12.0)                                     # 72 x 24 m museum block, 2 storeys + parapet
    h.prism("stucco", body, SK, 11.5, top=False)
    _jb_ribbon(h, "window", body, 2.0, 11.0, 4.5, wd, 0.07, 4.0, 1.5); _jb_piers(h, "paint", body, 0.0, 11.0, 6.0, 0.6, 0.4, wd, 5.0)
    h.prism("stone", _jb_off(body, 0.4), 10.8, 11.8, top=False); h.prism("terracotta", scale(body, 0.94), 11.8, 12.6, top=True, top_g="terracotta")
    h.pyramid("terracotta", scale(body, 0.5, (0, 0)), 12.6, 17.0)                                  # low tiled central roof
    tx, ty = -28.0, 6.0; sq = lambda r, z=0: [(tx - r, ty - r), (tx + r, ty - r), (tx + r, ty + r), (tx - r, ty + r)]
    h.prism("stucco", sq(4.5), SK, 31.0, top=False)                                                   # shaft
    _jb_ribbon(h, "window", sq(4.5), 5.0, 28.0, 7.0, wd, 0.07, 4.0, 1.5)
    for cx_, cy_ in ((-1, -1), (1, -1), (1, 1), (-1, 1)):                                              # corner buttress strips
        h.box("stone", tx + cx_ * 4.5 - 0.6, tx + cx_ * 4.5 + 0.6, ty + cy_ * 4.5 - 0.6, ty + cy_ * 4.5 + 0.6, SK, 31.0, top=False)
    for sx in (-4.5, 4.5):
        for z_ in (12.0, 21.0):
            h.quad("window", (tx + sx * 1.01, ty - 1.0, z_), (tx + sx * 1.01, ty + 1.0, z_), (tx + sx * 1.01, ty + 1.0, z_ + 4.5), (tx + sx * 1.01, ty - 1.0, z_ + 4.5))
            h.quad("window", (tx - 1.0, ty + sx * 1.01, z_), (tx + 1.0, ty + sx * 1.01, z_), (tx + 1.0, ty + sx * 1.01, z_ + 4.5), (tx - 1.0, ty + sx * 1.01, z_ + 4.5))
    h.prism("stone", sq(5.0), 31.0, 32.2, top=False)                                                  # cornice
    h.prism("stucco", sq(3.9), 32.2, 41.0, top=False)                                                 # belfry drum
    for sx in (-3.9, 3.9):
        for u in (-2.2, 0.0, 2.2):
            h.quad("window", (tx + sx * 1.01, ty + u - 0.8, 35.0), (tx + sx * 1.01, ty + u + 0.8, 35.0), (tx + sx * 1.01, ty + u + 0.8, 39.5), (tx + sx * 1.01, ty + u - 0.8, 39.5))
            h.quad("window", (tx + u - 0.8, ty + sx * 1.01, 35.0), (tx + u + 0.8, ty + sx * 1.01, 35.0), (tx + u + 0.8, ty + sx * 1.01, 39.5), (tx + u - 0.8, ty + sx * 1.01, 39.5))
    h.prism("stone", sq(4.4), 41.0, 42.0, top=False)
    o = lambda r: ngon(tx, ty, r, 8, math.pi / 8)
    _jb_loft(h, "glass", [o(4.3), o(4.1), o(3.5), o(2.5), o(1.2)], [42.0, 44.0, 48.0, 52.0, 55.0], cap=False)   # tiled dome (blue)
    h.prism("terracotta", o(1.3), 55.0, 57.0, top=True)                                               # lantern
    h.beam("metal", (tx, ty, 57.0), (tx, ty, 61.0), 0.12)
    return h
_jb_caltower()

def _jb_organ():
    """Spreckels Organ Pavilion (1914): the OSM footprint = two curved colonnade wings; central arched shell added."""
    d = _JB_D["organ"]; ring = ccw(d["ring"]); h = Hero("BD Balboa Park Organ Pavilion", d["lat"], d["lon"], d["hd"], 44.0, 24.0)
    h.prism("stone", ring, SK, 7.5, top=True, top_g="roof"); h.prism("paint", _jb_off(ring, 0.35), 6.8, 7.7, top=False)
    for a, b, L, t, n, i in _jb_edges(ring, _jb_wdir(d["hd"], 250.0), -2.0, 3.0):
        for k in range(int(L // 2.2)):
            u = 1.0 + k * 2.2; h.box("paint", a[0] + t[0] * u - 0.25, a[0] + t[0] * u + 0.25, a[1] + t[1] * u - 0.25, a[1] + t[1] * u + 0.25, 1.0, 7.0, top=False)
    cx = [(-9.0, -6.0), (9.0, -6.0), (9.0, 6.0), (-9.0, 6.0)]
    h.prism("stone", cx, SK, 15.0, top=True, top_g="stone")
    h.quad("window", (-4.5, -6.05, 2.0), (4.5, -6.05, 2.0), (4.5, -6.05, 11.0), (-4.5, -6.05, 11.0))   # central arch (dark)
    h.quad("window", (-4.5, 6.05, 2.0), (4.5, 6.05, 2.0), (4.5, 6.05, 11.0), (-4.5, 6.05, 11.0))
    h.prism("stone", [(-10.0, -7.0), (10.0, -7.0), (10.0, 7.0), (-10.0, 7.0)], 15.0, 16.0, top=True, top_g="roof")
_jb_organ()

def _jb_airspace():
    """San Diego Air & Space Museum (Ford Building, 1935 rotunda): OSM footprint to the cornice, a round drum and a shallow dome."""
    d = _JB_D["airspace"]; ring = ccw(d["ring"]); h = Hero("BD Balboa Park Air & Space Museum", d["lat"], d["lon"], d["hd"], 56.0, 52.0)
    wd = _jb_wdir(d["hd"], 250.0)
    h.prism("stucco", ring, SK, 13.0, top=True, top_g="roof"); _jb_piers(h, "stone", ring, 0.0, 13.0, 6.0, 0.7, 0.4, wd, 4.0); _jb_ribbon(h, "window", ring, 3.0, 12.0, 5.0, wd, 0.07, 4.0, 1.5)
    h.prism("stone", _jb_off(ring, 0.4), 12.5, 13.5, top=False)
    c = lambda r: ngon(0.0, 0.0, r, 24)
    h.prism("stucco", c(21.0), 13.5, 23.0, top=False); h.prism("stone", c(22.0), 23.0, 24.0, top=False)
    _jb_loft(h, "roof", [c(21.0), c(19.0), c(14.0), c(7.0), c(2.0)], [24.0, 26.5, 28.5, 30.0, 30.6], cap=True)
    for k in range(24):
        a = 2 * math.pi * k / 24
        h.quad("window", (21.05 * math.cos(a) - 0.7 * math.sin(a), 21.05 * math.sin(a) + 0.7 * math.cos(a), 16.0), (21.05 * math.cos(a) + 0.7 * math.sin(a), 21.05 * math.sin(a) - 0.7 * math.cos(a), 16.0),
               (21.05 * math.cos(a) + 0.7 * math.sin(a), 21.05 * math.sin(a) - 0.7 * math.cos(a), 21.5), (21.05 * math.cos(a) - 0.7 * math.sin(a), 21.05 * math.sin(a) + 0.7 * math.cos(a), 21.5))
_jb_airspace()

# hero_D_b04_b07.py: Little Italy / North Embarcadero towers from Shots/MapAudit/unmodeled/list.json batches B04 + B07 (16 buildings), each a hero with its own massing
# (podium + tower / split slabs / courtyard blocks), crown and facade rhythm: balcony slabs + dark ribbon + full-height fins on the residential towers, spandrel-banded
# curtain wall + mullions on the offices, precast corner fins + cornices on the hotels. Anchor = OSM footprint centre, heading = footprint long axis, keep-out = footprint bbox
# + 1 m. Facade colours from the list descriptions (cream / grey condo, dark glass office, tan precast); heights are the OSM values. Crowns and podium splits are from
# memory of the skyline (not surveyed). Water-facing = bearing ~250 (the bay is west / south-west of Little Italy). Self-contained (_hd_* helpers), no imports from other modules.

def _hd_off(ring, d):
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

def _hd_dir(h, bearing=250.0):
    b = math.radians(bearing); wx, wy = math.sin(b), math.cos(b); r = math.radians(h.heading)
    ex = (math.sin(r), math.cos(r)); ey = (-math.cos(r), math.sin(r))
    return (wx * ex[0] + wy * ex[1], wx * ey[0] + wy * ey[1])

def _hd_edges(ring, wdir=None, thr=-0.1, minlen=0.0):
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < max(minlen, 1e-6): continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if wdir and n[0] * wdir[0] + n[1] * wdir[1] < thr: continue
        out.append((a, b, L, t, n, i))
    return out

def _hd_fins(h, g, ring, z0, z1, bay, w, d, wdir=None, thr=-0.1, minlen=3.0):
    for a, b, L, t, n, i in _hd_edges(ring, wdir, thr, minlen):
        nb = max(1, int(round((L - 0.4) / bay)))
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for k in range(nb + 1):
            u = 0.2 + (L - 0.4) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
            h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
            h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _hd_bands(h, g, ring, z0, z1, every, dz, d, wdir=None, thr=-0.2, minlen=2.5):
    """Slab / spandrel bands, only on the edges that face the bay (no wrap round the hidden sides)."""
    ring = ccw(ring); off = _hd_off(ring, d); n_ = len(ring)
    for a, b, L, t, n, i in _hd_edges(ring, wdir, thr, minlen):
        oa, ob = off[i], off[(i + 1) % n_]; z = z0 + every
        while z < z1 - 0.3:
            h.quad(g, (oa[0], oa[1], z - dz), (ob[0], ob[1], z - dz), (ob[0], ob[1], z), (oa[0], oa[1], z)); z += every

def _hd_ribbon(h, g, ring, z0, z1, fl, wdir, thr, minlen, d=0.07):
    """Continuous glazing strip per floor on the chosen edges."""
    for a, b, L, t, n, i in _hd_edges(ring, wdir, thr, minlen):
        P = lambda u, z: (a[0] + t[0] * u + n[0] * d, a[1] + t[1] * u + n[1] * d, z)
        z = z0
        while z + fl <= z1 + 0.01:
            h.quad(g, P(0.5, z + 0.9), P(L - 0.5, z + 0.9), P(L - 0.5, z + fl - 0.5), P(0.5, z + fl - 0.5)); z += fl

def _hd_balc(h, ring, z0, z1, fl, slab, ribbon, wdir, thr=-0.3, minlen=5.0, ledge=0.55):
    off = _hd_off(ring, ledge); n_ = len(ring)
    for a, b, L, t, n, i in _hd_edges(ring, wdir, thr, minlen):
        oa, ob = off[i], off[(i + 1) % n_]
        z = z0 + fl
        while z < z1 - 0.2:
            h.quad(slab, (oa[0], oa[1], z - 0.4), (ob[0], ob[1], z - 0.4), (ob[0], ob[1], z), (oa[0], oa[1], z))
            h.quad(slab, (a[0], a[1], z - 0.4), (b[0], b[1], z - 0.4), (ob[0], ob[1], z - 0.4), (oa[0], oa[1], z - 0.4))
            zb = z - fl + 0.9
            P = lambda u, zz: (a[0] + t[0] * u + n[0] * 0.07, a[1] + t[1] * u + n[1] * 0.07, zz)
            h.quad(ribbon, P(0.7, zb), P(L - 0.7, zb), P(L - 0.7, z - 0.5), P(0.7, z - 0.5))
            z += fl

def _hd_clutter(h, ring, top, m, plant=True, mast=6.0):
    c = centroid(ring)
    if plant: h.obox("concrete", c[0], c[1], 0.0, m * 0.16, m * 0.12, top, top + 3.0)
    h.obox("metal", c[0] + m * 0.2, c[1] - m * 0.1, 0.0, 1.6, 1.2, top, top + 2.2)
    h.obox("roof", c[0] - m * 0.2, c[1] + m * 0.1, 0.0, 1.4, 1.0, top, top + 1.8)
    if mast > 0: h.beam("metal", (c[0] + m * 0.2, c[1] - m * 0.1, top + 2.2), (c[0] + m * 0.2, c[1] - m * 0.1, top + 2.2 + mast), 0.18)

def _hd_crown(h, ring, z, body, kind, wd, m):
    """ring = top of the shaft (cornice already placed at z). Adds the crown above z."""
    c = centroid(ring); fg = "stone"
    if kind == "flat":
        h.prism(fg, _hd_off(ring, 0.25), z, z + 0.9, top=False); _hd_clutter(h, scale(ring, 0.8, c), z, m, mast=0)
    elif kind == "screen":                                       # mechanical screen: louvered box on a slim plinth
        r1 = scale(ring, 0.74, c)
        h.prism(body, r1, z, z + 4.5, top_g="roof"); _hd_fins(h, "metal", r1, z, z + 4.5, 2.4, 0.3, 0.25, None, -2, 4.0)
        _hd_clutter(h, scale(r1, 0.6, c), z + 4.5, m * 0.5)
    elif kind == "stepped":
        r1 = scale(ring, 0.86, c); r2 = scale(ring, 0.64, c)
        h.prism(body, r1, z, z + 5.0, top_g="roof"); _hd_fins(h, "paint", r1, z, z + 5.0, 4.5, 0.4, 0.3, wd, 0.15, 5.0)
        h.prism(fg, _hd_off(r1, 0.35), z + 5.0, z + 5.7, top=False); z += 5.7
        h.prism(body, r2, z, z + 3.5, top_g="roof"); z += 3.5
        _hd_clutter(h, scale(r2, 0.7, c), z, m * 0.5)
    elif kind == "spire":
        r1 = scale(ring, 0.7, c)
        h.prism(body, r1, z, z + 5.0, top_g="roof"); h.prism(fg, _hd_off(r1, 0.3), z + 5.0, z + 5.6, top=False)
        h.beam("metal", (c[0], c[1], z + 5.6), (c[0], c[1], z + 17.0), 0.2)
        h.beam("metal", (c[0], c[1], z + 12.0), (c[0], c[1], z + 12.0), 0.1)
        h.box("metal", c[0] - 1.6, c[0] + 1.6, c[1] - 0.12, c[1] + 0.12, z + 11.0, z + 11.2, top=False)
    elif kind == "hip":                                          # Mediterranean terracotta hip on a plinth
        r1 = scale(ring, 0.84, c)
        h.prism(body, r1, z, z + 2.5, top=False); h.pyramid("terracotta", _hd_off(r1, 0.9), z + 2.5, z + 2.5 + max(3.0, m * 0.18))
    elif kind == "pergola":
        r1 = scale(ring, 0.8, c)
        h.prism(body, r1, z, z + 3.0, top_g="roof")
        for p in r1[::max(1, len(r1) // 6)]:                                  # corner posts about the crown centre
            q = (c[0] + (p[0] - c[0]) * 0.95, c[1] + (p[1] - c[1]) * 0.95); h.box("paint", q[0] - 0.3, q[0] + 0.3, q[1] - 0.3, q[1] + 0.3, z + 3.0, z + 6.0)
        xr = max(abs(p[0] - c[0]) for p in r1) * 0.95; yr = max(abs(p[1] - c[1]) for p in r1) * 0.95   # P11: measured from the crown centre, not the hero origin
        h.box("paint", c[0] - xr, c[0] + xr, c[1] - 0.2, c[1] + 0.2, z + 6.0, z + 6.4); h.box("paint", c[0] - 0.2, c[0] + 0.2, c[1] - yr, c[1] + yr, z + 6.0, z + 6.4)
    elif kind == "slant":                                        # offset-apex glazed cap (office crowns)
        r1 = scale(ring, 0.8, c)
        h.prism(body, r1, z, z + 3.0, top=False); xr = max(abs(p[0] - c[0]) for p in r1)
        h.pyramid("glass", _hd_off(r1, 0.2), z + 3.0, z + 3.0 + 7.0, apex=(c[0] + xr * 0.35, c[1]))

def _hd_block(h, ring, z0, H, cfg, wd, zs=None):
    """ring = inset tower ring (hero frame); z0 = where facade detail starts (above the podium); zs = where the body prism starts (default: the ground skirt)."""
    kind = cfg["kind"]; body = cfg.get("body", "precast"); fl = cfg.get("fl", 3.05); crh = {"flat": 1.0, "screen": 4.5, "stepped": 10.7, "spire": 5.6, "hip": 2.5, "pergola": 3.0, "slant": 3.0}[cfg["crown"]]
    ring = ccw(ring); zs = SK if zs is None else zs
    hs = H - crh - 1.0; xs = [p[0] for p in ring]; ys = [p[1] for p in ring]; m = min(max(xs) - min(xs), max(ys) - min(ys))
    if kind == "res":
        h.prism(body, ring, zs, hs, top=False)
        _hd_bands(h, cfg.get("slab", "paint"), ring, z0, hs, fl * 2, 0.35, 0.18, wd, -0.2)
        _hd_balc(h, ring, z0, hs, fl, cfg.get("slab", "paint"), cfg.get("ribbon", "glass"), wd)
        _hd_fins(h, cfg.get("slab", "paint"), ring, z0, hs, cfg.get("bay", 5.5), 0.4, 0.45, wd, -0.3, 5.0)
    elif kind == "glass":
        gl = cfg.get("glazing", "glass")
        h.prism(gl, ring, zs, hs, top=False)
        _hd_bands(h, cfg.get("spandrel", "stone"), ring, z0, hs, fl, 1.15, 0.12, wd, -0.2)
        _hd_fins(h, cfg.get("mull", "metal"), ring, z0, hs, cfg.get("bay", 6.0), 0.3, 0.3, wd, -0.3, 4.0)
    else:                                                                                  # "precast": punched windows (facade projection) + corner fins and cornices
        h.prism(body, ring, zs, hs, top=False)
        if cfg.get("ribbon"): _hd_ribbon(h, cfg["ribbon"], ring, z0, hs, fl, wd, -0.2, 4.0)
        _hd_bands(h, cfg.get("slab", "stone"), ring, z0, hs, fl * cfg.get("bandn", 3), 0.5, 0.2, wd, -0.2)
        _hd_fins(h, cfg.get("slab", "stone"), ring, z0, hs, cfg.get("bay", 7.5), 0.55, 0.35, wd, -0.3, 5.0)
    if z0 < 6.0:                                                                           # street-level glazing + stone band, bay-facing walls only
        _hd_ribbon(h, "darkglass", ring, 0.2, 5.2, 5.0, wd, -0.2, 5.0); _hd_bands(h, "stone", ring, 5.0, 6.4, 1.4, 0.8, 0.3, wd, -0.2)
    _hd_bands(h, "stone", ring, hs - 1.4, hs + 0.5, 1.2, 1.0, 0.5, wd, -0.2)               # crown cornice on the bay-facing walls
    h.prism(body if kind != "glass" else cfg.get("crownbody", "precast"), _hd_off(ring, 0.05), hs, hs + 1.0, top=False)
    _hd_crown(h, ring, hs + 1.0, body if kind != "glass" else cfg.get("crownbody", "precast"), cfg["crown"], wd, m)

def _hd_inside(p, ring):
    n = len(ring); c = False
    for i in range(n):
        a, b = ring[i - 1], ring[i]
        if (a[1] > p[1]) != (b[1] > p[1]) and p[0] < (b[0] - a[0]) * (p[1] - a[1]) / (b[1] - a[1]) + a[0]: c = not c
    return c

def _hd_filler(h, ring, H, body, wd):
    """OSM podium / neighbour block the keep-out would otherwise delete: plain prism + bay-facing glazing, cornice."""
    ring = ccw(ring)
    h.prism(body, ring, SK, H, top=True, top_g="roof")
    if H >= 12.0:
        _hd_ribbon(h, "glass", ring, 1.0, H - 1.0, 3.4, wd, -0.2, 5.0)
        _hd_bands(h, "stone", ring, H - 1.6, H + 0.2, 1.4, 0.7, 0.25, wd, -0.2)
        _hd_fins(h, "stone", ring, 3.0, H - 1.6, 6.0, 0.5, 0.3, wd, -0.2, 6.0)               # podium piers, bay-facing walls only
    elif H >= 8.0:
        _hd_ribbon(h, "glass", ring, 0.5, H - 0.8, 3.4, wd, -0.2, 5.0)

def _hd_tower(name, lat, lon, hd, towers, fillers=(), pod=None, wbear=250.0, keep=None):
    """Hero over the true OSM rings (written in the frame of the list.json anchor: x along hd, y to its left). towers = [(ring, H, cfg)]; fillers = [(ring, H, body)] low OSM
    blocks the keep-out covers (rebuilt so no hole is left); pod = (ring or None for the tower rings, podH, body). The anchor moves to the bbox centre of all rings, the keep-out
    is that bbox + 1 m (keep=(x0, x1, y0, y1) overrides it; cfg inset = how far a tower ring is pulled in from its OSM ring, default 1 m (Wells Fargo's wing uses 1.6 so its walls sit inside the tower's where the plans share a line, no coplanar glass / darkglass z-fight); a filler with a 4th element False is rebuilt but does not widen it). The tower ring is inset 1 m (OSM rings carry the cornice), so it never z-fights the podium walls."""
    allr = [ccw(r) for r, _, _ in towers] + [ccw(f[0]) for f in fillers if len(f) < 4 or f[3]] + ([ccw(pod[0])] if pod and pod[0] else [])
    xs = [p[0] for r in allr for p in r]; ys = [p[1] for r in allr for p in r]
    if keep: xs = [keep[0], keep[1]]; ys = [keep[2], keep[3]]
    cx, cy = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2
    r_ = math.radians(hd); mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(lat))
    ex = (math.sin(r_), math.cos(r_)); ey = (-math.cos(r_), math.sin(r_))
    lat2 = lat + (cx * ex[1] + cy * ey[1]) / mlat; lon2 = lon + (cx * ex[0] + cy * ey[0]) / mlon
    mv = lambda r: [(p[0] - cx, p[1] - cy) for p in ccw(r)]
    h = Hero(name, lat2, lon2, hd, (max(xs) - min(xs)) / 2 + 1.0, (max(ys) - min(ys)) / 2 + 1.0)
    wd = _hd_dir(h, wbear); fl_ = [(mv(f[0]), f[1], f[2]) for f in fillers]
    for r, H, body in fl_: _hd_filler(h, r, H, body, wd)
    for r, H, cfg in towers:
        full = mv(r); tr = _hd_off(full, -cfg.get("inset", 1.0)); z0 = cfg.get("z0", 5.8); zs = None
        if pod:
            pr = mv(pod[0]) if pod[0] else full
            if pod[0] is None:                                                             # podium on the tower's own footprint: tower body starts on its top
                zs = pod[1]
            _hd_filler(h, pr, pod[1], pod[2], wd); z0 = max(z0, pod[1])
        else:
            for fr, fH, _ in fl_:
                if fH < H and _hd_inside(centroid(tr), fr): z0 = max(z0, fH)
        _hd_block(h, tr, z0, H, cfg, wd, zs)
    return h

# ---- the buildings (ring literals = OSM FLSK footprints in sandiego.bytes, in the frame of the list.json anchor; heights are the OSM values) ----------------------------------
# B04
_hd_tower("Treo@Kettner", 32.71827, -117.168574, 0,                                                                       # two towers (82 m W, 66 m E) on one 11 m podium
          towers=[([(-42.1, -13.2), (-12.0, -13.2), (-12.5, 18.9), (-34.1, 18.9), (-34.1, 7.9), (-42.1, 7.9)], 82.0, dict(kind="res", body="stucco", crown="pergola", bay=5.2)),
                  ([(-4.0, -12.5), (48.7, -12.7), (48.7, 7.9), (-4.0, 8.0)], 66.0, dict(kind="res", body="concrete", slab="paint", crown="screen", bay=5.2))],
          fillers=[([(-35.1, 29.0), (-35.1, 9.4), (-42.1, 9.4), (-42.1, 30.5)], 13.3, "stucco", False)],
          pod=([(48.7, 7.9), (48.7, -12.7), (-4.0, -12.2), (-4.0, -7.7), (-11.5, -7.7), (-12.0, -13.2), (-42.1, -13.2), (-42.1, 7.9), (-34.1, 7.9), (-34.1, 18.9), (-12.5, 18.9), (-12.5, 15.4), (-3.5, 14.9), (-3.5, 8.4)], 11.0, "stucco"))
_hd_tower("Luma Apartments - LMC", 32.72018, -117.167685, 0,
          towers=[([(-22.1, -15.3), (22.0, -15.3), (22.0, 15.3), (-22.1, 15.3)], 88.0, dict(kind="res", body="sand", slab="paint", ribbon="glass", crown="stepped", bay=5.0))],
          pod=(None, 10.0, "precast"))
_ring = [(-35.3, -6.8), (-35.4, 4.5), (-32.7, 4.6), (-32.8, 13.2), (-36.6, 13.0), (-36.2, 24.5), (26.2, 24.3), (26.0, 10.5), (23.6, 9.7), (23.4, -8.4), (26.1, -8.3), (26.2, -36.1), (-4.8, -36.0), (-4.8, -20.0), (10.6, -20.2), (10.5, -17.5), (6.8, -17.3), (6.8, -11.4), (9.2, -10.7), (9.1, -8.0), (4.9, -8.0), (4.6, -5.8), (-1.4, -6.3), (-1.4, 1.2), (-6.3, 0.9), (-6.2, -4.5), (-15.2, -4.4), (-16.1, -6.8)]
_hd_tower("Harborview Inn & Suites", 32.725864, -117.16866, 160,                                                          # courtyard hotel, terracotta hip
          towers=[(_ring, 46.8, dict(kind="precast", body="stucco", slab="paint", ribbon="window", bay=6.5, bandn=2, crown="hip"))],
          fillers=[([(-36.1, -25.2), (-35.9, -12.9), (-8.6, -12.7), (-8.3, -25.1)], 16.6, "stucco")])
_hd_tower("Tabac Plus", 32.727886, -117.170625, 160,
          towers=[([(35.3, -24.3), (-26.8, -24.6), (-27.0, 33.6), (5.1, 33.7), (5.5, 5.3), (-6.9, 5.0), (-6.7, 18.8), (-11.7, 18.4), (-11.5, -10.4), (0.9, -10.2), (1.2, -4.9), (6.0, -5.1), (6.2, 2.9), (26.5, 3.0), (26.4, 11.5), (35.0, 11.6)],
                   45.4, dict(kind="precast", body="sand", slab="stone", ribbon="glass", bay=7.5, bandn=3, crown="screen"))],
          fillers=[([(17.8, 33.4), (16.9, 22.0), (5.9, 22.7), (6.7, 33.7)], 21.9, "sand"), ([(32.9, 33.7), (33.5, 22.3), (27.0, 22.0), (27.2, 16.6), (21.8, 16.4), (20.8, 32.8)], 15.4, "sand")])
_hd_tower("Simone", 32.72012, -117.165255, 90,                                                                            # grey concrete tower on a podium
          towers=[([(-23.8, -15.5), (23.4, -15.5), (23.9, 15.7), (-23.3, 15.7)], 124.0, dict(kind="res", body="concrete", slab="concrete", ribbon="darkglass", bay=5.5, crown="screen"))],
          pod=(None, 12.0, "concrete"))
_hd_tower("Andia", 32.717473, -117.156952, 90,                                                                            # cream tower on a podium
          towers=[([(-28.7, -26.8), (-28.7, 27.4), (26.0, 27.4), (26.0, 18.9), (29.0, 18.9), (29.0, -27.3)], 125.0, dict(kind="res", body="stucco", slab="paint", ribbon="window", crown="spire", bay=5.0))],
          pod=(None, 15.0, "stucco"))
_hd_tower("The Broderick", 32.738359, -117.16164, 0,
          towers=[([(26.9, 38.3), (26.9, -22.9), (-43.4, -23.4), (-43.4, 0.2), (1.3, 0.2), (1.3, 38.3)], 63.0, dict(kind="res", body="precast", slab="paint", crown="flat", bay=5.5))],
          fillers=[([(-13.8, 21.7), (-13.8, 36.8), (-6.3, 36.8), (-6.3, 21.7)], 6.9, "stucco"), ([(-34.4, 37.3), (-26.3, 37.3), (-26.3, 21.7), (-34.4, 21.7)], 9.4, "stucco"), ([(-24.3, 20.7), (-24.3, 35.8), (-15.8, 35.8), (-15.8, 20.7)], 8.3, "stucco"), ([(-36.4, 21.7), (-44.9, 21.7), (-44.9, 37.3), (-36.4, 37.3)], 7.0, "stucco")],
          pod=(None, 16.0, "stucco"))
_hd_tower("The Torrey", 32.718155, -117.165011, 179,                                                                      # blue-glass tower on the 38 m L-shaped base
          towers=[([(-31.6, -12.0), (-31.7, 14.1), (29.1, 14.1), (29.5, -16.5), (2.9, -16.6), (3.0, -12.1)], 136.0, dict(kind="glass", glazing="glass", spandrel="concrete", mull="metal", crown="stepped", crownbody="precast", bay=5.0))],
          fillers=[([(-62.3, -45.6), (-62.3, 14.2), (29.6, 13.6), (29.5, -16.0), (2.9, -16.6), (2.7, -31.6), (-24.2, -45.7)], 37.8, "precast"),
                   ],
          keep=(-63.3, 30.6, -27.0, 15.2))
# B07
_hd_tower("Imperial Bank Tower", 32.717479, -117.157884, 180,                                                             # dark glass office on its 26 m base
          towers=[([(10.4, -29.9), (-23.3, -29.9), (-23.8, 27.9), (-22.3, 28.9), (8.4, 28.9), (9.9, 28.4), (10.4, 24.3), (20.9, 23.8), (21.4, 8.3), (27.9, 2.8), (36.0, -1.8), (36.0, -13.3), (10.4, -13.8)],
                   109.0, dict(kind="glass", glazing="darkglass", spandrel="stone", mull="metal", crown="stepped", crownbody="darkglass", bay=5.5))],
          fillers=[([(67.0, -29.9), (36.4, -29.9), (36.0, -1.8), (27.9, 2.8), (21.4, 8.3), (20.9, 27.9), (66.6, 28.9)], 26.0, "stone"),
                   ([(67.1, -33.4), (36.5, -33.4), (36.4, -29.9), (67.0, -29.9)], 26.0, "stone"),                                # OSM 4203: 3.5 m strip of the base (30% inside the old keep-out), rebuilt, keep-out widened to hold it
                   ([(10.4, -29.9), (-23.3, -29.9), (-23.3, -30.9), (-22.3, -31.4), (10.4, -30.9)], 26.0, "stone")])                # OSM 4302: 1.5 m sliver on the tower's south wall rebuilt at base height, inside the keep-out
_hd_tower("Camden Tuscany", 32.722351, -117.168916, 0,
          towers=[([(-27.7, -15.6), (28.0, -15.1), (28.0, 15.0), (-27.7, 15.5)], 45.2, dict(kind="res", body="stucco", slab="paint", crown="hip", bay=5.5))])
_hd_tower("Allegro Towers", 32.720472, -117.168917, 0,                                                                    # tan precast tower on its 26 m podium
          towers=[([(13.7, 8.4), (13.7, 1.9), (17.2, -1.6), (15.7, -3.1), (16.7, -4.6), (9.6, -5.1), (9.6, -9.1), (-0.9, -9.1), (-0.9, -7.6), (-12.9, -8.1), (-14.5, -6.1), (-14.5, 8.4), (-0.9, 7.9), (-0.4, 6.9), (4.6, 8.4)],
                   87.0, dict(kind="res", body="precast", slab="stone", ribbon="window", crown="pergola", bay=4.5))],
          fillers=[([(-55.6, -15.7), (37.2, -15.7), (36.7, 14.4), (-55.6, 14.4)], 26.0, "precast")])
_hd_tower("Courtyard Marriott Downtown Little Italy", 32.722493, -117.165182, 91,
          towers=[([(-26.9, -13.3), (27.3, -12.9), (26.9, 13.2), (-27.3, 12.8)], 81.0, dict(kind="precast", body="sand", slab="paint", ribbon="window", bay=6.0, bandn=3, crown="screen"))],
          fillers=[([(-26.6, -32.9), (27.6, -31.9), (26.9, 13.2), (-27.3, 12.8)], 37.4, "sand")])
_hd_tower("525 Olive", 32.734293, -117.159894, 90,
          towers=[([(-30.5, -9.7), (-30.0, -3.2), (-30.5, 14.9), (-29.5, 15.9), (24.2, 16.4), (26.2, 12.3), (25.2, 7.8), (25.2, -22.8), (24.2, -22.8), (24.2, -26.3), (11.6, -26.3), (11.1, -10.7), (-29.5, -11.7)],
                   74.0, dict(kind="precast", body="concrete", slab="stone", ribbon="window", bay=6.5, bandn=2, crown="flat"))],
          fillers=[([(-27.0, -52.9), (-27.0, -17.8), (1.6, -17.8), (1.6, -25.3), (4.1, -25.3), (4.1, -32.8), (3.6, -44.9), (4.6, -44.9), (5.1, -50.4), (2.1, -50.4), (2.1, -52.9), (-9.4, -52.9), (-9.4, -36.8), (-22.5, -36.8), (-22.0, -52.9)], 18.3, "stucco", False)])
_hd_tower("First National Bank Center", 32.718484, -117.166874, 1,
          towers=[([(13.5, 24.6), (18.6, 18.7), (18.7, -15.4), (16.2, -18.0), (-20.9, -18.1), (-24.5, -15.7), (-24.2, -2.1), (1.4, 23.4)], 116.0, dict(kind="glass", glazing="glass", spandrel="stone", mull="stone", crown="spire", crownbody="precast", bay=5.5))],
          fillers=[([(-62.6, -18.3), (-65.7, -14.9), (-65.9, 29.3), (-43.8, 29.2), (-38.9, 33.8), (-30.4, 35.4), (3.2, 36.5), (5.3, 33.5), (13.3, 34.2), (18.4, 29.2), (18.7, -15.4), (16.2, -18.0)], 31.2, "stone")])
_hd_tower("Wells Fargo Plaza", 32.717384, -117.160646, 126,                                                               # 101 m tower + its 88 m wing (OSM 4297 + 4289)
          towers=[([(19.8, -17.6), (-19.5, -12.1), (-37.6, 12.0), (-30.3, 17.3), (10.5, 9.8), (19.6, 16.9), (35.7, -6.1)], 101.0, dict(kind="glass", glazing="darkglass", spandrel="metal", mull="metal", crown="slant", crownbody="darkglass", bay=6.0)),
                  ([(19.6, 16.9), (39.8, -11.8), (2.3, -39.6), (-13.8, -19.1), (-13.2, -13.1), (-19.5, -12.1), (-37.6, 12.0), (-22.6, 22.9)], 88.0, dict(kind="glass", glazing="glass", spandrel="stone", mull="metal", crown="flat", crownbody="precast", bay=6.0, inset=1.6))],
          fillers=[([(11.0, -64.3), (-3.2, -44.8), (45.7, -8.7), (60.2, -27.9)], 11.0, "stone", False)])

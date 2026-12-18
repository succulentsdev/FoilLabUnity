# hyatt.py: Manchester Grand Hyatt, Harbor Tower (1992, 40 floors, 152 m) and Seaport Tower (2003, 34 floors, 136 m).
# Exec'd into blender_sandiego_heroes.py; redefines hyatt_tower() with the same signature, anchors, heights and keep-outs.
# Silhouette from the OSM footprints (Resources/Skylines/sandiego.bytes) and the harbour footage:
#   Harbor Tower is two staggered slabs (SSW slab on the bay side, NNE slab set back 11 m toward the street). Each slab's outer long
#   face rakes back over the top 28 m behind sand fins (the sawtooth crown); its outer end is a blank pylon pair split by a full-height
#   window slot, a big dark opening near the top and a small one at the crown base. Seaport Tower is a slab under a steep pale hip roof
#   with a dark loggia band beneath the eave and a dark arcade at the foot.
# Windows are material zones, not geometry: one dark "window" strip per window column, crossed by one "sand" spandrel band per floor,
# with sand pilasters and fins as the only relief. Podium: the arched ballroom block and pool deck on the bay side, the lobby
# projection and three-storey wings toward the marina, all inside the existing keep-outs.

def _hy_wall(a, b):
    dx, dy = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dy); t = (dx / L, dy / L)
    return (a, t, (t[1], -t[0]), L)

def _hy_P(W, u, z, d=0.0):
    a, t, n, _ = W
    return (a[0] + t[0] * u + n[0] * d, a[1] + t[1] * u + n[1] * d, z)

def _hy_orient(pts, c):
    n = [0.0, 0.0, 0.0]
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
    m = [sum(p[k] for p in pts) / len(pts) for k in range(3)]
    return pts if sum(n[k] * (m[k] - c[k]) for k in range(3)) >= 0 else pts[::-1]

def _hy_hexa(h, g, p, skip=("bottom",)):
    """Convex 8-corner solid: p[0:4] one ring, p[4:8] the opposite ring; sides i = (i, i+1, i+5, i+4); side0 is 'back'."""
    c = [sum(q[k] for q in p) / 8 for k in range(3)]
    faces = {"bottom": [p[0], p[1], p[2], p[3]], "top": [p[4], p[5], p[6], p[7]]}
    for i, nm in enumerate(("back", "s1", "front", "s3")):
        j = (i + 1) % 4; faces[nm] = [p[i], p[j], p[j + 4], p[i + 4]]
    for nm, f in faces.items():
        if nm not in skip: h.poly(g, _hy_orient(f, c))

def _hy_wq(h, g, W, u0, u1, z0, z1, d):
    h.poly(g, [_hy_P(W, u0, z0, d), _hy_P(W, u1, z0, d), _hy_P(W, u1, z1, d), _hy_P(W, u0, z1, d)])

def _hy_wbox(h, g, W, u0, u1, z0, z1, d0, d1, z1b=None, skip=("bottom", "back")):
    """Box proud of a wall (d0..d1); z1b slopes the top to z1b at u1."""
    z1b = z1 if z1b is None else z1b
    p = [_hy_P(W, u0, z0, d0), _hy_P(W, u1, z0, d0), _hy_P(W, u1, z0, d1), _hy_P(W, u0, z0, d1),
         _hy_P(W, u0, z1, d0), _hy_P(W, u1, z1b, d0), _hy_P(W, u1, z1b, d1), _hy_P(W, u0, z1, d1)]
    _hy_hexa(h, g, p, skip)

def _hy_grid(h, W, cols, w, z0, pitch, n, sill=0.8, head=0.45, d=0.06):
    """Punched windows as zones: a dark strip per column, a sand spandrel band per floor over them."""
    if not cols: return
    for c in cols: _hy_wq(h, "window", W, c - w / 2, c + w / 2, z0 + sill, z0 + n * pitch - head, d)
    lo, hi = min(cols) - w / 2 - 0.05, max(cols) + w / 2 + 0.05
    for k in range(1, n): _hy_wq(h, "sand", W, lo, hi, z0 + k * pitch - head, z0 + k * pitch + sill, d + 0.1)

def _hy_rnd(*k):
    v = 0.0
    for i, x in enumerate(k): v += (x + 1.37) * (12.9898 + 7.7 * i)
    v = math.sin(v) * 43758.5453
    return v - math.floor(v)

def _hy_grid2(h, W, cols, w, z0, pitch, n, seed, rev=0.45, sill=0.8, head=0.45, spk=0.1, glass_ratio=0.4):
    """Punched windows with real reveals: window panes at the wall plane, proud sand piers between columns and proud spandrel
    boxes (front + soffit) per floor, and a seeded scatter of reflective panes and half-drawn blinds on single floors."""
    if not cols: return
    cols = sorted(cols)
    for c in cols: _hy_wq(h, "window", W, c - w / 2, c + w / 2, z0 + sill, z0 + n * pitch - head, 0.06)
    lo, hi = cols[0] - w / 2 - 0.15, cols[-1] + w / 2 + 0.15
    for k in range(1, n):
        _hy_wbox(h, "sand", W, lo, hi, z0 + k * pitch - head, z0 + k * pitch + sill, 0.05, rev, skip=("top", "back", "s1", "s3"))
    for a, b in zip(cols[:-1], cols[1:]):
        _hy_wbox(h, "sand", W, a + w / 2, b - w / 2, z0 + sill - 0.2, z0 + n * pitch - head + 0.1, 0.0, rev + 0.04, skip=("bottom", "back", "top"))
    for i, c in enumerate(cols):
        for k in range(n):
            r = _hy_rnd(seed, i, k)
            za, zb = z0 + k * pitch + sill, z0 + (k + 1) * pitch - head
            if k == 0: za = z0 + sill
            if r < spk * glass_ratio:
                _hy_wq(h, "glass", W, c - w / 2 + 0.05, c + w / 2 - 0.05, za + 0.05, zb - 0.05, 0.09)
            elif r < spk:
                _hy_wq(h, "precast", W, c - w / 2 + 0.05, c + w / 2 - 0.05, zb - 0.5 * (zb - za) * (0.4 + 0.5 * _hy_rnd(seed, k, i)), zb - 0.05, 0.09)
            elif r > 0.965:
                _hy_wq(h, "darkglass", W, c - w / 2 + 0.05, c + w / 2 - 0.05, za + 0.05, zb - 0.05, 0.09)

def _hy_rows(h, W, u0, u1, bands, pitch=3.0, pw=1.1):
    """Low-rise punched windows: a dark band per storey and sand piers over them."""
    for z0, z1 in bands: _hy_wq(h, "window", W, u0, u1, z0, z1, 0.05)
    n = max(1, int(round((u1 - u0) / pitch)))
    for k in range(n + 1):
        u = u0 + k * (u1 - u0) / n
        _hy_wq(h, "sand", W, max(u0 - 0.01, u - pw / 2), min(u1 + 0.01, u + pw / 2), bands[0][0] - 0.01, bands[-1][1] + 0.01, 0.1)

def _hy_cols(u0, u1, pitch):
    n = max(1, int(round((u1 - u0) / pitch))); s = (u1 - u0) / n
    return [u0 + s * (k + 0.5) for k in range(n)]


def _hy_off(ring, d):
    """Miter offset of a CCW ring (d > 0 outward)."""
    out, n = [], len(ring)
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nrm(a, b):
            dx, dy = b[0] - a[0], b[1] - a[1]; l = math.hypot(dx, dy); return (dy / l, -dx / l)
        n1, n2 = nrm(p0, p1), nrm(p1, p2); k = d / (1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _hy_parapet(h, ring, z, hgt=0.9, t=0.4, g="concrete", skip=()):
    """Roof parapet along the edges of a CCW ring (outer face flush with the wall, flat coping, inner face), minus the skipped edges."""
    ring = ccw(ring); n = len(ring); inn = _hy_off(ring, -t)
    for i in range(n):
        if i in skip: continue
        j = (i + 1) % n; a, b, c, d = ring[i], ring[j], inn[j], inn[i]
        h.quad(g, (a[0], a[1], z), (b[0], b[1], z), (b[0], b[1], z + hgt), (a[0], a[1], z + hgt))
        h.poly(g, [(a[0], a[1], z + hgt), (b[0], b[1], z + hgt), (c[0], c[1], z + hgt), (d[0], d[1], z + hgt)])
        h.quad(g, (c[0], c[1], z), (d[0], d[1], z), (d[0], d[1], z + hgt), (c[0], c[1], z + hgt))

def _hy_tbox(h, g, T, x0, x1, y0, y1, z0, z1, top=True):
    """Axis-aligned box given in a slab's own frame; T maps it to the tower frame (identity or a half turn)."""
    (ax, ay), (bx, by) = T(x0, y0), T(x1, y1)
    h.box(g, min(ax, bx), max(ax, bx), min(ay, by), max(ay, by), z0, z1, top)

def _hy_wpoly(h, g, W, pts):
    """Polygon on a wall from (u, z, d) points, wound to face the wall's outward normal."""
    P = [_hy_P(W, u, z, d) for u, z, d in pts]
    n = [0.0, 0.0, 0.0]
    for i in range(len(P)):
        a, b = P[i], P[(i + 1) % len(P)]
        n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
    o = W[2]
    h.poly(g, P if n[0] * o[0] + n[1] * o[1] >= 0 else P[::-1])

def _hy_arch_frame(h, g, W, uc, zs, zsp, rx, rz, w, d, steps=6):
    """A stone surround of width w round a semi-elliptical arched opening (spring line zsp, half span rx, rise rz) on a wall."""
    for j in range(steps):
        t0, t1 = math.pi * j / steps, math.pi * (j + 1) / steps
        ip = lambda t: (uc + rx * math.cos(t), zsp + rz * math.sin(t), d)
        op = lambda t: (uc + (rx + w) * math.cos(t), zsp + (rz + w) * math.sin(t), d)
        _hy_wpoly(h, g, W, [ip(t0), ip(t1), op(t1), op(t0)])
    for sgn in (-1, 1):
        u0, u1 = sorted((uc + sgn * rx, uc + sgn * (rx + w)))
        _hy_wpoly(h, g, W, [(u0, zs, d), (u1, zs, d), (u1, zsp, d), (u0, zsp, d)])


def hyatt_tower(name, lat, lon, axis, L, W, H):
    h = Hero(name, lat, lon, axis, L / 2 + 8, W / 2 + 8)
    if "Seaport" in name: _hy_seaport(h, H)
    else: _hy_harbor(h, H)


def _hy_harbor(h, H):
    zc, run, Hz = 124.0, 7.6, H - 124.0            # crown base, rake depth, crown rise
    z0, pitch, n = 16.4, 3.15, 34                  # guest floors over the podium
    # OSM footprint (local m): SSW slab x -34.4..7.0, y -3.4..14.3 (bay side); NNE slab x -11.7..34.4, y -14.3..3.2
    foot = [(-34.4, -3.4), (-11.7, -3.4), (-11.7, -14.3), (34.4, -14.3), (34.4, 3.2), (7.0, 3.2), (7.0, 14.3), (-34.4, 14.3)]
    h.prism("sand", foot, SK, zc, top=False)
    ln = math.hypot(Hz, run); od, oz = 1.3 * Hz / ln, 1.3 * run / ln   # fin projection off the rake

    def slab(T, xe, xi, yi, yo, vis_in, step_u, nb, vis, sid):
        vo, ve, vi, vs = vis
        Lo, Le = xi - xe, yo - yi
        Wo = _hy_wall(T(xi, yo), T(xe, yo))   # outer long face, u = xi - x
        We = _hy_wall(T(xe, yo), T(xe, yi))   # outer end, u = yo - y
        Wi = _hy_wall(T(xe, yi), T(xi, yi))   # inner long face, u = x - xe
        Ws = _hy_wall(T(xi, yi), T(xi, yo))   # step face at the inner end, u = y - yi
        fe = Lo - 5.0                      # windowed length; a 5 m blank pier at the outer end
        span = fe / nb
        # crown: outer face rakes back to the flat roof; dark glazed slots, sand top band and end pier
        s1 = (H - 7.0 - zc) / Hz
        for u0, u1, g0, g1 in ((0, fe, "window", "sand"), (fe, Lo, "sand", "sand")):
            h.poly(g0, [_hy_P(Wo, u0, zc, 0), _hy_P(Wo, u1, zc, 0), _hy_P(Wo, u1, zc + Hz * s1, -run * s1), _hy_P(Wo, u0, zc + Hz * s1, -run * s1)])
            h.poly(g1, [_hy_P(Wo, u0, zc + Hz * s1, -run * s1), _hy_P(Wo, u1, zc + Hz * s1, -run * s1), _hy_P(Wo, u1, H, -run), _hy_P(Wo, u0, H, -run)])
        h.cap("concrete", ccw([T(xe, yi), T(xi, yi), T(xi, yo - run), T(xe, yo - run)]), H, True)
        _hy_wq(h, "sand", Wi, 0, Lo, zc, H, 0)
        h.poly("sand", [_hy_P(We, 0, zc), _hy_P(We, Le, zc), _hy_P(We, Le, H), _hy_P(We, run, H)])
        h.poly("sand", [_hy_P(Ws, 0, zc), _hy_P(Ws, Le, zc), _hy_P(Ws, Le - run, H), _hy_P(Ws, 0, H)])
        # raking fins on the bay boundaries (their tops poke just above the roof: the sawtooth), pilasters below them
        for k in range(nb + 1):
            uc = k * span; u0, u1 = max(0.0, uc - 0.7), max(0.0, uc - 0.7) + 1.4
            B = lambda u, s: _hy_P(Wo, u, zc + Hz * s, -run * s)
            F = lambda u, s: _hy_P(Wo, u, zc + Hz * s + oz, -run * s + od)
            _hy_hexa(h, "sand", [B(u0, 0), B(u1, 0), F(u1, 0), F(u0, 0), B(u0, 1), B(u1, 1), F(u1, 1), F(u0, 1)], skip=("back",))
            _hy_wbox(h, "sand", Wo, u0, u1, 11.0, zc, 0, 0.6)
        colsO = [k * span + span * f for k in range(nb) for f in (0.25, 0.75)]
        if vo: _hy_grid2(h, Wo, colsO, min(1.8, span * 0.5 - 1.0), z0, pitch, n, sid * 10 + 1, rev=0.5)
        else: _hy_grid(h, Wo, colsO, min(1.8, span * 0.5 - 1.0), z0, pitch, n)
        if vo:   # sawtooth crown: sand ribs across the raked glazing between the fins, and string courses every ten floors
            for k in range(nb):
                ua, ub = max(0.0, k * span - 0.7) + 1.4, k * span + span - 0.7
                for s in (0.14, 0.3, 0.46, 0.62, 0.78):
                    Bp = lambda u, ss: _hy_P(Wo, u, zc + Hz * ss, -run * ss)
                    Fp = lambda u, ss: _hy_P(Wo, u, zc + Hz * ss + 0.5 * oz, -run * ss + 0.5 * od)
                    _hy_hexa(h, "sand", [Bp(ua, s), Bp(ub, s), Fp(ub, s), Fp(ua, s), Bp(ua, s + 0.05), Bp(ub, s + 0.05), Fp(ub, s + 0.05), Fp(ua, s + 0.05)], skip=("back", "top", "s1", "s3"))
            for kf in (11, 22):
                _hy_wbox(h, "sand", Wo, 0, Lo, z0 + kf * pitch - 0.5, z0 + kf * pitch + 0.55, 0, 0.8, skip=("top", "back", "s1", "s3"))
        # outer end: two blank pylons split by a full-height window slot; the WNW pylon's top follows the rake
        us = 6.9
        _hy_wbox(h, "sand", We, 0, us - 0.7, SK, zc, 0, 0.7, z1b=zc + Hz * (us - 0.7) / run)
        _hy_wbox(h, "sand", We, us + 0.7, Le, SK, H, 0, 0.7)
        if ve:
            _hy_grid2(h, We, [us], 1.1, z0, pitch, 38, sid * 10 + 2, rev=0.55, spk=0.1)
            for (ua, ub) in ((0, us - 0.7), (us + 0.7, Le)):   # precast panel joints on the blank pylons
                for kz in range(1, 9):
                    zz = z0 + kz * 2 * pitch - 0.6
                    if zz < zc - 1: _hy_wq(h, "concrete", We, ua + 0.1, ub - 0.1, zz, zz + 0.18, 0.72)
                m = int((ub - ua) / 2.4)
                for kj in range(1, m + 1):
                    uj = ua + (ub - ua) * kj / (m + 1); _hy_wq(h, "concrete", We, uj - 0.08, uj + 0.08, SK + 4.0, zc - 1.0, 0.72)
        else: _hy_grid(h, We, [us], 1.1, z0, pitch, 38)
        _hy_wq(h, "window", We, us - 0.6, us + 0.6, 0.3, z0 - 0.5, 0.06)
        _hy_wq(h, "window", We, 1.5, 4.1, zc + 0.5, zc + 3.5, 0.75)        # small opening at the crown base
        _hy_wq(h, "window", We, us + 1.3, us + 5.5, H - 14.0, H - 7.0, 0.75)  # big opening under the peak
        # inner long face (visible past the other slab) and the step face: plain punched grid
        (_hy_grid2 if vi else _hy_grid)(*((h, Wi, _hy_cols(2.2, vis_in - 1.0, 2.9), 1.7, z0, pitch, 41) + ((sid * 10 + 3,) if vi else ())))
        (_hy_grid2 if vs else _hy_grid)(*((h, Ws, _hy_cols(step_u + 1.0, Le - 1.0, 3.2), 1.7, z0, pitch, n) + ((sid * 10 + 4,) if vs else ())))
        _hy_wq(h, "window", Ws, (step_u + Le) / 2 - 1.3, (step_u + Le) / 2 + 1.3, zc + 0.5, zc + 3.5, 0.06)
        # ---- brief-2 detail: crown ledge, the ladder of ledges up the end pylon, opening surrounds, roof parapet and plant -----------
        _hy_wbox(h, "sand", Wo, 0, Lo, zc - 0.55, zc, 0, 1.0, skip=("back",))                       # ledge where the crown starts to rake
        for ua, ub in ((0, us - 0.7), (us + 0.7, Le)): _hy_wbox(h, "sand", We, ua, ub, zc - 0.55, zc, 0, 1.0, skip=("back",))
        z = z0 + 2 * pitch
        while z < zc - 4:                                                                           # stepped ledges up the inner edge of the end pylon
            _hy_wbox(h, "sand", We, Le - 1.5, Le, z, z + 0.4, 0.7, 1.2, skip=("back",)); z += 2 * pitch
        for ua, ub, za, zb in ((us + 1.3, us + 5.5, H - 14.0, H - 7.0), (1.5, 4.1, zc + 0.5, zc + 3.5)):   # thick surrounds on the two big openings
            for (p0, p1, q0, q1) in ((ua - 0.35, ub + 0.35, zb, zb + 0.4), (ua - 0.35, ub + 0.35, za - 0.4, za), (ua - 0.35, ua, za, zb), (ub, ub + 0.35, za, zb)):
                _hy_wbox(h, "sand", We, p0, p1, q0, q1, 0.7, 1.05)
        yr = yo - run; xm = (xe + xi) / 2
        _hy_tbox(h, "concrete", T, xe, xe + 0.4, yi, yr, H, H + 0.9); _hy_tbox(h, "concrete", T, xi - 0.4, xi, yi, yr, H, H + 0.9)
        _hy_tbox(h, "concrete", T, xe, xi, yi, yi + 0.4, H, H + 0.9)                                # parapet on the three sides that do not rake
        _hy_tbox(h, "concrete", T, xm - 8, xm + 8, yi + 1.8, yi + 7.4, H, H + 3.3)                  # plant room under a louvred screen
        _hy_tbox(h, "metal", T, xm - 8.4, xm + 8.4, yi + 1.4, yi + 7.8, H + 3.3, H + 4.5)
        _hy_tbox(h, "concrete", T, xi - 9.5, xi - 4.5, yi + 2.4, yi + 6.8, H, H + 6.4)               # lift overrun
        (mx, my), (cx, cy) = T(xi - 7.0, yi + 4.6), T(xm + 11.0, yi + 4.0)
        h.beam("steel", (mx, my, H + 6.4), (mx, my, H + 16.0), 0.1); h.beam("steel", (mx, my, H + 11.0), (mx + 0.0, my + 0.0, H + 11.2), 0.7)   # antenna mast with a dish ring
        _hy_tbox(h, "metal", T, xm + 5.0, xm + 9.0, yi + 1.6, yi + 3.4, H, H + 2.0)                 # cooling tower louvres
        _hy_tbox(h, "concrete", T, xm - 14.0, xm - 10.5, yi + 2.0, yi + 4.6, H, H + 2.4)
        gx, gy = T(xm - 3.0, yo - run - 0.8)                                                        # window-washing davit at the crown edge
        h.beam("steel", (gx, gy, H), (gx, gy, H + 2.2), 0.12); h.beam("steel", (gx, gy, H + 2.2), (T(xm - 3.0, yo - run + 1.6)[0], T(xm - 3.0, yo - run + 1.6)[1], H + 2.0), 0.1)

    slab(lambda x, y: (x, y), -34.4, 7.0, -3.4, 14.3, 22.7, 6.6, 6, (True, True, False, False), 1)        # SSW slab, bay side
    slab(lambda x, y: (-x, -y), -34.4, 11.7, -3.2, 14.3, 27.4, 6.6, 7, (False, False, True, True), 2)     # NNE slab, its own frame turned 180 degrees

    # ---- podium -----------------------------------------------------------------------------------------------------------------
    # A: ballroom block under the pool deck on the bay side: big arched windows, cornice, glass balustrade
    zA = 12.6
    h.box("sand", -41.5, 41.5, 14.3, 22.2, SK, zA, top=False); h.cap("stone", ccw(rect(41.5, 3.95, 0, 18.25)), zA, True)
    WA = _hy_wall((41.5, 22.2), (-41.5, 22.2))
    for k in range(6):
        uc = 9.0 + k * 13.0
        arc = [(uc + 3.4 * math.cos(math.pi * j / 6), 8.4 + 2.2 * math.sin(math.pi * j / 6)) for j in range(1, 6)]
        h.poly("window", [_hy_P(WA, u, z, 0.06) for u, z in [(uc - 3.4, 2.4), (uc + 3.4, 2.4), (uc + 3.4, 8.4)] + arc + [(uc - 3.4, 8.4)]])
    _hy_wbox(h, "sand", WA, 0, 83.0, zA - 1.4, zA - 0.6, 0, 0.45, skip=("back",))
    for Wr, Lr in ((WA, 83.0), (_hy_wall((-41.5, 22.2), (-41.5, 14.3)), 7.9)):   # glass balustrade round the deck edge, both faces
        _hy_wq(h, "darkglass", Wr, 0.3, Lr - 0.3, zA, zA + 1.1, -0.3)
        h.poly("darkglass", [_hy_P(Wr, 0.3, zA, -0.3), _hy_P(Wr, 0.3, zA + 1.1, -0.3), _hy_P(Wr, Lr - 0.3, zA + 1.1, -0.3), _hy_P(Wr, Lr - 0.3, zA, -0.3)])
    _hy_rows(h, _hy_wall((-41.5, 22.2), (-41.5, 14.3)), 0.6, 7.3, [(2.4, 6.0), (7.2, 10.0)])
    # B: lobby projection toward the marina, glazed under a sand fascia
    h.box("sand", -41.5, -34.4, -4.6, 3.4, SK, 9.0, top=False); h.cap("concrete", ccw(rect(3.55, 4.0, -37.95, -0.6)), 9.0, True)
    WB = _hy_wall((-41.5, 3.4), (-41.5, -4.6))
    _hy_wq(h, "window", WB, 0.4, 7.6, 0.3, 6.4, 0.05)
    for u in (0.4, 2.8, 5.2, 7.6): _hy_wq(h, "sand", WB, u - 0.25, u + 0.25, 0.3, 6.4, 0.1)
    # C: three-storey wing on the street side and under the NNE slab's SSW step
    zC = 11.0
    ringC = [(-36.0, -22.2), (34.4, -22.2), (34.4, -14.3), (-11.7, -14.3), (-11.7, -3.4), (-36.0, -3.4)]
    h.prism("sand", ringC, SK, zC, top_g="concrete")
    bands = [(1.0, 3.6), (4.6, 6.6), (8.0, 10.0)]
    _hy_rows(h, _hy_wall((-36.0, -3.4), (-36.0, -22.2)), 0.6, 18.2, bands)
    _hy_rows(h, _hy_wall((-36.0, -22.2), (34.4, -22.2)), 0.8, 69.6, bands, 4.0)
    # D: block between the towers under the SSW slab's NNE step
    ringD = [(34.4, -22.2), (41.5, -22.2), (41.5, 14.3), (7.0, 14.3), (7.0, 3.2), (34.4, 3.2)]
    h.prism("sand", ringD, SK, zA, top_g="concrete")
    _hy_rows(h, _hy_wall((41.5, -22.2), (41.5, 14.3)), 0.6, 35.9, [(1.0, 3.6), (4.8, 6.8), (8.4, 10.4)])

    # ---- brief-2 podium detail -------------------------------------------------------------------------------------------------------
    # ballroom face: stone surrounds and keystones on the six arches, sand pilasters between them, a stone water table, a glass balustrade with
    # stone coping and posts, and the pool on the deck behind it (ref: Midway->Hyatt aerial mw902, the three big arches over the pool deck)
    _hy_wbox(h, "stone", WA, 0, 83.0, 0, 1.0, 0, 0.35)
    for k in range(6):
        uc = 9.0 + k * 13.0
        _hy_arch_frame(h, "stone", WA, uc, 1.9, 8.4, 3.4, 2.2, 0.5, 0.12)
        _hy_wbox(h, "stone", WA, uc - 3.9, uc + 3.9, 1.9, 2.4, 0, 0.5)
        _hy_wbox(h, "stone", WA, uc - 0.45, uc + 0.45, 10.7, 11.5, 0, 0.3)
    for uc in (2.4, 15.5, 28.5, 41.5, 54.5, 67.5, 80.6): _hy_wbox(h, "sand", WA, uc - 0.45, uc + 0.45, 1.0, zA - 1.4, 0, 0.5)
    for Wr, Lr in ((WA, 83.0), (_hy_wall((-41.5, 22.2), (-41.5, 14.3)), 7.9)):
        _hy_wbox(h, "stone", Wr, 0.2, Lr - 0.2, zA + 1.05, zA + 1.3, -0.55, -0.05)
        for u in [0.45 + (Lr - 0.9) * i / max(1, int((Lr - 0.9) / 6.5)) for i in range(max(1, int((Lr - 0.9) / 6.5)) + 1)]:
            _hy_wbox(h, "sand", Wr, u - 0.3, u + 0.3, zA, zA + 1.3, -0.6, 0.0)
    for (x0, x1, y0, y1) in ((-27.0, 1.0, 16.4, 16.9), (-27.0, 1.0, 20.0, 20.5), (-27.0, -26.5, 16.4, 20.5), (0.5, 1.0, 16.4, 20.5)):
        h.box("stone", x0, x1, y0, y1, zA, zA + 0.3)                                                # pool coping
    h.poly("darkglass", [(-26.5, 16.9, zA + 0.2), (0.5, 16.9, zA + 0.2), (0.5, 20.0, zA + 0.2), (-26.5, 20.0, zA + 0.2)])
    # lobby projection: entry canopy on four piers
    h.box("concrete", -43.3, -41.5, -5.2, 4.0, 6.2, 6.9); h.box("sand", -43.4, -41.4, -5.3, 4.1, 6.9, 7.5)
    for y in (-4.4, -1.4, 1.6, 3.4): h.box("sand", -43.2, -42.6, y - 0.3, y + 0.3, 0, 6.2, top=False)
    # porte-cochere on the street wing's SSW face: a deep slab on four piers over a glazed entry
    WC = _hy_wall((-36.0, -3.4), (-36.0, -22.2))
    _hy_wq(h, "darkglass", WC, 4.2, 14.6, 0.3, 4.6, 0.12)
    for u in (3.8, 14.8): _hy_wbox(h, "stone", WC, u - 0.4, u + 0.4, 0.3, 5.2, 0.1, 0.5)
    h.box("concrete", -43.3, -36.0, -20.6, -6.0, 5.2, 5.9); h.box("sand", -43.4, -35.9, -20.7, -5.9, 5.9, 6.5)
    for y in (-20.0, -13.3, -6.6): h.box("sand", -43.1, -42.4, y - 0.35, y + 0.35, 0, 5.2, top=False)
    # street-side garage and loading portals under a concrete canopy on the long -y face
    WS = _hy_wall((-36.0, -22.2), (34.4, -22.2))
    for u0, u1 in ((10.0, 17.0), (24.0, 31.0), (46.0, 53.0)):
        _hy_wq(h, "darkglass", WS, u0, u1, 0.0, 4.2, 0.13)
        for uu in (u0 - 0.35, u1 - 0.05): _hy_wbox(h, "concrete", WS, uu, uu + 0.4, 0.0, 4.6, 0.1, 0.35)
        _hy_wbox(h, "concrete", WS, u0 - 0.5, u1 + 0.5, 4.2, 4.7, 0, 1.0, skip=("back",))
    # roofs: parapet round the wing and block roofs, cornice courses under them, plant rooms
    _hy_parapet(h, ringC, zC, 0.9, 0.4, skip=(1, 2, 3, 4))
    _hy_parapet(h, ringD, zA, 0.9, 0.4, skip=(2, 3, 4, 5))
    _hy_wbox(h, "stone", WS, 0, 70.4, zC - 0.9, zC - 0.35, 0, 0.45, skip=("back",))
    _hy_wbox(h, "stone", _hy_wall((41.5, -22.2), (41.5, 14.3)), 0, 36.5, zA - 0.9, zA - 0.35, 0, 0.45, skip=("back",))
    h.box("concrete", 12.0, 22.0, -21.0, -16.5, zC + 0.9, zC + 3.6); h.box("metal", 11.7, 22.3, -21.3, -16.2, zC + 3.6, zC + 4.5)
    h.box("concrete", 36.5, 40.5, -10.0, -3.0, zA + 0.9, zA + 3.0)

    # ---- quality pass: arch glazing, pool-deck furniture, crown plant and masts ----------------------------------------------------
    for k in range(6):     # mullions and a transom across each big arched window (front faces only)
        uc = 9.0 + k * 13.0
        for dx in (-1.13, 1.13): _hy_wq(h, "metal", WA, uc + dx - 0.07, uc + dx + 0.07, 2.4, 8.5, 0.14)
        _hy_wq(h, "metal", WA, uc - 3.4, uc + 3.4, 5.2, 5.4, 0.14); _hy_wq(h, "metal", WA, uc - 3.4, uc + 3.4, 2.4, 2.9, 0.14)
        _hy_wq(h, "metal", WA, uc - 0.07, uc + 0.07, 8.4, 10.6, 0.14)
    for x in (-24.0, -18.0, -12.0, -6.0, -1.5):    # pool deck umbrellas and loungers on the bay side of the pool
        h.pyramid("fabric", rect(1.5, 1.5, x, 21.6), zA + 2.9, zA + 3.5); h.beam("steel", (x, 21.6, zA), (x, 21.6, zA + 2.9), 0.05)
        h.box("fabric", x - 1.0, x + 1.0, 20.4, 20.9, zA, zA + 0.35)
    for x in (-22.0, -8.0, 8.0):                    # palm-wood planters along the deck edge
        h.box("stone", x - 1.2, x + 1.2, 21.3, 22.0, zA, zA + 0.7)


def _hy_seaport(h, H):
    a, b, ch = 37.8, 11.8, 3.0                     # OSM: 75.6 x 23.6 m, NNE corners chamfered
    eave = H - 23.0
    z0, pitch, n = 9.6, 3.0, 32
    ring = [(-a, -b), (a - ch, -b), (a, -b + ch), (a, b - ch), (a - ch, b), (-a, b)]
    h.prism("sand", ring, SK, eave, top=False)
    Wn, Ws = _hy_wall((a - ch, b), (-a, b)), _hy_wall((-a, -b), (a - ch, -b))
    Wsw, Wne = _hy_wall((-a, b), (-a, -b)), _hy_wall((a, -b + ch), (a, b - ch))
    # long faces: eleven bays of paired windows between pilasters, dark arcade at the foot, dark loggia under the eave
    Ll, nb = 2 * a - ch, 11; span = Ll / nb
    for Wl in (Wn, Ws):
        _hy_wq(h, "window", Wl, 0.3, Ll - 0.3, 0.3, 7.4, 0.06)
        _hy_wq(h, "window", Wl, 0.3, Ll - 0.3, eave - 6.6, eave - 2.1, 0.06)
        cl = [k * span + span * f for k in range(nb) for f in (0.25, 0.75)]
        if Wl is Wn: _hy_grid2(h, Wl, cl, 2.0, z0, pitch, n, 31, rev=0.45)
        else: _hy_grid(h, Wl, cl, 2.0, z0, pitch, n)
        for k in range(nb + 1):
            u0 = min(max(0.0, k * span - 0.5), Ll - 1.0)
            _hy_wbox(h, "sand", Wl, u0, u0 + 1.0, -1.0, eave - 1.2, 0, 0.55)
        # brief-2: stone plinth and arcade lintel, and the crown loggia's projecting balcony slab with a steel rail between the pilasters
        _hy_wbox(h, "stone", Wl, 0, Ll, -1.0, 0.9, 0, 0.75)
        _hy_wbox(h, "stone", Wl, 0, Ll, 7.4, 8.1, 0, 0.8, skip=("back",))
        if Wl is Wn:   # arcade: stone piers with round-headed bays and a steel transom across the glazing
            for k in range(nb + 1):
                u0 = min(max(0.0, k * span - 0.45), Ll - 0.9); _hy_wbox(h, "stone", Wl, u0, u0 + 0.9, 0.3, 7.4, 0, 0.5, skip=("bottom", "back", "top"))
            for k in range(nb):
                uc = (k + 0.5) * span; _hy_wq(h, "steel", Wl, uc - span / 2 + 0.5, uc + span / 2 - 0.5, 4.1, 4.3, 0.1)
                _hy_wq(h, "steel", Wl, uc - 0.06, uc + 0.06, 0.3, 7.2, 0.1)
        _hy_wbox(h, "sand", Wl, 0, Ll, eave - 7.2, eave - 6.6, 0, 1.15, skip=("back",))
        for k in range(nb): _hy_wq(h, "steel", Wl, k * span + 0.6, (k + 1) * span - 0.6, eave - 6.6, eave - 5.5, 1.13)
    # SSW end (above the low block) and NNE end: five window columns, loggia pair and the round window between them
    for We, Le, cols, zs in ((Wsw, 2 * b, [b - y for y in (-8.55, -4.6, 0, 4.6, 8.55)], 18.6), (Wne, 2 * (b - ch), [(b - ch) + y for y in (-6.6, -3.3, 0, 3.3, 6.6)], z0)):
        k0 = int(round((zs - z0) / pitch))
        if We is Wsw: _hy_grid2(h, We, cols, 2.4, z0 + k0 * pitch, pitch, n - k0, 32, rev=0.45)
        else: _hy_grid(h, We, cols, 2.4 if Le > 20 else 2.1, z0 + k0 * pitch, pitch, n - k0)
        m = Le / 2
        for u0 in (m - 5.4, m + 2.8): _hy_wq(h, "window", We, u0, u0 + 2.6, eave - 6.6, eave - 2.1, 0.06)
        h.poly("window", [_hy_P(We, m + 1.4 * math.cos(2 * math.pi * j / 10), eave - 4.35 + 1.4 * math.sin(2 * math.pi * j / 10), 0.06) for j in range(10)])
        for u in (1.0, m - 2.0, m + 2.0, Le - 1.0): _hy_wbox(h, "sand", We, u - 0.46, u + 0.46, zs - 1.0, eave - 1.2, 0, 0.6)
        _hy_wbox(h, "sand", We, 0, Le, eave - 7.2, eave - 6.6, 0, 1.15, skip=("back",))
        for ua, ub in ((1.5, m - 2.5), (m - 1.5, m + 1.5), (m + 2.5, Le - 1.5)): _hy_wq(h, "steel", We, ua, ub, eave - 6.6, eave - 5.5, 1.13)
    _hy_wq(h, "window", Wne, 0.3, 2 * (b - ch) - 0.3, 0.3, 7.4, 0.06)
    for W in (_hy_wall((a - ch, -b), (a, -b + ch)), _hy_wall((a, b - ch), (a - ch, b))): _hy_grid(h, W, [ch * 0.7071], 1.6, z0, pitch, n)
    # visible faces only: eave corbels, and two stone string courses at the tower's thirds
    for Wv, Lv in ((Wn, Ll), (Wsw, 2 * b)):
        for k in range(int(Lv / 1.8)):
            u = 0.9 + k * 1.8
            if u < Lv - 0.4: _hy_wbox(h, "sand", Wv, u - 0.3, u + 0.3, eave - 1.9, eave - 0.9, 0.0, 1.05, skip=("top", "back", "s1", "s3"))
        for kz in (11, 21): _hy_wbox(h, "stone", Wv, 0, Lv, z0 + kz * pitch - 0.45, z0 + kz * pitch + 0.45, 0, 0.8, skip=("top", "back", "s1", "s3"))
    # eave cornice and the steep pale hip roof
    o, t = 0.9, 0.9 * 0.4142
    h.prism("sand", [(-a - o, -b - o), (a - ch + t, -b - o), (a + o, -b + ch - t), (a + o, b - ch + t), (a - ch + t, b + o), (-a - o, b + o)], eave - 0.9, eave + 0.3, bottom=True)
    zb, xr = eave + 0.3, a - 14.0
    c = (0.0, 0.0, zb + 5.0)
    pr = lambda q: (q[0], q[1], zb)
    for f in ([pr(ring[4]), pr(ring[5]), (-xr, 0, H), (xr, 0, H)], [pr(ring[0]), pr(ring[1]), (xr, 0, H), (-xr, 0, H)],
              [pr(ring[5]), pr(ring[0]), (-xr, 0, H)], [pr(ring[1]), pr(ring[2]), (xr, 0, H)], [pr(ring[2]), pr(ring[3]), (xr, 0, H)], [pr(ring[3]), pr(ring[4]), (xr, 0, H)]):
        h.poly("turquoise", _hy_orient(f, c))
    for x in (-xr, xr): h.box("steel", x - 0.2, x + 0.2, -0.2, 0.2, H - 0.5, H + 2.45)
    # brief-2: steel arris caps down the six hips and along the ridge, and the small teeth that crest the ridge (ref: Midway->Hyatt aerial mw902)
    for k, sx in ((0, -1), (5, -1), (1, 1), (4, 1), (2, 1), (3, 1)):
        h.beam("steel", (ring[k][0], ring[k][1], zb + 0.1), (sx * xr, 0.0, H), 0.2)
    h.beam("steel", (-xr, 0, H), (xr, 0, H), 0.25)
    # standing seams up the two long slopes and the SSW hip (the slopes that face the bay and the marina)
    def seam(e0, e1, r0, r1, nrm, cnt, w=0.16, g="steel"):
        for i in range(1, cnt):
            t = i / cnt
            E = [e0[j] + (e1[j] - e0[j]) * t for j in range(3)]; Rr = [r0[j] + (r1[j] - r0[j]) * t for j in range(3)]
            h.poly(g, _hy_orient([(E[0] - w * nrm[0], E[1] - w * nrm[1], E[2]), (E[0] + w * nrm[0], E[1] + w * nrm[1], E[2]), (Rr[0] + w * nrm[0], Rr[1] + w * nrm[1], Rr[2]), (Rr[0] - w * nrm[0], Rr[1] - w * nrm[1], Rr[2])], c))
    seam((ring[4][0], ring[4][1], zb + 0.05), (ring[5][0], ring[5][1], zb + 0.05), (xr, 0, H - 0.05), (-xr, 0, H - 0.05), (1, 0, 0), 22)
    seam((ring[5][0], ring[5][1], zb + 0.05), (ring[0][0], ring[0][1], zb + 0.05), (-xr, 0, H - 0.05), (-xr, 0, H - 0.05), (0, 1, 0), 7)
    for i in range(1, 9): h.box("steel", -xr + 2 * xr * i / 9 - 0.3, -xr + 2 * xr * i / 9 + 0.3, -0.3, 0.3, H, H + 1.1)
    # five-storey block at the SSW end and along the ESE side (between the towers), punched windows in bands
    ringB = [(-45.5, -19.5), (20.0, -19.5), (20.0, -b), (-a, -b), (-a, 15.0), (-45.5, 15.0)]
    zB = 17.5
    h.prism("sand", ringB, SK, zB, top_g="concrete")
    bands = [(1.0, 3.4), (4.6, 6.1), (7.8, 9.3), (11.0, 12.5), (14.2, 15.7)]
    Wb = _hy_wall((-45.5, 15.0), (-45.5, -19.5))
    _hy_rows(h, Wb, 0.6, 33.9, bands)
    _hy_wbox(h, "sand", Wb, 0, 34.5, zB - 0.9, zB, 0, 0.4, skip=("back",))
    _hy_rows(h, _hy_wall((-45.5, -19.5), (20.0, -19.5)), 0.6, 64.9, bands)
    _hy_rows(h, _hy_wall((-a, 15.0), (-45.5, 15.0)), 0.5, 7.2, bands)
    _hy_rows(h, _hy_wall((20.0, -19.5), (20.0, -b)), 0.5, 7.2, bands)
    # brief-2: block roof parapet, cornices and belt courses on every visible face, plant rooms, entry canopy on the SSW end
    _hy_parapet(h, ringB, zB, 0.9, 0.4, skip=(2, 3))
    WbS, WbE, WbN = _hy_wall((-45.5, -19.5), (20.0, -19.5)), _hy_wall((20.0, -19.5), (20.0, -b)), _hy_wall((-a, 15.0), (-45.5, 15.0))
    for Wq, Lq in ((WbS, 65.5), (WbE, 7.7), (WbN, 7.7), (Wb, 34.5)):
        if Wq is not Wb: _hy_wbox(h, "sand", Wq, 0, Lq, zB - 0.9, zB, 0, 0.4, skip=("back",))
        _hy_wbox(h, "stone", Wq, 0, Lq, 9.8, 10.25, 0, 0.35, skip=("back",))
    h.box("concrete", -44.3, -39.5, 4.0, 10.5, zB + 0.9, zB + 4.0); h.box("metal", -44.6, -39.2, 3.7, 10.8, zB + 4.0, zB + 5.0)
    h.box("concrete", 2.0, 12.0, -17.5, -13.5, zB + 0.9, zB + 3.4)
    h.box("concrete", -46.9, -45.5, -10.5, 4.5, 4.3, 4.9); h.box("sand", -47.0, -45.4, -10.6, 4.6, 4.9, 5.4)
    for y in (-10.0, -3.0, 4.0): h.box("sand", -46.8, -46.2, y - 0.3, y + 0.3, 0, 4.3, top=False)
    _hy_wq(h, "darkglass", Wb, 12.0, 26.0, 0.3, 4.0, 0.12)

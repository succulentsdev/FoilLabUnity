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

def _wall(a, b):
    dx, dy = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dy); t = (dx / L, dy / L)
    return (a, t, (t[1], -t[0]), L)

def _P(W, u, z, d=0.0):
    a, t, n, _ = W
    return (a[0] + t[0] * u + n[0] * d, a[1] + t[1] * u + n[1] * d, z)

def _orient(pts, c):
    n = [0.0, 0.0, 0.0]
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
    m = [sum(p[k] for p in pts) / len(pts) for k in range(3)]
    return pts if sum(n[k] * (m[k] - c[k]) for k in range(3)) >= 0 else pts[::-1]

def _hexa(h, g, p, skip=("bottom",)):
    """Convex 8-corner solid: p[0:4] one ring, p[4:8] the opposite ring; sides i = (i, i+1, i+5, i+4); side0 is 'back'."""
    c = [sum(q[k] for q in p) / 8 for k in range(3)]
    faces = {"bottom": [p[0], p[1], p[2], p[3]], "top": [p[4], p[5], p[6], p[7]]}
    for i, nm in enumerate(("back", "s1", "front", "s3")):
        j = (i + 1) % 4; faces[nm] = [p[i], p[j], p[j + 4], p[i + 4]]
    for nm, f in faces.items():
        if nm not in skip: h.poly(g, _orient(f, c))

def _wq(h, g, W, u0, u1, z0, z1, d):
    h.poly(g, [_P(W, u0, z0, d), _P(W, u1, z0, d), _P(W, u1, z1, d), _P(W, u0, z1, d)])

def _wbox(h, g, W, u0, u1, z0, z1, d0, d1, z1b=None, skip=("bottom", "back")):
    """Box proud of a wall (d0..d1); z1b slopes the top to z1b at u1."""
    z1b = z1 if z1b is None else z1b
    p = [_P(W, u0, z0, d0), _P(W, u1, z0, d0), _P(W, u1, z0, d1), _P(W, u0, z0, d1),
         _P(W, u0, z1, d0), _P(W, u1, z1b, d0), _P(W, u1, z1b, d1), _P(W, u0, z1, d1)]
    _hexa(h, g, p, skip)

def _grid(h, W, cols, w, z0, pitch, n, sill=0.8, head=0.45, d=0.06):
    """Punched windows as zones: a dark strip per column, a sand spandrel band per floor over them."""
    if not cols: return
    for c in cols: _wq(h, "window", W, c - w / 2, c + w / 2, z0 + sill, z0 + n * pitch - head, d)
    lo, hi = min(cols) - w / 2 - 0.05, max(cols) + w / 2 + 0.05
    for k in range(1, n): _wq(h, "sand", W, lo, hi, z0 + k * pitch - head, z0 + k * pitch + sill, d + 0.1)

def _rows(h, W, u0, u1, bands, pitch=3.0, pw=1.1):
    """Low-rise punched windows: a dark band per storey and sand piers over them."""
    for z0, z1 in bands: _wq(h, "window", W, u0, u1, z0, z1, 0.05)
    n = max(1, int(round((u1 - u0) / pitch)))
    for k in range(n + 1):
        u = u0 + k * (u1 - u0) / n
        _wq(h, "sand", W, max(u0 - 0.01, u - pw / 2), min(u1 + 0.01, u + pw / 2), bands[0][0] - 0.01, bands[-1][1] + 0.01, 0.1)

def _cols(u0, u1, pitch):
    n = max(1, int(round((u1 - u0) / pitch))); s = (u1 - u0) / n
    return [u0 + s * (k + 0.5) for k in range(n)]


def hyatt_tower(name, lat, lon, axis, L, W, H):
    h = Hero(name, lat, lon, axis, L / 2 + 8, W / 2 + 8)
    if "Seaport" in name: _seaport(h, H)
    else: _harbor(h, H)


def _harbor(h, H):
    zc, run, Hz = 124.0, 7.6, H - 124.0            # crown base, rake depth, crown rise
    z0, pitch, n = 16.4, 3.15, 34                  # guest floors over the podium
    # OSM footprint (local m): SSW slab x -34.4..7.0, y -3.4..14.3 (bay side); NNE slab x -11.7..34.4, y -14.3..3.2
    foot = [(-34.4, -3.4), (-11.7, -3.4), (-11.7, -14.3), (34.4, -14.3), (34.4, 3.2), (7.0, 3.2), (7.0, 14.3), (-34.4, 14.3)]
    h.prism("sand", foot, SK, zc, top=False)
    ln = math.hypot(Hz, run); od, oz = 1.3 * Hz / ln, 1.3 * run / ln   # fin projection off the rake

    def slab(T, xe, xi, yi, yo, vis_in, step_u, nb):
        Lo, Le = xi - xe, yo - yi
        Wo = _wall(T(xi, yo), T(xe, yo))   # outer long face, u = xi - x
        We = _wall(T(xe, yo), T(xe, yi))   # outer end, u = yo - y
        Wi = _wall(T(xe, yi), T(xi, yi))   # inner long face, u = x - xe
        Ws = _wall(T(xi, yi), T(xi, yo))   # step face at the inner end, u = y - yi
        fe = Lo - 5.0                      # windowed length; a 5 m blank pier at the outer end
        span = fe / nb
        # crown: outer face rakes back to the flat roof; dark glazed slots, sand top band and end pier
        s1 = (H - 7.0 - zc) / Hz
        for u0, u1, g0, g1 in ((0, fe, "window", "sand"), (fe, Lo, "sand", "sand")):
            h.poly(g0, [_P(Wo, u0, zc, 0), _P(Wo, u1, zc, 0), _P(Wo, u1, zc + Hz * s1, -run * s1), _P(Wo, u0, zc + Hz * s1, -run * s1)])
            h.poly(g1, [_P(Wo, u0, zc + Hz * s1, -run * s1), _P(Wo, u1, zc + Hz * s1, -run * s1), _P(Wo, u1, H, -run), _P(Wo, u0, H, -run)])
        h.cap("concrete", ccw([T(xe, yi), T(xi, yi), T(xi, yo - run), T(xe, yo - run)]), H, True)
        _wq(h, "sand", Wi, 0, Lo, zc, H, 0)
        h.poly("sand", [_P(We, 0, zc), _P(We, Le, zc), _P(We, Le, H), _P(We, run, H)])
        h.poly("sand", [_P(Ws, 0, zc), _P(Ws, Le, zc), _P(Ws, Le - run, H), _P(Ws, 0, H)])
        # raking fins on the bay boundaries (their tops poke just above the roof: the sawtooth), pilasters below them
        for k in range(nb + 1):
            uc = k * span; u0, u1 = max(0.0, uc - 0.7), max(0.0, uc - 0.7) + 1.4
            B = lambda u, s: _P(Wo, u, zc + Hz * s, -run * s)
            F = lambda u, s: _P(Wo, u, zc + Hz * s + oz, -run * s + od)
            _hexa(h, "sand", [B(u0, 0), B(u1, 0), F(u1, 0), F(u0, 0), B(u0, 1), B(u1, 1), F(u1, 1), F(u0, 1)], skip=("back",))
            _wbox(h, "sand", Wo, u0, u1, 11.0, zc, 0, 0.6)
        _grid(h, Wo, [k * span + span * f for k in range(nb) for f in (0.25, 0.75)], min(1.8, span * 0.5 - 1.0), z0, pitch, n)
        # outer end: two blank pylons split by a full-height window slot; the WNW pylon's top follows the rake
        us = 6.9
        _wbox(h, "sand", We, 0, us - 0.7, SK, zc, 0, 0.7, z1b=zc + Hz * (us - 0.7) / run)
        _wbox(h, "sand", We, us + 0.7, Le, SK, H, 0, 0.7)
        _grid(h, We, [us], 1.1, z0, pitch, 38)
        _wq(h, "window", We, us - 0.6, us + 0.6, 0.3, z0 - 0.5, 0.06)
        _wq(h, "window", We, 1.5, 4.1, zc + 0.5, zc + 3.5, 0.75)        # small opening at the crown base
        _wq(h, "window", We, us + 1.3, us + 5.5, H - 14.0, H - 7.0, 0.75)  # big opening under the peak
        # inner long face (visible past the other slab) and the step face: plain punched grid
        _grid(h, Wi, _cols(2.2, vis_in - 1.0, 2.9), 1.7, z0, pitch, 41)
        _grid(h, Ws, _cols(step_u + 1.0, Le - 1.0, 3.2), 1.7, z0, pitch, n)
        _wq(h, "window", Ws, (step_u + Le) / 2 - 1.3, (step_u + Le) / 2 + 1.3, zc + 0.5, zc + 3.5, 0.06)

    slab(lambda x, y: (x, y), -34.4, 7.0, -3.4, 14.3, 22.7, 6.6, 6)        # SSW slab, bay side
    slab(lambda x, y: (-x, -y), -34.4, 11.7, -3.2, 14.3, 27.4, 6.6, 7)     # NNE slab, its own frame turned 180 degrees

    # ---- podium -----------------------------------------------------------------------------------------------------------------
    # A: ballroom block under the pool deck on the bay side: big arched windows, cornice, glass balustrade
    zA = 12.6
    h.box("sand", -41.5, 41.5, 14.3, 22.2, SK, zA, top=False); h.cap("stone", ccw(rect(41.5, 3.95, 0, 18.25)), zA, True)
    WA = _wall((41.5, 22.2), (-41.5, 22.2))
    for k in range(6):
        uc = 9.0 + k * 13.0
        arc = [(uc + 3.4 * math.cos(math.pi * j / 6), 8.4 + 2.2 * math.sin(math.pi * j / 6)) for j in range(1, 6)]
        h.poly("window", [_P(WA, u, z, 0.06) for u, z in [(uc - 3.4, 2.4), (uc + 3.4, 2.4), (uc + 3.4, 8.4)] + arc + [(uc - 3.4, 8.4)]])
    _wbox(h, "sand", WA, 0, 83.0, zA - 1.4, zA - 0.6, 0, 0.45, skip=("back",))
    for Wr, Lr in ((WA, 83.0), (_wall((-41.5, 22.2), (-41.5, 14.3)), 7.9)):   # glass balustrade round the deck edge, both faces
        _wq(h, "darkglass", Wr, 0.3, Lr - 0.3, zA, zA + 1.1, -0.3)
        h.poly("darkglass", [_P(Wr, 0.3, zA, -0.3), _P(Wr, 0.3, zA + 1.1, -0.3), _P(Wr, Lr - 0.3, zA + 1.1, -0.3), _P(Wr, Lr - 0.3, zA, -0.3)])
    _rows(h, _wall((-41.5, 22.2), (-41.5, 14.3)), 0.6, 7.3, [(2.4, 6.0), (7.2, 10.0)])
    # B: lobby projection toward the marina, glazed under a sand fascia
    h.box("sand", -41.5, -34.4, -4.6, 3.4, SK, 9.0, top=False); h.cap("concrete", ccw(rect(3.55, 4.0, -37.95, -0.6)), 9.0, True)
    WB = _wall((-41.5, 3.4), (-41.5, -4.6))
    _wq(h, "window", WB, 0.4, 7.6, 0.3, 6.4, 0.05)
    for u in (0.4, 2.8, 5.2, 7.6): _wq(h, "sand", WB, u - 0.25, u + 0.25, 0.3, 6.4, 0.1)
    # C: three-storey wing on the street side and under the NNE slab's SSW step
    zC = 11.0
    ringC = [(-36.0, -22.2), (34.4, -22.2), (34.4, -14.3), (-11.7, -14.3), (-11.7, -3.4), (-36.0, -3.4)]
    h.prism("sand", ringC, SK, zC, top_g="concrete")
    bands = [(1.0, 3.6), (4.6, 6.6), (8.0, 10.0)]
    _rows(h, _wall((-36.0, -3.4), (-36.0, -22.2)), 0.6, 18.2, bands)
    _rows(h, _wall((-36.0, -22.2), (34.4, -22.2)), 0.8, 69.6, bands, 4.0)
    # D: block between the towers under the SSW slab's NNE step
    ringD = [(34.4, -22.2), (41.5, -22.2), (41.5, 14.3), (7.0, 14.3), (7.0, 3.2), (34.4, 3.2)]
    h.prism("sand", ringD, SK, zA, top_g="concrete")
    _rows(h, _wall((41.5, -22.2), (41.5, 14.3)), 0.6, 35.9, [(1.0, 3.6), (4.8, 6.8), (8.4, 10.4)])


def _seaport(h, H):
    a, b, ch = 37.8, 11.8, 3.0                     # OSM: 75.6 x 23.6 m, NNE corners chamfered
    eave = H - 23.0
    z0, pitch, n = 9.6, 3.0, 32
    ring = [(-a, -b), (a - ch, -b), (a, -b + ch), (a, b - ch), (a - ch, b), (-a, b)]
    h.prism("sand", ring, SK, eave, top=False)
    Wn, Ws = _wall((a - ch, b), (-a, b)), _wall((-a, -b), (a - ch, -b))
    Wsw, Wne = _wall((-a, b), (-a, -b)), _wall((a, -b + ch), (a, b - ch))
    # long faces: eleven bays of paired windows between pilasters, dark arcade at the foot, dark loggia under the eave
    Ll, nb = 2 * a - ch, 11; span = Ll / nb
    for Wl in (Wn, Ws):
        _wq(h, "window", Wl, 0.3, Ll - 0.3, 0.3, 7.4, 0.06)
        _wq(h, "window", Wl, 0.3, Ll - 0.3, eave - 6.6, eave - 2.1, 0.06)
        _grid(h, Wl, [k * span + span * f for k in range(nb) for f in (0.25, 0.75)], 2.0, z0, pitch, n)
        for k in range(nb + 1):
            u0 = min(max(0.0, k * span - 0.5), Ll - 1.0)
            _wbox(h, "sand", Wl, u0, u0 + 1.0, -1.0, eave - 1.2, 0, 0.55)
    # SSW end (above the low block) and NNE end: five window columns, loggia pair and the round window between them
    for We, Le, cols, zs in ((Wsw, 2 * b, [b - y for y in (-8.55, -4.6, 0, 4.6, 8.55)], 18.6), (Wne, 2 * (b - ch), [(b - ch) + y for y in (-6.6, -3.3, 0, 3.3, 6.6)], z0)):
        k0 = int(round((zs - z0) / pitch))
        _grid(h, We, cols, 2.4 if Le > 20 else 2.1, z0 + k0 * pitch, pitch, n - k0)
        m = Le / 2
        for u0 in (m - 5.4, m + 2.8): _wq(h, "window", We, u0, u0 + 2.6, eave - 6.6, eave - 2.1, 0.06)
        h.poly("window", [_P(We, m + 1.4 * math.cos(2 * math.pi * j / 10), eave - 4.35 + 1.4 * math.sin(2 * math.pi * j / 10), 0.06) for j in range(10)])
        for u in (1.0, m - 2.0, m + 2.0, Le - 1.0): _wbox(h, "sand", We, u - 0.46, u + 0.46, zs - 1.0, eave - 1.2, 0, 0.6)
    _wq(h, "window", Wne, 0.3, 2 * (b - ch) - 0.3, 0.3, 7.4, 0.06)
    for W in (_wall((a - ch, -b), (a, -b + ch)), _wall((a, b - ch), (a - ch, b))): _grid(h, W, [ch * 0.7071], 1.6, z0, pitch, n)
    # eave cornice and the steep pale hip roof
    o, t = 0.9, 0.9 * 0.4142
    h.prism("sand", [(-a - o, -b - o), (a - ch + t, -b - o), (a + o, -b + ch - t), (a + o, b - ch + t), (a - ch + t, b + o), (-a - o, b + o)], eave - 0.9, eave + 0.3, bottom=True)
    zb, xr = eave + 0.3, a - 14.0
    c = (0.0, 0.0, zb + 5.0)
    pr = lambda q: (q[0], q[1], zb)
    for f in ([pr(ring[4]), pr(ring[5]), (-xr, 0, H), (xr, 0, H)], [pr(ring[0]), pr(ring[1]), (xr, 0, H), (-xr, 0, H)],
              [pr(ring[5]), pr(ring[0]), (-xr, 0, H)], [pr(ring[1]), pr(ring[2]), (xr, 0, H)], [pr(ring[2]), pr(ring[3]), (xr, 0, H)], [pr(ring[3]), pr(ring[4]), (xr, 0, H)]):
        h.poly("paint", _orient(f, c))
    for x in (-xr, xr): h.box("steel", x - 0.2, x + 0.2, -0.2, 0.2, H - 0.5, H + 2.45)
    # five-storey block at the SSW end and along the ESE side (between the towers), punched windows in bands
    ringB = [(-45.5, -19.5), (20.0, -19.5), (20.0, -b), (-a, -b), (-a, 15.0), (-45.5, 15.0)]
    zB = 17.5
    h.prism("sand", ringB, SK, zB, top_g="concrete")
    bands = [(1.0, 3.4), (4.6, 6.1), (7.8, 9.3), (11.0, 12.5), (14.2, 15.7)]
    Wb = _wall((-45.5, 15.0), (-45.5, -19.5))
    _rows(h, Wb, 0.6, 33.9, bands)
    _wbox(h, "sand", Wb, 0, 34.5, zB - 0.9, zB, 0, 0.4, skip=("back",))
    _rows(h, _wall((-45.5, -19.5), (20.0, -19.5)), 0.6, 64.9, bands)
    _rows(h, _wall((-a, 15.0), (-45.5, 15.0)), 0.5, 7.2, bands)
    _rows(h, _wall((20.0, -19.5), (20.0, -b)), 0.5, 7.2, bands)

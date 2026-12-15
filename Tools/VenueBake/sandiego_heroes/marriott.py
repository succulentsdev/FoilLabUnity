# marriott.py: Marriott Marquis San Diego Marina, the two 25-floor, 110 m mirrored-glass towers (North 1984, South 1987; CTBUH / Wikipedia).
# exec'd into blender_sandiego_heroes.py; redefines marriott_tower(name, lat, lon, heading, L, W, H) with the main script's signature.
# Plans are least-squares circle fits to the OSM tower outlines (ways 305376407 / 305376408, "building:part", 25 levels, height 110 m):
#   North: a lens, both long faces convex (R 54.9 m), tips 75 m apart on bearing 73/253; the main call's 244 is 9 deg off -> overridden below.
#   South: a crescent, concave face to the bay/marina on the west (R 58.6), convex east face (R 79.4) with a 23 m core bay 1.4 m proud,
#   ends cut by angled horn faces. Local +y is the marina side for both (North 163 deg = SSE, South 270 = W).
# Base: the 2-level hotel podium (OSM way 31557331) wraps the city side of both towers and links them; the marina side of each tower comes
# straight down to the pool deck. Only the podium inside each keep-out is built (the OSM detail outside it carries on).
# Facade (San-Diego-Skyline-Mural-Wallpaper.jpg, Coronado, due south): balconied long faces read as horizontal mirror banding (the glass
# shader's floor grid), set 1.1 m behind full-height plain mirror end panels and a one-floor mirror crown band; faceted ~4 m so the curve
# breaks up reflections; dark lobby floors; a pale coping and a pale ~3.5 m penthouse along most of the roof that shows over the coping.
# No stepped ends: both towers rise full height to a flat roof.
# Detail pass: a poured balcony slab at every floor on the long faces (the per-floor banding in the Coronado photo, concrete fascia + soffit,
# fewer facets than the glass; the cheap strip on the city faces), a lobby canopy line on the marina faces, a drip-edge cornice, a broken-up
# penthouse (stair/lift head + two plant blocks) and the podium's arcade: dark glazing bays between pilasters, a guard rail on the deck edge.

MARRIOTT_FIX = {   # name -> (lat, lon, heading): OSM tower-outline frames. Only the North heading changes (244 -> 253).
    "Marriott Marquis North Tower": (32.708344, -117.165793, 253.0),
    "Marriott Marquis South Tower": (32.707844, -117.165013, 0.0),
}

def _arc(cx, cy, r, a0, a1, n):
    """Points on a circle, angle in radians CCW from +x, a0 -> a1 inclusive."""
    return [(cx + r * math.cos(a0 + (a1 - a0) * k / n), cy + r * math.sin(a0 + (a1 - a0) * k / n)) for k in range(n + 1)]

def _offset(ring, d):
    """Mitred outward offset of a simple ring (CCW)."""
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % len(ring)]
        e1 = norm((p1[0] - p0[0], p1[1] - p0[1], 0.0)); e2 = norm((p2[0] - p1[0], p2[1] - p1[1], 0.0))
        n1, n2 = (e1[1], -e1[0]), (e2[1], -e2[0])
        m = (n1[0] + n2[0], n1[1] + n2[1]); l = math.hypot(*m)
        m = (m[0] / l, m[1] / l) if l > 1e-6 else n1
        k = d / max(0.35, m[0] * n1[0] + m[1] * n1[1])
        out.append((p1[0] + m[0] * k, p1[1] + m[1] * k))
    return out

def _run(ring, keep):
    """The ring's kept points in ring order, starting just after a rejected point, so a run that wraps the ring's start stays whole."""
    n = len(ring); i0 = next(i for i in range(n) if not keep(ring[i]) and keep(ring[(i + 1) % n]))
    return [ring[(i0 + 1 + k) % n] for k in range(n) if keep(ring[(i0 + 1 + k) % n])]

def _yat(cx, cy, r, x, sign):
    return cy + sign * math.sqrt(max(r * r - (x - cx) ** 2, 0.0))

def _north_ring():
    """Lens: SSE face (+y) centre (0,-38.2), NNW face mirrored, R 54.9; 3.8 m blunt ends at x = +-37.5."""
    R, C, xe, n = 54.9, 38.2, 37.5, 20
    a = math.asin(xe / R)
    sse = _arc(0.0, -C, R, math.pi / 2 - a, math.pi / 2 + a, n)          # +x -> -x along the marina face
    nnw = _arc(0.0, C, R, -math.pi / 2 - a, -math.pi / 2 + a, n)         # -x -> +x along the city face
    return sse + nnw

def _south_ring():
    """Crescent: concave west (+y) face R 58.6 about (-0.8, 63.3), convex east face R 79.4 about (-0.8, 65.2) with the core bay at
    x -11.1..11.6 flat at y -14.9; horn ends angled from the west corners (+-33) to blunt tips at +-47."""
    cx, ci, ri, co, ro = -0.8, 63.3, 58.6, 65.2, 79.4
    pts = []
    # east face, south tip -> north tip, with the core bay
    xs = [-46.0 + 92.0 * k / 24 for k in range(25)]
    for x in xs:
        if -11.1 < x < 11.6: continue
        pts.append((x, _yat(cx, co, ro, x, -1)))
        if x < -11.1 and xs[xs.index(x) + 1] > -11.1:
            pts += [(-11.1, _yat(cx, co, ro, -11.1, -1)), (-11.1, -14.9), (11.6, -14.9), (11.6, _yat(cx, co, ro, 11.6, -1))]
    # north horn: blunt tip, angled end, west corner
    pts += [(47.1, 2.0), (47.0, 3.8), (43.4, 8.1), (39.7, 11.1), (36.6, 13.2)]
    # west (concave) face, north corner -> south corner
    for k in range(17):
        x = 33.0 - 66.0 * k / 16
        pts.append((x, _yat(cx, ci, ri, x, -1)))
    pts += [(-38.3, 11.5), (-43.6, 6.8), (-47.3, 2.6), (-47.2, 0.9)]
    return pts


def _decimate(pts, stride, corner=0.2):
    """Open polyline -> kept indices: the ends, every corner (turn > corner rad) and at least every `stride`-th point."""
    out, last = [0], 0
    for i in range(1, len(pts) - 1):
        a1 = math.atan2(pts[i][1] - pts[i - 1][1], pts[i][0] - pts[i - 1][0]); a2 = math.atan2(pts[i + 1][1] - pts[i][1], pts[i + 1][0] - pts[i][0])
        if abs((a2 - a1 + math.pi) % (2 * math.pi) - math.pi) > corner or i - last >= stride: out.append(i); last = i
    out.append(len(pts) - 1); return out

def _runs(ring, ok):
    """Index runs of consecutive ring edges p -> q (ring CCW) that satisfy ok(p, q); every run is a list of point indices."""
    n = len(ring); s = next(i for i in range(n) if not ok(ring[i], ring[(i + 1) % n])); runs, cur = [], []
    for k in range(n):
        i = (s + 1 + k) % n
        if ok(ring[i], ring[(i + 1) % n]):
            if not cur: cur = [i]
            cur.append((i + 1) % n)
        elif cur: runs.append(cur); cur = []
    if cur: runs.append(cur)
    return runs

def _slabs(h, ring, ok, z_top0, pitch, n, t, d_out, d_in, stride, under=True):
    """A poured balcony slab at every floor along the faces picked by ok(p, q): concrete fascia t high at offset d_out from the ring, soffit back to d_in.
    The fascia is decimated (stride facets per chord), so it is far cheaper than the glass it sits on."""
    out_r, in_r = _offset(ring, d_out), _offset(ring, d_in)
    for run in _runs(ring, ok):
        idx = [run[j] for j in _decimate([ring[i] for i in run], stride)]
        for k in range(n):
            z1 = z_top0 + pitch * k; z0 = z1 - t
            for a, b in zip(idx, idx[1:]):
                A, B = out_r[a], out_r[b]
                h.quad("concrete", (A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1))
                if under:
                    Ai, Bi = in_r[a], in_r[b]
                    h.poly("concrete", [(Ai[0], Ai[1], z0), (Bi[0], Bi[1], z0), (B[0], B[1], z0), (A[0], A[1], z0)])

def _bays(h, a, b, z0, z1, span, pw, depth):
    """Dark glazing bays between concrete pilasters along the wall edge a -> b (CCW ring: outward is to the right): a flat glass strip, a pilaster per `span`."""
    dx, dy = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dy)
    if L < 3.0 * span / 2: return
    tx, ty = dx / L, dy / L; nx, ny = ty, -tx; n = max(1, round(L / span)); P = lambda u, d: (a[0] + tx * u + nx * d, a[1] + ty * u + ny * d)
    g0 = P(0.0, 0.05); g1 = P(L, 0.05)
    h.quad("darkglass", (g0[0], g0[1], z0), (g1[0], g1[1], z0), (g1[0], g1[1], z1), (g0[0], g0[1], z1))
    for i in range(n + 1):
        u = L * i / n; u0, u1 = max(0.0, u - pw / 2), min(L, u + pw / 2)
        p0, p1, q0, q1 = P(u0, 0.05), P(u1, 0.05), P(u0, depth), P(u1, depth)
        h.quad("concrete", (q0[0], q0[1], z0), (q1[0], q1[1], z0), (q1[0], q1[1], z1), (q0[0], q0[1], z1))      # face
        h.quad("concrete", (q1[0], q1[1], z0), (p1[0], p1[1], z0), (p1[0], p1[1], z1), (q1[0], q1[1], z1))      # flank facing +t
        h.quad("concrete", (p0[0], p0[1], z0), (q0[0], q0[1], z0), (q0[0], q0[1], z1), (p0[0], p0[1], z1))      # flank facing -t

def _inside(p, ring):
    c, n = False, len(ring)
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]
        if (a[1] > p[1]) != (b[1] > p[1]) and p[0] < a[0] + (p[1] - a[1]) * (b[0] - a[0]) / (b[1] - a[1]): c = not c
    return c

def _dec_ring(ring, stride):
    """Closed ring, decimated like _decimate (starts at the sharpest corner so the blunt tips survive)."""
    n = len(ring); turn = lambda i: abs((math.atan2(ring[(i + 1) % n][1] - ring[i][1], ring[(i + 1) % n][0] - ring[i][0]) - math.atan2(ring[i][1] - ring[i - 1][1], ring[i][0] - ring[i - 1][0]) + math.pi) % (2 * math.pi) - math.pi)
    i0 = max(range(n), key=turn); rot = ring[i0:] + ring[:i0]
    return [rot[j] for j in _decimate(rot + [rot[0]], stride)[:-1]]

def _podium_detail(h, ring, tower, kx, ky, z1=9.0):
    """Arcade bays on the podium walls, a pale string course under the deck edge and a glass guard rail on top; skip the edges on the keep-out box."""
    n = len(ring)
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]
        if (abs(a[0]) > kx - 0.6 and abs(b[0]) > kx - 0.6 and abs(a[0] - b[0]) < 0.6) or (abs(a[1]) > ky - 0.6 and abs(b[1]) > ky - 0.6 and abs(a[1] - b[1]) < 0.6): continue
        if math.hypot(b[0] - a[0], b[1] - a[1]) < 6.0 or _inside(((a[0] + b[0]) / 2, (a[1] + b[1]) / 2), tower): continue
        _bays(h, a, b, 1.6, z1 - 2.0, 5.2, 0.9, 0.5)
        dx, dy = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dy); nx, ny = dy / L, -dx / L
        ri, ro = (a[0] - nx * 0.2, a[1] - ny * 0.2), (b[0] - nx * 0.2, b[1] - ny * 0.2)
        h.quad("metal", (ri[0], ri[1], z1 + 0.5), (ro[0], ro[1], z1 + 0.5), (ro[0], ro[1], z1 + 1.5), (ri[0], ri[1], z1 + 1.5))   # deck guard rail (outward face)

def _podium(h, ring, z1=9.0):
    h.prism("concrete", ring, SK, z1, top_g="roof")
    # parapet coping, a pale line under the tower glass
    h.prism("stone", _offset(ring, 0.25), z1 - 0.7, z1 + 0.5, top_g="roof", bottom=True)

def _tc(h, tag):
    if os.environ.get('SD_DEBUG'): print('TC', h.name, tag, sum(len(v[1]) // 3 for v in h.g.values()))

def marriott_tower(name, lat, lon, heading, L, W, H):
    lat, lon, heading = MARRIOTT_FIX.get(name, (lat, lon, heading))
    north = "North" in name
    h = Hero(name, lat, lon, heading, L / 2 + 8, W / 2 + 10)
    kx, ky = h.kx, h.ky
    ring = ccw(_north_ring() if north else _south_ring())
    base, band, cap = 9.5, H - 7.0, H - 2.2
    end = 31.0 if north else 33.0          # the flat mirror end panels (no balconies) start here along x
    core = _offset(ring, -1.1)              # the balconied long faces sit 1.1 m behind the end panels and the crown band
    # lobby floors in dark glass, then the balcony floors (horizontal mirror banding from the glass shader)
    h.prism("darkglass", core, SK, base, top=False)
    h.prism("glass", core, base, band, top=False)
    # full-height mirror end panels at both tips (S: the angled horn faces), framing the balconied faces
    for s in (1, -1):
        tip = _run(ring, lambda p: s * p[0] > end)
        a, b = tip[0], tip[-1]
        h.prism("glass", tip + [(s * (end - 2.0), b[1] * 0.6), (s * (end - 2.0), a[1] * 0.6)], base, band, top=False, bottom=True)
    if not north:   # the east core bay runs flush to the crown
        h.prism("glass", [(-11.1, -14.9), (11.6, -14.9), (11.6, -10.0), (-11.1, -10.0)], base, band, top=False, bottom=True)
    # balcony slabs: one poured slab at every floor (25 levels; the Coronado photo reads them as the per-floor banding), concrete fascia 0.5 m
    # high and 0.85 m proud of the glass, 0.25 m behind the end panels. The marina faces get the finer chords, the city faces coarser ones.
    lim = end - 0.4
    def face(sign, bay=False):
        def ok(p, q):
            dx, l = q[0] - p[0], math.hypot(q[0] - p[0], q[1] - p[1]); mx = (p[0] + q[0]) / 2
            return sign * (-dx / l) > 0.25 and abs(mx) < lim and not (bay and -11.3 < mx < 11.8)   # outward normal's y (ring is CCW)
        return ok
    pitch = (band - base) / 24.0
    _tc(h, 'shell')
    _slabs(h, ring, face(1), band, -pitch, 25, 0.5, -0.25, -1.6, 3)                       # marina (+y) face, every floor
    _slabs(h, ring, face(-1, bay=not north), band, -pitch, 25, 0.5, -0.25, -1.6, 4, under=False)   # city (-y) face: coarser chords, fascia only
    _tc(h, 'slabs')
    # lobby canopy: a projecting slab over the entrance level of the marina face (splits the dark base into two storeys)
    _slabs(h, ring, face(1), 4.9, 1.0, 1, 0.45, 0.5, -1.1, 2)
    _tc(h, 'canopy')
    # crown: one tall band of plain mirror glass (top floor), pale coping, a thin drip-edge cornice proud of it, flat roof
    h.prism("glass", ring, band, cap, top=False, bottom=True)
    h.prism("concrete", _offset(ring, 0.3), cap, H - 0.5, top=False)
    h.prism("concrete", _dec_ring(_offset(ring, 0.75), 3), H - 0.5, H, top_g="roof", bottom=True)
    _tc(h, 'crown')
    # pale mechanical penthouse, ~3.5 m, set back ~3 m from both faces along most of the length (aviation lights; it shows over the coping),
    # with a lift/stair head and a plant block standing up out of it
    pen = _run(_offset(ring, -3.0), lambda p: abs(p[0]) < (29.0 if north else 38.0))
    h.prism("concrete", pen, H, H + 3.5, top_g="roof")
    ymid = (lambda x: 0.0) if north else (lambda x: (_yat(-0.8, 63.3, 58.6, x, -1) + _yat(-0.8, 65.2, 79.4, x, -1)) / 2)
    tang = (lambda x: 0.0) if north else (lambda x: math.atan2(ymid(x + 1) - ymid(x - 1), 2.0))
    for x, hx, hy, hz, g in ((-9.0, 3.6, 3.0, 3.2, "concrete"), (13.0, 3.0, 2.4, 2.2, "concrete"), (-24.0, 2.6, 2.0, 1.6, "metal")):
        h.obox(g, x, ymid(x), tang(x), hx, hy, H + 3.5, H + 3.5 + hz)
    _tc(h, 'penthouse')
    if north:
        # 2-level podium on the city (-y) side and its arm toward the South tower; the marina edge runs inside the tower
        pod = [(37.0, -1.0), (kx, -8.4), (kx, -ky), (-42.4, -ky), (-45.7, -14.4), (-kx, -12.6), (-kx, 18.9),
               (-43.5, 15.4), (-39.2, 10.7), (-34.2, 6.2), (-34.5, 0.5)]
    else:
        # podium east of the tower, out to the keep-out; the link arm leaves past the north horn, the south edge angles off the tip
        mid = [(x, _yat(-0.8, 65.2, 71.0, x, -1)) for x in (40.0, 30.0, 20.0, 10.0, 0.0, -10.0, -20.0, -30.0, -40.0)]
        pod = [(-kx, -ky), (kx, -ky), (kx, ky), (52.1, ky), (49.6, 21.5), (48.1, 19.9), (45.3, 16.9), (48.3, 13.5), (42.0, 5.0)] + mid + \
              [(-41.0, -1.5), (-kx, -19.9)]
    _podium(h, pod)
    _tc(h, 'podium')
    _podium_detail(h, ccw(pod), _offset(ring, 1.0), kx, ky)
    _tc(h, 'podium detail')

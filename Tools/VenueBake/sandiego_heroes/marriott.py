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

def _podium(h, ring, z1=9.0):
    h.prism("concrete", ring, SK, z1, top_g="roof")
    # parapet coping, a pale line under the tower glass
    h.prism("stone", _offset(ring, 0.25), z1 - 0.7, z1 + 0.5, top_g="roof", bottom=True)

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
    # crown: one tall band of plain mirror glass (top floor), pale coping proud of it, flat roof
    h.prism("glass", ring, band, cap, top=False, bottom=True)
    h.prism("concrete", _offset(ring, 0.3), cap, H, top_g="roof", bottom=True)
    # pale mechanical penthouse, ~3.5 m, set back ~3 m from both faces along most of the length (aviation lights; it shows over the coping)
    pen = _run(_offset(ring, -3.0), lambda p: abs(p[0]) < (29.0 if north else 38.0))
    h.prism("concrete", pen, H, H + 3.5, top_g="roof")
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

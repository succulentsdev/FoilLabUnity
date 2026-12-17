# Wyndham San Diego Bayside (1355 N Harbor Dr, opened 1960s as the Holiday Inn on the Bay; 600 rooms, "14 stories"). Two parallel
# north-south slabs facing the bay: cream precast with continuous dark ribbon windows, a tan stair/lift spine in the middle of each
# long face that rises above the roof, a penthouse on the north half, blue-painted blank south end walls. In front, along Harbor Dr:
# a low 4-storey wing, the lobby link, a two-storey red-tiled restaurant, a one-storey canopy wing and, behind, a low parking deck.
# OSM (2026): North tower part 458903472 (12 levels, row 4236), South tower 194277129 (13 levels, row 4243), west wing part 458903474
# (5 levels, row 4131), site building 194277130 (row 3059, a 40 m box over the whole lot), 194277131 (row 3056), 194277128 (row 3057),
# 28534602 (row 3058, inside the hotel's tourism=hotel area 487080516).
# Reference frames: sandiegodowntownaerialoldsailingshiptomidwayPOV 413-414 (from the WNW) and 997 (from the SW).
# Detail pass (brief 2): the frames show cream spandrel bands against dark ribbon glass, a cream stair/lift spine that stands proud of both
# faces with a stepped cap and glazed stair slits, a cream penthouse and a small blue box on the roofs, a white logo plate high on each blue
# south wall, a grey low wing with white coping and floor-slab lines, a canopy row along the lobby frontage, a red hip-roofed restaurant on
# a pier arcade, and an open-sided parking deck with slab edges and a round ramp end.
# Frame: heading 0 (x north, y west, so the bay faces look +y). Plans are noted as (E, N) metres from the north tower's centroid
# (32.719342, -117.171931); local x = N + 63, y = -(E + 35).

import random

def _wy_off(ring, d):
    """Mitred outward offset of a ring (any winding; returned CCW)."""
    ring = ccw(ring); out = []; n = len(ring)
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        e1 = (p1[0] - p0[0], p1[1] - p0[1]); e2 = (p2[0] - p1[0], p2[1] - p1[1])
        l1, l2 = math.hypot(*e1), math.hypot(*e2)
        n1, n2 = (e1[1] / l1, -e1[0] / l1), (e2[1] / l2, -e2[0] / l2)
        k = d / (1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _wy_band(h, g, ring, d, z0, z1, top=True):
    """A slab edge / string course d metres proud of a ring wall: outer face, top and soffit per edge (no hidden inner caps)."""
    ring = ccw(ring); o = _wy_off(ring, d); n = len(ring)
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]; A, B = o[i], o[(i + 1) % n]
        h.quad(g, (A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1))
        if top: h.quad(g, (A[0], A[1], z1), (B[0], B[1], z1), (b[0], b[1], z1), (a[0], a[1], z1))
        h.quad(g, (a[0], a[1], z0), (b[0], b[1], z0), (B[0], B[1], z0), (A[0], A[1], z0))

def wyndham():
    h = Hero("Wyndham San Diego Bayside", 32.718775, -117.172305, 0.0, 109.0, 57.0)
    L = lambda E, N: (N + 63.0, -(E + 35.0))

    def wall(g, a, b, z0, z1):   # vertical quad, outside on the right of a -> b (as in a CCW ring)
        h.quad(g, (a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1))

    def slab(x0, x1, ye, yw, floors, ph_x, blue_box, free):
        """Slab x0..x1 (south..north), east face y = ye, bay face y = yw; ribbon windows on the bay face."""
        zl, p = 5.0, 2.95
        zr = zl + floors * p
        SW, NW, NE, SE = (x0, yw), (x1, yw), (x1, ye), (x0, ye)
        wall("darkglass", NW, SW, SK, zr)        # glazing behind the spandrels (lobby glass at the bottom)
        wall("precast", SE, NE, SK, zr)          # the city face: punched-window precast
        wall("stone", NE, NW, SK, zr)            # blank north end
        wall("steel", SW, SE, SK, zr)            # the blue-painted south end
        d = 0.35
        for k in range(floors):                  # cream spandrel bands, proud of the glass
            z0 = zl + k * p; z1 = z0 + 1.15
            a, b = (x1, yw + d), (x0, yw + d)
            wall("stone", a, b, z0, z1)
            h.quad("stone", (x1, yw, z1), (x1, yw + d, z1), (x0, yw + d, z1), (x0, yw, z1))   # sill top
            h.quad("stone", (x0, yw, z0), (x0, yw + d, z0), (x1, yw + d, z0), (x1, yw, z0))   # soffit
        # the end bays of the long faces close with a cream corner pier (the dark strip beside it in the frames is the blue end wall)
        for xe in (x0, x1 - 1.1):
            h.box("stone", xe, xe + 1.1, yw, yw + 0.5, zl - 0.6, zr, top=False)
        # ground floor: lobby glass between slim cream piers, a slab edge over it
        n = max(4, int(round((x1 - x0) / 7.4)))
        for i in range(1, n):
            xi = x0 + (x1 - x0) * i / n
            h.box("stone", xi - 0.35, xi + 0.35, yw, yw + 0.55, SK, zl - 0.6, top=False)
        h.box("concrete", x0, x1, yw, yw + 0.7, zl - 0.6, zl, top=True)        # entrance-level slab edge
        h.prism("stone", rect((x1 - x0) / 2 + 0.3, (yw - ye) / 2 + 0.45, (x0 + x1) / 2, (ye + yw) / 2), zr, zr + 1.0, top_g="roof")   # parapet and roof
        xm = (x0 + x1) / 2
        # the stair / lift spine: a shaft standing proud of both faces, glazed stair slits, a stepped cap, a lift overrun
        h.box("stone", xm - 3.0, xm + 3.0, ye - 1.2, yw + 1.5, SK, zr + 4.2)
        for s in (-1.6, 1.6):
            wall("darkglass", (xm + s + 0.45, yw + 1.54), (xm + s - 0.45, yw + 1.54), 6.0, zr + 2.4)
            wall("darkglass", (xm + s - 0.45, ye - 1.24), (xm + s + 0.45, ye - 1.24), 6.0, zr + 2.4)
        h.prism("concrete", rect(3.5, (yw - ye) / 2 + 2.1, xm, (ye + yw) / 2 + 0.15), zr + 4.2, zr + 4.9, top_g="roof", bottom=True)
        h.box("stone", xm - 1.6, xm + 1.6, (ye + yw) / 2 - 1.6, (ye + yw) / 2 + 1.6, zr + 4.9, zr + 6.4)
        # the penthouse on the north half with a deeper cap, and a perforated screen on its bay side
        h.box("stone", ph_x[0], ph_x[1], ye + 3.0, yw - 3.0, zr + 1.0, zr + 3.8)
        h.prism("concrete", rect((ph_x[1] - ph_x[0]) / 2 + 0.3, (yw - ye) / 2 - 2.6, (ph_x[0] + ph_x[1]) / 2, (ye + yw) / 2), zr + 3.8, zr + 4.2, top_g="roof")
        yb = yw - 3.0
        h.box("metal", ph_x[0] + 1.0, ph_x[1] - 1.0, yb, yb + 0.25, zr + 1.0, zr + 3.2, top=True)
        # the blue-painted south wall: a white logo plate high up, and the roof box that shows over the parapet
        h.box("paint", x0 - 0.12, x0, (ye + yw) / 2 - 3.2, (ye + yw) / 2 + 3.2, zr - 7.2, zr - 4.4, top=False)
        if blue_box:
            h.box("steel", x0 + 1.5, x0 + 8.5, yw - 9.0, yw - 2.0, zr + 1.0, zr + 4.0)
        # roof plant behind a low screen (south half)
        xs = (x0 + xm) / 2 - 3.0 if not blue_box else xm + 7.0
        h.box("metal", xs, xs + 8.0, (ye + yw) / 2 - 3.5, (ye + yw) / 2 + 3.5, zr + 1.0, zr + 3.0)
        # ---- quality pass: window rhythm, per-pane tone breaks, spandrel weathering, spine/penthouse/roof detail ----
        rng = random.Random(int(abs(x0) * 7 + floors))
        nb = max(4, int(round((x1 - x0 - 2.2) / 4.0))); xa, xb = x0 + 1.1, x1 - 1.1
        mx = [xa + (xb - xa) * i / nb for i in range(nb + 1)]
        for k in range(floors):
            zg0 = zl + k * p + 1.15; zg1 = zl + (k + 1) * p - 0.02 if k < floors - 1 else zr
            for i in range(nb):
                u0, u1 = mx[i] + 0.16, mx[i + 1] - 0.16
                r = rng.random()
                if r < 0.07: gp = "glass"
                elif r < 0.12: gp = "paint"          # drapes drawn
                elif r < 0.17: gp = "window"         # warm-dark room glass
                else: gp = None
                if gp: wall(gp, (u1, yw + 0.04), (u0, yw + 0.04), zg0 + 0.04, zg1 - 0.04)
                if i > 0:                            # mullion: a slim cream fin standing off the glass
                    wall("stone", (mx[i] + 0.07, yw + 0.2), (mx[i] - 0.07, yw + 0.2), zg0, zg1)
                if rng.random() < 0.2:               # weathered / re-skinned spandrel panel (different tone, same plane)
                    wall("concrete", (mx[i + 1] - 0.1, yw + d + 0.02), (mx[i] + 0.1, yw + d + 0.02), zl + k * p + 0.12, zl + k * p + 1.03)
            # light shelf / sill reveal line under each glass strip
            wall("concrete", (x1 - 1.1, yw + 0.1), (x0 + 1.1, yw + 0.1), zg0, zg0 + 0.1)
        # blank end walls: panel seams every floor and every 4 m
        for k in range(floors + 1):
            zz = zl + k * p
            wall("metal", (x0 - 0.04, yw), (x0 - 0.04, ye), zz, zz + 0.1)
            wall("metal", (x1 + 0.04, ye), (x1 + 0.04, yw), zz, zz + 0.1)
        for j in range(1, 5):
            yy = ye + (yw - ye) * j / 5
            wall("metal", (x0 - 0.045, yy + 0.05), (x0 - 0.045, yy - 0.05), zl, zr)
            wall("metal", (x1 + 0.045, yy - 0.05), (x1 + 0.045, yy + 0.05), zl, zr)
        # spine: floor-line bands, standing fins, cornice under the cap
        ys = yw + 1.5
        for k in range(0, floors, 2):
            zz = zl + k * p + 1.5
            wall("concrete", (xm + 3.0, ys + 0.05), (xm - 3.0, ys + 0.05), zz, zz + 0.25)
        for fx in (-2.5, 0.0, 2.5):
            h.box("concrete", xm + fx - 0.12, xm + fx + 0.12, ys, ys + 0.2, 6.0, zr + 4.2, top=False)
        h.box("concrete", xm - 3.3, xm + 3.3, ye - 1.5, yw + 1.8, zr + 3.9, zr + 4.2)
        # penthouse: vertical louvres on the bay face, glazed band on the south/north sides
        n_l = int((ph_x[1] - ph_x[0] - 1.0) / 1.4)
        for i in range(n_l):
            lx = ph_x[0] + 1.2 + i * 1.4
            wall("metal", (lx + 0.55, yb + 0.28), (lx - 0.55, yb + 0.28), zr + 1.2, zr + 3.0)
        # roof: coping, plant, stacks, davit, dish
        _wy_band(h, "concrete", rect((x1 - x0) / 2 + 0.3, (yw - ye) / 2 + 0.45, (x0 + x1) / 2, (ye + yw) / 2), 0.1, zr + 0.85, zr + 1.15)
        yc = (ye + yw) / 2; zb = zr + 1.0
        for (fa, fb) in free:
            xc = fa
            while xc + 2.4 < fb:
                h.box("metal", xc, xc + 2.4, yc - 3.6, yc - 2.3, zb, zb + 1.2 + rng.random() * 0.4)
                h.box("metal", xc, xc + 2.4, yc + 2.2, yc + 3.5, zb, zb + 1.1)
                h.box("concrete", xc + 0.7, xc + 1.1, yc - 0.3, yc + 0.1, zb, zb + 2.4 + rng.random() * 1.2, top=True)   # exhaust stack
                xc += 3.2
        for dx_ in (-0.3, 0.3):
            h.beam("steel", (ph_x[0] + 3.0, yc + dx_ * 4, zr + 4.2), (ph_x[0] + 3.0, yc + dx_ * 4, zr + 9.0 + 0.5 * dx_), 0.06)     # antenna
        h.pyramid("metal", rect(0.9, 0.9, ph_x[1] - 3.0, yc + 2.0), zr + 4.2, zr + 5.4)        # dish / hood
        for k in range(3):                      # window-washing davit stubs on the bay parapet
            h.box("steel", x0 + 6 + k * (x1 - x0 - 12) / 2, x0 + 6.4 + k * (x1 - x0 - 12) / 2, yw + 0.1, yw + 0.4, zr + 1.0, zr + 2.0)
        return zr

    # North tower: E -11..11, N -28..28; South tower: E -61..-39, N -152..-112
    (nx0, nyw), (nx1, nye) = L(-11, -28), L(11, 28)
    slab(nx0, nx1, nye, nyw, 12, (66.0, 84.0), False, ((36.5, 45.0), (85.0, 90.0)))
    (sx0, syw), (sx1, sye) = L(-61, -152), L(-39, -112)
    slab(sx0, sx1, sye, syw, 13, (-66.0, -53.0), True, ((-80.0, -73.0),))

    # the bent four-storey wing on Harbor Dr (OSM part 458903474, a shallow chevron): slab edges at each floor, white coping, stair caps
    wing = ccw([L(-46.4, 32.4), L(-67.4, 31.4), L(-61.4, -0.6), L(-67.4, -35.6), L(-46.4, -35.6), L(-42.4, 0.4)])
    h.prism("precast", wing, SK, 13.6, top=False)
    for z in (3.4, 6.9, 10.4):
        _wy_band(h, "concrete", wing, 0.3, z, z + 0.45)
    _wy_band(h, "concrete", wing, 0.55, 13.6, 14.8, top=False)                          # coping, proud of the wall
    h.cap("roof", _wy_off(wing, 0.55), 14.8, True)
    ap = L(-61.4, -0.6)
    h.box("concrete", ap[0] - 3.0, ap[0] + 3.0, ap[1] - 2.5, ap[1] + 2.5, 14.8, 17.6)      # stair tower at the chevron's point
    h.box("metal", 76.0, 86.0, 17.0, 23.0, 14.8, 16.8)                                   # roof plant, north end
    # lobby link between wing and north tower, porte-cochere lobe to the south of it
    h.prism("concrete", rect(20.5, 15.75, 77.5, -7.75), SK, 6.5, top_g="roof")
    h.quad("darkglass", (57.0, 8.04, 0.6), (98.0, 8.04, 0.6), (98.0, 8.04, 4.6), (57.0, 8.04, 4.6))      # lobby glazing, bay-side face of the link
    h.box("concrete", 56.6, 98.4, -23.6, 8.4, 6.5, 7.2)                                       # link parapet / cornice
    h.prism("concrete", rect(14.5, 10.0, 24.5, -13.0), SK, 5.0, top_g="roof")
    h.quad("darkglass", (10.0, -3.04, 0.6), (39.0, -3.04, 0.6), (39.0, -3.04, 3.8), (10.0, -3.04, 3.8))
    # porte-cochere canopy: a flat slab on slim columns over the drive (the dark canopies with pale edges along the base in the frames)
    h.prism("concrete", rect(13.0, 5.5, 24.5, 4.5), 4.6, 5.3, top_g="roof", bottom=True)
    for cx in (13.0, 24.5, 36.0):
        for cy in (-0.2, 9.2):
            h.box("metal", cx - 0.3, cx + 0.3, cy - 0.3, cy + 0.3, SK, 4.6, top=False)
    # one-storey canopy wing in front of the south tower (OSM 194277131), with a deep canopy edge on the bay side
    h.prism("precast", rect(27.5, 9.5, -66.5, 37.5), SK, 6.0, top_g="roof")
    _wy_band(h, "concrete", rect(27.5, 9.5, -66.5, 37.5), 0.35, 6.0, 6.7)
    h.prism("concrete", rect(24.0, 3.0, -66.5, 49.0), 4.2, 4.8, top_g="roof", bottom=True)      # canopy strip along the lot side
    for cx in (-86.0, -66.5, -47.0):
        for cy in (47.4, 50.6):
            h.box("metal", cx - 0.25, cx + 0.25, cy - 0.25, cy + 0.25, SK, 4.2, top=False)
    # two-storey restaurant with a red-tile hip roof (OSM 194277128) on an arcade of piers with a first-floor balcony slab
    h.box("stucco", -30.0, -3.0, 18.0, 47.0, SK, 8.0, top=False)
    h.box("stucco", -30.6, -2.4, 17.4, 47.6, 3.6, 4.2, top=True)                              # balcony / floor slab
    for x in (-29.7, -22.0, -14.5, -7.0, -3.3):
        for y in (17.7, 47.3):
            h.box("stucco", x - 0.4, x + 0.4, y - 0.3, y + 0.3, SK, 3.6, top=False)
    hip(h, -30.0, -3.0, 18.0, 47.0, 8.0, 12.0, 0.8)
    h.box("stucco", -17.8, -15.2, 31.2, 33.8, 12.0, 14.0)                                     # the little ridge turret
    # three-level parking deck behind the south tower (OSM 28534602, round ramp end to the south)
    deck = ccw([(dy - 66.8, -(dx + 19.7)) for dx, dy in ((-21, 65), (18, 65), (18, -21), (10, -26), (6, -31), (1, -34), (-6, -33), (-12, -29), (-15, -22), (-20, -22))])
    h.prism("concrete", deck, SK, 10.5, top=False)
    nd = len(deck)
    for i in range(nd):                      # open decks: three dark slots per face, one slab edge between each
        a, b = deck[i], deck[(i + 1) % nd]
        if math.hypot(b[0] - a[0], b[1] - a[1]) < 3.0: continue
        n1 = (b[1] - a[1], a[0] - b[0]); l = math.hypot(*n1); o = 0.06 / l
        pa, pb = (a[0] + n1[0] * o, a[1] + n1[1] * o), (b[0] + n1[0] * o, b[1] + n1[1] * o)
        for z in (0.9, 4.1, 7.3):
            wall("darkglass", pa, pb, z, z + 2.2)
    _wy_band(h, "concrete", deck, 0.25, 10.5, 11.5, top=False)                           # roof parapet, proud
    h.cap("roof", _wy_off(deck, 0.25), 11.5, True)
    for i in range(nd):                      # slab-edge piers on the long faces
        a, b = deck[i], deck[(i + 1) % nd]; Ls = math.hypot(b[0] - a[0], b[1] - a[1])
        if Ls < 20.0: continue
        m = int(Ls // 11.0); n1 = (b[1] - a[1], a[0] - b[0]); l = math.hypot(*n1); n1 = (n1[0] / l, n1[1] / l)
        for k in range(1, m + 1):
            t = k / (m + 1); px, py = a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t
            h.box("concrete", px - 0.35 + n1[0] * 0.2, px + 0.35 + n1[0] * 0.2, py - 0.35 + n1[1] * 0.2, py + 0.35 + n1[1] * 0.2, SK, 10.5, top=False)
    h.box("concrete", -9.0, -3.0, -35.0, -29.0, 11.5, 14.4)                   # stair tower on the deck roof

    # ---- quality pass: podium, wing, frontage ----
    prng = random.Random(1355)
    def ribbons(a, b, zones, pitch, g_pier="concrete", off=0.03, var=0.12):
        """Glazing ribbons with slim piers and the odd drawn-drape / lit pane along one wall a -> b (outside on its right)."""
        Ln = math.hypot(b[0] - a[0], b[1] - a[1])
        if Ln < 3.0: return
        ux, uy = (b[0] - a[0]) / Ln, (b[1] - a[1]) / Ln; nx, ny = uy, -ux
        n = max(1, int(round(Ln / pitch)))
        P = lambda t, o: (a[0] + ux * t + nx * o, a[1] + uy * t + ny * o)
        for (z0, z1) in zones:
            for i in range(n):
                t0, t1 = Ln * i / n + 0.2, Ln * (i + 1) / n - 0.2
                r = prng.random()
                gp = "darkglass" if r > var else ("paint" if r > var * 0.5 else "glass")
                wall(gp, P(t0, off), P(t1, off), z0, z1)
                if i: wall(g_pier, P(Ln * i / n + 0.14, off + 0.15), P(Ln * i / n - 0.14, off + 0.15), z0, z1)
            wall("concrete", P(Ln - 0.1, off + 0.12), P(0.1, off + 0.12), z0 - 0.12, z0 + 0.06)     # sill
    n_ = len(wing)
    for i in range(n_):
        a, b = wing[i], wing[(i + 1) % n_]
        ny_ = -(b[0] - a[0]) / max(1e-6, math.hypot(b[0] - a[0], b[1] - a[1]))
        if ny_ < -0.3: continue
        ribbons(a, b, ((0.7, 3.1), (4.0, 6.55), (7.5, 10.05), (11.0, 13.4)), 3.4)
    # planters and lamp posts along the Harbor Dr frontage
    for lx in range(-82, 98, 18):
        h.beam("metal", (float(lx), 53.0, SK), (float(lx), 53.0, 6.0), 0.07)
        h.box("metal", lx - 0.25, lx + 0.25, 52.5, 54.5, 5.9, 6.2)
    # lobby link: glazing bay rhythm with a transom, porte-cochere lobe likewise
    for xs_, xe_, yy in ((57.0, 98.0, 8.04), (10.0, 39.0, -3.04)):
        n = int((xe_ - xs_) / 3.4)
        for i in range(1, n):
            xx = xs_ + (xe_ - xs_) * i / n
            wall("concrete", (xx + 0.1, yy + 0.06), (xx - 0.1, yy + 0.06), 0.6, 4.6 if yy > 0 else 3.8)
        wall("concrete", (xe_, yy + 0.07), (xs_, yy + 0.07), 3.0, 3.18)
    # canopy wing: ground-floor glazing between slim piers under the canopy edge
    ribbons((-39.0, 47.0), (-94.0, 47.0), ((0.5, 3.8),), 4.2, var=0.0)
    ribbons((-94.0, 47.0), (-94.0, 28.0), ((0.5, 3.8),), 4.2, var=0.0)
    # restaurant: arcade glazing, upper windows with stucco surrounds, a first-floor rail
    for x in (-26.0, -18.0, -10.5, -5.0):
        wall("darkglass", (x + 2.6, 47.04), (x - 2.6, 47.04), 0.3, 3.4)
    for x in (-26.0, -18.0, -10.5, -5.0):
        wall("window", (x + 1.0, 47.06), (x - 1.0, 47.06), 4.9, 7.2)
        for (xa_, xb_, za, zb_) in ((x - 1.25, x - 1.0, 4.8, 7.3), (x + 1.0, x + 1.25, 4.8, 7.3)):
            h.box("stone", xa_, xb_, 47.0, 47.22, za, zb_, top=False)
        h.box("stone", x - 1.3, x + 1.3, 47.0, 47.3, 7.2, 7.5); h.box("stone", x - 1.3, x + 1.3, 47.0, 47.34, 4.7, 4.9)   # head and sill
    for y in (23.0, 32.5, 42.0):
        wall("window", (-30.04, y - 1.0), (-30.04, y + 1.0), 4.9, 7.2)
    for x in range(-29, -2, 2):                                    # railing on the balcony slab
        h.box("metal", x - 0.03, x + 0.03, 47.4, 47.5, 4.2, 5.25, top=False)
    h.box("metal", -30.5, -2.5, 47.45, 47.55, 5.2, 5.3)
    # parking deck: light poles and a rail on the roof, stair tower slits
    for px in (-88.0, -68.0, -48.0, -28.0):
        for py in (-22.0, -8.0):
            h.beam("metal", (px, py, 11.5), (px, py, 15.0), 0.06); h.box("metal", px - 0.3, px + 0.3, py - 0.3, py + 0.3, 14.9, 15.1)
    wall("darkglass", (-4.4, -28.94), (-7.6, -28.94), 12.6, 14.0)

wyndham()

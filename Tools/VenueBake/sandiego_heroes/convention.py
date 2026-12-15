# convention.py: San Diego Convention Center (Erickson 1989, HNTB / Tucker Sadler 2001), redefines convention() of blender_sandiego_heroes.py.
# Local frame as before: origin (32.706264, -117.161938), +x along bearing 123 (toward the Hilton Bayfront), +y landward (Harbor Drive), keep-out unchanged.
# Footprint: the OSM outline (way 5621 in sandiego.bytes), not the old 618 x 209 box. It is a long hall (x -309..310) whose SE half (the 2001 expansion)
# is skewed ~6 deg, whose bay face steps out 17 m at x = 50, with a 45 deg NW end face, a 41 deg chamfer and a 21 x 40 m stair jut on the bay side.
# The Sails Pavilion is the OSM way 5648 (h 26): x -127..-17, y -6..86 (the old model had it at the NW end, 192 x 124 m, apex 42 m).
# Bayfront (San-Diego-Skyline-Mural-Wallpaper.jpg, Coronado; crops D:/Tools/sailborne-recon/hotels/convention/cc_a.png, cc_b.png, cc_front.png):
#   a glazed concourse of horizontal half-cylinder vaults (one per ~21 m bay, ~4.5-10 m up) under a pale fascia, a dark-blue clerestory band set back
#   behind it at ~11-14 m, the hall roof ~19-20 m behind that, and a row of white pylons (slender slabs, leaning ~20 deg along the front, tops to ~21 m,
#   21.5 m pitch) standing in front of it from the NW end to the Sails; the Sails rise as white tent peaks to ~26 m behind a dark glass front.
# Not verified (no photo): the 2001 expansion hall (x > 50) is modelled as a plain 22 m hall with banding and pilasters, as the brief asks.

def cc_offset(ring, d):
    """Mitred outward offset of a simple ring (any winding)."""
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % len(ring)]
        e1 = (p1[0] - p0[0], p1[1] - p0[1]); e2 = (p2[0] - p1[0], p2[1] - p1[1])
        l1 = math.hypot(*e1); l2 = math.hypot(*e2)
        n1 = (e1[1] / l1, -e1[0] / l1); n2 = (e2[1] / l2, -e2[0] / l2)
        m = (n1[0] + n2[0], n1[1] + n2[1]); lm = math.hypot(*m)
        m = (m[0] / lm, m[1] / lm) if lm > 1e-6 else n1
        k = d / max(0.4, m[0] * n1[0] + m[1] * n1[1])
        out.append((p1[0] + m[0] * k, p1[1] + m[1] * k))
    return out

def cc_face(h, g, pts, hint):
    """Polygon wound CCW seen from the side `hint` (a vector out of the solid) points to."""
    n = (0.0, 0.0, 0.0)
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n = (n[0] + (a[1] - b[1]) * (a[2] + b[2]), n[1] + (a[2] - b[2]) * (a[0] + b[0]), n[2] + (a[0] - b[0]) * (a[1] + b[1]))
    h.poly(g, pts if n[0] * hint[0] + n[1] * hint[1] + n[2] * hint[2] >= 0 else list(reversed(pts)))

def cc_hexa(h, g, bot, top, g_top=None, bottom=False):
    """Convex solid from a bottom quad and a top quad (same vertex order): 4 sides, a top, optionally a bottom."""
    c = [sum(p[i] for p in bot + top) / 8.0 for i in range(3)]
    def hint(pts):
        m = [sum(p[i] for p in pts) / len(pts) for i in range(3)]; return (m[0] - c[0], m[1] - c[1], m[2] - c[2])
    for i in range(4):
        j = (i + 1) % 4; q = [bot[i], bot[j], top[j], top[i]]; cc_face(h, g, q, hint(q))
    cc_face(h, g_top or g, list(top), hint(top))
    if bottom: cc_face(h, g, list(bot), hint(bot))

def cc_band(h, g, ring, z0, z1, d, top_g=None):
    """A projecting band round a ring: outer wall, a top ledge and an underside back to the wall (the wall itself is the base ring)."""
    ring = ccw(ring); out = cc_offset(ring, d)
    for i in range(len(ring)):
        j = (i + 1) % len(ring); a, b, A, B = ring[i], ring[j], out[i], out[j]
        h.quad(g, (A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1))
        h.poly(top_g or g, [(A[0], A[1], z1), (B[0], B[1], z1), (b[0], b[1], z1), (a[0], a[1], z1)], (0, 0, 1))
        h.poly(g, [(a[0], a[1], z0), (b[0], b[1], z0), (B[0], B[1], z0), (A[0], A[1], z0)], (0, 0, -1))

def cc_pylon(h, p, t, z0, z1, lean_deg=20.0, w=4.2, th=1.7, g="paint"):
    """A slender slab at p, wide along the unit tangent t (the front line, +x side), thick along its normal, leaning along t."""
    n = (-t[1], t[0]); d = (z1 - z0) * math.tan(math.radians(lean_deg))
    def ring(z, s):
        return [(p[0] + t[0] * (s + u * w / 2) + n[0] * v * th / 2, p[1] + t[1] * (s + u * w / 2) + n[1] * v * th / 2, z) for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    cc_hexa(h, g, ring(z0, 0.0), ring(z1, d))

def cc_box(h, g, x0, x1, y0, y1, z0, z1, top=True): h.box(g, x0, x1, y0, y1, z0, z1, top)

def convention():
    h = Hero("San Diego Convention Center", 32.706264, -117.161938, 123.0, 318.0, 118.0)
    # ---- footprints (local m), OSM way 5621 simplified ------------------------------------------------------------------------------
    PODIUM = [(-245, 109), (3, 104), (50, 101.3), (50, -38), (49, -55), (-17, -47), (-32, -44), (-71, -78), (-101, -78), (-114, -71), (-155, -71), (-199.5, -66.3),
              (-309, 44), (-281, 72), (-250, 86), (-245, 86)]
    HALL_N = [(-245, 109), (3, 104), (50, 101.3), (50, -30), (-17, -26), (-17, 86), (-127, 86), (-127, -28), (-185, -52), (-288, 60), (-262, 78), (-245, 86)]
    HALL_S = [(50, 101.3), (246, 90), (260, 71), (310, -4), (310, -21), (279, -63), (50, -38)]
    ZC, ZN, ZS = 11.0, 19.5, 22.0        # concourse roof, north hall roof, expansion hall roof
    # ---- the concourse podium (stone-grey) and the two halls --------------------------------------------------------------------------------------
    h.prism("concrete", PODIUM, SK, ZC, top=True, top_g="roof")
    h.prism("stone", HALL_N, ZC, ZN, top=True, top_g="roof")
    h.prism("stone", HALL_S, SK, ZS, top=True, top_g="roof")
    # parapet copings and banding
    for ring, z in ((HALL_N, ZN), (HALL_S, ZS)):
        cc_band(h, "concrete", ring, z - 1.0, z + 0.7, 0.35)
    cc_band(h, "concrete", HALL_S, 7.3, 8.0, 0.3, "concrete"); cc_band(h, "concrete", HALL_S, 14.3, 15.0, 0.3, "concrete")
    cc_band(h, "concrete", PODIUM, ZC - 0.9, ZC + 0.5, 0.35)
    # the dark-blue clerestory band set back behind the concourse fascia (reads as a dark strip along the front of the north hall)
    for a, b in (((-127, -28), (-185, -52)), ((-185, -52), (-288, 60)), ((50, -30), (-17, -26))):
        dx, dy = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dy); nx, ny = dy / L, -dx / L   # outward (to the bay)
        # outward normal of the CW ring is (dy, -dx) / L for this edge order only if the edge runs with the interior on its left; test by the ring centre
        mx, my = (a[0] + b[0]) / 2, (a[1] + b[1]) / 2
        if (nx * (mx + 100) + ny * (my + 100)) > 0 and False: nx, ny = -nx, -ny
        ox, oy = 0.06 * nx, 0.06 * ny
        # pick the side that faces the bay (-y or -x): the bay is toward negative y for the front edges, toward the NW for the diagonal
        if ny > 0.3 or (abs(ny) <= 0.3 and nx > 0): ox, oy = -ox, -oy
        cc_face(h, "glass", [(a[0] + ox, a[1] + oy, ZC + 0.4), (b[0] + ox, b[1] + oy, ZC + 0.4), (b[0] + ox, b[1] + oy, ZC + 3.4), (a[0] + ox, a[1] + oy, ZC + 3.4)], (ox, oy, 0))

    # ---- vault concourse and pylons along the bayfront ------------------------------------------------------------------------------------
    VP = [(0.0, 10.4), (2.0, 9.6), (3.6, 7.6), (4.5, 4.4)]          # vault profile (outward offset m, z)
    def run(p0, p1, pylons, vaults):
        dx, dy = p1[0] - p0[0], p1[1] - p0[1]; L = math.hypot(dx, dy); t = (dx / L, dy / L)
        n = (t[1], -t[0])                                            # outward to the bay for a run drawn from the NW end to the SE
        if n[1] > 0 or (abs(n[1]) < 1e-6 and n[0] > 0): n = (-n[0], -n[1])
        if t[0] < 0: t = (-t[0], -t[1])                              # tangent toward +x
        P = lambda u, d: (p0[0] + (dx / L) * u + n[0] * d, p0[1] + (dy / L) * u + n[1] * d)
        for s in pylons:
            q = P(s, 1.3); cc_pylon(h, q, t, 0.0, 21.5)
        for (u0, u1) in vaults:
            for (da, za), (db, zb) in zip(VP, VP[1:]):
                A0, A1, B0, B1 = P(u0, da), P(u1, da), P(u0, db), P(u1, db)
                cc_face(h, "darkglass", [(A0[0], A0[1], za), (A1[0], A1[1], za), (B1[0], B1[1], zb), (B0[0], B0[1], zb)], (n[0], n[1], 0.4))
            # fascia beam above the vault and the dark glazing wall under it
            F0, F1 = P(u0, 0.5), P(u1, 0.5)
            h.quad("stone", (F0[0], F0[1], 10.4), (F1[0], F1[1], 10.4), (F1[0], F1[1], ZC), (F0[0], F0[1], ZC)) if (n[1] < 0) else None
            if n[1] < 0 or n[0] < 0:
                cc_face(h, "stone", [(F0[0], F0[1], 10.4), (F1[0], F1[1], 10.4), (F1[0], F1[1], ZC + 0.3), (F0[0], F0[1], ZC + 0.3)], (n[0], n[1], 0))
            G0, G1 = P(u0, 0.15), P(u1, 0.15)
            cc_face(h, "darkglass", [(G0[0], G0[1], 0.5), (G1[0], G1[1], 0.5), (G1[0], G1[1], 4.4), (G0[0], G0[1], 4.4)], (n[0], n[1], 0))
    # NW end face (the diagonal): pylons every ~34 m along it, vaults between
    A0, A1 = (-305.0, 40.0), (-199.5, -66.3)
    LA = math.hypot(A1[0] - A0[0], A1[1] - A0[1])
    run(A0, A1, [14, 48, 82, 116], [(3, 31), (37, 65), (71, 99), (105, 133)])
    # the straight bayfront: pylons at 21.5 m pitch to the Sails
    B0p, B1p = (-199.5, -66.3), (-114.0, -71.0)
    LB = math.hypot(B1p[0] - B0p[0], B1p[1] - B0p[1])
    run(B0p, B1p, [10, 31.5, 53, 74.5], [(0, 21), (21, 42), (42, 64), (64, 85.5)])
    # the Sails Pavilion front (x -127..-17): a dark glass wall on the bay edge, walkway canopy on slim piers
    for a, b in (((-114, -71), (-101, -78)), ((-101, -78), (-71, -78)), ((-71, -78), (-32, -44))):
        cc_face(h, "darkglass", [(a[0], a[1] - 0.05, 0.5) if False else (a[0], a[1], 0.5), (b[0], b[1], 0.5), (b[0], b[1], 10.2), (a[0], a[1], 10.2)], (0, -1, 0))
    for a, b, nx, ny in (((-101, -78), (-71, -78), 0, -1), ((-71, -78), (-32, -44), 0.66, -0.75)):
        dx, dy = b[0] - a[0], b[1] - a[1]
        d = 5.0
        p = [(a[0], a[1]), (b[0], b[1]), (b[0] + nx * d, b[1] + ny * d), (a[0] + nx * d, a[1] + ny * d)]
        h.prism("concrete", p, 5.6, 6.1, top=True)
        for q in (p[2], p[3]): h.box("metal", q[0] - 0.25, q[0] + 0.25, q[1] - 0.25, q[1] + 0.25, 0.0, 5.6, top=False)
    # the stair jut and the inclined elevator beside it (the OSM bay-side projection at x -136..-115)
    for k in range(5):
        y0 = -71 - 8 * (k + 1); y1 = -71 - 8 * k
        h.box("concrete", -136, -115, y0, y1, SK, 10.0 - 2.1 * k)
    h.beam("metal", (-113.6, -108, 0.8), (-113.6, -75, 11.4), 0.9)
    h.box("concrete", -137.2, -136, -108, -72, SK, 5.0)

    # ---- the Sails Pavilion: a 3 x 3 field of white tent peaks (36.7 x ~30 m cells), rising away from the bay, over a dark glass enclosure ----------------------------
    sx0, sx1, sy0, sy1 = -127.0, -17.0, -6.0, 86.0
    nc, nr = 3, 3; dx, dy = (sx1 - sx0) / nc, (sy1 - sy0) / nr
    rows_e = (ZC, ZC + 3.0, ZC + 4.8)          # eave z per row (front to back)
    rows_a = (21.5, 24.5, 26.5)                # apex z per row
    for j in range(nr):
        ye0, ye1 = sy0 + dy * j, sy0 + dy * (j + 1)
        ze, za = rows_e[j], rows_a[j]
        for i in range(nc):
            xe0, xe1 = sx0 + dx * i, sx0 + dx * (i + 1); cx, cy = (xe0 + xe1) / 2, (ye0 + ye1) / 2
            # eave ring: corners a little proud, edge mid-points sagging; apex on a mast
            ring = [(xe0, ye0, ze + 1.2), (cx, ye0, ze), (xe1, ye0, ze + 1.2), (xe1, cy, ze), (xe1, ye1, ze + 1.2), (cx, ye1, ze), (xe0, ye1, ze + 1.2), (xe0, cy, ze)]
            for k in range(8):
                a, b = ring[k], ring[(k + 1) % 8]
                cc_face(h, "fabric", [a, b, (cx, cy, za)], (cx - (a[0] + b[0]) / 2 + 0.0, cy - (a[1] + b[1]) / 2 + 0.0, -1.0) if False else ((a[0] + b[0]) / 2 - cx, (a[1] + b[1]) / 2 - cy, 1.0))
            h.box("metal", cx - 0.35, cx + 0.35, cy - 0.35, cy + 0.35, za, za + 3.2, top=True)
        if j + 1 < nr:   # the clerestory glass where the next row steps up
            z0, z1 = ze, rows_e[j + 1]
            cc_face(h, "darkglass", [(sx0, ye1, z0), (sx1, ye1, z0), (sx1, ye1, z1 + 0.8), (sx0, ye1, z1 + 0.8)], (0, -1, 0))
    # side and back walls of the pavilion (dark glass), the hall wall behind it carries on in stone
    h.poly("darkglass", [(sx0, sy1, ZC), (sx0, sy0, ZC), (sx0, sy0, ZC + 1.2), (sx0, sy1, ZC + 1.2)], (-1, 0, 0))
    h.poly("darkglass", [(sx1, sy0, ZC), (sx1, sy1, ZC), (sx1, sy1, ZC + 1.2), (sx1, sy0, ZC + 1.2)], (1, 0, 0))

    # ---- the expansion hall (x 50..310): a long blank bay wall with pilasters, banding, entrances, plant --------------------------------------------------
    ux, uy = (279.0 - 50.0), (-63.0 + 38.0)
    LS = math.hypot(ux, uy); tx, ty = ux / LS, uy / LS; nx, ny = ty, -tx            # tangent along the bay face (SE), outward normal
    PS = lambda u, d: (50.0 + tx * u + nx * d, -38.0 + ty * u + ny * d)
    for k in range(1, 11):
        u = 22.0 * k - 2.0
        for z0, z1 in ((SK, ZS - 0.4),):
            a = PS(u - 0.8, 0.0); b = PS(u + 0.8, 0.0); c = PS(u + 0.8, 0.7); d_ = PS(u - 0.8, 0.7)
            h.prism("concrete", [a, b, c, d_], z0, z1)
    # three entrance pavilions on the bay face: glazed box, deep canopy slab on two piers
    for u in (46.0, 118.0, 190.0):
        a = PS(u - 9, 0.0); b = PS(u + 9, 0.0); c = PS(u + 9, 4.0); d_ = PS(u - 9, 4.0)
        h.prism("darkglass", [a, b, c, d_], 0.0, 7.0, top=False)
        a = PS(u - 11, 0.0); b = PS(u + 11, 0.0); c = PS(u + 11, 8.0); d_ = PS(u - 11, 8.0)
        h.prism("concrete", [a, b, c, d_], 7.0, 7.7)
        for pp in (c, d_): h.box("metal", pp[0] - 0.3, pp[0] + 0.3, pp[1] - 0.3, pp[1] + 0.3, 0.0, 7.0, top=False)
    # SE end wall of the hall and the landward loading docks (blank walls need breaking up here too)
    h.box("darkglass", 309.8, 310.6, -19.5, -5.5, 0.5, 8.5, top=False)
    # rooftop plant: screened mechanical blocks along the hall roofs
    for (x, y, wx, wy, hz, zbase) in ((-215, 80, 16, 9, 4.6, ZN), (-170, 92, 22, 8, 3.4, ZN), (-95, 99, 14, 6, 4.2, ZN), (-45, 96, 18, 8, 3.8, ZN), (-4, 88, 12, 8, 3.2, ZN), (30, 80, 16, 10, 5.0, ZN),
                                      (95, 70, 26, 14, 4.2, ZS), (150, 52, 18, 12, 3.6, ZS), (195, 74, 24, 10, 4.8, ZS), (240, 40, 16, 12, 3.4, ZS), (270, 8, 14, 10, 4.4, ZS), (120, 10, 20, 12, 3.0, ZS)):
        h.box("concrete", x - wx / 2, x + wx / 2, y - wy / 2, y + wy / 2, zbase, zbase + hz)
        h.box("metal", x - wx / 2 + 1, x + wx / 2 - 1, y - wy / 2 + 1, y + wy / 2 - 1, zbase + hz, zbase + hz + 0.5)
    # Harbor Drive pedestrian bridge stub on the landward side (the OSM notch at x -21..3): deck on two piers, ends 1 m short of the keep-out
    h.box("concrete", -14.0, -8.0, 107.0, 118.0, 12.5, 13.8)
    h.box("metal", -14.1, -13.8, 107.0, 118.0, 13.8, 14.8, top=False); h.box("metal", -8.2, -7.9, 107.0, 118.0, 13.8, 14.8, top=False)
    for y in (110.0, 116.0): h.box("concrete", -12.2, -9.8, y - 0.9, y + 0.9, SK, 12.5, top=False)

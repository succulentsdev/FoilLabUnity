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

def cc_pylon(h, p, t, z0, z1, lean_deg=20.0, w=4.2, th=1.7, g="paint", taper=0.72):
    """A slender slab at p, wide along the unit tangent t (the front line, +x side), thick along its normal, leaning along t, tapering to the tip, on a footing."""
    n = (-t[1], t[0]); d = (z1 - z0) * math.tan(math.radians(lean_deg))
    def ring(z, s, k):
        return [(p[0] + t[0] * (s + u * w * k / 2) + n[0] * v * th * k / 2, p[1] + t[1] * (s + u * w * k / 2) + n[1] * v * th * k / 2, z) for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    cc_hexa(h, g, ring(z0 + 0.7, 0.0, 1.0), ring(z1, d, taper))
    h.obox("concrete", p[0], p[1], math.atan2(t[1], t[0]), w * 0.62, th * 0.9, z0, z0 + 0.7)

def cc_strip(h, g, a, b, z0, z1, hint, off=0.0):
    """A flat vertical strip from plan point a to b (z0..z1), pushed `off` along the (flat) hint."""
    hl = math.hypot(hint[0], hint[1]) or 1.0; ox, oy = hint[0] / hl * off, hint[1] / hl * off
    cc_face(h, g, [(a[0] + ox, a[1] + oy, z0), (b[0] + ox, b[1] + oy, z0), (b[0] + ox, b[1] + oy, z1), (a[0] + ox, a[1] + oy, z1)], (hint[0], hint[1], 0.0))

def cc_box(h, g, x0, x1, y0, y1, z0, z1, top=True): h.box(g, x0, x1, y0, y1, z0, z1, top)

def cc_tree(h, x, y, ht, R):
    """A bayfront tree: 5-sided trunk and two stacked foliage cones (dense green crown)."""
    w = ht * 0.30; z0 = ht * 0.30
    for k in range(5):
        a1 = k * 1.2566; a2 = (k + 1) * 1.2566
        h.poly("wood", [(x + 0.14 * math.cos(a1), y + 0.14 * math.sin(a1), 0.0), (x + 0.14 * math.cos(a2), y + 0.14 * math.sin(a2), 0.0), (x + 0.08 * math.cos(a2), y + 0.08 * math.sin(a2), z0 + 0.5), (x + 0.08 * math.cos(a1), y + 0.08 * math.sin(a1), z0 + 0.5)], (math.cos(a1 + 0.6), math.sin(a1 + 0.6), 0))
    for (zb, rr, zt) in ((z0, w * 1.05, ht * 0.82), (z0 + ht * 0.28, w * 0.75, ht)):
        rr *= 0.85 + R.random() * 0.3
        for k in range(6):
            a1 = k * 1.0472 + 0.3; a2 = a1 + 1.0472
            p1 = (x + rr * math.cos(a1), y + rr * math.sin(a1), zb); p2 = (x + rr * math.cos(a2), y + rr * math.sin(a2), zb)
            h.poly("foliage", [p1, p2, (x, y, zt)], (math.cos(a1 + 0.52), math.sin(a1 + 0.52), 0.5))

def cc_mast(h, x, y, ht):
    """A slim white mast with a spreader, standing among the trees (the marina rigging reads against the green)."""
    h.beam("paint", (x, y, 0.0), (x, y, ht), 0.09)
    h.beam("paint", (x - 0.7, y, ht * 0.7), (x + 0.7, y, ht * 0.7), 0.04)

def convention():
    import random as _rnd
    R = _rnd.Random(1989)               # seeded, deterministic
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
    # the blue clerestory band set back behind the concourse fascia: 6 m glass panels (a seeded few dark), pale mullions, a sill and a head
    for a, b in (((-127, -28), (-185, -52)), ((-185, -52), (-288, 60)), ((50, -30), (-17, -26))):
        dx, dy = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dy); tx_, ty_ = dx / L, dy / L; nx, ny = ty_, -tx_
        if ny > 0.3 or (abs(ny) <= 0.3 and nx > 0): nx, ny = -nx, -ny           # outward, toward the bay
        ox, oy = 0.06 * nx, 0.06 * ny
        m = max(2, int(round(L / 6.0)))
        for i in range(m):
            pa = (a[0] + tx_ * L * i / m, a[1] + ty_ * L * i / m); pb = (a[0] + tx_ * L * (i + 1) / m, a[1] + ty_ * L * (i + 1) / m)
            cc_face(h, "darkglass" if R.random() < 0.22 else "glass", [(pa[0] + ox, pa[1] + oy, ZC + 0.7), (pb[0] + ox, pb[1] + oy, ZC + 0.7), (pb[0] + ox, pb[1] + oy, ZC + 3.2), (pa[0] + ox, pa[1] + oy, ZC + 3.2)], (nx, ny, 0))
            if i % 2 == 0:
                cc_strip(h, "paint", (pa[0] - 0.1 * tx_, pa[1] - 0.1 * ty_), (pa[0] + 0.1 * tx_, pa[1] + 0.1 * ty_), ZC + 0.4, ZC + 3.4, (nx, ny, 0), 0.16)
        cc_strip(h, "concrete", a, b, ZC + 3.2, ZC + 4.0, (nx, ny, 0), 0.3)              # head beam
        cc_strip(h, "concrete", a, b, ZC + 0.4, ZC + 0.8, (nx, ny, 0), 0.25)            # sill

    # ---- vault concourse and pylons along the bayfront ------------------------------------------------------------------------------------
    VP = [(0.0, 10.4), (2.0, 9.6), (3.6, 7.6), (4.5, 4.4)]          # vault profile (outward offset m, z)
    poles = []
    def run(p0, p1, pylons, vaults):
        dx, dy = p1[0] - p0[0], p1[1] - p0[1]; L = math.hypot(dx, dy); t = (dx / L, dy / L)
        n = (t[1], -t[0])                                            # outward to the bay for a run drawn from the NW end to the SE
        if n[1] > 0 or (abs(n[1]) < 1e-6 and n[0] > 0): n = (-n[0], -n[1])
        if t[0] < 0: t = (-t[0], -t[1])                              # tangent toward +x
        P = lambda u, d: (p0[0] + (dx / L) * u + n[0] * d, p0[1] + (dy / L) * u + n[1] * d)
        ts = (dx / L, dy / L)
        for s in pylons:
            q = P(s, 1.3); cc_pylon(h, q, t, 0.0, 21.5)
        bounds = sorted(set([v[0] for v in vaults] + [v[1] for v in vaults]))
        for (u0, u1) in vaults:
            cols = max(2, int(round((u1 - u0) / 5.0)))
            lit = R.random() < 0.6          # this bay's vault reads lit (glass) or dark
            for a in range(cols):
                ua, ub = u0 + (u1 - u0) * a / cols, u0 + (u1 - u0) * (a + 1) / cols
                g = ("glass" if R.random() < 0.8 else "darkglass") if lit else ("darkglass" if R.random() < 0.85 else "glass")
                for (da, za), (db, zb) in zip(VP, VP[1:]):
                    A0, A1, B0, B1 = P(ua, da), P(ub, da), P(ua, db), P(ub, db)
                    cc_face(h, g, [(A0[0], A0[1], za), (A1[0], A1[1], za), (B1[0], B1[1], zb), (B0[0], B0[1], zb)], (n[0], n[1], 0.4))
            # glazing bars: pale ribs proud of the vault skin
            for a in range(1, cols):
                ua = u0 + (u1 - u0) * a / cols
                for (da, za), (db, zb) in zip(VP, VP[1:]):
                    l = math.hypot(db - da, zb - za); nd, nz = -(zb - za) / l, (db - da) / l
                    A0, A1 = P(ua - 0.09, da + nd * 0.13), P(ua + 0.09, da + nd * 0.13); B0, B1 = P(ua - 0.09, db + nd * 0.13), P(ua + 0.09, db + nd * 0.13)
                    cc_face(h, "paint", [(A0[0], A0[1], za + nz * 0.13), (A1[0], A1[1], za + nz * 0.13), (B1[0], B1[1], zb + nz * 0.13), (B0[0], B0[1], zb + nz * 0.13)], (n[0] * nd, n[1] * nd, nz))
            # the fascia beam above the vault, with a projecting cornice
            F0, F1 = P(u0, 0.5), P(u1, 0.5)
            cc_face(h, "stone", [(F0[0], F0[1], 10.4), (F1[0], F1[1], 10.4), (F1[0], F1[1], ZC + 0.3), (F0[0], F0[1], ZC + 0.3)], (n[0], n[1], 0))
            # storefront under the vault: plinth, dark glazing, transom, mullions
            G0, G1 = P(u0, 0.15), P(u1, 0.15)
            cc_face(h, "stone", [(G0[0], G0[1], 0.0), (G1[0], G1[1], 0.0), (G1[0], G1[1], 0.5), (G0[0], G0[1], 0.5)], (n[0], n[1], 0))
            cc_face(h, "darkglass", [(G0[0], G0[1], 0.5), (G1[0], G1[1], 0.5), (G1[0], G1[1], 4.4), (G0[0], G0[1], 4.4)], (n[0], n[1], 0))
            cc_strip(h, "metal", G0, G1, 2.55, 2.8, (n[0], n[1], 0), 0.1)
            mm = max(2, int(round((u1 - u0) / 3.0)))
            for a in range(1, mm):
                ua = u0 + (u1 - u0) * a / mm
                cc_strip(h, "metal", P(ua - 0.07, 0.15), P(ua + 0.07, 0.15), 0.5, 4.4, (n[0], n[1], 0), 0.1)
        # bay-divider fins (solid vault ends) and their foot columns
        for k, u in enumerate(bounds):
            for sgn in (-1, 1):
                uu = u + sgn * 0.22
                pts = [(P(uu, d)[0], P(uu, d)[1], z) for d, z in VP] + [(P(uu, 4.5)[0], P(uu, 4.5)[1], 4.4), (P(uu, 0.0)[0], P(uu, 0.0)[1], 4.4)]
                pts = [pts[0], pts[1], pts[2], pts[3], pts[5]]
                cc_face(h, "paint", pts, (ts[0] * sgn, ts[1] * sgn, 0))
            for (da, za), (db, zb) in zip(VP, VP[1:]):
                A0, A1, B0, B1 = P(u - 0.22, da), P(u + 0.22, da), P(u - 0.22, db), P(u + 0.22, db)
                l = math.hypot(db - da, zb - za); nd, nz = -(zb - za) / l, (db - da) / l
                cc_face(h, "paint", [(A0[0] + n[0] * nd * .1, A0[1] + n[1] * nd * .1, za + nz * .1), (A1[0] + n[0] * nd * .1, A1[1] + n[1] * nd * .1, za + nz * .1),
                                      (B1[0] + n[0] * nd * .1, B1[1] + n[1] * nd * .1, zb + nz * .1), (B0[0] + n[0] * nd * .1, B0[1] + n[1] * nd * .1, zb + nz * .1)], (n[0] * nd, n[1] * nd, nz))
            bt = [P(u - 0.22, 4.1), P(u + 0.22, 4.1), P(u + 0.22, 4.5), P(u - 0.22, 4.5)]
            cc_hexa(h, "metal", [(q[0], q[1], 0.0) for q in bt], [(q[0], q[1], 4.4) for q in bt])
            if k % 3 == 0: poles.append(P(u, 7.4))
        # the cornice (a continuous projecting ledge along the run) and the stone base ledge
        c0, c1 = P(bounds[0], 0.5), P(bounds[-1], 0.5); c2, c3 = P(bounds[-1], 1.15), P(bounds[0], 1.15)
        cc_hexa(h, "stone", [(c0[0], c0[1], ZC - 0.5), (c1[0], c1[1], ZC - 0.5), (c2[0], c2[1], ZC - 0.5), (c3[0], c3[1], ZC - 0.5)],
                [(c0[0], c0[1], ZC + 0.3), (c1[0], c1[1], ZC + 0.3), (c2[0], c2[1], ZC + 0.3), (c3[0], c3[1], ZC + 0.3)], bottom=True)
    # NW end face (the diagonal): pylons every ~34 m along it, vaults between
    run((-305.0, 40.0), (-199.5, -66.3), [14, 48, 82, 116], [(3, 31), (37, 65), (71, 99), (105, 133)])
    # the straight bayfront: pylons at 21.5 m pitch to the Sails
    run((-199.5, -66.3), (-114.0, -71.0), [10, 31.5, 53, 74.5], [(0, 21), (21, 42), (42, 64), (64, 85.5)])
    # the Sails Pavilion front (x -127..-17): a dark glass wall on the bay edge with mullions and a transom, walkway canopy on slim piers
    segs = (((-114, -71), (-101, -78)), ((-101, -78), (-71, -78)), ((-71, -78), (-32, -44)))
    for a, b in segs:
        dx, dy = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dy); nx, ny = dy / L, -dx / L
        cc_face(h, "darkglass", [(a[0], a[1], 0.5), (b[0], b[1], 0.5), (b[0], b[1], 10.2), (a[0], a[1], 10.2)], (nx, ny, 0))
        cc_strip(h, "stone", a, b, 0.0, 0.5, (nx, ny, 0), 0.05)
        cc_strip(h, "concrete", a, b, 10.2, 11.2, (nx, ny, 0), 0.3)
        cc_strip(h, "metal", a, b, 6.0, 6.25, (nx, ny, 0), 0.12)
        m = max(2, int(round(L / 3.6)))
        for i in range(1, m):
            q = (a[0] + dx * i / m, a[1] + dy * i / m)
            cc_strip(h, "metal", (q[0] - 0.08 * dx / L, q[1] - 0.08 * dy / L), (q[0] + 0.08 * dx / L, q[1] + 0.08 * dy / L), 0.5, 10.2, (nx, ny, 0), 0.12)
    for a, b, nx, ny in (((-101, -78), (-71, -78), 0, -1), ((-71, -78), (-32, -44), 0.66, -0.75)):
        d = 5.0
        p = [(a[0], a[1]), (b[0], b[1]), (b[0] + nx * d, b[1] + ny * d), (a[0] + nx * d, a[1] + ny * d)]
        h.prism("concrete", p, 5.6, 6.1, top=True, bottom=True)
        cc_strip(h, "metal", p[3], p[2], 5.35, 5.6, (nx, ny, 0), 0.02)
        for q in (p[2], p[3]): h.box("metal", q[0] - 0.25, q[0] + 0.25, q[1] - 0.25, q[1] + 0.25, 0.0, 5.6, top=False)
    # the stair jut and the inclined elevator beside it (the OSM bay-side projection at x -136..-115)
    for k in range(5):
        y0 = -71 - 8 * (k + 1); y1 = -71 - 8 * k
        h.box("concrete", -136, -115, y0, y1, SK, 10.0 - 2.1 * k)
        cc_strip(h, "paint", (-136, y0), (-115, y0), 10.0 - 2.1 * k, 11.0 - 2.1 * k, (0, -1, 0), 0.05)   # handrail line on each flight
    h.beam("metal", (-113.6, -108, 0.8), (-113.6, -75, 11.4), 0.9)
    h.box("concrete", -137.2, -136, -108, -72, SK, 5.0)

    # ---- the Sails Pavilion: a 3 x 3 field of white tent peaks (36.7 x ~30 m cells), rising away from the bay, over a dark glass enclosure ----------------------------
    sx0, sx1, sy0, sy1 = -127.0, -17.0, -6.0, 86.0
    nc, nr = 3, 3; dx, dy = (sx1 - sx0) / nc, (sy1 - sy0) / nr
    rows_e = (ZC, ZC + 3.0, ZC + 4.8)          # eave z per row (front to back)
    rows_a = (27.0, 30.5, 33.5)                # apex z per row (taller white peaks, reads from the water)
    for j in range(nr):
        ye0, ye1 = sy0 + dy * j, sy0 + dy * (j + 1)
        ze, za = rows_e[j], rows_a[j]
        for i in range(nc):
            xe0, xe1 = sx0 + dx * i, sx0 + dx * (i + 1); cx, cy = (xe0 + xe1) / 2, (ye0 + ye1) / 2
            # eave ring: corners a little proud, edge mid-points sagging; apex on a mast; the fabric has a mid ring so the panels sag between the ridges
            ring = [(xe0, ye0, ze + 1.2), (cx, ye0, ze), (xe1, ye0, ze + 1.2), (xe1, cy, ze), (xe1, ye1, ze + 1.2), (cx, ye1, ze), (xe0, ye1, ze + 1.2), (xe0, cy, ze)]
            mid = []
            for k, q in enumerate(ring):
                f = 0.52; zz = q[2] + (za - q[2]) * f + (0.35 if k % 2 == 0 else -0.85)   # ridges (corners) hold, panels (edge middles) sag
                mid.append((q[0] + (cx - q[0]) * f, q[1] + (cy - q[1]) * f, zz))
            for k in range(8):
                a, b = ring[k], ring[(k + 1) % 8]; ma, mb = mid[k], mid[(k + 1) % 8]
                out = ((a[0] + b[0]) / 2 - cx, (a[1] + b[1]) / 2 - cy, 1.0)
                cc_face(h, "fabric", [a, b, mb, ma], out)
                cc_face(h, "fabric", [ma, mb, (cx, cy, za)], out)
            h.box("metal", cx - 0.3, cx + 0.3, cy - 0.3, cy + 0.3, za, za + 3.2, top=True)
            h.box("paint", cx - 0.55, cx + 0.55, cy - 0.55, cy + 0.55, za - 0.5, za + 0.1, top=False)    # mast collar
        if j + 1 < nr:   # the clerestory glass where the next row steps up, with mullions
            z0, z1 = ze, rows_e[j + 1]
            cc_face(h, "darkglass", [(sx0, ye1, z0), (sx1, ye1, z0), (sx1, ye1, z1 + 0.8), (sx0, ye1, z1 + 0.8)], (0, -1, 0))
            for i in range(1, 22):
                xx = sx0 + (sx1 - sx0) * i / 22.0
                cc_strip(h, "paint", (xx - 0.08, ye1), (xx + 0.08, ye1), z0, z1 + 0.8, (0, -1, 0), 0.08)
    # side and back walls of the pavilion (dark glass), the hall wall behind it carries on in stone
    h.poly("darkglass", [(sx0, sy1, ZC), (sx0, sy0, ZC), (sx0, sy0, ZC + 1.2), (sx0, sy1, ZC + 1.2)], (-1, 0, 0))
    h.poly("darkglass", [(sx1, sy0, ZC), (sx1, sy1, ZC), (sx1, sy1, ZC + 1.2), (sx1, sy0, ZC + 1.2)], (1, 0, 0))

    # ---- the expansion hall (x 50..310): a long bay wall with pilasters, banding, glazed ribbons, entrances, plant ----------------------------------------
    ux, uy = (279.0 - 50.0), (-63.0 + 38.0)
    LS = math.hypot(ux, uy); tx, ty = ux / LS, uy / LS; nx, ny = ty, -tx            # tangent along the bay face (SE), outward normal
    PS = lambda u, d: (50.0 + tx * u + nx * d, -38.0 + ty * u + ny * d)
    ENT = (46.0, 118.0, 190.0)
    for k in range(1, 11):
        u = 22.0 * k - 2.0
        a = PS(u - 0.8, 0.0); b = PS(u + 0.8, 0.0); c = PS(u + 0.8, 0.7); d_ = PS(u - 0.8, 0.7)
        h.prism("concrete", [a, b, c, d_], SK, ZS - 0.4)
        e0 = PS(u - 1.1, 0.0); e1 = PS(u + 1.1, 0.0); e2 = PS(u + 1.1, 1.0); e3 = PS(u - 1.1, 1.0)
        h.prism("concrete", [e0, e1, e2, e3], ZS - 1.5, ZS - 0.4, bottom=True)                    # capital
        h.prism("concrete", [e0, e1, e2, e3], 0.0, 0.8)                                            # base
        # the bay between this pilaster and the last: a glazed ribbon low down and a dark louvre band at the head (not at the entrances)
        c0 = 22.0 * (k - 1) - 2.0 + 1.2 if k > 1 else 1.0; c1 = u - 1.2
        if min(abs((c0 + c1) / 2 - e) for e in ENT) > 14.0:
            m = 3
            for i in range(m):
                ua, ub = c0 + (c1 - c0) * i / m, c0 + (c1 - c0) * (i + 1) / m
                A, B = PS(ua, 0.08), PS(ub, 0.08)
                cc_face(h, "darkglass" if R.random() < 0.7 else "glass", [(A[0], A[1], 2.2), (B[0], B[1], 2.2), (B[0], B[1], 6.6), (A[0], A[1], 6.6)], (nx, ny, 0))
                if i > 0: cc_strip(h, "metal", PS(ua - 0.07, 0.0), PS(ua + 0.07, 0.0), 2.2, 6.6, (nx, ny, 0), 0.12)
            A, B = PS(c0, 0.08), PS(c1, 0.08)
            cc_face(h, "darkglass", [(A[0], A[1], 16.4), (B[0], B[1], 16.4), (B[0], B[1], 19.6), (A[0], A[1], 19.6)], (nx, ny, 0))
            cc_strip(h, "metal", PS(c0, 0), PS(c1, 0), 6.6, 6.9, (nx, ny, 0), 0.1)
            cc_strip(h, "metal", PS(c0, 0), PS(c1, 0), 2.0, 2.2, (nx, ny, 0), 0.1)
    # three entrance pavilions on the bay face: glazed box (mullioned), deep canopy slab on two piers, steps
    for u in ENT:
        a = PS(u - 9, 0.0); b = PS(u + 9, 0.0); c = PS(u + 9, 4.0); d_ = PS(u - 9, 4.0)
        h.prism("darkglass", [a, b, c, d_], 0.0, 7.0, top=False)
        for i in range(1, 8):
            uu = u - 9 + 18.0 * i / 8
            cc_strip(h, "metal", PS(uu - 0.07, 4.0), PS(uu + 0.07, 4.0), 0.0, 7.0, (nx, ny, 0), 0.1)
        cc_strip(h, "metal", PS(u - 9, 4.0), PS(u + 9, 4.0), 3.4, 3.6, (nx, ny, 0), 0.1)
        a = PS(u - 11, 0.0); b = PS(u + 11, 0.0); c = PS(u + 11, 8.0); d_ = PS(u - 11, 8.0)
        h.prism("concrete", [a, b, c, d_], 7.0, 7.7, bottom=True)
        for pp in (c, d_): h.box("metal", pp[0] - 0.3, pp[0] + 0.3, pp[1] - 0.3, pp[1] + 0.3, 0.0, 7.0, top=False)
        a = PS(u - 11, 8.0); b = PS(u + 11, 8.0); c = PS(u + 11, 11.0); d_ = PS(u - 11, 11.0)
        h.prism("concrete", [a, b, c, d_], 0.0, 0.35)                                              # forecourt apron / steps
    # SE end wall of the hall and the landward loading docks (blank walls need breaking up here too)
    h.box("darkglass", 309.8, 310.6, -19.5, -5.5, 0.5, 8.5, top=False)
    # rooftop plant: screened mechanical blocks along the hall roofs, with vents, a louvre screen and a few masts
    for (x, y, wx, wy, hz, zbase) in ((-215, 80, 16, 9, 4.6, ZN), (-170, 92, 22, 8, 3.4, ZN), (-95, 99, 14, 6, 4.2, ZN), (-45, 96, 18, 8, 3.8, ZN), (-4, 88, 12, 8, 3.2, ZN), (30, 80, 16, 10, 5.0, ZN),
                                      (95, 70, 26, 14, 4.2, ZS), (150, 52, 18, 12, 3.6, ZS), (195, 74, 24, 10, 4.8, ZS), (240, 40, 16, 12, 3.4, ZS), (270, 8, 14, 10, 4.4, ZS), (120, 10, 20, 12, 3.0, ZS)):
        h.box("concrete", x - wx / 2, x + wx / 2, y - wy / 2, y + wy / 2, zbase, zbase + hz)
        h.box("metal", x - wx / 2 + 1, x + wx / 2 - 1, y - wy / 2 + 1, y + wy / 2 - 1, zbase + hz, zbase + hz + 0.5)
        h.box("metal", x - 1.3, x - 0.3, y - 1.0, y, zbase + hz + 0.5, zbase + hz + 1.9)
        h.box("metal", x + 0.8, x + 1.4, y - 0.3, y + 0.3, zbase + hz + 0.5, zbase + hz + 2.8, top=False)
    for (x, y, zb) in ((-250, 40, ZN), (-130, -20, ZN), (120, -22, ZS), (255, 40, ZS)):
        h.beam("metal", (x, y, zb), (x, y, zb + 9.0), 0.1)
    # Harbor Drive pedestrian bridge stub on the landward side (the OSM notch at x -21..3): deck on two piers, ends 1 m short of the keep-out
    h.box("concrete", -14.0, -8.0, 107.0, 118.0, 12.5, 13.8)
    h.box("metal", -14.1, -13.8, 107.0, 118.0, 13.8, 14.8, top=False); h.box("metal", -8.2, -7.9, 107.0, 118.0, 13.8, 14.8, top=False)
    for y in (110.0, 116.0): h.box("concrete", -12.2, -9.8, y - 0.9, y + 0.9, SK, 12.5, top=False)
    # waterfront light poles along the concourse front and the expansion hall bay face
    for q in poles: h.box("metal", q[0] - 0.12, q[0] + 0.12, q[1] - 0.12, q[1] + 0.12, 0.0, 7.0, top=True)
    for u in range(12, 232, 44):
        q = PS(u, 6.0); h.box("metal", q[0] - 0.12, q[0] + 0.12, q[1] - 0.12, q[1] + 0.12, 0.0, 7.0, top=True)
    # ---- dense green tree / mast strip along the waterline (two staggered rows in front of the concourse, the Sails walkway and the expansion hall) ----
    TR = _rnd.Random(2001); ntree = 0
    def strip(P_, u0, u1, n_, d0, step, rows=2):
        nonlocal ntree
        k = 0; u = u0
        while u < u1:
            for r in range(rows):
                q = P_(u + (step * 0.5 if r else 0.0), d0 + r * 3.4 + TR.uniform(-0.5, 0.5))
                if k % 7 == 3 and r == 0: cc_mast(h, q[0], q[1], 9.0 + TR.random() * 5.0)
                else: cc_tree(h, q[0], q[1], 6.5 + TR.random() * 3.5, TR); ntree += 1
            u += step; k += 1
    # straight bayfront (-199.5,-66.3) -> (-114,-71) and the NW diagonal (-305,40) -> (-199.5,-66.3)
    def line_P(p0, p1):
        dx, dy = p1[0] - p0[0], p1[1] - p0[1]; L = math.hypot(dx, dy); nx_, ny_ = dy / L, -dx / L
        if ny_ > 0 or (abs(ny_) < 1e-6 and nx_ > 0): nx_, ny_ = -nx_, -ny_
        return (lambda u, d: (p0[0] + dx / L * u + nx_ * d, p0[1] + dy / L * u + ny_ * d)), L
    Pa, La = line_P((-199.5, -66.3), (-114.0, -71.0)); strip(Pa, 2.0, La - 2.0, 0, 9.0, 4.2)
    Pb, Lb = line_P((-305.0, 40.0), (-199.5, -66.3)); strip(Pb, 4.0, Lb - 2.0, 0, 9.0, 4.4)
    Pc, Lc = line_P((-101.0, -78.0), (-71.0, -78.0)); strip(Pc, 1.0, Lc - 1.0, 0, 9.5, 4.2)
    strip(PS, 6.0, LS - 6.0, 0, 15.0, 4.6)

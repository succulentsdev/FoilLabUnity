# seaport.py: Seaport Village, the low waterfront shops at the foot of the Manchester Grand Hyatt (detail pass, brief 2).
# Exec'd into blender_sandiego_heroes.py; REDEFINES seaport_village() (the main script calls it by name after the modules load) with the same hero,
# anchor, keep-out and building layout as the original, plus the exterior detail a sailor sees at 50-400 m:
#   arched arcade openings and columns on the long restaurant, campanile with arched belfry, balcony slab and rail, string courses, corner
#   quoins and a spire; the two-storey hall with columns under its balcony, an open rail and a hip roof with ridge and hip caps; the Dutch
#   house rebuilt with its ridge along the shore (the white stepped gable end faces the campanile, the long terracotta slope faces the bay, as in
#   sandiegodowntownclosewaterfront f330 / f735) with front dormers; the big timber hall with a rake fascia, ridge cap, dormers and a shed-roofed
#   porch; chimney stacks with caps and flue pots; sloped shop awnings; eave fascia and soffits on every roof.
# Dimensions are estimated from those frames (see the original seaport_village() notes); the heights and footprints of every building are kept.

def _sp_poly_out(h, g, pts, c):
    """Polygon wound so that its normal points away from the interior point c."""
    n = [0.0, 0.0, 0.0]
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
    m = [sum(p[k] for p in pts) / len(pts) for k in range(3)]
    h.poly(g, pts if sum(n[k] * (m[k] - c[k]) for k in range(3)) >= 0 else pts[::-1])

def _sp_hip(h, x0, x1, y0, y1, z0, z1, over=0.6, g="terracotta", arris=False, fascia="stucco"):
    """Hip roof (as the original), plus a ridge cap, optional hip arrises, and an eave fascia ring with a soffit."""
    X0, X1, Y0, Y1 = x0 - over, x1 + over, y0 - over, y1 + over
    A, B, C, D = (X0, Y0, z0), (X1, Y0, z0), (X1, Y1, z0), (X0, Y1, z0)
    cx, cy = (X0 + X1) / 2, (Y0 + Y1) / 2
    if X1 - X0 >= Y1 - Y0:
        hw = (Y1 - Y0) / 2; R1, R2 = (X0 + hw, cy, z1), (X1 - hw, cy, z1)
        faces = [[A, B, R2, R1], [B, C, R2], [C, D, R1, R2], [D, A, R1]]; ends = ((A, R1), (D, R1), (B, R2), (C, R2))
    else:
        hw = (X1 - X0) / 2; R1, R2 = (cx, Y0 + hw, z1), (cx, Y1 - hw, z1)
        faces = [[A, B, R1], [B, C, R2, R1], [C, D, R2], [D, A, R1, R2]]; ends = ((A, R1), (B, R1), (C, R2), (D, R2))
    if abs(R1[0] - R2[0]) < 1e-6 and abs(R1[1] - R2[1]) < 1e-6:
        faces = [[A, B, R1], [B, C, R1], [C, D, R1], [D, A, R1]]
    for f in faces: h.poly(g, f)
    if abs(R1[0] - R2[0]) + abs(R1[1] - R2[1]) > 1e-6: h.beam(g, R1, R2, 0.16)
    if arris:
        for c, r in ends: h.beam(g, (c[0], c[1], c[2] + 0.1), r, 0.1)
    if fascia: h.prism(fascia, [(X0, Y0), (X1, Y0), (X1, Y1), (X0, Y1)], z0 - 0.38, z0, top=False, bottom=True)

def _sp_gable(h, x0, x1, y0, y1, z0, z1, along="x", wall="stucco", g="terracotta", over=0.55, fill=(True, True), rake=None, ridge=True):
    """Gable roof (as the original): the gable ends are filled with `wall` where fill[i], a ridge cap and optional rake boards (a group name)."""
    ax = along == "x"
    u0, u1, v0, v1 = (x0, x1, y0, y1) if ax else (y0, y1, x0, x1)
    u0, u1, v0, v1 = u0 - over / 3, u1 + over / 3, v0 - over, v1 + over
    cv = (v0 + v1) / 2
    P = (lambda u, v, z: (u, v, z)) if ax else (lambda u, v, z: (v, u, z))
    def poly(m, pts): h.poly(m, pts if ax else pts[::-1])
    A, B, C, D = P(u0, v0, z0), P(u1, v0, z0), P(u1, v1, z0), P(u0, v1, z0)
    R0, R1 = P(u0, cv, z1), P(u1, cv, z1)
    poly(g, [A, B, R1, R0]); poly(g, [C, D, R0, R1])
    if fill[1]: poly(wall, [B, C, R1])
    if fill[0]: poly(wall, [D, A, R0])
    if ridge: h.beam(g, R0, R1, 0.15)
    if rake:
        for a_, r_ in ((A, R0), (D, R0), (B, R1), (C, R1)): h.beam(rake, (a_[0], a_[1], a_[2] + 0.05), r_, 0.09)
    h.prism("stucco" if wall == "stucco" else wall, [(P(u0, v0, 0)[0], P(u0, v0, 0)[1]), (P(u1, v0, 0)[0], P(u1, v0, 0)[1]), (P(u1, v1, 0)[0], P(u1, v1, 0)[1]), (P(u0, v1, 0)[0], P(u0, v1, 0)[1])], z0 - 0.38, z0, top=False, bottom=True)

def _sp_shop(h, x0, x1, y, z0, z1, n, margin=0.5, gap=0.7, face=-1, mat="window"):
    """n dark window openings along a wall at y (face -1 = seaward, +1 = landward), a hair proud of it (as the original shopfront)."""
    w = ((x1 - x0) - 2 * margin - gap * (n - 1)) / n
    yy = y + face * 0.05
    for i in range(n):
        a = x0 + margin + i * (w + gap); b = a + w
        q = [(a, yy, z0), (b, yy, z0), (b, yy, z1), (a, yy, z1)]
        h.poly(mat, q if face < 0 else q[::-1])

def _sp_side(h, y0, y1, x, z0, z1, n, face, margin=1.2, gap=0.9):
    """Windows on an end wall at x (face +1 = looking along +x), as the original side_windows."""
    w = ((y1 - y0) - 2 * margin - gap * (n - 1)) / n
    xx = x + face * 0.05
    for i in range(n):
        a = y0 + margin + i * (w + gap); b = a + w
        q = [(xx, a, z0), (xx, b, z0), (xx, b, z1), (xx, a, z1)]
        h.poly("window", q if face > 0 else q[::-1])

def _sp_arches(h, x0, x1, y, z0, z1, n, margin, gap, face=-1, rise=1.0, mat="window"):
    """n arch-headed dark openings along a wall at y (spring line z1 - rise). Returns the opening centres and width."""
    w = ((x1 - x0) - 2 * margin - gap * (n - 1)) / n; yy = y + face * 0.05; zs = z1 - rise; cs = []
    for i in range(n):
        a = x0 + margin + i * (w + gap); b = a + w; cx = (a + b) / 2; cs.append(cx)
        arc = [(cx + w / 2 * math.cos(math.pi * j / 6), yy, zs + rise * math.sin(math.pi * j / 6)) for j in range(1, 6)]
        q = [(a, yy, z0), (b, yy, z0), (b, yy, zs)] + arc + [(a, yy, zs)]
        h.poly(mat, q if face < 0 else q[::-1])
    return cs, w

def _sp_chimney(h, x, y, z0, z1, wx=1.2, wy=1.0):
    h.box("stucco", x, x + wx, y, y + wy, z0, z1)
    h.box("concrete", x - 0.15, x + wx + 0.15, y - 0.15, y + wy + 0.15, z1, z1 + 0.28)
    h.box("terracotta", x + wx / 2 - 0.22, x + wx / 2 + 0.22, y + wy / 2 - 0.22, y + wy / 2 + 0.22, z1 + 0.28, z1 + 0.85)

def _sp_awning(h, x0, x1, y, z, depth=1.3, drop=0.8, face=-1, g="fabric"):
    """A sloped shop awning on the wall at y (face -1 = seaward): top at z, outer edge `drop` lower, a short valance."""
    yo = y + face * depth; zo = z - drop; c = ((x0 + x1) / 2, y + face * depth * 0.5, z - drop * 0.5 - 0.1)
    _sp_poly_out(h, g, [(x0, y, z), (x1, y, z), (x1, yo, zo), (x0, yo, zo)], (c[0], c[1], c[2] - 1.0))
    _sp_poly_out(h, g, [(x0, yo, zo), (x1, yo, zo), (x1, yo, zo - 0.35), (x0, yo, zo - 0.35)], (c[0], y, c[2]))
    for xs in (x0, x1):
        _sp_poly_out(h, g, [(xs, y, z), (xs, yo, zo), (xs, yo, zo - 0.35), (xs, y, zo - 0.35)], ((x0 + x1) / 2, c[1], c[2]))

def _sp_dormer(h, P, tc, hw, s_f, zr0, ze0, S, g="terracotta", wall="stucco", hwall=1.9, rise=1.2):
    """A gabled dormer on one roof slope. P(t, s, z) maps (along the ridge, down-slope distance from the ridge, height) to the hero frame.
    The slope falls from z = zr0 at s = 0 to ze0 at s = S; the dormer's front wall stands at down-slope distance s_f."""
    zm = lambda s: zr0 - (zr0 - ze0) * s / S
    zf = zm(s_f); zt = zf + hwall; zr = zt + rise
    s_e = (zr0 - zt) * S / (zr0 - ze0); s_rb = (zr0 - zr) * S / (zr0 - ze0)
    cen = P(tc, (s_f + s_rb) / 2, (zf + zr) / 2 - 0.2)
    f = lambda t, s, z: P(t, s, z)
    _sp_poly_out(h, wall, [f(tc - hw, s_f, zf), f(tc + hw, s_f, zf), f(tc + hw, s_f, zt), f(tc, s_f, zr), f(tc - hw, s_f, zt)], cen)
    for sg in (-1, 1):
        _sp_poly_out(h, wall, [f(tc + sg * hw, s_f, zf), f(tc + sg * hw, s_f, zt), f(tc + sg * hw, s_e, zt)], cen)
        _sp_poly_out(h, g, [f(tc + sg * hw, s_f, zt), f(tc, s_f, zr), f(tc, s_rb, zr), f(tc + sg * hw, s_e, zt)], cen)
    # the window, a hair proud of the dormer's front wall
    _sp_poly_out(h, "window", [f(tc - hw + 0.35, s_f + 0.04, zf + 0.35), f(tc + hw - 0.35, s_f + 0.04, zf + 0.35), f(tc + hw - 0.35, s_f + 0.04, zt - 0.15), f(tc - hw + 0.35, s_f + 0.04, zt - 0.15)], cen)


def seaport_village():
    h = Hero("Seaport Village", 32.708657, -117.170075, 125.0, 110.0, 26.0)
    SKs = -2.0
    # A: the long arcaded restaurant at the west end, one storey, white with a terracotta hip roof and a dark arcade of arched openings
    h.box("stucco", -108, -72, -9, 3, SKs, 4.6); _sp_hip(h, -108, -72, -9, 3, 4.6, 7.6, arris=True)
    cs, w = _sp_arches(h, -108, -72, -9, 0.4, 3.3, 9, 0.8, 1.2, rise=1.1)
    h.box("stucco", -108.4, -71.6, -9.5, -9.0, 3.5, 3.9)                                                               # arcade lintel
    for i in range(10):                                                                                                  # arcade piers between the arches
        px = -108 + 0.8 - 0.6 + i * (w + 1.2)
        h.box("stucco", px - 0.35, px + 0.35, -9.7, -9.0, 0.0, 3.5, top=False)
    h.box("stucco", -108.5, -71.5, -9.75, -9.45, 3.9, 4.15)                                                              # the cornice band over the arcade
    _sp_side(h, -9, 3, -72, 0.8, 3.0, 2, 1)
    _sp_chimney(h, -90.0, -3.4, 6.0, 9.6)
    # B: the white campanile, arched belfry openings on four faces with a balcony and rail, string courses, quoins and a terracotta cap and spire
    h.box("stucco", -69, -62, -6, 1, SKs, 13.5); _sp_hip(h, -69, -62, -6, 1, 13.5, 18.2, 0.7, fascia=None)
    for face in (-1, 1): _sp_arches(h, -69, -62, -6 if face < 0 else 1, 9.4, 12.4, 2, 1.0, 1.2, face, rise=1.0)
    for face in (-1, 1): _sp_side(h, -6, 1, -69 if face < 0 else -62, 9.4, 12.2, 2, face, 1.2, 1.2)
    h.box("stucco", -69.4, -61.6, -6.4, 1.4, 13.0, 13.5)                                                                # belfry cornice
    h.box("stucco", -69.25, -61.75, -6.25, 1.25, 8.6, 9.0)                                                              # string course under the belfry
    for qx in (-69, -62):
        for qy in (-6, 1): h.box("stucco", qx - 0.15 if qx < -65 else qx - 0.45, qx + 0.45 if qx < -65 else qx + 0.15, qy - 0.15 if qy < -2 else qy - 0.45, qy + 0.45 if qy < -2 else qy + 0.15, SKs, 13.0)
    h.box("stucco", -68.4, -62.6, -6.9, -6.0, 9.0, 9.3); h.box("stucco", -68.4, -62.6, -6.9, -6.7, 9.3, 10.3, top=True)   # belfry balcony slab and its balustrade
    h.beam("metal", (-65.5, -2.5, 18.2), (-65.5, -2.5, 20.8), 0.1); h.box("terracotta", -65.8, -65.2, -2.8, -2.2, 18.0, 18.5)
    # C: two-storey main hall: white ground floor on columns under a deep balcony, dark-timber upper storey, terracotta hip roof
    h.box("stucco", -58, -22, -8, 4, SKs, 4.3); h.box("wood", -58.2, -21.8, -8.2, 4.2, 4.3, 8.0)
    h.box("wood", -59.2, -20.8, -9.6, -8.2, 4.3, 4.6)                                                                   # balcony slab
    h.box("wood", -59.2, -20.8, -9.6, -9.4, 4.6, 4.95, top=False)                                                       # solid kick rail
    for i in range(8): h.box("wood", -59.0 + i * 5.3, -58.7 + i * 5.3, -9.6, -9.4, 4.95, 5.6)                           # balcony posts
    h.box("wood", -59.2, -20.8, -9.65, -9.35, 5.6, 5.8)                                                                 # top rail
    for i in range(9): h.box("stucco", -58.5 + i * 4.45, -58.0 + i * 4.45, -9.55, -9.05, SKs, 4.3, top=False)           # columns under the balcony
    _sp_hip(h, -58, -22, -8, 4, 8.0, 12.4, 0.8, arris=True, fascia="wood")
    _sp_shop(h, -58, -22, -8, 0.4, 3.4, 6, 1.5, 1.4); _sp_shop(h, -58.2, -21.8, -8.2, 5.2, 7.2, 7, 1.2, 1.3, -1, "window")
    _sp_side(h, -8, 4, -22, 0.8, 3.2, 2, 1); _sp_side(h, -8, 4, -58, 0.8, 3.2, 2, -1)
    _sp_chimney(h, -45.0, -3.0, 8.0, 13.6, 1.4, 1.4)
    # D: the Dutch-style house, ridge along the shore: stepped white gable end to the west, long terracotta slope and dormers to the bay
    h.box("stucco", -14, 4, -5, 3, SKs, 5.4); _sp_gable(h, -14, 4, -5, 3, 5.4, 10.4, "x", "stucco", "terracotta", 0.6, fill=(False, True))
    for t, (hy_, zt_) in enumerate(((3.6, 5.4), (2.8, 6.4), (1.9, 7.4), (1.0, 8.4))):                                    # crow steps of the west gable
        h.box("stucco", -14.45, -13.55, -1 - hy_, -1 + hy_, zt_ - 0.05, zt_ + 1.05 + (0.55 if t == 3 else 0.0))
    _sp_shop(h, -14, 4, -5, 0.5, 3.3, 4, 1.4, 1.5); _sp_side(h, -5, 3, 4, 1.0, 3.4, 2, 1, 1.2, 1.4); _sp_side(h, -5, 3, -14, 1.2, 3.4, 2, -1, 1.2, 1.4)
    _sp_side(h, -5, 3, -14.45, 6.0, 8.0, 1, -1, 3.2, 0.9)
    dP = lambda t, s, z: (t, -1.0 - s, z)                                                                              # the -y (bay) slope of D
    zr0, ze0, S = 10.4, 5.4, 4.0 + 0.6
    for tc in (-8.5, -1.5): _sp_dormer(h, dP, tc, 1.1, 3.2, zr0, ze0, S, hwall=1.7, rise=1.0)
    _sp_chimney(h, -6.0, -1.6, 9.0, 12.6)
    _sp_awning(h, -13, 3, -5, 3.6, 1.3, 0.8)
    # E: small shop and a few low stucco annexes behind (terracotta hip roofs)
    h.box("stucco", 8, 22, -6, 2, SKs, 3.8); _sp_hip(h, 8, 22, -6, 2, 3.8, 6.4, 0.6); _sp_shop(h, 8, 22, -6, 0.5, 2.9, 3, 1.0, 1.4)
    _sp_awning(h, 9, 21, -6, 3.3, 1.2, 0.7)
    _sp_chimney(h, 14.0, -3.0, 5.0, 8.0)
    for (xa, xb, ya, yb, zh) in ((-98, -82, 6, 16, 3.9), (-30, -12, 9, 18, 4.2), (4, 22, 8, 17, 3.8)):
        h.box("stucco", xa, xb, ya, yb, SKs, zh); _sp_hip(h, xa, xb, ya, yb, zh, zh + 2.7, 0.55)
        _sp_shop(h, xa, xb, ya, 0.6, 2.8, 3, 1.0, 1.4)
    # F: the big dark-timber hall, steep grey-brown shingle roof, front gable to the bay; a rake fascia, ridge cap, flank dormers, a shed-roofed porch
    h.box("wood", 28, 58, -9, 5, SKs, 5.4)
    _sp_gable(h, 28, 58, -9, 5, 5.4, 12.4, "y", "wood", "roof", 0.8, rake="wood")
    _sp_shop(h, 28, 58, -9, 0.6, 3.6, 6, 1.4, 1.2); _sp_shop(h, 28, 58, -9, 6.4, 8.8, 3, 7.0, 5.0)
    fP = lambda sgn: (lambda t, s, z: (43.0 + sgn * s, t, z))
    for sgn in (-1, 1):
        for tc in (-4.0, 1.0): _sp_dormer(h, fP(sgn), tc, 1.0, 9.5, 12.4, 5.4, 15.0 + 0.8, "roof", "wood", 1.6, 1.1)
    _sp_poly_out(h, "roof", [(29.6, -9.0, 5.0), (56.4, -9.0, 5.0), (56.4, -11.2, 4.1), (29.6, -11.2, 4.1)], (43, -10.0, 3.0))              # porch shed roof
    h.poly("wood", [(29.6, -11.2, 3.95), (56.4, -11.2, 3.95), (56.4, -9.0, 4.85), (29.6, -9.0, 4.85)])                                 # its soffit
    for i in range(7): h.box("wood", 30.2 + i * 4.2, 30.7 + i * 4.2, -10.9, -10.4, SKs, 3.95, top=False)
    h.box("wood", 58, 70, -6, 3, SKs, 3.8); _sp_gable(h, 58, 70, -6, 3, 3.8, 6.6, "x", "wood", "roof", 0.6, rake="wood"); _sp_shop(h, 58, 70, -6, 0.6, 2.8, 2, 1.2, 1.5)
    _sp_awning(h, 59, 69, -6, 3.2, 1.1, 0.6, g="roof")
    # G: a second small dark-timber building at the marina end
    h.box("wood", 76, 92, -5, 3, SKs, 3.8); _sp_gable(h, 76, 92, -5, 3, 3.8, 7.0, "x", "wood", "roof", 0.6, rake="wood"); _sp_shop(h, 76, 92, -5, 0.6, 2.8, 3, 1.2, 1.4)
    _sp_awning(h, 77, 91, -5, 3.2, 1.1, 0.6, g="roof")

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


import random as _spr

def _sp_rib(h, a, b, g="terracotta", w=0.07, ht=0.12):
    """A low triangular rib (a tile roll or shingle course) from a to b lying on a roof surface: two visible faces."""
    d = [b[i] - a[i] for i in range(3)]; L = math.sqrt(sum(x * x for x in d))
    if L < 1e-6: return
    e = [x / L for x in d]; sd = (-e[1], e[0], 0.0); sl = math.hypot(sd[0], sd[1])
    if sl < 1e-6: sd = (0.0, 1.0, 0.0); sl = 1.0
    sd = (sd[0] / sl, sd[1] / sl, 0.0); nn = cross(sd, e); nn = tuple(-x for x in nn) if nn[2] < 0 else nn
    P = lambda q, k, m: (q[0] + sd[0] * w * k + nn[0] * ht * m, q[1] + sd[1] * w * k + nn[1] * ht * m, q[2] + sd[2] * w * k + nn[2] * ht * m)
    c = (a[0] + b[0]) / 2 - nn[0], (a[1] + b[1]) / 2 - nn[1], (a[2] + b[2]) / 2 - nn[2]
    _sp_poly_out(h, g, [P(a, -1, 0), P(b, -1, 0), P(b, 0, 1), P(a, 0, 1)], c)
    _sp_poly_out(h, g, [P(a, 1, 0), P(b, 1, 0), P(b, 0, 1), P(a, 0, 1)], c)

def _sp_hip_ribs(h, x0, x1, y0, y1, z0, z1, over, sp=1.05, courses=3, skip=()):
    """Tile rolls up the seaward (-y) slope of a hip roof built by _sp_hip (ridge along x) and horizontal tile courses across it."""
    X0, X1, Y0, Y1 = x0 - over, x1 + over, y0 - over, y1 + over; cy = (Y0 + Y1) / 2; hw = (Y1 - Y0) / 2
    R1x, R2x = X0 + hw, X1 - hw; x = R1x + sp / 2
    while x < R2x - sp / 3:
        if not any(abs(x - s_) < 1.5 for s_ in skip): _sp_rib(h, (x, Y0 - 0.05, z0 - 0.02), (x, cy, z1))
        x += sp
    for k in range(1, courses + 1):
        f = k / (courses + 1.0); zz = z0 + (z1 - z0) * f; yy = Y0 + hw * f - 0.02
        _sp_rib(h, (X0 + hw * f + 0.3, yy, zz), (X1 - hw * f - 0.3, yy, zz), w=0.09, ht=0.09)

def _sp_win_trim(h, a, b, y, z0, z1, shut=True, sill=True, face=-1, g="stucco"):
    """Sill, lintel and a pair of louvred shutters around one window opening on a wall at y."""
    yo = y + face * 0.12
    if sill: h.box(g, a - 0.25, b + 0.25, y + face * 0.3, y, z0 - 0.22, z0 - 0.02, top=True)
    h.box(g, a - 0.2, b + 0.2, y + face * 0.18, y, z1 + 0.02, z1 + 0.24)
    if shut:
        for x0_, x1_ in ((a - 0.62, a - 0.08), (b + 0.08, b + 0.62)):
            q = [(x0_, yo, z0 - 0.05), (x1_, yo, z0 - 0.05), (x1_, yo, z1 + 0.05), (x0_, yo, z1 + 0.05)]
            h.poly("wood", q if face < 0 else q[::-1])
            for k in range(1, 4):                                                                                       # louvre slats
                zz = z0 + (z1 - z0) * k / 4.0
                h.box("wood", x0_, x1_, yo + face * 0.0, yo + face * 0.05, zz, zz + 0.07, top=True)

def _sp_lamp(h, x, y):
    h.beam("metal", (x, y, 0.0), (x, y, 3.8), 0.07); h.box("metal", x - 0.22, x + 0.22, y - 0.22, y + 0.22, 3.8, 3.86)
    h.box("fabric", x - 0.17, x + 0.17, y - 0.17, y + 0.17, 3.86, 4.3, top=False)
    h.pyramid("metal", [(x - 0.28, y - 0.28), (x + 0.28, y - 0.28), (x + 0.28, y + 0.28), (x - 0.28, y + 0.28)], 4.3, 4.65)

def _sp_palm(h, x, y, ht, lean=0.0):
    tl = (x + lean, y + 0.0)
    for k in range(4):                                                                                                  # a slightly leaning ringed trunk
        z0, z1 = ht * k / 4.0, ht * (k + 1) / 4.0; l0, l1 = lean * k / 4.0, lean * (k + 1) / 4.0
        r0, r1 = 0.30 - 0.03 * k, 0.30 - 0.03 * (k + 1)
        for j in range(6):
            a0, a1 = 2 * math.pi * j / 6, 2 * math.pi * (j + 1) / 6
            h.quad("wood", (x + l0 + r0 * math.cos(a0), y + r0 * math.sin(a0), z0), (x + l0 + r0 * math.cos(a1), y + r0 * math.sin(a1), z0),
                   (x + l1 + r1 * math.cos(a1), y + r1 * math.sin(a1), z1), (x + l1 + r1 * math.cos(a0), y + r1 * math.sin(a0), z1))
    cx, cz = x + lean, ht
    for j in range(11):                                                                                                  # drooping fronds
        a = 2 * math.pi * j / 11 + 0.3 * j; ca, sa = math.cos(a), math.sin(a); ln = 3.2 + 0.5 * ((j * 7) % 3)
        tip = (cx + ca * ln, y + sa * ln, cz - 0.8 - 0.3 * (j % 2)); mid = (cx + ca * ln * 0.55, y + sa * ln * 0.55, cz + 0.55)
        pa = (-sa * 0.65, ca * 0.65)
        f = [(cx, y, cz + 0.1), (mid[0] + pa[0], mid[1] + pa[1], mid[2]), tip, (mid[0] - pa[0], mid[1] - pa[1], mid[2])]
        h.poly("wood", f); h.poly("wood", f[::-1])
    h.box("wood", cx - 0.25, cx + 0.25, y - 0.25, y + 0.25, cz - 0.3, cz + 0.2)

def _sp_barrel(h, x, y, r=0.55, ht=0.8):
    ring = ngon(x, y, r, 8); h.prism("wood", ring, 0.0, ht, top=False)
    h.cap("sand", scale(ring, 0.9), ht - 0.06, True)
    h.prism("metal", scale(ring, 1.03), ht * 0.3, ht * 0.38, top=False); h.prism("metal", scale(ring, 1.03), ht * 0.72, ht * 0.8, top=False)

def _sp_carousel(h, cx, cy):
    """The carousel pavilion: an octagonal platform, eight slim posts, a striped canopy cone with a valance and a gilt finial."""
    R = 4.6; ring = ngon(cx, cy, R, 8, math.pi / 8)
    h.prism("concrete", scale(ring, 1.12), 0.0, 0.35); h.prism("stucco", ring, 0.35, 0.55)
    h.prism("paint", scale(ring, 0.28), 0.55, 4.0, top=False)                                                       # central drum
    for i, p in enumerate(ring):
        h.beam("stucco", (p[0], p[1], 0.55), (p[0], p[1], 4.0), 0.11)
    top = ngon(cx, cy, R + 0.6, 8, math.pi / 8)
    for i in range(8):                                                                                                    # canopy panels, alternating red / cream
        a, b = top[i], top[(i + 1) % 8]; g = "terracotta" if i % 2 == 0 else "fabric"
        _sp_poly_out(h, g, [(a[0], a[1], 4.0), (b[0], b[1], 4.0), (cx, cy, 6.3)], (cx, cy, 3.0))
        _sp_poly_out(h, "fabric" if i % 2 == 0 else "terracotta", [(a[0], a[1], 4.0), (b[0], b[1], 4.0), (b[0], b[1], 3.45), (a[0], a[1], 3.45)], (cx, cy, 3.0))
    h.beam("metal", (cx, cy, 6.2), (cx, cy, 7.4), 0.06); h.box("stucco", cx - 0.2, cx + 0.2, cy - 0.2, cy + 0.2, 6.2, 6.5)
    for i in range(0, 8, 2):                                                                                              # horses
        p = ring[i]; q = ngon(cx, cy, R * 0.6, 4, math.pi / 4 * i / 2)[0]
        h.box("paint", q[0] - 0.3, q[0] + 0.3, q[1] - 0.12, q[1] + 0.12, 0.7, 1.9)

def _sp_seat_wall(h, x0, x1, y0, y1, g="stucco"):
    h.box(g, x0, x1, y0, y1, 0.0, 0.55); h.box("stone", x0 - 0.06, x1 + 0.06, y0 - 0.06, y1 + 0.06, 0.55, 0.65)


def seaport_village():
    _spr.seed(7)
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
    h.box(_spr.choice(("precast", "stucco")), 8, 22, -6, 2, SKs, 3.8); _sp_hip(h, 8, 22, -6, 2, 3.8, 6.4, 0.6); _sp_shop(h, 8, 22, -6, 0.5, 2.9, 3, 1.0, 1.4)
    _sp_awning(h, 9, 21, -6, 3.3, 1.2, 0.7)
    _sp_chimney(h, 14.0, -3.0, 5.0, 8.0)
    for (xa, xb, ya, yb, zh) in ((-98, -82, 6, 16, 3.9), (-30, -12, 9, 18, 4.2), (4, 22, 8, 17, 3.8)):
        h.box(_spr.choice(("stucco", "precast", "paint")), xa, xb, ya, yb, SKs, zh); _sp_hip(h, xa, xb, ya, yb, zh, zh + 2.7, 0.55)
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

    # ---- detail pass: roofs, trim, promenade, seawall, lamps, palms, carousel, dock -------------------------------------------------------------------
    # tile rolls and courses on every terracotta hip / gable slope that faces the bay
    _sp_hip_ribs(h, -108, -72, -9, 3, 4.6, 7.6, 0.6, courses=2)
    _sp_hip_ribs(h, -58, -22, -8, 4, 8.0, 12.4, 0.8, courses=3)
    _sp_hip_ribs(h, 8, 22, -6, 2, 3.8, 6.4, 0.6, courses=2)
    # D (gable, ridge along x): rolls up the bay slope between the dormers
    for x in [-13.0 + 1.05 * i for i in range(16)]:
        if all(abs(x - t) > 1.7 for t in (-8.5, -1.5)): _sp_rib(h, (x, -5.62, 5.38), (x, -1.0, 10.4))
    for k in (1, 2, 3): zz = 5.4 + 5.0 * k / 4.0; _sp_rib(h, (-13.7, -5.6 + 4.6 * k / 4.0, zz), (4.3, -5.6 + 4.6 * k / 4.0, zz), w=0.09, ht=0.09)
    # F and the two dark-timber shops: shingle courses on the grey roofs (dark edges read as the shadow line of each course)
    for sgn in (-1, 1):
        for k in range(1, 8):
            f = k / 8.0; xx = 43.0 + sgn * 15.8 * (1 - f); zz = 5.4 + 7.0 * f
            _sp_rib(h, (xx, -9.75, zz), (xx, 5.75, zz), "wood", 0.1, 0.10)
    for (xa, xb, ya, yb, z0_, z1_) in ((58, 70, -6, 3, 3.8, 6.6), (76, 92, -5, 3, 3.8, 7.0)):
        for k in range(1, 4):
            f = k / 4.0; yy = ya - 0.6 + (yb - ya + 1.2) / 2 * f
            _sp_rib(h, (xa - 0.2, yy, z0_ + (z1_ - z0_) * f), (xb + 0.2, yy, z0_ + (z1_ - z0_) * f), "wood", 0.1, 0.09)
    # weathered plank battens on the timber walls facing the bay
    for (xa, xb, ya, z0_, z1_) in ((28, 58, -9, 0.2, 5.3), (58, 70, -6, 0.2, 3.7), (76, 92, -5, 0.2, 3.7)):
        x = xa + 0.8
        while x < xb - 1.0:
            w_ = 0.22 + 0.2 * _spr.random(); za = z0_ + _spr.random() * 1.2; zb = z1_ - _spr.random() * 1.5
            h.poly("roof", [(x, ya - 0.06, za), (x + w_, ya - 0.06, za), (x + w_, ya - 0.06, zb), (x, ya - 0.06, zb)])
            x += 0.9 + 1.3 * _spr.random()
    # F: front-gable attic window with surround, and wide double-door openings with transoms
    h.poly("window", [(41.5, -9.88, 8.2), (44.5, -9.88, 8.2), (44.5, -9.88, 10.4), (43.0, -9.88, 11.4), (41.5, -9.88, 10.4)][::-1]); h.box("stucco", 41.2, 44.8, -10.0, -9.8, 7.9, 8.1)
    # C: sills, lintels and shutters on the seaward upper windows; hanging signs under the balcony; eave rafter tails
    wC = ((36.4) - 2.4 - 1.3 * 6) / 7
    for i in range(7):
        a = -58.2 + 1.2 + i * (wC + 1.3); _sp_win_trim(h, a, a + wC, -8.2, 5.2, 7.2, shut=(i % 2 == 0))
    for i, (xa, wd, g) in enumerate(((-54.0, 2.6, "fabric"), (-45.5, 3.0, "paint"), (-36.0, 2.4, "fabric"), (-27.5, 2.8, "paint"))):
        h.box(g, xa, xa + wd, -9.3, -9.2, 3.0, 3.8); h.box("wood", xa + 0.2, xa + 0.28, -9.3, -9.2, 3.8, 4.3); h.box("wood", xa + wd - 0.28, xa + wd - 0.2, -9.3, -9.2, 3.8, 4.3)
    for (x0_, x1_, y0_, z_) in ((-108.6, -71.4, -9.6, 4.6), (-58.8, -21.2, -8.8, 8.0)):
        x = x0_ + 0.5
        while x < x1_ - 0.3:
            h.box("wood", x, x + 0.2, y0_ - 0.45, y0_ + 0.1, z_ - 0.55, z_ - 0.3); x += 1.5
    # A: stucco surrounds on the arch piers' cap blocks and a cornice shadow band; corner buttress at the west end
    h.box("stucco", -109.0, -107.2, -10.0, -8.2, SKs, 3.6); h.box("stone", -109.2, -107.0, -10.2, -8.0, 3.6, 3.8)
    # D: sills and shutters on the four seaward windows
    wD = (18 - 2.8 - 1.5 * 3) / 4
    for i in range(4):
        a = -14 + 1.4 + i * (wD + 1.5); _sp_win_trim(h, a, a + wD, -5.0, 0.5, 3.3, shut=True)
    for i in range(3):                                                                                                   # E shop
        a = 8 + 1.0 + i * (((14) - 2.0 - 2.8) / 3 + 1.4); _sp_win_trim(h, a, a + ((14) - 2.0 - 2.8) / 3, -6.0, 0.5, 2.9, shut=False)
    # campanile: ribs on the hip and a bell in the bay-side belfry opening
    TX0, TX1, TY0, TY1 = -69.7, -61.3, -6.7, 1.7; cxT, cyT = -65.5, -2.5
    for k, f in enumerate((0.25, 0.5, 0.75)):
        _sp_rib(h, (TX0 + (TX1 - TX0) * f, TY0 - 0.02, 13.5), (cxT, cyT, 18.2), w=0.07, ht=0.1)
    h.box("metal", -66.0, -65.0, -6.0, -5.85, 9.8, 11.2)
    # ---- the waterfront: seawall lip, brick promenade, rail, lamps, palms, planters, carousel, dock --------------------------------------------------
    PY0, PY1 = -9.8, -19.0
    h.box("concrete", -112, 96, PY1 - 1.0, PY1, SKs - 0.5, 0.55)                                                          # seawall block
    h.box("stone", -112.2, 96.2, PY1 - 1.2, PY1 + 0.15, 0.55, 0.7)                                                       # its cap lip
    h.box("terracotta", -111.0, 95.0, PY1 + 0.15, PY0, -0.2, 0.12, top=True)                                              # the brick-red paved promenade
    for x in [-110 + 6.0 * i for i in range(35)]:                                                                         # concrete expansion bands every 6 m
        h.poly("concrete", [(x, PY0, 0.125), (x + 0.12, PY0, 0.125), (x + 0.12, PY1 + 0.15, 0.125), (x, PY1 + 0.15, 0.125)][::-1])
    for y_ in (PY0 - 0.15, PY1 + 0.45):
        h.poly("concrete", [(-111.0, y_, 0.125), (95.0, y_, 0.125), (95.0, y_ - 0.35, 0.125), (-111.0, y_ - 0.35, 0.125)])
    x = -111.5
    while x < 96:                                                                                                         # rail posts on the lip
        h.box("metal", x, x + 0.1, PY1 - 0.12, PY1 + 0.0, 0.7, 1.6, top=True); x += 3.4
    h.beam("metal", (-111.5, PY1 - 0.06, 1.55), (95.5, PY1 - 0.06, 1.55), 0.045); h.beam("metal", (-111.5, PY1 - 0.06, 1.1), (95.5, PY1 - 0.06, 1.1), 0.03)
    for x in [-106, -92, -76, -52, -34, -16, 2, 25, 46, 62, 80]: _sp_lamp(h, x, PY0 - 4.2 if x not in (25,) else PY0 - 1.0)
    for x, ht, ln in ((-104, 8.4, 0.5), (-84, 7.2, -0.4), (-64.5, 9.0, 0.3), (-20, 8.0, -0.3), (-4, 9.2, 0.4), (-10, 7.6, 0.0), (27, 8.5, 0.4), (63, 7.0, -0.4), (74, 9.4, 0.3)): _sp_palm(h, x, PY0 - 2.0 - 1.5 * _spr.random(), ht, ln)
    for x, y_ in ((-101, -11.8), (-79, -11.4), (-60, -11.6), (-17, -11.5), (6, -11.4), (25, -12.8), (60, -9.6), (74, -9.0), (92, -9.0)): _sp_barrel(h, x, y_)
    for (xa, xb) in ((-88, -82), (-69, -64), (-45, -41), (-8, -3), (30, 35)):
        _sp_seat_wall(h, xa, xb, PY0 - 2.6, PY0 - 2.1)
    _sp_carousel(h, 15.0, -14.5)
    # the small pier at the west end: deck on piles with a rail
    h.box("deck", -101.0, -97.8, PY1 - 14.0, PY1 + 0.15, -0.35, 0.0)
    for k in range(6):
        for sx in (-101.0, -98.1): h.box("wood", sx, sx + 0.3, PY1 - 13.9 + k * 2.6, PY1 - 13.6 + k * 2.6, -3.0, 0.9)
    for sx in (-101.0, -97.9): h.beam("metal", (sx + 0.05, PY1 - 13.8, 1.0), (sx + 0.05, PY1 - 0.2, 1.0), 0.04)

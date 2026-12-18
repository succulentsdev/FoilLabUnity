"""Seaport Village architecture vocabulary: materials, windows / shopfronts, roofs, dormers, chimneys, balconies, awnings, props."""
import math, random
from sv_kit import *

R_ = random.Random(3)

# materials
STUCCO = mtex("stucco_cream", "stucco_cream", 0.92, strength=0.8)
WHITE = mtex("stucco_white", "stucco_white", 0.9, strength=0.8)
SALMON = mtex("stucco_salmon", "stucco_salmon", 0.9, strength=0.8)
PEACH = mtex("stucco_peach", "stucco_peach", 0.9, strength=0.8)
TILE = mtex("tile_roof", "tile_roof", 0.62, strength=1.0)
SHB = mtex("shingle_brown", "shingle_brown", 0.88)
SHG = mtex("shingle_grey", "shingle_grey", 0.88)
CLN = mtex("clapboard_navy", "clapboard_navy", 0.7)
CLB = mtex("clapboard_brown", "clapboard_brown", 0.8)
GLASS = mtex("glass", "glass", 0.07, 0.25, nrm=False)
WOOD = mtex("wood_dark", "wood_dark", 0.75)
DECK = mtex("deck_plank", "deck_plank", 0.8)
PAVER = mtex("paver", "paver", 0.85)
CONC = mtex("concrete", "concrete", 0.9)
AWN = mtex("awning", "awning", 0.9, nrm=False)
CANOPY = mtex("canopy", "canopy", 0.9, nrm=False)
FROND = mtex("frond", "frond", 0.8, nrm=False, alpha=True, dbl=True)
TRIM = mflat("trim_cream", (240, 232, 214), 0.6)
SHUT = mflat("shutter_salmon", (176, 84, 62), 0.7)
SHUTB = mflat("shutter_blue", (60, 84, 100), 0.7)
INTERIOR = mflat("interior_dark", (60, 44, 34), 0.9)
METAL = mflat("metal_dark", (30, 31, 34), 0.45, 0.8)
TAN = mflat("umbrella_tan", (176, 148, 108), 0.85)
BRASS = mflat("brass", (176, 136, 60), 0.4, 0.8)
PAINT_R = mflat("paint_red", (160, 52, 40), 0.7)
PAINT_B = mflat("paint_blue", (44, 90, 130), 0.7)
PAINT_Y = mflat("paint_gold", (206, 168, 70), 0.6)
WALL_NAVY = CLN


def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


# ---- windows / openings ---------------------------------------------------------------------------------------------------------------------
def frame_rect(a, W, u0, u1, z0, z1, d, trim=TRIM, mull=1, trans=False, sill=True, lintel=True, w=0.1):
    """Frame bars, mullions and sill around a rectangular opening already cut in the wall."""
    W.box(a, u0 - w, u0, z0 - (0.12 if sill else w), z1 + w, 0, 0.06, trim)
    W.box(a, u1, u1 + w, z0 - (0.12 if sill else w), z1 + w, 0, 0.06, trim)
    if lintel: W.box(a, u0 - w, u1 + w, z1, z1 + w + 0.1, 0, 0.1, trim)
    if sill: W.box(a, u0 - 0.14, u1 + 0.14, z0 - 0.15, z0 - 0.0, 0, 0.18, trim)
    for k in range(1, mull + 1):
        um = u0 + (u1 - u0) * k / (mull + 1); W.box(a, um - 0.03, um + 0.03, z0, z1, -d + 0.03, -d + 0.11, trim)
    if trans: zt = z0 + (z1 - z0) * 0.72; W.box(a, u0, u1, zt - 0.03, zt + 0.03, -d + 0.03, -d + 0.11, trim)

def shutters(a, W, u0, u1, z0, z1, mat=SHUT, slats=5):
    for (ua, ub) in ((u0 - 0.62, u0 - 0.1), (u1 + 0.1, u1 + 0.62)):
        W.box(a, ua, ub, z0 - 0.02, z1 + 0.04, 0.0, 0.07, mat)
        for k in range(1, slats):
            zz = z0 + (z1 - z0) * k / slats; W.box(a, ua + 0.04, ub - 0.04, zz - 0.012, zz + 0.012, 0.07, 0.1, mat)

def window(a, W, u0, u1, z0, z1, d=0.28, mull=1, shut=None, trans=True, back=GLASS):
    frame_rect(a, W, u0, u1, z0, z1, d, mull=mull, trans=trans)
    if shut: shutters(a, W, u0, u1, z0, z1, shut)
    return hole_rect(u0, u1, z0, z1, d, back, TRIM)

def shopfront(a, W, u0, u1, z0, z1, d=0.45, back=GLASS):
    """A recessed glazed shop opening: transom, a door-width mullion pair, dark frame."""
    frame_rect(a, W, u0, u1, z0, z1, d, mull=2, trans=True, sill=False, trim=WOOD)
    return hole_rect(u0, u1, z0, z1, d, back, WOOD)

def arch_open(a, W, u0, u1, z0, z1, rise, d=1.8, back=INTERIOR, rim=True):
    if rim:   # the arch's moulded rim: a slim proud band at each pier
        pass
    return hole_arch(u0, u1, z0, z1, rise, d, back, STUCCO)

def bays(L, n, margin, gap):
    w = (L - 2 * margin - gap * (n - 1)) / n
    return [(margin + i * (w + gap), margin + i * (w + gap) + w) for i in range(n)]


# ---- awnings, balconies, rails ------------------------------------------------------------------------------------------------------------------
def awning(a, W, u0, u1, z, depth=1.3, drop=0.7, mat=AWN):
    """Sloped fabric awning on a wall: top edge at z against the wall, outer edge drop lower, valance and two side cheeks."""
    P = W.P; h = W.n3()
    a.poly([P(u0, z, 0), P(u1, z, 0), P(u1, z - drop, depth), P(u0, z - drop, depth)], mat, hint=(h[0], h[1], 1.0),
           uvs=[(0, 0), ((u1 - u0) / 2, 0), ((u1 - u0) / 2, depth / 2), (0, depth / 2)])
    a.poly([P(u0, z - drop, depth), P(u1, z - drop, depth), P(u1, z - drop - 0.3, depth), P(u0, z - drop - 0.3, depth)], mat, hint=h,
           uvs=[(0, 0), ((u1 - u0) / 2, 0), ((u1 - u0) / 2, 0.15), (0, 0.15)])
    for u in (u0, u1):
        a.poly([P(u, z, 0), P(u, z - drop, depth), P(u, z - drop - 0.3, depth), P(u, z - drop - 0.3, 0)], mat, hint=((W.t[0] if u == u1 else -W.t[0]), (W.t[1] if u == u1 else -W.t[1]), 0))

def rail(a, W, u0, u1, z, o, h=0.95, mat=WOOD, bal=0.3, post=2.4):
    """A balustrade run along a wall at outward offset o: posts, top rail, bottom rail and balusters."""
    L = u1 - u0; n = max(1, int(round(L / post)))
    for k in range(n + 1):
        u = u0 + L * k / n; W.box(a, u - 0.07, u + 0.07, z, z + h, o - 0.07, o + 0.07, mat)
    W.box(a, u0 - 0.07, u1 + 0.07, z + h, z + h + 0.07, o - 0.1, o + 0.1, mat)
    W.box(a, u0, u1, z + 0.12, z + 0.2, o - 0.04, o + 0.04, mat)
    m = int(L / bal)
    for k in range(m + 1):
        u = u0 + L * k / max(m, 1); W.box(a, u - 0.022, u + 0.022, z + 0.2, z + h, o - 0.022, o + 0.022, mat)

def balcony(a, W, u0, u1, z, depth=1.5, post_sp=4.0, mat=WOOD, support=True, z_ground=0.0, rail_h=0.95):
    """A timber balcony: slab (deck), joist fascia, rail, brackets under it, columns down to the ground when support."""
    W.box(a, u0, u1, z - 0.3, z, 0, depth, mat)
    a.poly([W.P(u0, z, 0), W.P(u1, z, 0), W.P(u1, z, depth), W.P(u0, z, depth)], DECK, hint=(0, 0, 1), uvs=None)
    rail(a, W, u0, u1, z, depth - 0.1, rail_h, mat)
    for u in (u0, u1): rail_side(a, W, u, z, depth, mat, rail_h)
    n = max(1, int((u1 - u0) / post_sp))
    for k in range(n + 1):
        u = u0 + 0.2 + (u1 - u0 - 0.4) * k / n
        if support: W.box(a, u - 0.12, u + 0.12, z_ground, z - 0.3, depth - 0.3, depth - 0.06, mat)
        a.beam(W.P(u, z - 1.0, 0.0), W.P(u, z - 0.3, depth - 0.3), 0.12, 0.1, mat)

def rail_side(a, W, u, z, depth, mat, h=0.95):
    for o in (0.05, depth - 0.1):
        pass
    W.box(a, u - 0.04, u + 0.04, z + h, z + h + 0.07, 0.0, depth, mat)
    for k in range(1, 5):
        o = depth * k / 5; W.box(a, u - 0.022, u + 0.022, z + 0.2, z + h, o - 0.022, o + 0.022, mat)


# ---- roofs --------------------------------------------------------------------------------------------------------------------------------------
def fascia_ring(a, X0, X1, Y0, Y1, z0, mat, x0, x1, y0, y1, drop=0.32):
    a.box(X0, X1, Y0, Y1, z0 - drop, z0 + 0.04, mat, top=False)
    out = [(X0, Y0), (X1, Y0), (X1, Y1), (X0, Y1)]; inn = [(x0, y0), (x0, y1), (x1, y1), (x1, y0)]
    a.tess(out, [inn], lambda x, y: (x, y, z0 - drop), mat, (0, 0, -1), uv=lambda x, y: (x / 2, y / 2))

def hip(a, x0, x1, y0, y1, z0, z1, over=0.6, roof=TILE, fascia=STUCCO, ridge_cap=True, arris=True, tile=2.0):
    X0, X1, Y0, Y1 = x0 - over, x1 + over, y0 - over, y1 + over
    A_, B_, C_, D_ = (X0, Y0, z0), (X1, Y0, z0), (X1, Y1, z0), (X0, Y1, z0)
    cx, cy = (X0 + X1) / 2, (Y0 + Y1) / 2
    if X1 - X0 >= Y1 - Y0:
        hw = (Y1 - Y0) / 2; R1, R2 = (X0 + hw, cy, z1), (X1 - hw, cy, z1)
        faces = [([A_, B_, R2, R1], (0, -1, .6)), ([B_, C_, R2], (1, 0, .6)), ([C_, D_, R1, R2], (0, 1, .6)), ([D_, A_, R1], (-1, 0, .6))]
        ends = ((A_, R1), (D_, R1), (B_, R2), (C_, R2))
    else:
        hw = (X1 - X0) / 2; R1, R2 = (cx, Y0 + hw, z1), (cx, Y1 - hw, z1)
        faces = [([A_, B_, R1], (0, -1, .6)), ([B_, C_, R2, R1], (1, 0, .6)), ([C_, D_, R2], (0, 1, .6)), ([D_, A_, R1, R2], (-1, 0, .6))]
        ends = ((A_, R1), (B_, R1), (C_, R2), (D_, R2))
    if abs(R1[0] - R2[0]) < 1e-6 and abs(R1[1] - R2[1]) < 1e-6:
        faces = [([A_, B_, R1], (0, -1, .6)), ([B_, C_, R1], (1, 0, .6)), ([C_, D_, R1], (0, 1, .6)), ([D_, A_, R1], (-1, 0, .6))]
        ridge_cap = False
    for pts, hnt in faces: a.slope(pts, roof, hnt, tile)
    if ridge_cap: a.beam((R1[0], R1[1], z1 + 0.06), (R2[0], R2[1], z1 + 0.06), 0.34, 0.26, roof, tile=1.0)
    if arris:
        for c, r in ends: a.beam((c[0], c[1], c[2] + 0.1), (r[0], r[1], r[2] + 0.1), 0.22, 0.16, roof, tile=1.0)
    fascia_ring(a, X0, X1, Y0, Y1, z0, fascia, x0, x1, y0, y1)
    return dict(R1=R1, R2=R2, X0=X0, X1=X1, Y0=Y0, Y1=Y1)

def gable(a, x0, x1, y0, y1, z0, z1, along="x", wall=STUCCO, roof=TILE, fascia=STUCCO, over=0.55, rake=0.35, ends=(True, True), tile=2.0, cap=True):
    """Gable roof; the ridge runs `along`; the gable end triangles are `wall`."""
    sw = (lambda u, v, z: (u, v, z)) if along == "x" else (lambda u, v, z: (v, u, z))
    hv = (lambda u, v, w: (u, v, w)) if along == "x" else (lambda u, v, w: (v, u, w))
    u0, u1, v0, v1 = (x0, x1, y0, y1) if along == "x" else (y0, y1, x0, x1)
    U0, U1, V0, V1 = u0 - rake, u1 + rake, v0 - over, v1 + over; cv = (v0 + v1) / 2
    A_, B_, C_, D_ = sw(U0, V0, z0), sw(U1, V0, z0), sw(U1, V1, z0), sw(U0, V1, z0); R0, R1 = sw(U0, cv, z1), sw(U1, cv, z1)
    a.slope([A_, B_, R1, R0], roof, hv(0, -1, .6), tile); a.slope([C_, D_, R0, R1], roof, hv(0, 1, .6), tile)
    for k, (ue, ok) in enumerate(((u0, ends[0]), (u1, ends[1]))):
        if ok:
            tri = [sw(ue, v0, z0), sw(ue, v1, z0), sw(ue, cv, z1 - (z1 - z0) * 0.0)]
            a.poly([sw(ue, v0, z0 - 0.0), sw(ue, v1, z0), sw(ue, cv, z1)], wall, hint=hv(-1 if k == 0 else 1, 0, 0))
    if cap: a.beam((R0[0], R0[1], z1 + 0.05), (R1[0], R1[1], z1 + 0.05), 0.34 if along == "x" else 0.34, 0.26, roof, tile=1.0)
    for ue in (U0, U1):   # rake boards
        for vs in (V0, V1):
            p = sw(ue, vs, z0); r = sw(ue, cv, z1); a.beam((p[0], p[1], p[2] + 0.02), (r[0], r[1], r[2] + 0.04), 0.16, 0.22, fascia, tile=1.0)
    for vs in (V0, V1):   # eave fascia
        p = sw(U0, vs, z0 - 0.3); q = sw(U1, vs, z0 + 0.03)
        a.box(min(p[0], q[0]) - (0.0 if along == "x" else 0.03), max(p[0], q[0]) + (0.0 if along == "x" else 0.03), min(p[1], q[1]) - (0.03 if along == "x" else 0.0), max(p[1], q[1]) + (0.03 if along == "x" else 0.0), z0 - 0.3, z0 + 0.03, fascia, top=False)

def shed(a, x0, x1, y_wall, y_out, z_wall, z_out, roof=TILE, mat_under=WOOD, side_mat=None, tile=2.0):
    """A lean-to roof sloping from the wall at y_wall (high) down to y_out (low)."""
    s = 1.0 if y_out > y_wall else -1.0
    P = [(x0, y_out, z_out), (x1, y_out, z_out), (x1, y_wall, z_wall), (x0, y_wall, z_wall)]
    a.slope(P, roof, (0, s, 0.6), tile)
    a.poly([(x0, y_wall, z_wall - 0.1), (x1, y_wall, z_wall - 0.1), (x1, y_out, z_out - 0.1), (x0, y_out, z_out - 0.1)], mat_under, hint=(0, 0, -1))
    a.box(x0, x1, y_out - s * 0.06, y_out + s * 0.06, z_out - 0.3, z_out + 0.05, TRIM, top=False)

def chimney(a, x, y, z0, z1, wx=1.2, wy=1.0, mat=STUCCO):
    a.box(x, x + wx, y, y + wy, z0, z1, mat)
    a.box(x - 0.14, x + wx + 0.14, y - 0.14, y + wy + 0.14, z1, z1 + 0.28, mat)
    a.box(x + wx / 2 - 0.2, x + wx / 2 + 0.2, y + wy / 2 - 0.2, y + wy / 2 + 0.2, z1 + 0.28, z1 + 0.8, TILE)

def dormer(a, cx, y_f, zr0, ze0, y_e, y_r, hw=1.1, hwall=1.7, rise=1.0, wall=STUCCO, roof=TILE, away=-1):
    """Gabled dormer on a slope that falls from the ridge (y_r, zr0) to the eave (y_e, ze0), the slope facing `away` (-1 = -y). Window in its front."""
    zm = lambda y: zr0 + (ze0 - zr0) * (y - y_r) / (y_e - y_r)
    zf = zm(y_f); zt = zf + hwall; zrk = zt + rise
    # back y where the dormer ridge meets the slope, and the eave line where the dormer eave meets it
    yb_e = y_r + (y_e - y_r) * (zr0 - zt) / (zr0 - ze0); yb_r = y_r + (y_e - y_r) * (zr0 - zrk) / (zr0 - ze0)
    hnt = (0, away, 0)
    W = WF((cx + hw, y_f), (cx - hw, y_f)) if away < 0 else WF((cx - hw, y_f), (cx + hw, y_f))
    # front wall with a window hole (pentagon outline)
    front = [(0, zf - 0.05), (2 * hw, zf - 0.05), (2 * hw, zt), (hw, zrk), (0, zt)]
    d = 0.22
    hole = hole_rect(0.35, 2 * hw - 0.35, zf + 0.35, zt - 0.2, d, GLASS, TRIM)
    a.tess(front, [hole["pts"]], lambda u, z: W.P(u, z), wall, W.n3(), uv=lambda u, z: (u / 2, z / 2))
    for i in range(4):
        p, q = hole["pts"][i], hole["pts"][(i + 1) % 4]
        a.poly([W.P(p[0], p[1], 0), W.P(q[0], q[1], 0), W.P(q[0], q[1], -d), W.P(p[0], p[1], -d)], TRIM, hint=sub(W.P(hw, (zf + zt) / 2, -d / 2), W.P((p[0] + q[0]) / 2, (p[1] + q[1]) / 2, -d / 2)))
    a.tess(hole["pts"], [], lambda u, z: W.P(u, z, -d), GLASS, W.n3(), uv=lambda u, z: (u / 3, z / 3))
    frame_rect(a, W, 0.35, 2 * hw - 0.35, zf + 0.35, zt - 0.2, d, mull=1, trans=False, sill=True)
    for sg in (-1, 1):   # cheeks and roof planes
        x = cx + sg * hw
        a.poly([(x, y_f, zf - 0.05), (x, y_f, zt), (x, yb_e, zt)], wall, hint=(sg, 0, 0))
        a.slope([(x, y_f, zt), (cx, y_f, zrk), (cx, yb_r, zrk), (x, yb_e, zt)], roof, (sg, 0, .6))
    a.beam((cx, y_f, zrk + 0.04), (cx, yb_r, zrk + 0.04), 0.26, 0.2, roof, tile=1.0)
    for sg in (-1, 1):
        a.beam((cx + sg * hw, y_f, zt + 0.02), (cx, y_f, zrk + 0.04), 0.16, 0.2, TRIM, tile=1.0)


# ---- props -------------------------------------------------------------------------------------------------------------------------------------
def lamp(a, x, y, h=3.8):
    a.cyl(x, y, 0.16, 0, 0.35, METAL, 8, tile=1.0); a.cyl(x, y, 0.07, 0.35, h, METAL, 6, tile=1.0, cap=False)
    a.cyl(x, y, 0.14, h, h + 0.08, METAL, 6)
    a.cyl(x, y, 0.2, h + 0.08, h + 0.5, mflat("lamp_glass", (232, 220, 170), 0.3), 4, r1=0.17, rot=math.pi / 4)
    a.cyl(x, y, 0.3, h + 0.5, h + 0.55, METAL, 4, rot=math.pi / 4); a.pyramid(ngon(x, y, 0.3, 4, math.pi / 4), h + 0.55, (x, y, h + 0.85), METAL)

def barrel(a, x, y, r=0.5, h=0.85):
    a.cyl(x, y, r, 0, h, WOOD, 10, r1=r * 0.93, tile=1.0)
    for z in (0.15, 0.7): a.cyl(x, y, r * 1.015, z, z + 0.05, METAL, 10, cap=False, tile=1.0)

def bench(a, x, y, ang=0.0, L=1.8):
    c, s = math.cos(ang), math.sin(ang)
    a.obox(x, y, ang, L / 2, 0.22, 0.42, 0.5, CONC); a.obox(x - s * 0.0, y, ang, 0.1, 0.22, 0.0, 0.42, CONC)

def planter(a, x, y, L=2.0, W_=1.0):
    a.box(x - L / 2, x + L / 2, y - W_ / 2, y + W_ / 2, 0, 0.6, WHITE); a.box(x - L / 2 + 0.1, x + L / 2 - 0.1, y - W_ / 2 + 0.1, y + W_ / 2 - 0.1, 0.55, 0.7, CANOPY)

def umbrella(a, x, y, r=1.4, h=2.4):
    a.cyl(x, y, 0.04, 0, h, METAL, 6, cap=False, tile=1.0)
    a.pyramid(ngon(x, y, r, 8), h, (x, y, h + 0.45), TAN)
    a.cyl(x, y, 0.55, 0.0, 0.05, METAL, 8, tile=1.0); a.obox(x, y, 0, 0.45, 0.45, 0.72, 0.78, WOOD)
    a.cyl(x, y, 0.06, 0.05, 0.72, METAL, 6, tile=1.0, cap=False)

def palm(f, x, y, ht, lean=0.0, seed=0):
    rr = random.Random(seed); n = 8
    for k in range(6):
        z0, z1 = ht * k / 6.0, ht * (k + 1) / 6.0; l0, l1 = lean * (k / 6.0) ** 1.5, lean * ((k + 1) / 6.0) ** 1.5
        r0, r1 = 0.30 - 0.025 * k, 0.30 - 0.025 * (k + 1)
        for j in range(n):
            a0, a1 = 2 * math.pi * j / n, 2 * math.pi * (j + 1) / n
            f.poly([(x + l0 + r0 * math.cos(a0), y + r0 * math.sin(a0), z0), (x + l0 + r0 * math.cos(a1), y + r0 * math.sin(a1), z0),
                    (x + l1 + r1 * math.cos(a1), y + r1 * math.sin(a1), z1), (x + l1 + r1 * math.cos(a0), y + r1 * math.sin(a0), z1)], WOOD, tile=1.0,
                   hint=(math.cos((a0 + a1) / 2), math.sin((a0 + a1) / 2), 0.0))
    cx, cz = x + lean, ht
    for j in range(13):
        ang = 2 * math.pi * j / 13 + rr.random() * 0.3; ca, sa = math.cos(ang), math.sin(ang); ln = 3.4 + rr.random() * 1.2; wd = 0.75
        up0 = 0.4 + rr.random() * 0.5
        pts = []
        for k in range(5):   # frond arc: rises then droops
            t = k / 4.0; rr_ = ln * t; zz = cz + up0 * 4 * t * (1 - t) * 1.2 + 0.2 - 1.6 * t * t
            pts.append((cx + ca * rr_, y + sa * rr_, zz))
        for k in range(4):
            p, q = pts[k], pts[k + 1]; sx, sy = -sa * wd * (1 - 0.35 * k / 4), ca * wd * (1 - 0.35 * k / 4); sx2, sy2 = -sa * wd * (1 - 0.35 * (k + 1) / 4), ca * wd * (1 - 0.35 * (k + 1) / 4)
            f.poly([(p[0] - sx, p[1] - sy, p[2]), (p[0] + sx, p[1] + sy, p[2]), (q[0] + sx2, q[1] + sy2, q[2]), (q[0] - sx2, q[1] - sy2, q[2])], FROND,
                   uvs=[(0, 1 - k / 4), (1, 1 - k / 4), (1, 1 - (k + 1) / 4), (0, 1 - (k + 1) / 4)], hint=(0, 0, 1))
    f.cyl(cx, y, 0.34, cz - 0.4, cz + 0.15, WOOD, 8, tile=1.0)

def tree(f, x, y, ht=7.0, spread=4.0, seed=0):
    """A shade-tree canopy: a brown trunk and a lumpy cluster of leaf blobs."""
    rr = random.Random(seed)
    f.cyl(x, y, 0.28, 0, ht * 0.55, WOOD, 8, r1=0.16, tile=1.0)
    for k in range(5):
        a_ = rr.random() * 6.28; d = spread * 0.45 * rr.random(); cx, cy = x + d * math.cos(a_), y + d * math.sin(a_)
        cz = ht * 0.65 + rr.random() * ht * 0.25; r = spread * (0.5 + rr.random() * 0.25)
        blob(f, cx, cy, cz, r, r * 0.72, CANOPY, rr)

def blob(f, cx, cy, cz, rx, rz, mat, rr, sub=2):
    import bmesh as _bm
    bm = _bm.new(); _bm.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
    for v in bm.verts:
        k = 1 + rr.uniform(-0.12, 0.12); v.co.x *= rx * k; v.co.y *= rx * k; v.co.z *= rz * k
    for face in bm.faces:
        vs = [v.co for v in face.verts]
        f.poly([(cx + p.x, cy + p.y, cz + p.z) for p in vs], mat, hint=(face.normal.x, face.normal.y, face.normal.z), tile=3.0)
    bm.free()

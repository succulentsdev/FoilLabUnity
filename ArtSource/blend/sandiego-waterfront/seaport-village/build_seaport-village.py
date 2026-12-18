"""Seaport Village (San Diego) as a hand-modelled Blender asset. Run:
D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P ArtSource/blend/sandiego-waterfront/seaport-village/build_seaport-village.py [-- preview]
Contents: the long arcaded restaurant, campanile, two-storey hall, Dutch house, shops, dark-clapboard cottages, carousel, boardwalk and seawall rail
(the old 'Seaport Village' hero); the five East Shops; Edgewater Grill (the Pier Cafe on its pier) + Shorebird hall; the Seaport Village Deli cottage."""
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE); sys.path.insert(0, os.path.dirname(HERE))
import bpy
from sd_common import *
from sv_kit import *
from sv_arch import *

PREV = "preview" in sys.argv
REPL = ["Seaport Village", "Seaport Village East Shops", "Edgewater Grill and Shorebird", "HL 31802638 Seaport Village Deli"]
A0 = Anchor(32.70866, -117.17007)
rr = random.Random(21)

def hero_ll(x, y, lat0, lon0, heading):
    h = math.radians(heading); an = Anchor(lat0, lon0)
    e = math.sin(h) * x + math.sin(h - math.pi / 2) * y; n = math.cos(h) * x + math.cos(h - math.pi / 2) * y
    return an.latlon(e, n)

SV = (32.708657, -117.170075, 125.0)
def sv_g(x, y):
    w, g = dem(*hero_ll(x, y, *SV)); return g
def sv_wet(x, y):
    return dem(*hero_ll(x, y, *SV))[0]

b = Acc("sv_buildings", bevel=0.05); s = Acc("sv_site", bevel=0.03); f = Acc("sv_foliage", bevel=0, smooth=True)

def frame_hero(lat, lon, heading):
    ox, oy = A0.xy(lat, lon)
    for acc in (b, s, f): acc.push(90.0 - heading, ox, oy)
def unframe():
    for acc in (b, s, f): acc.pop()
def at_ground(g):
    for acc in (b, s, f): acc.push(0, 0, 0, g)
def off_ground():
    for acc in (b, s, f): acc.pop()


# ============================== hero 'Seaport Village' ===========================================================================================
def bA():
    x0, x1, y0, y1, H = -108, -72, -9, 3, 4.6
    R = rect_ring(x0, x1, y0, y1); W = WF(R[0], R[1]); hs = []; bs = bays(W.L, 9, 0.9, 1.4)
    for (u0, u1) in bs: hs.append(arch_open(b, W, u0, u1, 0.0, 3.5, 1.3, 1.9))
    wall(b, W, -1.5, H, STUCCO, hs)
    for i in range(len(bs) - 1):   # proud pilasters between the arches, with a stone cap
        ua, ub = bs[i][1] + 0.12, bs[i + 1][0] - 0.12
        W.box(b, ua, ub, -1.0, H - 0.5, 0, 0.22, STUCCO)
        W.box(b, ua - 0.05, ub + 0.05, H - 0.85, H - 0.5, 0, 0.3, TRIM)
    W.box(b, 0, W.L, H - 0.5, H - 0.08, 0, 0.3, TRIM)       # cornice band
    for i, (u0, u1) in enumerate(bs):   # hanging lanterns inside the arcade
        b.cyl(*W.P((u0 + u1) / 2, 0, -0.9)[:2], 0.12, 2.5, 3.0, mflat("lamp_glass", (232, 220, 170), 0.3), 6)
    We = WF(R[1], R[2]); hE = [window(b, We, u0, u1, 1.0, 3.0, shut=SHUT) for (u0, u1) in bays(We.L, 2, 2.5, 3.0)]
    wall(b, We, -1.5, H, STUCCO, hE)
    Wn = WF(R[2], R[3]); wall(b, Wn, -1.5, H, STUCCO, [window(b, Wn, u0, u1, 1.0, 3.0) for (u0, u1) in bays(Wn.L, 7, 2.0, 2.4)])
    Ww = WF(R[3], R[0]); wall(b, Ww, -1.5, H, STUCCO, [window(b, Ww, u0, u1, 1.0, 3.0, shut=SHUT) for (u0, u1) in bays(Ww.L, 2, 2.5, 3.0)])
    hip(b, x0, x1, y0, y1, H, 7.9, 0.55)
    chimney(b, -90, -3.4, 6.0, 9.4)

def bB():
    x0, x1, y0, y1 = -69, -62, -6, 1; H = 13.5
    R = rect_ring(x0, x1, y0, y1)
    for i in range(4):
        W = WF(R[i], R[(i + 1) % 4]); hs = [arch_open(b, W, u0, u1, 9.2, 12.4, 1.0, 0.7, INTERIOR) for (u0, u1) in bays(W.L, 2, 1.0, 1.2)]
        if i == 0: hs += [window(b, W, 2.9, 4.1, 3.5, 6.2, shut=SHUT, mull=0)]
        wall(b, W, -1.5, H, STUCCO, hs)
        W.box(b, -0.1, W.L + 0.1, 8.5, 8.9, -0.0, 0.24, TRIM); W.box(b, -0.1, W.L + 0.1, H - 0.55, H, 0, 0.32, TRIM)
        W.box(b, 0.0, 0.55, -1.0, H - 0.55, 0, 0.1, WHITE); W.box(b, W.L - 0.55, W.L, -1.0, H - 0.55, 0, 0.1, WHITE)
    b.pyramid(ngon(-65.5, -2.5, 0, 4)[:0] or [(x0 - 0.7, y0 - 0.7), (x1 + 0.7, y0 - 0.7), (x1 + 0.7, y1 + 0.7), (x0 - 0.7, y1 + 0.7)], H, (-65.5, -2.5, 18.2), TILE)
    b.box(x0 - 0.7, x1 + 0.7, y0 - 0.7, y1 + 0.7, H - 0.3, H + 0.02, STUCCO, top=False)
    b.beam((-65.5, -2.5, 18.1), (-65.5, -2.5, 20.8), 0.12, 0.12, METAL); b.cyl(-65.5, -2.5, 0.22, 18.0, 18.5, PAINT_Y, 8, r1=0.1)
    for sg in (-1, 1):   # the bell, seen in the bay-side belfry
        pass

def bC():
    x0, x1, y0, y1 = -58, -22, -8, 4; H = 8.0; zf = 4.3
    R = rect_ring(x0, x1, y0, y1); W = WF(R[0], R[1]); hs = []
    for (u0, u1) in bays(W.L, 8, 1.0, 1.0): hs.append(shopfront(b, W, u0, u1, 0.3, 3.5, 0.5))
    for (u0, u1) in bays(W.L, 9, 1.0, 2.0): hs.append(window(b, W, u0, u1, 5.1, 7.1, shut=SHUT if True else None))
    wall(b, W, -1.5, H, STUCCO, hs)
    W.box(b, -0.1, W.L + 0.1, zf - 0.2, zf + 0.15, 0, 0.18, TRIM)         # string course at the floor line
    balcony(b, W, -1.0, W.L + 1.0, zf + 0.15, 1.6, 4.0, WOOD, True, 0.0)
    for (xa, wd, g) in ((-54.0, 2.6, AWN), (-45.5, 3.0, PAINT_B), (-36.0, 2.4, AWN), (-27.5, 2.8, PAINT_R)):   # hanging shop signs under the balcony
        u = xa - x0; W.box(b, u, u + wd, 2.9, 3.6, 1.3, 1.38, g); W.box(b, u + 0.2, u + 0.26, 3.6, 4.0, 1.32, 1.36, METAL); W.box(b, u + wd - 0.26, u + wd - 0.2, 3.6, 4.0, 1.32, 1.36, METAL)
    We = WF(R[1], R[2]); wall(b, We, -1.5, H, STUCCO, [window(b, We, 2.8, 4.2, 1.0, 3.2, shut=SHUT), window(b, We, 7.0, 8.4, 1.0, 3.2, shut=SHUT), window(b, We, 2.8, 4.2, 5.2, 7.0), window(b, We, 7.0, 8.4, 5.2, 7.0)])
    Ww = WF(R[3], R[0]); wall(b, Ww, -1.5, H, STUCCO, [window(b, Ww, 2.8, 4.2, 5.2, 7.0), window(b, Ww, 7.0, 8.4, 5.2, 7.0)])
    Wn = WF(R[2], R[3]); wall(b, Wn, -1.5, H, STUCCO)
    hip(b, x0, x1, y0, y1, H, 12.4, 0.8)
    chimney(b, -45.0, -3.0, 8.0, 13.4, 1.4, 1.4)
    for xd in (-50.0, -36.0):   # two hip dormers worth of attic vents
        pass

def bD():
    x0, x1, y0, y1, H, Z = -14, 4, -5, 3, 5.4, 10.4
    R = rect_ring(x0, x1, y0, y1); W = WF(R[0], R[1])
    hs = [shopfront(b, W, u0, u1, 0.4, 3.2, 0.45) for (u0, u1) in bays(W.L, 4, 1.4, 1.5)]
    wall(b, W, -1.5, H, STUCCO, hs)
    for (u0, u1) in bays(W.L, 4, 1.4, 1.5): shutters(b, W, u0, u1, 0.4, 3.2, SHUT)
    We = WF(R[1], R[2]); wall(b, We, -1.5, H, STUCCO, [window(b, We, u0, u1, 1.0, 3.4, shut=SHUT) for (u0, u1) in bays(We.L, 2, 1.4, 1.5)])
    Wn = WF(R[2], R[3]); wall(b, Wn, -1.5, H, STUCCO)
    Ww = WF(R[3], R[0]); wall(b, Ww, -1.5, H, STUCCO, [window(b, Ww, u0, u1, 1.0, 3.4, shut=SHUT) for (u0, u1) in bays(Ww.L, 2, 1.4, 1.5)])
    gable(b, x0, x1, y0, y1, H, Z, "x", STUCCO, TILE, STUCCO, 0.6, 0.15, ends=(False, True))
    # the stepped (crow-step) west gable
    cy = -1.0
    # left goes up to (cy, H+5); mirror to the right
    left = [(-5.0, H - 0.3)] + [(-5.0, H + 1.25)] + [pt for k in range(4) for pt in ((-5.0 + k, H + 1.25 * (k + 1)), (-4.0 + k, H + 1.25 * (k + 1)))]
    full = left + [(cy + (cy - p[0]), p[1]) for p in reversed(left[1:-1])] + [(3.0, H - 0.3)]
    xw0, xw1 = x0 - 0.3, x0 + 0.15
    # silhouette in (y, z) extruded in x
    outline = full
    def P(xx, yy, zz): return (xx, yy, zz)
    cen = (0.5 * (xw0 + xw1), cy, H + 1)
    b.tess([(p[0], p[1]) for p in outline], [], lambda yv, zv: (xw0, yv, zv), STUCCO, (-1, 0, 0), uv=lambda yv, zv: (yv / 2, zv / 2))
    b.tess([(p[0], p[1]) for p in outline], [], lambda yv, zv: (xw1, yv, zv), STUCCO, (1, 0, 0), uv=lambda yv, zv: (yv / 2, zv / 2))
    for i in range(len(outline)):
        p, q = outline[i], outline[(i + 1) % len(outline)]
        b.poly([(xw0, p[0], p[1]), (xw1, p[0], p[1]), (xw1, q[0], q[1]), (xw0, q[0], q[1])], STUCCO, hint=(0, (p[0] + q[0]) / 2 - cy, ((p[1] + q[1]) / 2 - (H + 2)) * 0.2))
    # coping on the steps
    for k in range(4):
        b.box(xw0 - 0.06, xw1 + 0.06, -5.0 + k - 0.05, -4.0 + k + 0.0 + 0.05, H + 1.25 * (k + 1) - 0.02, H + 1.25 * (k + 1) + 0.1, TRIM)
        b.box(xw0 - 0.06, xw1 + 0.06, cy + (cy - (-4.0 + k)) - 0.05, cy + (cy - (-5.0 + k)) + 0.05, H + 1.25 * (k + 1) - 0.02, H + 1.25 * (k + 1) + 0.1, TRIM)
    Ww = WF(R[3], R[0])
    for tc in (-8.5, -1.5): dormer(b, tc, -4.3, Z, H, y0 - 0.6, -1.0, 1.1, 1.7, 1.0, STUCCO, TILE, -1)
    chimney(b, -6.0, -1.6, 9.0, 12.4)
    awning(b, W, 1.0, W.L - 1.0, 3.7, 1.3, 0.75)

def bE():
    x0, x1, y0, y1, H = 8, 22, -6, 2, 3.8
    R = rect_ring(x0, x1, y0, y1); W = WF(R[0], R[1])
    bs = bays(W.L, 3, 1.0, 1.4)
    wall(b, W, -1.5, H, SALMON, [window(b, W, u0, u1, 0.6, 3.0, shut=SHUTB) for (u0, u1) in bs])
    for (u0, u1) in bs: awning(b, W, u0 - 0.2, u1 + 0.2, 3.3, 1.2, 0.6)
    We = WF(R[1], R[2]); wall(b, We, -1.5, H, SALMON)
    wall(b, WF(R[2], R[3]), -1.5, H, SALMON); wall(b, WF(R[3], R[0]), -1.5, H, SALMON)
    hip(b, x0, x1, y0, y1, H, 6.4, 0.6); chimney(b, 14.0, -3.0, 5.0, 7.8)
    for (xa, xb, ya, yb, zh, m) in ((-98, -82, 6, 16, 3.9, PEACH), (-30, -12, 9, 18, 4.2, STUCCO), (4, 22, 8, 17, 3.8, SALMON)):
        Rr = rect_ring(xa, xb, ya, yb)
        for i in range(4):
            Wi = WF(Rr[i], Rr[(i + 1) % 4]); wall(b, Wi, -1.5, zh, m, [window(b, Wi, u0, u1, 0.8, 2.8, shut=SHUTB) for (u0, u1) in bays(Wi.L, max(1, int(Wi.L // 5)), 1.5, 2.0)] if i == 0 else [])
        hip(b, xa, xb, ya, yb, zh, zh + 2.7, 0.55)

def bF():
    x0, x1, y0, y1, H = 28, 58, -9, 5, 5.4
    R = rect_ring(x0, x1, y0, y1); W = WF(R[0], R[1])
    hs = [window(b, W, u0, u1, 1.0, 3.8, d=0.3, mull=1, shut=None) for (u0, u1) in bays(W.L, 7, 1.6, 2.6)]
    wall(b, W, -1.5, H, CLN, hs, rev_mat=TRIM)
    for (u0, u1) in bays(W.L, 7, 1.6, 2.6): shutters(b, W, u0, u1, 1.0, 3.8, TRIM, slats=6)
    for i in range(1, 4):
        Wi = WF(R[i], R[(i + 1) % 4]); wall(b, Wi, -1.5, H, CLN, [window(b, Wi, u0, u1, 1.0, 3.8) for (u0, u1) in bays(Wi.L, max(1, int(Wi.L // 6)), 3.0, 2.4)] if i in (1, 3) else [])
    hip(b, x0, x1, y0, y1, H, 9.4, 0.9, TILE, CLN)
    # cupola: a square lantern with louvres and a tile pyramid
    cx, cy = 43.0, -2.0
    b.box(cx - 1.1, cx + 1.1, cy - 1.1, cy + 1.1, 9.0, 11.2, CLN, top=False)
    for sg in (-1, 1):
        for k in range(5):
            zz = 9.6 + 0.4 * k
            b.box(cx - 0.7, cx + 0.7, cy + sg * 1.1 - 0.0, cy + sg * 1.14 + 0.0, zz, zz + 0.12, TRIM, top=False)
    b.box(cx - 1.25, cx + 1.25, cy - 1.25, cy + 1.25, 11.1, 11.35, TRIM)
    b.pyramid([(cx - 1.4, cy - 1.4), (cx + 1.4, cy - 1.4), (cx + 1.4, cy + 1.4), (cx - 1.4, cy + 1.4)], 11.35, (cx, cy, 12.9), TILE)
    b.beam((cx, cy, 12.8), (cx, cy, 14.0), 0.08, 0.08, METAL)
    # wrap veranda on the bay side: shed roof on posts, rail and deck
    shed(b, x0 - 1.2, x1 + 1.2, y0, y0 - 2.4, 4.25, 3.55, TILE)
    for k in range(10):
        xx = x0 - 0.8 + k * (30.8 / 9.0); b.box(xx - 0.1, xx + 0.1, y0 - 2.3, y0 - 2.1, -0.1, 3.5, WOOD)
    b.poly([(x0 - 1.2, y0 - 2.4, 0.02), (x1 + 1.2, y0 - 2.4, 0.02), (x1 + 1.2, y0, 0.02), (x0 - 1.2, y0, 0.02)][::-1], DECK, hint=(0, 0, 1))
    rail(b, WF((x0 - 1.2, y0 - 2.4), (x1 + 1.2, y0 - 2.4)), 0, 0, 0, 0) if False else None
    Wv = WF((x1 + 1.2, y0 - 2.3), (x0 - 1.2, y0 - 2.3)); rail(b, WF((x0 - 1.0, y0 - 2.2), (x1 + 1.0, y0 - 2.2)), 0.0, x1 - x0 + 2.0, 0.0, 0.0, 0.95)
    for (xa, xb, ya_, yb_, zh) in ((58, 70, -6, 3, 3.8), (76, 92, -5, 3, 3.8)):
        Rr = rect_ring(xa, xb, ya_, yb_)
        for i in range(4):
            Wi = WF(Rr[i], Rr[(i + 1) % 4]); n = max(1, int(Wi.L // 4.5)) if i in (0, 2) else 1
            wall(b, Wi, -1.5, zh, CLN, [window(b, Wi, u0, u1, 0.9, 2.9, shut=TRIM) for (u0, u1) in bays(Wi.L, n, 1.4, 1.6)] if i in (0, 1, 3) else [])
        gable(b, xa, xb, ya_, yb_, zh, 6.6 if xa == 58 else 7.0, "x", CLN, TILE, CLN, 0.6, 0.4)
        W0 = WF(Rr[0], Rr[1]); awning(b, W0, 1.0, W0.L - 1.0, 3.3, 1.1, 0.6, PAINT_B if xa == 58 else AWN)

def carousel(cx=15.0, cy=-14.5):
    R = 4.6; ring = ngon(cx, cy, R, 8, math.pi / 8)
    b.cyl(cx, cy, R * 1.13, -0.4, 0.35, CONC, 8, rot=math.pi / 8); b.cyl(cx, cy, R, 0.35, 0.55, STUCCO, 8, rot=math.pi / 8)
    b.cyl(cx, cy, 0.5, 0.55, 4.0, PAINT_Y, 8, tile=1.0)
    for p in ring: b.cyl(p[0], p[1], 0.1, 0.55, 4.0, WOOD, 6, tile=1.0)
    for i in range(8):
        pa, pb = ring[i], ring[(i + 1) % 8]; top = [ngon(cx, cy, R + 0.5, 8, math.pi / 8)[i], ngon(cx, cy, R + 0.5, 8, math.pi / 8)[(i + 1) % 8]]
        mt = PAINT_R if i % 2 == 0 else TRIM
        b.poly([(top[0][0], top[0][1], 4.0), (top[1][0], top[1][1], 4.0), (cx, cy, 6.3)], mt, hint=((top[0][0] + top[1][0]) / 2 - cx, (top[0][1] + top[1][1]) / 2 - cy, 1))
        b.poly([(top[0][0], top[0][1], 4.0), (top[1][0], top[1][1], 4.0), (top[1][0], top[1][1], 3.5), (top[0][0], top[0][1], 3.5)], PAINT_Y if i % 2 == 0 else PAINT_R, hint=((top[0][0] + top[1][0]) / 2 - cx, (top[0][1] + top[1][1]) / 2 - cy, 0))
    b.beam((cx, cy, 6.2), (cx, cy, 7.4), 0.1, 0.1, PAINT_Y); b.cyl(cx, cy, 0.2, 6.2, 6.5, PAINT_Y, 8)
    for i in range(0, 8, 2):
        q = ngon(cx, cy, R * 0.62, 4, math.pi / 4)[i // 2]
        b.obox(q[0], q[1], i * 0.4, 0.55, 0.13, 0.7, 1.9, PAINT_R if i % 4 == 0 else PAINT_B)

def sv_site():
    # shore edge: for each x, scan seaward (-y) from the building line to where the DEM turns to water
    xs = [-112 + 4.0 * i for i in range(57)]; edge = []
    for x in xs:
        y = -9.5
        while y > -45 and not sv_wet(x, y - 0.5): y -= 0.5
        edge.append(max(y, -30.0))
    # paver promenade: conforming strip between the shop line and the shore edge
    for i in range(len(xs) - 1):
        ya_ = -9.6
        for x0_, e0, x1_, e1 in ((xs[i], edge[i], xs[i + 1], edge[i + 1]),):
            ye0, ye1 = e0 + 0.35, e1 + 0.35
            n = 3
            for j in range(n):
                ta, tb = j / n, (j + 1) / n
                pts = []
                for (xx, yy) in ((x0_, ya_ + (ye0 - ya_) * ta), (x1_, ya_ + (ye1 - ya_) * ta), (x1_, ya_ + (ye1 - ya_) * tb), (x0_, ya_ + (ye0 - ya_) * tb)):
                    pts.append((xx, yy, sv_g(xx, yy) + 0.07))
                s.poly(pts, PAVER, hint=(0, 0, 1), uvs=[(p[0] / 4.0, p[1] / 4.0) for p in pts])
    # seawall cap lip + metal rail on the shore edge
    for i in range(len(xs) - 1):
        a_ = (xs[i], edge[i] + 0.2); b_ = (xs[i + 1], edge[i + 1] + 0.2)
        za, zb = sv_g(*a_) + 0.08, sv_g(*b_) + 0.08
        s.beam((a_[0], a_[1], za + 0.04), (b_[0], b_[1], zb + 0.04), 0.5, 0.16, CONC, tile=2.0)
        s.poly([(a_[0], a_[1] - 0.05, za + 0.04), (a_[0], a_[1] - 0.05, -1.2), (b_[0], b_[1] - 0.05, -1.2), (b_[0], b_[1] - 0.05, zb + 0.04)], CONC, hint=(0, -1, 0),
               uvs=[(0, za / 3), (0, -1.2 / 3), (4 / 3, -1.2 / 3), (4 / 3, zb / 3)])
        s.beam((a_[0], a_[1], za + 1.15), (b_[0], b_[1], zb + 1.15), 0.06, 0.06, METAL, tile=1.0)
        s.beam((a_[0], a_[1], za + 0.7), (b_[0], b_[1], zb + 0.7), 0.04, 0.04, METAL, tile=1.0)
        s.beam((a_[0], a_[1], za + 0.28), (b_[0], b_[1], zb + 0.28), 0.04, 0.04, METAL, tile=1.0)
        s.beam((a_[0], a_[1], za + 0.1), (a_[0], a_[1], za + 1.15), 0.07, 0.07, METAL, tile=1.0)
    return xs, edge

def sv_props(xs, edge):
    def ey(x):
        i = max(0, min(len(xs) - 2, int((x + 112) // 4.0))); t = (x - xs[i]) / 4.0; return edge[i] + (edge[i + 1] - edge[i]) * t
    for x in (-106, -92, -76, -52, -34, -16, 2, 25, 46, 62, 80):
        g = sv_g(x, -12.5)
        s.push(0, 0, 0, g); lamp(s, x, -12.5 if x != 25 else -11.0); s.pop()
    for k, (x, ht, ln) in enumerate(((-104, 8.4, 0.5), (-84, 7.2, -0.4), (-64.5, 9.0, 0.3), (-20, 8.0, -0.3), (-4, 9.2, 0.4), (-10, 7.6, 0.0), (27, 8.5, 0.4), (63, 7.0, -0.4), (74, 9.4, 0.3))):
        y = -13 - 1.5 * rr.random(); f.push(0, 0, 0, sv_g(x, y)); palm(f, x, y, ht, ln, k); f.pop()
    for x, y in ((-101, -11.8), (-79, -11.4), (-60, -11.6), (-17, -11.5), (6, -11.4), (25, -12.8), (60, -9.6), (74, -9.0), (92, -9.0)):
        s.push(0, 0, 0, sv_g(x, y)); barrel(s, x, y); s.pop()
    for x in (-86, -66, -43, -6, 32, 52):
        y = -13.8; s.push(0, 0, 0, sv_g(x, y)); s.box(x - 3, x + 3, y - 0.3, y + 0.3, 0, 0.55, CONC); s.box(x - 3.05, x + 3.05, y - 0.35, y + 0.35, 0.55, 0.65, CONC); s.pop()
    for x, y in ((-90, -17), (-47, -17), (-30, -16), (-8, -15), (36, -16), (48, -17)):
        s.push(0, 0, 0, sv_g(x, y)); umbrella(s, x, y, 1.5, 2.5); s.pop()
    for x, y, sd in ((-100, -20, 1), (-70, -20, 2), (-24, -18, 3), (66, -19, 4)):
        f.push(0, 0, 0, sv_g(x, y)); tree(f, x, y, 6.5, 4.4, sd); f.pop()
    for x, y in ((-114, 2), (-112, -10), (96, 0), (-120, 8)):
        f.push(0, 0, 0, sv_g(x, y)); tree(f, x, y, 7.5, 4.8, int(abs(x))); f.pop()


# ============================== cottages (East Shops, Deli, Edgewater parts) ===================================================================
def cottage(hl, hw, H, kind="hip", wall_m=STUCCO, roof_h=3.2, sea=(0, -1), shutter=SHUT, two=None, awn=True, seed=0, ground_front=True):
    """A Mission-style shop in a local frame (centre 0,0): bay-side (sea = unit vector) edges get the full facade; two storeys when H > 6."""
    r_ = random.Random(seed); two = H > 6.5 if two is None else two
    R = rect_ring(-hl, hl, -hw, hw); zf = H * 0.48 if two else 0
    for i in range(4):
        W = WF(R[i], R[(i + 1) % 4]); front = (W.n[0] * sea[0] + W.n[1] * sea[1]) > 0.5; side = (W.n[0] * sea[0] + W.n[1] * sea[1]) > -0.5
        hs = []
        if front and ground_front:
            if two:
                hs += [shopfront(b, W, u0, u1, 0.3, zf - 0.8, 0.45) for (u0, u1) in bays(W.L, max(2, int(W.L // 4.4)), 1.0, 0.9)]
                nw = max(2, int(W.L // 3.4)); ups = bays(W.L, nw, 1.2, 1.4)
                hs += [window(b, W, u0, u1, zf + 0.9, H - 0.8, shut=shutter) for (u0, u1) in ups]
            else:
                hs += [window(b, W, u0, u1, 0.8, H - 1.0, shut=shutter if k % 2 else None) for k, (u0, u1) in enumerate(bays(W.L, max(2, int(W.L // 4.0)), 1.2, 1.4))]
        elif side:
            hs += [window(b, W, u0, u1, 0.9 if not two else zf + 0.9, (H - 0.8) if two else H - 1.0, shut=shutter) for (u0, u1) in bays(W.L, max(1, int(W.L // 7)), 2.0, 2.0)]
        wall(b, W, -1.5, H, wall_m, hs)
        if front and two: balcony(b, W, 0.6, W.L - 0.6, zf, 1.3, 3.8, WOOD, True, 0.0, 0.95)
        elif front and awn: [awning(b, W, u0 - 0.2, u1 + 0.2, H - 0.7, 1.1, 0.6) for (u0, u1) in bays(W.L, max(2, int(W.L // 4.0)), 1.2, 1.4)]
    if kind == "hip": hip(b, -hl, hl, -hw, hw, H, H + roof_h, 0.7)
    else: gable(b, -hl, hl, -hw, hw, H, H + roof_h, "x" if hl >= hw else "y", wall_m, TILE, STUCCO, 0.7, 0.4)
    chimney(b, hl * 0.3, hw * 0.2, H, H + roof_h + 1.4)

SPE = {"lat": 32.708819, "lon": -117.168323, "parts": [((-17.6, -20.2, 19.4, 10.2, 0.8), 8.6), ((-59.2, -13.0, 14.6, 12.3, 90.0), 8.0), ((5.0, 8.9, 27.4, 12.5, 113.4), 9.4)]}
SPE_BAY = 199

def east_shops():
    frame_hero(SPE["lat"], SPE["lon"], 90.0)
    for k, ((cx, cy, hl, hw, ang), H) in enumerate(SPE["parts"]):
        hl_, hw_ = min(hl, 14.0), min(hw, 9.0)
        g = dem(*hero_ll(cx, cy, SPE["lat"], SPE["lon"], 90.0))[1]
        for acc in (b, s, f): acc.push(ang, cx, cy, g)
        # sea direction in this rect frame: the bay bearing 199 deg (compass) -> math angle 251
        sa = math.radians(251 - ang); sea = (math.cos(sa), math.sin(sa))
        cottage(hl_, hw_, H, "hip" if k % 2 == 0 else "gable", STUCCO if k != 1 else PEACH, 3.4, sea, SHUT, seed=k)
        for acc in (b, s, f): acc.pop()
    unframe()

def deli():
    lat, lon, hd = 32.7091262, -117.1717846, 137.9
    frame_hero(lat, lon, hd)
    g = dem(lat, lon)[1]
    for acc in (b, s, f): acc.push(0, 0, 0, g)
    cottage(7.2, 5.0, 5.0, "hip", WHITE, 2.8, (0.0, -1.0), SHUTB, two=False, seed=9)
    for acc in (b, s, f): acc.pop()
    unframe()

def edgewater():
    lat, lon = 32.708826, -117.171636
    frame_hero(lat, lon, 90.0)
    deck = 3.0
    ring0 = [(24.1, 17.8), (28.6, 17.8), (28.6, 8.3), (29.6, 8.3), (29.6, 4.3), (32.6, 4.8), (32.6, 1.3), (36.1, -1.3), (43.2, -1.8), (43.7, -8.3), (41.2, -8.3), (41.2, -9.8), (48.2, -9.8), (48.2, -25.8), (32.6, -25.8), (32.6, -21.8), (29.1, -21.8), (29.1, -18.3), (22.1, -18.3), (22.1, -14.8), (18.1, -10.8), (15.1, -10.8), (15.1, -3.3), (11.0, -3.3), (11.0, 0.3), (7.5, 0.3), (7.5, 15.3), (14.6, 15.3), (14.6, 18.8), (24.1, 18.8)]
    ring1 = [(-29.6, 21.3), (-29.1, 23.3), (-27.1, 23.3), (-27.1, 16.3), (-28.6, 16.3), (-27.6, 14.8), (-28.6, 12.8), (-33.1, 12.8), (-35.6, 10.8), (-47.7, 10.8), (-48.2, 18.8), (-47.2, 18.3), (-47.2, 25.3), (-39.1, 25.8), (-39.1, 21.3)]
    for ring in (ring0, ring1):   # the pier: concrete fascia, plank top, timber piles
        rg = ccw(ring)
        b.prism(rg, deck - 0.9, deck, WOOD, top=False)
        b.tess(rg, [], lambda x, y: (x, y, deck), DECK, (0, 0, 1), uv=lambda x, y: (x / 2.0, y / 2.0))
        for i in range(len(rg)):
            p, q = rg[i], rg[(i + 1) % len(rg)]; L_ = math.hypot(q[0] - p[0], q[1] - p[1]); n_ = max(1, int(L_ // 2.6))
            for k in range(n_):
                t = k / n_; x_, y_ = p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t
                b.cyl(x_, y_, 0.2, -3.0, deck - 0.85, WOOD, 6, tile=1.0)
    # the Pier Cafe style two-storey dark-shingle restaurant on the pier: hip roof + cupola, wrap balcony
    for acc in (b, s, f): acc.push(126.6, 28.2, -5.0, deck)
    hl, hw, H = 11.0, 7.5, 7.4
    R = rect_ring(-hl, hl, -hw, hw); sea = (math.cos(math.radians(226 - 126.6)), math.sin(math.radians(226 - 126.6)))
    for i in range(4):
        W = WF(R[i], R[(i + 1) % 4]); fr = (W.n[0] * sea[0] + W.n[1] * sea[1]) > 0.3
        hs = [window(b, W, u0, u1, 0.9, 3.0, shut=SHUTB) for (u0, u1) in bays(W.L, max(2, int(W.L // 3.2)), 1.2, 1.2)] + [window(b, W, u0, u1, 4.6, 6.4, shut=SHUTB) for (u0, u1) in bays(W.L, max(2, int(W.L // 3.2)), 1.2, 1.2)]
        wall(b, W, -0.5, H, SHB, hs, rev_mat=TRIM)
        if fr: balcony(b, W, -0.6, W.L + 0.6, 3.7, 1.6, 4.0, WOOD, True, 0.0)
    hip(b, -hl, hl, -hw, hw, H, H + 3.6, 0.9, TILE, SHB)
    b.box(-1.2, 1.2, -1.2, 1.2, H + 2.0, H + 4.2, SHB, top=False); b.pyramid([(-1.5, -1.5), (1.5, -1.5), (1.5, 1.5), (-1.5, 1.5)], H + 4.2, (0, 0, H + 6.0), TILE)
    b.box(-0.9, 0.9, -0.9, 0.9, H + 2.6, H + 3.6, WHITE, top=False)
    for acc in (b, s, f): acc.pop()
    # Shorebird hall: gabled shingle shed
    for acc in (b, s, f): acc.push(0.0, -37.6, 18.3, deck)
    hl, hw, H = 7.0, 5.0, 4.8; R = rect_ring(-hl, hl, -hw, hw)
    for i in range(4):
        W = WF(R[i], R[(i + 1) % 4]); wall(b, W, -0.5, H, SHB, [window(b, W, u0, u1, 1.0, 3.2, shut=SHUTB) for (u0, u1) in bays(W.L, max(1, int(W.L // 4.0)), 1.2, 1.4)], rev_mat=TRIM)
    gable(b, -hl, hl, -hw, hw, H, H + 2.8, "x", SHB, TILE, SHB, 0.6, 0.4)
    for acc in (b, s, f): acc.pop()
    unframe()


# ============================== assemble ============================================================================================================
frame_hero(*SV)
for fn, (xc, yc) in ((bA, (-90, -3)), (bB, (-65.5, -2.5)), (bC, (-40, -2)), (bD, (-5, -1)), (bE, (15, -2)), (bF, (50, -2))):
    at_ground(sv_g(xc, yc)); fn(); off_ground()
at_ground(sv_g(15, -14.5)); carousel(); off_ground()
xs, edge = sv_site(); sv_props(xs, edge)
unframe()
east_shops(); deli(); edgewater()

coll = bpy.context.scene.collection
objs = [b.build(coll), s.build(coll), f.build(coll)]
tris = 0
for o in objs:
    o.data.calc_loop_triangles(); tris += len(o.data.loop_triangles); print("OBJ", o.name, len(o.data.loop_triangles), "tris")
print("TOTAL tris", tris)
blend = os.path.join(HERE, "seaport-village.blend")
export("seaport-village", A0, REPL, objs, blend)
if PREV:
    OUTP = r"C:\Users\Grant\AppData\Local\Temp\claude\s\039730148563\scratchpad\blendassets\seaport-village"
    os.makedirs(OUTP, exist_ok=True)
    def H2(x, y): return hero_ll(x, y, *SV)
    sa = Anchor(SPE["lat"], SPE["lon"]); ea = Anchor(32.708826, -117.171636)
    def off(an, brg, d):
        t = math.radians(brg); return an.latlon(d * math.sin(t), d * math.cos(t))
    shots = {"p100_spe": (off(sa, 199, 100), (sa.lat, sa.lon), 3.0, 8.0), "p100_edge": (off(ea, 224, 100), (ea.lat, ea.lon), 3.0, 8.0),
             "p40_C": (H2(-40, -46), H2(-40, 0), 3.0, 5.0), "p40_B": (H2(-72, -44), H2(-68, 0), 3.0, 8.0), "p60_F": (H2(40, -62), H2(40, 0), 3.0, 5.0),
             "p100_west": (H2(-60, -105), H2(-60, 0), 3.0, 6.0), "p100_east": (H2(40, -105), H2(40, 0), 3.0, 6.0), "p100_mid": (H2(-20, -102), H2(0, 0), 3.0, 8.0), "p300": (H2(0, -300), H2(0, 0), 3.0, 8.0)}
    only = [a for a in sys.argv if a.startswith("shot=")]
    for k, (cam, look, ch, lh) in shots.items():
        if only and ("shot=" + k) not in only: continue
        preview(A0, cam, look, os.path.join(OUTP, k + ".png"), cam_h=ch, look_h=lh, res=(1600, 900))

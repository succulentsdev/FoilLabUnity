"""Rebuild the 18ft Skiff `Hull` from a lines table (idempotent).

blender -b <in.blend> -P edit_hull.py -- <out.blend>

Owns: Hull (collection `Hull`, child of EXPORT_HULL). Slots: Mat_Hull_Paint, Mat_Deck_NonSkid.
Frame: +X bow, +Y port, Z=0 static waterline, X in [-2.743, +2.743].
Build: PCHIP-interpolated lines table (keel, chine, gunwale, sheer, crown) -> station rings -> loft.
"""
import math
import os
import sys

import bmesh
import bpy
import numpy as np

OWNED = ("Hull", "CockpitFittings", "Foredeck")
LOA = 5.486
X_STERN, X_BOW = -LOA / 2, LOA / 2
N_STATIONS = 100
N_BOT, N_ARC, N_SIDE, N_DECK = 6, 5, 6, 7
SIDE_FLARE = math.radians(22.0)  # one flat flared panel, chine to gunwale
BOW_R = 0.035
BOW_RAKE = math.radians(3.5)  # keel->chine, chine->knuckle, knuckle->gunwale, gunwale->centreline
UP_FLARE = math.radians(8.0)  # upper topside flare from vertical
GUNWALE_R = 0.015
TRANSOM_R = 0.025
N_FWD_SPACING = 0.035
RAKE = math.radians(5.0)
KNUCKLE_FRAC = 0.33          # knuckle depth below gunwale as a fraction of (sheer - keel)

# ------------------------------------------------------------------ lines table
# x, keel z, chine half-breadth, chine z, gunwale half-breadth, sheer z, topside bulge (cross-section convexity)
LINES = np.array([
    # x      zk      (yc unused)  zc      yg      (zs unused)   zk keel z, zc chine z, yg gunwale half-breadth
    (-2.743, -0.085, 0, 0.080, 0.750, 0, 0),
    (-2.000, -0.108, 0, 0.085, 0.820, 0, 0),
    (-1.000, -0.122, 0, 0.100, 0.845, 0, 0),
    (-0.300, -0.124, 0, 0.140, 0.850, 0, 0),
    (0.300, -0.124, 0, 0.180, 0.845, 0, 0),
    (0.600, -0.124, 0, 0.215, 0.830, 0, 0),
    (1.000, -0.075, 0, 0.265, 0.800, 0, 0),
    (1.300, -0.020, 0, 0.310, 0.760, 0, 0),
    (1.600, 0.030, 0, 0.360, 0.705, 0, 0),
    (2.000, 0.075, 0, 0.430, 0.620, 0, 0),
    (2.400, 0.140, 0, 0.500, 0.470, 0, 0),
    (2.648, 0.120, 0, 0.545, 0.300, 0, 0),
    (2.708, 0.130, 0, 0.555, 0.200, 0, 0),
    (2.736, 0.142, 0, 0.562, 0.110, 0, 0),
    (2.743, 0.155, 0, 0.565, 0.075, 0, 0),
])
CROWN_X = (0.30, 1.30)   # foredeck crown ramps in between
CROWN_H = 0.005          # centreline crown above gunwale at full crown (~1 cm flat deck, Grant)
# Wedge side view (Grant 2026-12-18): keel is ONE straight line rising to the stem foot, deck is ONE straight line mast -> stem top.
KEEL_ZF = 0.155   # keel-line z at x = X_BOW (before the forefoot round)
KEEL_B = 0.059     # keel-line slope dz/dx
KEEL_ZMIN = -0.129  # keel depth floor (spec waterlineY 0.124)
FOREFOOT_R = 0.045       # side-view round where the keel meets the stem (never dips below the keel line)



def pchip(xs, ys, x):
    xs = np.asarray(xs, float)
    ys = np.asarray(ys, float)
    h = np.diff(xs)
    d = np.diff(ys) / h
    n = len(xs)
    m = np.zeros(n)
    for i in range(1, n - 1):
        if d[i - 1] * d[i] > 0:
            w1, w2 = 2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1]
            m[i] = (w1 + w2) / (w1 / d[i - 1] + w2 / d[i])

    def end(h0, h1, d0, d1):
        v = ((2 * h0 + h1) * d0 - h0 * d1) / (h0 + h1)
        if v * d0 <= 0:
            return 0.0
        if d0 * d1 <= 0 and abs(v) > 3 * abs(d0):
            return 3 * d0
        return v
    m[0] = end(h[0], h[1], d[0], d[1])
    m[-1] = end(h[-1], h[-2], d[-1], d[-2])
    x = min(max(x, xs[0]), xs[-1])
    i = min(max(int(np.searchsorted(xs, x)) - 1, 0), n - 2)
    t = (x - xs[i]) / h[i]
    h00, h10, h01, h11 = 2 * t**3 - 3 * t**2 + 1, t**3 - 2 * t**2 + t, -2 * t**3 + 3 * t**2, t**3 - t**2
    return h00 * ys[i] + h10 * h[i] * m[i] + h01 * ys[i + 1] + h11 * h[i] * m[i + 1]


def sstep(t):
    t = min(max(t, 0.0), 1.0)
    return t * t * (3 - 2 * t)


SHEER_PTS = ((-2.743, 0.36), (2.743, 0.64))   # ONE straight sheer/deck line transom -> stem top (Grant 2026-12-18; Honda outline)


_SM = {}


def _smoothed(k, sigma=0.10):
    if k not in _SM:
        g = np.arange(X_STERN, X_BOW + 1e-9, 0.005)
        v = np.array([pchip(LINES[:, 0], LINES[:, k], x) for x in g])
        n = int(3 * sigma / 0.005)
        w = np.exp(-0.5 * (np.arange(-n, n + 1) * 0.005 / sigma) ** 2)
        w /= w.sum()
        pad = np.concatenate([np.full(n, v[0]), v, np.full(n, v[-1])])
        _SM[k] = (g, np.convolve(pad, w, mode="valid"))
    return _SM[k]


def channel(k, x):
    if k in (3, 4):   # chine z and gunwale half-breadth: gaussian-faired (C2-ish) over ~0.1 m
        g, v = _smoothed(k)
        return float(np.interp(x, g, v))
    if k == 5:   # one straight line, transom to stem top
        return SHEER_PTS[0][1] + (SHEER_PTS[1][1] - SHEER_PTS[0][1]) * (x - SHEER_PTS[0][0]) / (SHEER_PTS[1][0] - SHEER_PTS[0][0])
    if k == 1:
        line = KEEL_ZF + KEEL_B * (x - X_BOW)
        z = 0.5 * ((line + KEEL_ZMIN) + math.sqrt((line - KEEL_ZMIN) ** 2 + 0.03 ** 2))   # straight, floored aft
        xc = X_BOW - FOREFOOT_R
        if x > xc:   # forefoot round: quarter circle rising from the keel line into the stem face, never below it
            d = min(x - xc, FOREFOOT_R)
            z += FOREFOOT_R - math.sqrt(max(FOREFOOT_R ** 2 - d * d, 0.0))
        return float(z)
    return float(pchip(LINES[:, 0], LINES[:, k], x))


SIDE_DECK_W = 0.22
FLOOR_DROP = 0.050


def deck_geom(x, yg):
    ws = min(SIDE_DECK_W, 0.45 * yg)
    return ws, yg - ws, min(0.06, 0.3 * (yg - ws))


def deck_profile(x, y, yg, zs):
    """Flat side deck flush with the gunwale, a short rounded step down to a flat cockpit floor aft,
    and a low (<=0.05 m) parabolic foredeck crown forward."""
    ws, ysd, tw = deck_geom(x, yg)
    k = sstep((x - CROWN_X[0]) / (CROWN_X[1] - CROWN_X[0]))
    t = min(max((ysd - y) / max(tw, 1e-6), 0.0), 1.0)
    d = 1.0 - sstep((x - 0.02) / 0.18)   # cockpit step exists aft of x=0.02, fully gone by x=0.20
    z = zs - FLOOR_DROP * d * sstep(t)
    if y < ysd:
        z += CROWN_H * k * (1 - sstep((x - 1.5) / 1.243)) * (1 - (y / max(ysd, 1e-6)) ** 2)
    return z


def half_ring(x):
    zk, zc, yg = channel(1, x), channel(3, x), channel(4, x)
    zs = channel(5, x)
    zc = min(zc, zs - 0.05)
    yc = max(yg - math.tan(SIDE_FLARE) * (zs - zc), 0.004)
    def lerp(a, b, t):
        return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t)
    K, C, G = (0.0, zk), (yc, zc), (yg, zs)
    len1, len_u = math.dist(K, C), math.dist(C, G)
    re = min(GUNWALE_R, 0.3 * yg, 0.4 * len_u)
    # chine radius: crisp aft, running out forward of x~1.3 into a soft rounded bow by x~1.9 (Grant's chine line ends ~75% forward)
    rr = 0.012 + 0.32 * sstep((x - 0.9) / 1.0)
    rr = min(rr, 0.45 * len1, 0.45 * (len_u - re))
    P1 = lerp(K, C, 1 - rr / max(len1, 1e-9))
    P2 = lerp(C, G, rr / max(len_u, 1e-9))
    U = lerp(C, G, 1 - re / max(len_u, 1e-9))
    D = (yg - re, deck_profile(x, yg - re, yg, zs))
    pts = []
    for i in range(1, N_BOT + 1):          # V bottom, keel -> chine
        sb = i / N_BOT
        pb = 1.0 + 1.3 * sstep((x - 0.6) / 1.8)   # V aft, rounding into a soft U bottom toward the bow
        pts.append((P1[0] * sb, K[1] + (P1[1] - K[1]) * sb ** pb))
    for j in range(1, N_ARC + 1):          # chine arc (quadratic bezier P1-C-P2)
        t = j / N_ARC
        pts.append(tuple((1 - t) ** 2 * np.array(P1) + 2 * t * (1 - t) * np.array(C) + t * t * np.array(P2)))
    for i in range(1, N_SIDE + 1):         # flat flared side panel
        pts.append(lerp(P2, U, i / N_SIDE))
    for t in (0.25, 0.5, 0.75):            # rolled gunwale edge (quadratic bezier U-G-D)
        pts.append(tuple((1 - t) ** 2 * np.array(U) + 2 * t * (1 - t) * np.array(G) + t * t * np.array(D)))
    n_side = len(pts)
    pts.append(D)
    ws, ysd, tw = deck_geom(x, yg)
    span = D[0] - ysd
    ys = [D[0] - span * f for f in (0.15, 0.78, 1.0)] + [ysd * (1 - g) for g in (0.1, 0.25, 0.45, 0.7, 1.0)]
    for y in ys:
        pts.append((y, deck_profile(x, y, yg, zs)))
    return zk, pts, n_side


def station_xs():
    r = TRANSOM_R
    out = []
    for th in (0, 30, 60, 90):          # rounded transom corner: (inset e, depth s) on a quarter circle
        a = math.radians(th)
        out.append((X_STERN + r * (1 - math.cos(a)), r * (1 - math.sin(a))))
    x0 = X_STERN + r + 0.02
    x1, x2 = 1.2, X_BOW - BOW_R - 0.02
    aft = x0 + (x1 - x0) * np.linspace(0, 1, 46) ** 1.25          # clustered toward the transom
    nf = int(round((x2 - x1) / N_FWD_SPACING))
    fwd = x1 + (x2 - x1) * np.linspace(0, 1, nf + 1)[1:]
    out += [(float(x), 0.0) for x in aft]
    out += [(float(x), 0.0) for x in fwd]
    for th in (90, 60, 30, 0):          # rounded stem edge
        a = math.radians(th)
        out.append((X_BOW - BOW_R * (1 - math.cos(a)), BOW_R * (1 - math.sin(a))))
    return out


def offset_ring(P, e, bow=False):
    n = len(P)
    P = np.array(P, float)
    area = sum(P[i, 0] * P[(i + 1) % n, 1] - P[(i + 1) % n, 0] * P[i, 1] for i in range(n))
    sg = 1.0 if area > 0 else -1.0
    out = []
    for i in range(n):
        a = P[i] - P[i - 1]
        b = P[(i + 1) % n] - P[i]
        a /= max(np.linalg.norm(a), 1e-12)
        b /= max(np.linalg.norm(b), 1e-12)
        na = sg * np.array([-a[1], a[0]])
        nb = sg * np.array([-b[1], b[0]])
        mv = na + nb
        mv /= max(np.linalg.norm(mv), 1e-12)
        wz = (1.0 - 0.8 * sstep((P[i][1] - 0.40) / 0.20)) if bow else 1.0 - sstep((P[i][1] - 0.18) / 0.12)
        step = e * wz * mv / max(float(mv @ na), 0.6)
        if bow:
            step[1] = max(step[1], 0.0)   # the stem-edge round widens the bow but never drops below the keel line
        out.append(P[i] + step)
    return out


def shear_x(x, z):
    w = 1.0 - sstep((x - X_STERN) / 0.6)
    x = x + (channel(5, X_STERN) - z) * math.tan(RAKE) * w
    wb = sstep((x - 2.45) / (X_BOW - 2.45))   # short stem rakes: deck tip is the most forward point
    return x - min(0.55, max(channel(5, X_BOW) - 0.0125 - z, 0.0)) * math.tan(BOW_RAKE) * wb


def build(out_name="Hull"):
    st = station_xs()
    xs = [a for a, _ in st]
    ring_n, deck_flags = None, None
    rings = []
    for x, e in st:
        zk, half, n_side = half_ring(float(x))
        yz = [(0.0, zk)] + list(half) + [(-y, z) for y, z in half[:-1]][::-1]
        if e > 0:
            yz = offset_ring(yz, e, bow=(x > 0))
        ring = [(shear_x(float(x), z), y, z) for y, z in yz]
        rings.append(ring)
        if ring_n is None:
            ring_n = len(ring)
            g_port = n_side
            g_stbd = ring_n - n_side
            deck_flags = [g_port <= j < g_stbd for j in range(ring_n)]
    m = ring_n
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    bv = [[bm.verts.new(p) for p in ring] for ring in rings]
    u_vals = [(x - X_STERN) / LOA for x in xs]
    # arc-length v along the ring from the starboard deck centre ... use index-based girth (arc length of mean ring)
    girth = np.zeros(m)
    mid = rings[len(rings) // 2]
    for j in range(1, m):
        girth[j] = girth[j - 1] + math.dist(mid[j], mid[j - 1])
    girth /= girth[-1]
    U0, U1 = 0.0, 0.88
    for i in range(len(rings) - 1):
        for j in range(m - 1):
            f = bm.faces.new((bv[i][j], bv[i][j + 1], bv[i + 1][j + 1], bv[i + 1][j]))
            f.material_index = 1 if (deck_flags[j] and deck_flags[j + 1]) else 0
            for lp, (ii, jj) in zip(f.loops, ((i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j))):
                lp[uv].uv = (U0 + (U1 - U0) * u_vals[ii], girth[jj])
        # close the ring (last -> first, both on the keel line)
        j = m - 1
        f = bm.faces.new((bv[i][j], bv[i][0], bv[i + 1][0], bv[i + 1][j]))
        f.material_index = 0
        for lp, (ii, jj, vv) in zip(f.loops, ((i, j, 1.0), (i, 0, 1.0), (i + 1, 0, 1.0), (i + 1, j, 1.0))):
            lp[uv].uv = (U0 + (U1 - U0) * u_vals[ii], girth[jj] if jj else 1.0)
    # end caps (transom flat, stem sliver)
    # stem cap: fan from the ring centroid (small convex lens, keeps every triangle well shaped)
    vb = bv[-1]
    cen = np.mean([[v.co.x, v.co.y, v.co.z] for v in vb], axis=0)
    cv = bm.verts.new(tuple(cen))
    for a_, b_ in zip(vb, vb[1:] + vb[:1]):
        f = bm.faces.new((a_, b_, cv))
        f.material_index = 0
        for lp in f.loops:
            lp[uv].uv = (0.97, 0.5)
    for ring_idx, flip, ox in ((0, True, 0.90),):
        vs = bv[ring_idx][::-1] if flip else bv[ring_idx]
        f = bm.faces.new(vs)
        f.material_index = 0
        ys = [v.co.y for v in vs]
        zs_ = [v.co.z for v in vs]
        for lp in f.loops:
            lp[uv].uv = (ox + 0.04 * (lp.vert.co.y - min(ys)) / max(max(ys) - min(ys), 1e-6),
                         (lp.vert.co.z - min(zs_)) / max(max(zs_) - min(zs_), 1e-6) * 0.45)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-6, edges=bm.edges)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_area() < 1e-9], context="FACES_ONLY")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    sv = sum(f.calc_area() * f.normal.dot(f.calc_center_median()) for f in bm.faces) / 3.0
    if sv < 0:  # recalc picked the inward orientation: flip the whole shell outward
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    caps = [f for f in bm.faces if len(f.verts) > 4]
    bmesh.ops.triangulate(bm, faces=caps, quad_method="BEAUTY", ngon_method="BEAUTY")
    for _ in range(6):  # ear-clip leaves collinear sliver tris on straight panels: flip their long edge
        slivers = [f for f in bm.faces if f.calc_area() < 1e-9]
        if not slivers:
            break
        es = []
        for f in slivers:
            e = max(f.edges, key=lambda e: e.calc_length())
            if len(e.link_faces) == 2 and e not in es:
                es.append(e)
        bmesh.ops.rotate_edges(bm, edges=es, use_ccw=False)
    me = bpy.data.meshes.new(out_name)
    bm.to_mesh(me)
    bm.free()
    return me


def build_tanks():
    """Low cockpit side tanks (CockpitFittings), sitting on the hull deck floor."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    X0, X1, NX = -2.30, -0.15, 26
    for sgn in (1, -1):
        rings = []
        for i in range(NX + 1):
            x = X0 + (X1 - X0) * i / NX
            yg, zs = channel(4, x), channel(5, x)
            yo, yi = yg - SIDE_DECK_W - 0.01, yg - SIDE_DECK_W - 0.22
            zf = zs - FLOOR_DROP - 0.012
            zt = zs + 0.03
            q = [(yi, zf), (yo, zf), (yo, zt), (yi + 0.07, zt)]
            rings.append([bm.verts.new((x, sgn * y, z)) for y, z in q])
        for i in range(NX):
            for j in range(4):
                jn = (j + 1) % 4
                f = bm.faces.new((rings[i][j], rings[i][jn], rings[i + 1][jn], rings[i + 1][j]))
                for lp in f.loops:
                    lp[uv].uv = ((lp.vert.co.x + 2.5) / 3.0, abs(lp.vert.co.y) / 1.0)
        for r in (rings[0], rings[-1]):
            f = bm.faces.new(r)
            for lp in f.loops:
                lp[uv].uv = ((lp.vert.co.x + 2.5) / 3.0, abs(lp.vert.co.y) / 1.0)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("CockpitFittings")
    bm.to_mesh(me)
    bm.free()
    return me


def main():
    out = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
    scn = bpy.context.scene
    for n in OWNED:
        ob = bpy.data.objects.get(n)
        if ob:
            old = ob.data
            bpy.data.objects.remove(ob, do_unlink=True)
            if old and old.users == 0:
                bpy.data.meshes.remove(old)
    me = build()
    mats = [bpy.data.materials.get("Mat_Hull_Paint") or bpy.data.materials.new("Mat_Hull_Paint"),
            bpy.data.materials.get("Mat_Deck_NonSkid") or bpy.data.materials.new("Mat_Deck_NonSkid")]
    for m in mats:
        me.materials.append(m)
    ob = bpy.data.objects.new("Hull", me)
    col = bpy.data.collections.get("Hull") or bpy.data.collections.new("Hull")
    exp = bpy.data.collections.get("EXPORT_HULL")
    if exp and col.name not in exp.children and col.name != "EXPORT_HULL":
        exp.children.link(col)
    col.objects.link(ob)
    tm = build_tanks()
    tm.materials.append(mats[1])
    tob = bpy.data.objects.new("CockpitFittings", tm)
    dcol = bpy.data.collections.get("Deck") or bpy.data.collections.new("Deck")
    if exp and dcol.name not in exp.children:
        exp.children.link(dcol)
    dcol.objects.link(tob)
    tm.shade_smooth()
    # shading: smooth with crisp chine/knuckle
    try:
        me.shade_smooth()
        if hasattr(me, "set_sharp_from_angle"):
            me.set_sharp_from_angle(angle=math.radians(55))
    except Exception as e:
        print("shade warn", e)
    me.update()

    # ---- report
    bm = bmesh.new()
    bm.from_mesh(me)
    nm = sum(1 for e in bm.edges if len(e.link_faces) != 2)
    vol = sum(f.calc_area() * f.normal.dot(f.calc_center_median()) for f in bm.faces) / 3.0
    tris = sum(len(f.verts) - 2 for f in bm.faces)
    xs_ = [v.co.x for v in bm.verts]
    ys_ = [v.co.y for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    bm.free()
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    bot = [f for f in bm.faces if f.calc_center_median().z < -0.01]
    bad_bot = [f for f in bot if f.normal.z > 0.02]
    side = [f for f in bm.faces if f.material_index == 0 and 0.06 < f.calc_center_median().z < channel(5, f.calc_center_median().x) - 0.02
            and abs(f.calc_center_median().y) > 0.05 and f.calc_center_median().x > X_STERN + 0.05]
    bad_side = [f for f in side if f.normal.y * math.copysign(1, f.calc_center_median().y) < 0.0]
    tr = [f for f in bm.faces if f.calc_center_median().x < X_STERN + 0.03 and abs(f.normal.x) > 0.5]
    bad_tr = [f for f in tr if f.normal.x > 0]
    print("@@NORMALS signed_volume=%.4f bottom_faces=%d bottom_up=%d topside_faces=%d topside_inboard=%d transom_faces=%d transom_forward=%d"
          % (vol, len(bot), len(bad_bot), len(side), len(bad_side), len(tr), len(bad_tr)))
    bm.free()
    print("@@HULL zero_area_faces=%d" % sum(1 for f in me.polygons if f.area < 1e-9))
    print("@@HULL verts=%d tris=%d nonmanifold_edges=%d volume=%.4f" % (len(me.vertices), tris, nm, vol))
    print("@@HULL bbox x[%.3f,%.3f] y[%.3f,%.3f] z[%.3f,%.3f]" % (min(xs_), max(xs_), min(ys_), max(ys_), min(zs), max(zs)))
    print("@@KEEL " + " ".join("x=%.3f:%.3f" % (xq, channel(1, xq)) for xq in (0.8, 1.6, 2.3, 2.743)))
    os.makedirs(os.path.dirname(out), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out, compress=True)
    print("@@SAVED", out)


main()

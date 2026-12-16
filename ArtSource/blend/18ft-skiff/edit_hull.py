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
N_BOT, N_LOW, N_UP, N_DECK = 6, 7, 4, 8  # keel->chine, chine->knuckle, knuckle->gunwale, gunwale->centreline
UP_FLARE = math.radians(8.0)  # upper topside flare from vertical
GUNWALE_R = 0.015
TRANSOM_R = 0.025
RAKE = math.radians(5.0)
KNUCKLE_FRAC = 0.33          # knuckle depth below gunwale as a fraction of (sheer - keel)

# ------------------------------------------------------------------ lines table
# x, keel z, chine half-breadth, chine z, gunwale half-breadth, sheer z, topside bulge (cross-section convexity)
LINES = np.array([
    # x      zk      yc     zc      yg     zs     (zk keel z, yc/zc chine, yg gunwale half-breadth, zs sheer z)
    (-2.743, -0.085, 0.450, -0.020, 0.750, 0.360, 0),
    (-2.000, -0.108, 0.500, -0.020, 0.820, 0.373, 0),
    (-1.000, -0.122, 0.505, -0.015, 0.845, 0.397, 0),
    (-0.300, -0.124, 0.490, -0.005, 0.850, 0.440, 0),
    (0.300, -0.124, 0.460, 0.010, 0.845, 0.470, 0),
    (1.000, -0.122, 0.390, 0.050, 0.800, 0.520, 0),
    (1.600, -0.116, 0.290, 0.120, 0.720, 0.572, 0),
    (2.100, -0.100, 0.165, 0.210, 0.550, 0.622, 0),
    (2.450, -0.060, 0.085, 0.300, 0.360, 0.665, 0),
    (2.650, -0.015, 0.040, 0.360, 0.160, 0.688, 0),
    (2.743, 0.020, 0.012, 0.400, 0.012, 0.700, 0),
])
CROWN_X = (0.30, 1.30)   # foredeck crown ramps in between
CROWN_H = 0.050          # centreline crown above gunwale at full crown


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


SHEER_PTS = ((-2.743, 0.36), (0.3, 0.47), (1.6, 0.60), (2.743, 0.70))  # single PCHIP sheer (table col 5 unused)


def channel(k, x):
    if k == 5:
        return float(pchip([p[0] for p in SHEER_PTS], [p[1] for p in SHEER_PTS], x))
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
        z += CROWN_H * k * (1 - sstep((x - 2.2) / 0.543)) * (1 - (y / max(ysd, 1e-6)) ** 2)
    return z


def half_ring(x):
    zk, yc, zc, yg, zs = (channel(k, x) for k in range(1, 6))
    zn = zs - KNUCKLE_FRAC * (zs - zk)             # knuckle height
    yn = max(yg - math.tan(UP_FLARE) * (zs - zn), yc + 0.004)  # knuckle half-breadth (upper side near vertical)
    zn = max(zn, zc + 0.02)
    pts = []
    # bottom keel -> chine, stopping short of the chine so it can be rounded
    r = 0.028
    def lerp(a, b, t):
        return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t)
    K, C, N, G = (0.0, zk), (yc, zc), (yn, zn), (yg, zs)
    lb = math.dist(K, C)
    lc = math.dist(C, N)
    ta = max(1 - r / lb, 0.5)
    tb = min(r / lc, 0.5)
    for i in range(1, N_BOT + 1):
        pts.append(lerp(K, C, ta * i / N_BOT))
    pts.append(lerp(C, N, tb))             # rounded chine (two points either side)
    for i in range(1, N_LOW + 1):          # lower topside, strongly flared, ends at the crisp knuckle
        pts.append(lerp(C, N, tb + (1 - tb) * i / N_LOW))
    n_knuckle = len(pts) - 1
    len_u = math.dist(N, G)
    re = min(GUNWALE_R, 0.3 * yg, 0.4 * len_u)
    U = lerp(N, G, 1 - re / max(len_u, 1e-9))
    D = (yg - re, deck_profile(x, yg - re, yg, zs))
    for i in range(1, N_UP + 1):           # upper topside, near vertical
        pts.append(lerp(N, U, i / N_UP))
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
    t = np.linspace(0, 1, N_STATIONS)
    s = 0.5 - 0.5 * np.cos(np.pi * t)  # cluster at both transom and stem
    xs = X_STERN + LOA * s
    xs[-1] = X_BOW
    out = []
    r = TRANSOM_R
    for th in (0, 30, 60, 90):          # rounded transom corner: (inset e, depth s) on a quarter circle
        a = math.radians(th)
        out.append((X_STERN + r * (1 - math.cos(a)), r * (1 - math.sin(a))))
    out += [(float(x), 0.0) for x in xs if x > X_STERN + r + 0.012]
    return out


def offset_ring(P, e):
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
        wz = 1.0 - sstep((P[i][1] - 0.18) / 0.12)   # round side/bottom corners; keep the deck edge crisp
        out.append(P[i] + e * wz * mv / max(float(mv @ na), 0.6))
    return out


def shear_x(x, z):
    w = 1.0 - sstep((x - X_STERN) / 0.6)
    return x + (channel(5, X_STERN) - z) * math.tan(RAKE) * w


def build(out_name="Hull"):
    st = station_xs()
    xs = [a for a, _ in st]
    ring_n, deck_flags = None, None
    rings = []
    for x, e in st:
        zk, half, n_side = half_ring(float(x))
        yz = [(0.0, zk)] + list(half) + [(-y, z) for y, z in half[:-1]][::-1]
        if e > 0:
            yz = offset_ring(yz, e)
        if x == st[-1][0]:
            yz = [(0.0, z) for _, z in yz]   # stem: collapse the sliver onto the centreline (welded below)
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
    bmesh.ops.triangulate(bm, faces=caps, quad_method="BEAUTY", ngon_method="EAR_CLIP")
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
            me.set_sharp_from_angle(angle=math.radians(38))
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
    os.makedirs(os.path.dirname(out), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out, compress=True)
    print("@@SAVED", out)


main()

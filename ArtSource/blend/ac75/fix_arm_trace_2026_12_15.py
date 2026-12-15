"""AC75 foil-arm shape fix, 2026-12-15 (master edit, builders frozen).

Grant reference: Tools/BoatPipeline/workspace/ac75/refs/grant-ac75-arm.jpg
(Luna Rossa, raised arm out of water). Pixel centerline traced root->bulb:
deviation from root-bulb chord peaks 0.222 of chord at s=0.61, root tangent
~19 deg off chord, straight run into bulb from s~0.71. Photo deviation is
perspective-inflated (unscaled crest would exceed the 3.911 m rule tip), so
the deviation profile is scaled 0.436 to crest y=3.405 m, inside the tip,
keeping the s-location/tangent pattern. Old arm deviation peaked at s=0.25
(horizontal shoulder, then near-vertical leg = the bend).

New centerline: penalized cubic B-spline (G2) fit to the scaled trace
targets, RMS 49 mm, tangent rotation monotonic. Only the arm loft island
of FoilArm_Port/Stbd is deformed (offset-preserving map old->new
centerline by normalized arc length); wing, flap, bulb, trunnion, pivots,
materials/PBR and UVs untouched. Beam/draft are set by the wing, unchanged.

Run: blender -b AC75_master.blend --python fix_arm_trace_2026_12_15.py
"""
import bpy
import math
from collections import defaultdict

# Old arm centerline (x, y, z), port, from builder seed (master matches).
OLD_PTS = [
    (0.4968, 2.050, 0.520),
    (0.46, 2.520, 0.440),
    (0.36, 3.020, 0.100),
    (0.24, 3.300, -0.850),
    (0.12, 3.320, -2.150),
    (0.04, 3.260, -3.550),
    (0.0, 3.224, -4.745),
]
# New centerline B-spline control points (y, z), port. Fit to scaled trace
# targets root-exit (2.37, 0.48) -> bulb (3.224, -4.745), pivot pre-point.
CTRL = [
    (2.050, 0.520),
    (2.505, 0.560),
    (2.687, -0.245),
    (3.010, -1.352),
    (3.383, -2.476),
    (3.439, -3.548),
    (3.296, -4.335),
    (3.224, -4.745),
]
KNOTS = [-0.06] * 3 + [-0.06 + 1.06 * i / 5 for i in range(6)] + [1.0] * 3


def bspline_basis(i, k, t, knots):
    if k == 0:
        return 1.0 if knots[i] <= t < knots[i + 1] or (t == knots[-1] and i == len(knots) - 2) else 0.0
    d1 = knots[i + k] - knots[i]
    d2 = knots[i + k + 1] - knots[i + 1]
    a = (t - knots[i]) / d1 * bspline_basis(i, k - 1, t, knots) if d1 else 0.0
    b = (knots[i + k + 1] - t) / d2 * bspline_basis(i + 1, k - 1, t, knots) if d2 else 0.0
    return a + b


def new_yz(t):
    if t >= KNOTS[-1]:
        return CTRL[-1]
    if t <= KNOTS[0]:
        return CTRL[0]
    y = sum(bspline_basis(i, 3, t, KNOTS) * c[0] for i, c in enumerate(CTRL))
    z = sum(bspline_basis(i, 3, t, KNOTS) * c[1] for i, c in enumerate(CTRL))
    return y, z


def catmull_old(n=1200):
    pts = []
    seg = n // (len(OLD_PTS) - 1)
    for i in range(len(OLD_PTS) - 1):
        p0 = OLD_PTS[max(0, i - 1)]; p1 = OLD_PTS[i]
        p2 = OLD_PTS[i + 1]; p3 = OLD_PTS[min(len(OLD_PTS) - 1, i + 2)]
        for j in range(seg):
            t = j / seg
            pts.append(tuple(0.5 * ((2 * p1[k]) + (-p0[k] + p2[k]) * t
                             + (2 * p0[k] - 5 * p1[k] + 4 * p2[k] - p3[k]) * t * t
                             + (-p0[k] + 3 * p1[k] - 3 * p2[k] + p3[k]) * t ** 3)
                             for k in range(3)))
    pts.append(OLD_PTS[-1])
    return pts


def arc_table(pts):
    """pts: list of (x,y,z). Returns cumulative arc, total."""
    cum = [0.0]
    for a, b in zip(pts, pts[1:]):
        cum.append(cum[-1] + math.dist(a, b))
    return cum, cum[-1]


def sample_at(pts, cum, total, u):
    """Interpolate point + tangent (y,z) at normalized arc u."""
    d = u * total
    i = 0
    while i < len(cum) - 2 and cum[i + 1] < d:
        i += 1
    seg = cum[i + 1] - cum[i] or 1.0
    f = (d - cum[i]) / seg
    p = tuple(pts[i][k] + f * (pts[i + 1][k] - pts[i][k]) for k in range(3))
    ty = pts[i + 1][1] - pts[i][1]
    tz = pts[i + 1][2] - pts[i][2]
    m = math.hypot(ty, tz) or 1.0
    return p, (ty / m, tz / m)


OLD = catmull_old()
OLD_CUM, OLD_TOTAL = arc_table(OLD)
# New centerline samples; x follows old centerline x at same arc fraction.
NEW = []
for i in range(1201):
    t = -0.06 + 1.06 * i / 1200
    y, z = new_yz(t)
    NEW.append((0.0, y, z))
NEW_CUM, NEW_TOTAL = arc_table(NEW)


def deform(ob, sign):
    me = ob.data
    adj = defaultdict(set)
    for e in me.edges:
        a, b = e.vertices
        adj[a].add(b); adj[b].add(a)
    seen = set(); arm = None
    for v in range(len(me.vertices)):
        if v in seen:
            continue
        stack = [v]; seen.add(v); comp = []
        while stack:
            c = stack.pop(); comp.append(c)
            for nb in adj[c]:
                if nb not in seen:
                    seen.add(nb); stack.append(nb)
        if len(comp) > 1000:
            vs = [ob.matrix_world @ me.vertices[i].co for i in comp]
            if min(v.z for v in vs) < -4.0 and max(v.z for v in vs) > 0.0:
                arm = comp
    assert arm, f"arm island not found in {ob.name}"
    inv = ob.matrix_world.inverted()
    moved = 0
    for i in arm:
        w = ob.matrix_world @ me.vertices[i].co
        # mirror to port frame
        py, pz, px = sign * w.y, w.z, w.x
        # nearest old centerline sample (coarse then refine)
        best, bd = 0, 1e9
        for j in range(0, len(OLD), 8):
            d = (OLD[j][1] - py) ** 2 + (OLD[j][2] - pz) ** 2
            if d < bd:
                bd, best = d, j
        for j in range(max(0, best - 8), min(len(OLD), best + 9)):
            d = (OLD[j][1] - py) ** 2 + (OLD[j][2] - pz) ** 2
            if d < bd:
                bd, best = d, j
        u = OLD_CUM[best] / OLD_TOTAL
        (ox, oy, oz), (oty, otz) = sample_at(OLD, OLD_CUM, OLD_TOTAL, u)
        (_, ny, nz), (nty, ntz) = sample_at(NEW, NEW_CUM, NEW_TOTAL, u)
        # offset decomposition: x chord offset + YZ normal offset
        x_off = px - ox
        n_old = (-otz, oty)
        n_off = (py - oy) * n_old[0] + (pz - oz) * n_old[1]
        n_new = (-ntz, nty)
        new_w = (ox + x_off,
                 sign * (ny + n_off * n_new[0]),
                 nz + n_off * n_new[1])
        from mathutils import Vector
        me.vertices[i].co = inv @ Vector(new_w)
        moved += 1
    me.update()
    vs = [ob.matrix_world @ me.vertices[i].co for i in arm]
    print(f"{ob.name}: deformed {moved} arm verts, "
          f"y[{min(v.y for v in vs):.3f},{max(v.y for v in vs):.3f}] "
          f"z[{min(v.z for v in vs):.3f},{max(v.z for v in vs):.3f}]")


deform(bpy.data.objects["FoilArm_Port"], +1.0)
deform(bpy.data.objects["FoilArm_Stbd"], -1.0)
bpy.ops.wm.save_mainfile()
print("saved", bpy.data.filepath)

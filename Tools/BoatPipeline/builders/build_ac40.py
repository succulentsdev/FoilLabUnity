"""Procedural AC40 (bpy), upgraded with PR #2 blunt round-nosed bow geometry,
closed manifold seams (0 non-manifold edges), game-ready tri budget (~46k tris / <=1.5MB GLB),
accurate 3.50 m draft & 17.92 m mast, and FoilLabUnity Pipeline CLI compatibility.

Supports CLI: blender --background --python build_ac40.py -- <out_blend>
"""
from __future__ import annotations

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
import numpy as np

_HERE = os.path.dirname(os.path.abspath(__file__))
_PIPE_BLENDER = os.path.abspath(os.path.join(_HERE, "..", "blender"))
for _d in (_PIPE_BLENDER, _HERE):
    if _d not in sys.path:
        sys.path.insert(0, _d)

import boat_cad as cad  # noqa: E402

SLUG = "ac40"


def interp(table, x):
    xs, ys = zip(*table)
    xs, ys = np.array(xs, float), np.array(ys, float)
    x = float(np.clip(x, xs[0], xs[-1]))
    h = np.diff(xs)
    d = np.diff(ys) / h
    m = np.zeros_like(ys)
    for k in range(1, len(xs) - 1):
        if d[k - 1] * d[k] > 0:
            w1, w2 = 2 * h[k] + h[k - 1], h[k] + 2 * h[k - 1]
            m[k] = (w1 + w2) / (w1 / d[k - 1] + w2 / d[k])
    m[0], m[-1] = d[0], d[-1]
    k = int(np.clip(np.searchsorted(xs, x) - 1, 0, len(xs) - 2))
    t = (x - xs[k]) / h[k]
    h00 = 2 * t ** 3 - 3 * t ** 2 + 1
    h10 = t ** 3 - 2 * t ** 2 + t
    h01 = -2 * t ** 3 + 3 * t ** 2
    h11 = t ** 3 - t ** 2
    return float(h00 * ys[k] + h10 * h[k] * m[k] + h01 * ys[k + 1] + h11 * h[k] * m[k + 1])


# ---------------------------------------------------------------- mesh helpers

def finalize_mesh(ob, sharp_deg=38, weld_dist=2e-5):
    """Weld close seam duplicates, strip degenerate faces, recalc outward normals, and smooth."""
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    if weld_dist > 0:
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=weld_dist)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-6)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    visited = set()
    islands = []
    for f in bm.faces:
        if f.index in visited:
            continue
        stack = [f]
        comp = []
        visited.add(f.index)
        while stack:
            cur = stack.pop()
            comp.append(cur)
            for e in cur.edges:
                for nf in e.link_faces:
                    if nf.index not in visited:
                        visited.add(nf.index)
                        stack.append(nf)
        islands.append(comp)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for comp in islands:
        vol6 = 0.0
        for f in comp:
            vs = [v.co for v in f.verts]
            for i in range(1, len(vs) - 1):
                vol6 += vs[0].dot(vs[i].cross(vs[i + 1]))
        if vol6 < -1e-7:
            bmesh.ops.reverse_faces(bm, faces=comp)

    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    me.update()
    cad.set_auto_smooth(me, sharp_deg)
    return ob


def new_obj(name, verts, faces, uvs=None, mats=None, mat_idx=None, parent=None, sharp_deg=38, weld_dist=2e-5):
    me = bpy.data.meshes.new(name + "_Mesh")
    me.from_pydata([tuple(map(float, v)) for v in verts], [], faces)
    me.validate()
    if uvs is not None:
        uvl = me.uv_layers.new(name="UVMap")
        for poly in me.polygons:
            for li in poly.loop_indices:
                uvl.data[li].uv = uvs[me.loops[li].vertex_index]
    for m in (mats or []):
        me.materials.append(m)
    if mat_idx is not None:
        for p, mi in zip(me.polygons, mat_idx):
            p.material_index = mi
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    if parent:
        ob.parent = parent
    return finalize_mesh(ob, sharp_deg=sharp_deg, weld_dist=weld_dist)


def _strip_cap_faces(ring_indices, flip=False):
    n = len(ring_indices)
    if n < 3:
        return []
    out = []
    i, j = 1, n - 1
    first = [ring_indices[0], ring_indices[1], ring_indices[-1]]
    out.append(tuple(reversed(first)) if flip else tuple(first))
    while i + 1 < j:
        if i + 1 == j - 1:
            tri = [ring_indices[i], ring_indices[i + 1], ring_indices[j]]
            out.append(tuple(reversed(tri)) if flip else tuple(tri))
            break
        quad = [ring_indices[i], ring_indices[i + 1], ring_indices[j - 1], ring_indices[j]]
        out.append(tuple(reversed(quad)) if flip else tuple(quad))
        i += 1
        j -= 1
    return out


def loft(rings, close_ring=True, cap_start=True, cap_end=True, u_vals=None):
    nr, n = len(rings), len(rings[0])
    verts, uvs, faces, fv = [], [], [], []
    for i, r in enumerate(rings):
        u = u_vals[i] if u_vals is not None else i / max(1, nr - 1)
        for j, p in enumerate(r):
            verts.append(tuple(p))
            uvs.append((u, j / n))
    seg = n if close_ring else n - 1
    for i in range(nr - 1):
        for j in range(seg):
            a, b = i * n + j, i * n + (j + 1) % n
            faces.append((a, b, b + n, a + n))
            fv.append(j)
    for cap, i, flip in ((cap_start, 0, True), (cap_end, nr - 1, False)):
        if not cap:
            continue
        r_idx = [i * n + j for j in range(n)]
        if cap == "ngon":
            faces.append(tuple(r_idx[::-1]) if flip else tuple(r_idx))
            fv.append(-1)
        elif cap == "sym":
            nh = n // 2 + 1
            m = lambda k: k if k in (0, nh - 1) else n - k
            for k in range(nh - 1):
                a, b = i * n + k, i * n + k + 1
                ma, mb = i * n + m(k), i * n + m(k + 1)
                if ma == a:
                    poly = (a, mb, b)
                elif mb == b:
                    poly = (a, ma, b)
                else:
                    poly = (a, ma, mb, b)
                faces.append(tuple(reversed(poly)) if flip else poly)
                fv.append(-1)
        else:
            for poly in _strip_cap_faces(r_idx, flip=flip):
                faces.append(poly)
                fv.append(-1)
    return verts, faces, uvs, fv


def material(name, rgb, rough=0.5, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*rgb, 1.0)
    return m


def naca(n=12, t=0.12):
    xs = [(1 - math.cos(math.pi * k / n)) / 2 for k in range(n + 1)]
    yt = [
        5 * t * (0.2969 * math.sqrt(x) - 0.1260 * x - 0.3516 * x ** 2 + 0.2843 * x ** 3 - 0.1036 * x ** 4)
        for x in xs
    ]
    upper = [(x, y) for x, y in zip(xs, yt)][::-1]
    lower = [(x, -y) for x, y in zip(xs, yt)][1:-1]
    return upper + lower


def smooth_path(ctrl, per_seg=6):
    P = [np.array(p, float) for p in ctrl]
    P = [2 * P[0] - P[1]] + P + [2 * P[-1] - P[-2]]
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for k in range(per_seg):
            t = k / per_seg
            out.append(
                0.5 * (
                    (2 * p1)
                    + (-p0 + p2) * t
                    + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t ** 2
                    + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3
                )
            )
    out.append(P[-2])
    return out


def _bspline_basis(t, nc):
    """Clamped cubic B-spline basis (uniform internal knots), Cox-de Boor."""
    knots = np.r_[[0.0] * 3, np.linspace(0, 1, nc - 2), [1.0] * 3]
    B = np.zeros((len(t), nc))
    for i, tt in enumerate(t):
        tt = min(float(tt), 1 - 1e-9)
        N = np.zeros(len(knots) - 1)
        for j in range(len(knots) - 1):
            if knots[j] <= tt < knots[j + 1]:
                N[j] = 1.0
        for k in range(1, 4):
            N2 = np.zeros(len(knots) - 1 - k)
            for j in range(len(N2)):
                a = (tt - knots[j]) / (knots[j + k] - knots[j]) if knots[j + k] > knots[j] else 0.0
                b = (knots[j + k + 1] - tt) / (knots[j + k + 1] - knots[j + 1]) if knots[j + k + 1] > knots[j + 1] else 0.0
                N2[j] = a * N[j] + b * N[j + 1]
            N = N2
        B[i] = N[:nc]
    return B


def fair_bspline_path(ctrl, nc=12, lam=0.3, weights=None, rings=60):
    """G2-fair centreline: penalized cubic B-spline fit to traced points.

    Round-8 (Grant: arm has a bend, make a smooth S chord): Catmull-Rom
    through the round-6 trace is only C1 -- tangent angle reversed by
    23 deg in total along the arm and curvature jumped by up to
    1.47 /m between rings, on non-uniform ring spacing (0.058-0.156 m).
    That is the visible elbow. A cubic B-spline is C2 by construction;
    fitting it to the trace with a third-difference (curvature-variation)
    penalty fairs the bend out while keeping endpoints exact and the
    crest/run within ~60 mm of the trace. Samples are resampled at
    uniform arc length so mesh rings are evenly spaced.
    """
    P = np.array(ctrl, float)
    d = np.r_[0.0, np.cumsum(np.hypot(*np.diff(P, axis=0).T))]
    t = d / d[-1]
    B = _bspline_basis(t, nc)
    D3 = np.diff(np.eye(nc), 3, axis=0)
    w = np.ones(len(P)) if weights is None else np.array(weights, float)
    A = np.vstack([B * w[:, None], math.sqrt(lam) * D3, 30 * B[[0]], 30 * B[[-1]]])
    Y = np.vstack([P * w[:, None], np.zeros((nc - 3, P.shape[1])), 30 * P[[0]], 30 * P[[-1]]])
    C, *_ = np.linalg.lstsq(A, Y, rcond=None)
    dense = _bspline_basis(np.linspace(0, 1, 800), nc) @ C
    s = np.r_[0.0, np.cumsum(np.hypot(*np.diff(dense, axis=0).T))]
    su = np.linspace(0, s[-1], rings)
    out = np.column_stack([np.interp(su, s, dense[:, k]) for k in range(P.shape[1])])
    out[0], out[-1] = P[0], P[-1]
    return [tuple(p) for p in out]


def dsec(n=14, t=0.30, te=0.16, nose=0.30):
    xs = [(1 - math.cos(math.pi * k / n)) / 2 for k in range(n + 1)]
    hh = lambda x: 0.5 * t * (
        math.sqrt(max(1 - (1 - x / nose) ** 2, 0.0))
        if x < nose
        else 1 - (1 - te) * ((x - nose) / (1 - nose)) ** 1.15
    )
    upper = [(x, hh(x)) for x in xs][::-1]
    lower = [(x, -hh(x)) for x in xs][1:]
    return upper + lower


def sweep(path, chords, thick, chord_dir=(1, 0, 0), le_frac=0.3, n=12, cap=True, sec=None):
    sec = sec or naca(n, thick)
    D = np.array(chord_dir, float)
    rings = []
    for i, p in enumerate(path):
        a = path[max(i - 1, 0)]
        b = path[min(i + 1, len(path) - 1)]
        T = np.array(b) - np.array(a)
        T /= np.linalg.norm(T)
        Dp = D - D.dot(T) * T
        Dp /= np.linalg.norm(Dp)
        N = np.cross(T, Dp)
        c = chords[i]
        rings.append([np.array(p) + Dp * (le_frac - x) * c + N * y * c for x, y in sec])
    return loft(rings, cap_start=cap, cap_end=cap)


def tube(p0, p1, r0, r1=None, n=10):
    r1 = r0 if r1 is None else r1
    p0, p1 = np.array(p0, float), np.array(p1, float)
    T = p1 - p0
    T /= np.linalg.norm(T)
    U = np.cross(T, [0, 0, 1]) if abs(T[2]) < 0.9 else np.cross(T, [1, 0, 0])
    U /= np.linalg.norm(U)
    V = np.cross(T, U)
    rings = [
        [p + r * (math.cos(2 * math.pi * k / n) * U + math.sin(2 * math.pi * k / n) * V) for k in range(n)]
        for p, r in ((p0, r0), (p1, r1))
    ]
    return loft(rings, cap_start=True, cap_end=True)


def merge(parts):
    v, f, uv, mi = [], [], [], []
    for (pv, pf, puv, _), m in parts:
        off = len(v)
        v += pv
        uv += puv
        f += [tuple(i + off for i in face) for face in pf]
        mi += [m] * len(pf)
    return v, f, uv, mi


# ---------------------------------------------------------------- principal dimensions

LOA = 11.80
SX = LOA / 11.80
X_STERN, X_BOW = -LOA / 2, LOA / 2
FORWARD_HULL = "reference"
BOW_REV = 0.02   # v10: near-vertical stem
R_FORE = 0.36 if FORWARD_HULL == "reference" else 0.10   # v11: ~0.25 m forefoot under a full-depth stem (side-profile render)
R_TOP = 0.06 if FORWARD_HULL == "reference" else 0.0    # v10: near-square deck-to-stem knuckle (full-depth bow)
RF = 0.04   # v11: tighter transom round-over (0.10 folded the deck-edge lip at the wider transom corners)


def _sx(tbl):
    return [(x * SX, v) for x, v in tbl]


ST = tuple(i / 10 for i in range(11))


def _st(vals):
    return [(X_STERN + t * LOA, v) for t, v in zip(ST, vals)]


# Blunt reference AC40 hull lines (PR #2 calibration against ETNZ / American Magic / McConaghy photos)
#              x/LOA: 0.0    0.1    0.2    0.3    0.4    0.5    0.6    0.7    0.8    0.9    1.0
# v9: near-level sheer (side-on photos: the deck runs almost straight from stem to transom, ~0.15 m lower aft) and a
# keel that sweeps up aft to a ~0.5 m deep transom, replacing the old cigar profile (deck dropping 0.6 m to a knife stern)
# v10 (no banana rocker): keel flat from the foil arm (x/L 0.5) to ~0.92 L, the forefoot turned up only in the last
# ~8 % by the R_FORE radius into a near-vertical blunt stem; aft of the arm a straight diagonal run up to a shallow
# transom. Sheer eases down toward the stem under a turtle-back foredeck crown (Z_DECK_ST); the upper chine
# sweeps down from the sheer near midships toward the forefoot (F_CHINE_ST).
# v12: traced from Grant's side-profile render (Dec 11; 85 px/m, crown top ~1.07 m amidships, keel within 2 cm): deck level forward of
# x/L 0.3 and dropping ~0.5 m to the transom; keel deepest (-0.53) just forward of midships, a full-depth plumb bow
# turned only by a small forefoot radius, a straight run up to a ~0.28 m transom; chine low (≈0.15-0.2 m) amidships
# v13: slimmed to the reference sheet's side profile (Dec 11; 105 px/m): 1.22 m deep amidships, deepest just forward of
# midships, a long straight run up to a ~0.13 m knife transom, deck rising gently to the bow; datum keeps the keel at -0.36
Z_SHEER_ST = [0.382, 0.570, 0.700, 0.781, 0.854, 0.878, 0.894, 0.898, 0.892, 0.904, 0.910]   # v13b: 5% taller than the sheet trace (Grant, Dec 11)
Z_KEEL_ST  = [0.242, 0.047, -0.081, -0.195, -0.281, -0.336, -0.357, -0.357, -0.338, -0.290, -0.230]
Z_DECK_ST  = [0.011, 0.026, 0.058, 0.063, 0.053, 0.058, 0.058, 0.063, 0.079, 0.095, 0.105]
F_CHINE_ST = [0.21, 0.25, 0.30, 0.38, 0.43, 0.45, 0.43, 0.47, 0.57, 0.67, 0.95]
SCOOP = _st([0.0] * 11)
DECK_CROWN_SHARE = 0.6

F_CHINE = _st(F_CHINE_ST)
HB = _sx([   # v11: near-parallel aft run to a ~2.8 m transom (reference sheet top / rear views)
    # Round-5 (Grant top view): ONE monotonic plan outline. The old HB/HB_R blend
    # dipped to 1.589 m at x=1.0 then bulged back to 1.627 m at x=1.5 -- the dent
    # Grant circled. Knots below taper smoothly from max half-beam 1.690
    # (mesh beam 3.375 after bevel) to the bow with steadily steepening slope; no local indent.
    (-5.90, 1.40), (-5.75, 1.44), (-5.50, 1.48), (-5.00, 1.53), (-4.50, 1.57),
    (-3.50, 1.63), (-2.50, 1.67), (-0.50, 1.690), (0.50, 1.675), (1.00, 1.655),
    (1.50, 1.628), (2.00, 1.595), (2.50, 1.545), (3.00, 1.465), (3.50, 1.350),
    (4.00, 1.205), (4.50, 1.030), (5.00, 0.810), (5.20, 0.690), (5.40, 0.580),
    (5.60, 0.440), (5.70, 0.396), (5.78, 0.336), (5.84, 0.252), (5.87, 0.183),
    (5.89, 0.108), (5.897, 0.059), (5.90, 0.004),
])
SHEER = _st(Z_SHEER_ST)
KEEL = _st(Z_KEEL_ST)
BUSTLE = _sx([   # integrator 2026-12-15: deep narrow centreline bustle + concave undercut (front studio rendering)
    (-5.90, 0.10), (-4.50, 0.16), (-2.00, 0.22), (1.00, 0.22), (3.00, 0.16), (4.60, 0.07), (5.40, 0.02), (5.90, 0.0),
])
BUSTLE_W = _sx([
    (-5.90, 0.07), (-2.00, 0.09), (2.50, 0.09), (4.60, 0.06), (5.90, 0.04),
])
VEE, VEE_BULGE = 1.0, 0.05   # v11: underbody control points on the keel-to-chine chord, bulged out 5 cm (rounded V)
FLANK_P = _sx([(-5.90, 0.60), (-1.00, 0.65), (2.00, 0.68), (4.60, 0.74), (5.90, 0.78)])   # v10: fuller forebody
SPINE_W = 0.48
SPINE_H = _sx([(-5.90, 0.00), (-5.20, 0.05), (-4.40, 0.16), (-3.50, 0.22), (-1.00, 0.24),
               (1.50, 0.22), (3.00, 0.10), (4.20, 0.0), (5.90, 0.0)])
DECK = _st(Z_DECK_ST)

HB_F = _sx([
    (1.00, 1.67), (1.80, 1.585), (2.60, 1.43), (3.40, 1.21), (4.10, 0.95),
    (4.70, 0.70), (5.20, 0.48), (5.50, 0.29), (5.70, 0.155), (5.85, 0.04), (5.90, 0.004),
])
KEEL_F = _sx([
    (0.90, -0.269), (1.60, -0.235), (2.40, -0.150), (3.20, -0.040), (4.00, 0.070),
    (4.70, 0.175), (5.20, 0.255), (5.55, 0.315), (5.78, 0.380), (5.90, 0.450),
])
FLANK_P_F = _sx([(1.60, 0.55), (2.40, 0.55), (3.40, 0.56), (4.40, 0.58), (5.20, 0.62), (5.90, 0.70)])
BUSTLE_F = _sx([(1.60, 0.31), (2.80, 0.18), (3.80, 0.07), (4.60, 0.02), (5.20, 0.0), (5.90, 0.0)])
BUSTLE_W_F = _sx([(1.60, 0.31), (2.50, 0.24), (3.80, 0.12), (4.60, 0.05), (5.20, 0.02), (5.90, 0.01)])

HB_R = HB   # round-5: reference forward outline is the same monotonic HB table (no blend wave)

if FORWARD_HULL == "reference":
    HB_FW, FLANK_P_FW, BUSTLE_FW, BUSTLE_W_FW = HB_R, FLANK_P, BUSTLE, BUSTLE_W
else:
    HB_FW, FLANK_P_FW, BUSTLE_FW, BUSTLE_W_FW = HB_F, FLANK_P_F, BUSTLE_F, BUSTLE_W_F


def _fwd(old, new, x, a, b):
    w = min(max((x - a * SX) / ((b - a) * SX), 0.0), 1.0)
    w = w * w * (3 - 2 * w)
    return interp(old, x) if w == 0 else (1 - w) * interp(old, x) + w * interp(new, x)


def keel_z(x):
    return interp(KEEL, x) if FORWARD_HULL == "reference" else _fwd(KEEL, KEEL_F, x, 0.9, 1.6)


LIV_BELOW = 0.08
X_T0, X_T1 = -4.35 * SX, -0.40 * SX
X_DIV = -2.30 * SX
TRENCH_D = 0.36
DIV_D = 0.22
POD_WALL = 0.55
POD_CORNER = 0.45
COAM = 0.035
DECK_N = [0.0, 0.10, 0.18, 0.25, 0.31, 0.37, 0.50, 0.62, 0.74, 0.86, 0.96, 1.04,
          1.13, 1.20, 1.28, 1.37, 1.46, 1.55]
POD_DISH = [0.22, 0.62, 0.92, 1.0, 0.70, 0.22]
ND = len(DECK_N)
POD_COLS = range(6, 12)
NU = 14

# Appendage & Rig stations (exact spec draft = 3.50m, mast = 17.92m)
X_FOIL = -0.05 * SX
FOIL_TIP_Z = -3.20   # bulb datum; wing outer tip droops to -3.50 draft
X_MAST = 0.40 * SX
MAST_LEN = 17.92
MAST_RAKE = math.radians(3.0)
SPREADER_H = 9.30
SPREADER_L = 1.00
SPREADER_SWEEP = math.radians(25)
X_RUD = X_STERN - 0.12
PK_X, PK_Z, PK_D = 0.80, 0.22, 0.005   # round-4/5: was 0.05, then 0.012; pocket must not dent the plan outline at all (Grant top view). Pocket reads via dark insert + lips.
RUD_TIP_Z = -2.40


# ---------------------------------------------------------------- hull

def edge_hb(x):
    # Round-5: single-table outline; the x=1.0..1.6 HB->HB_R blend was the top-view dent.
    if FORWARD_HULL == "reference":
        return max(interp(HB, x), 0.004)
    return max(_fwd(HB, HB_FW, x, 1.0, 1.6), 0.004)


def chine_z(x):
    return keel_z(x) + interp(F_CHINE, x) * (interp(SHEER, x) - keel_z(x))


def radii(x):
    s = min(1.0, edge_hb(x) / 0.6)
    dr = min(1.0, (interp(SHEER, x) - chine_z(x)) / 0.22)
    return 0.12 * s * max(dr, 0.35), 0.22 * s * max(dr, 0.4), 0.12 * s * dr


def chine_hb(x):
    return edge_hb(x) - min(max(interp(SCOOP, x), 0.0), 0.55 * edge_hb(x))


def deck_hb(x):
    return edge_hb(x) - radii(x)[2]


def ramp(v, a, b):
    return min(max((v - a) / (b - a), 0.0), 1.0)


def spine_w(x):
    return SPINE_W + 0.45 * ramp(x, 1.5, 3.5)


def deck_z(x, y=0.0):
    yd = deck_hb(x)
    rise = interp(DECK, x)
    c = DECK_CROWN_SHARE * min(1.0, yd / 0.8) * (1 - min(abs(y) / max(yd, 1e-6), 1.0) ** 2)
    q = abs(y) / spine_w(x)
    sp = (1 - DECK_CROWN_SHARE) * math.cos(0.5 * math.pi * q) ** 2 if q < 1 else 0.0
    return interp(SHEER, x) + rise * (c + sp)


def pod_depth(x):
    if not X_T0 <= x <= X_T1:
        return 0.0
    e = min((x - X_T0) / POD_WALL, (X_T1 - x) / POD_WALL, 1.0)
    d = TRENCH_D * e * e * (3 - 2 * e)
    g = 1 - ramp(abs(x - X_DIV), 0.08, 0.30)
    g = g * g * (3 - 2 * g)
    return d * (1 - (1 - DIV_D / TRENCH_D) * g)


def coaming(x):
    return COAM * ramp(x, X_T0, X_T0 + POD_CORNER) * (1 - ramp(x, X_T1 - POD_CORNER, X_T1))


def pod_inset(x):
    if X_T0 <= x <= X_T1:
        e = min(x - X_T0, X_T1 - x)
        if e < POD_CORNER:
            return POD_CORNER * (1 - math.sqrt(max(1 - (1 - e / POD_CORNER) ** 2, 0.0)))
    return 0.0


def deck_cols(x, k):
    ys = [yn * k for yn in DECK_N]
    a = pod_inset(x)
    if a > 0:
        ys[6] += a
        ys[11] -= a
        ys[12] -= a
        ys[13] -= a
        for c in (7, 8, 9, 10):
            ys[c] = ys[6] + (ys[11] - ys[6]) * (c - 6) / 5
    return ys


_FP = {}


def _fp(x):
    k = round(float(x), 6)
    if k not in _FP:
        _FP[k] = (
            chine_z(x),
            _fwd(BUSTLE, BUSTLE_FW, x, 1.6, 2.4),
            keel_z(x),
            chine_hb(x),
            _fwd(BUSTLE_W, BUSTLE_W_FW, x, 1.6, 2.4),
            _fwd(FLANK_P, FLANK_P_FW, x, 1.6, 2.4),
        )
    return _FP[k]


def flank_arr(x, s):
    zc, D, kl, yu, bw, P = _fp(x)
    D = min(D, 0.85 * (zc - kl))
    wb = min(bw, 0.5 * yu)
    s = np.asarray(s, float)
    y = yu * s
    q = np.clip(y / max(wb, 1e-6), 0, 1)
    zb_ = kl + D * (1 - np.sqrt(np.maximum(1 - q * q, 0)))
    R = max(zc - kl - D, 0.04)
    u = np.linspace(0, 1, 260)
    p0, p1, p2, p3 = (wb, kl + D), (wb, kl + D + P * R), (wb + 0.55 * (yu - wb), zc - 0.02 * R), (yu, zc)
    dy, dz = yu - wb, zc - kl - D
    ln = max(math.hypot(dy, dz), 1e-6)
    lv = lambda t: (wb + t * dy + VEE_BULGE * dz / ln, kl + D + t * dz - VEE_BULGE * dy / ln)
    p1 = tuple(a + VEE * (b - a) for a, b in zip(p1, lv(1 / 3)))
    p2 = tuple(a + VEE * (b - a) for a, b in zip(p2, lv(2 / 3)))
    by = sum(c * v[0] for c, v in zip(((1 - u) ** 3, 3 * u * (1 - u) ** 2, 3 * u ** 2 * (1 - u), u ** 3), (p0, p1, p2, p3)))
    bz = sum(c * v[1] for c, v in zip(((1 - u) ** 3, 3 * u * (1 - u) ** 2, 3 * u ** 2 * (1 - u), u ** 3), (p0, p1, p2, p3)))
    zf = np.interp(y, by, bz)
    return y, np.where(y < wb, zb_, zf)


def flank(x, s):
    y, z = flank_arr(x, s)
    return float(y), float(z)


def under_z(x, y):
    return flank(x, min(max(y / chine_hb(x), 0.0), 1.0))[1]


def flank_s_at(x, z):
    lo, hi = 0.0, 1.0
    for _ in range(36):
        m = 0.5 * (lo + hi)
        if flank(x, m)[1] > z:
            hi = m
        else:
            lo = m
    return 0.5 * (lo + hi)


def foil_z():
    return 0.444512   # v11: pinned to the v10 cant axis height (the traced chine is ~0.3 m lower)


def pocket_w(x, z):
    e = math.hypot((x - X_FOIL) / PK_X, (z - foil_z()) / PK_Z)
    if e >= 1.0:
        return 0.0
    return 1.0 if e <= 0.6 else 0.5 * (1 + math.cos(math.pi * (e - 0.6) / 0.4))


def side_y(x, z):
    pts = raw_half(x, pocket=False)[I_LIP:]
    zz = [p[2] for p in pts][::-1]
    yy = [p[1] for p in pts][::-1]
    return float(np.interp(z, zz, yy))


I_LIP = ND + 3
I_TOP = I_LIP + 8
I_CHN = I_TOP + 3
I_BAND = I_CHN + 6


def raw_half(x, pocket=True):
    zs = interp(SHEER, x)
    ysE = edge_hb(x)
    ysC = chine_hb(x)
    rt, rc, fl = radii(x)
    yd = ysE - fl
    k = (yd - rt) / DECK_N[-1]
    dep, cm = pod_depth(x), coaming(x)
    pts = []
    for c, y in enumerate(deck_cols(x, k)):
        z = deck_z(x, y)
        if c in POD_COLS:
            z = max(z - dep * POD_DISH[c - 6], under_z(x, y) + 0.12) if dep > 0 else z
        elif c in (12, 13):
            z += cm
        pts.append((x, y, z))
    zt = zs - rt
    for a in np.linspace(90, 0, 5)[1:]:
        r = math.radians(a)
        pts.append((x, yd - rt + rt * math.cos(r), zt + rt * math.sin(r)))
    zc = chine_z(x)
    K = np.array([ysC, zc])
    sh = lambda t: np.array([yd + (ysC - yd) * math.sin(0.5 * math.pi * t), zt + (zc - zt) * t])
    dsh = sh(1.0) - sh(0.97)
    dsh /= np.linalg.norm(dsh)
    fpt = lambda s: np.array(flank(x, s))
    dfl = fpt(0.97) - fpt(1.0)
    dfl /= np.linalg.norm(dfl)
    a0 = min(rc, 0.45 * (zt - zc))
    for t in np.linspace(0, 1, 9)[1:]:
        p = sh(t)
        if t == 1.0:
            p = K - dsh * a0
        pts.append((x, p[0], p[1]))
    P0, P2 = K - dsh * a0, K + dfl * a0
    for t in (0.25, 0.5, 0.75):
        p = (1 - t) ** 2 * P0 + 2 * (1 - t) * t * K + t * t * P2
        pts.append((x, p[0], p[1]))
    s0 = flank_s_at(x, P2[1])
    zb = max(zc - LIV_BELOW, keel_z(x) + 0.35 * (zc - keel_z(x)))
    sb = flank_s_at(x, zb)
    for s in np.linspace(s0, sb, 6):
        p = fpt(s)
        pts.append((x, p[0], p[1]))
    fy, fz = flank_arr(x, np.linspace(sb, 0, 800))
    arc = np.concatenate([[0], np.cumsum(np.hypot(np.diff(fy), np.diff(fz)))])
    for u in np.linspace(0, arc[-1], NU + 1)[1:]:
        pts.append((x, float(np.interp(u, arc, fy)), float(np.interp(u, arc, fz))))
    if pocket and abs(x - X_FOIL) < PK_X:
        for i in range(I_LIP + 1, len(pts) - 1):
            px, py, pz = pts[i]
            pts[i] = (px, py - PK_D * pocket_w(px, pz), pz)
    return pts


def half_section(x):
    pts = raw_half(x)
    x0 = X_BOW - 1.2
    if x > x0 and BOW_REV:
        w = ((x - x0) / 1.2) ** 2
        zb, zt = pts[-1][2], pts[0][2]
        pts = [(px - BOW_REV * w * min(max((pz - zb) / (zt - zb), 0.0), 1.0), py, pz) for px, py, pz in pts]
    if FORWARD_HULL == "reference":
        q = lambda r: r * (1 - math.sqrt(max(1 - ((x - (X_BOW - r)) / r) ** 2, 0.0))) if x > X_BOW - r else 0.0
        dB, dT = q(R_FORE), q(R_TOP)
        if dB or dT:
            zb, zt = pts[-1][2], max(p[2] for p in pts)
            span = max(zt - zb, 1e-6)
            sc = max(span - dB - dT, 0.02 * span) / span
            pts = [(px, py, zb + dB + (pz - zb) * sc) for px, py, pz in pts]
        return pts
    xf = X_BOW - R_FORE
    if x > xf:
        tt = (x - xf) / R_FORE
        floor = pts[-1][2] + R_FORE * (1 - math.sqrt(max(1 - tt * tt, 0.0)))
        pts = [(px, py, max(pz, floor)) for px, py, pz in pts]
    return pts


def full_section(x):
    half = half_section(x)
    return half + [(px, -py, pz) for px, py, pz in half[1:-1]][::-1]


def stations():
    # Tuned longitudinal density (~135 stations) to hit <=50k tris total with zero shape loss
    xs = list(np.linspace(X_STERN + RF, X_BOW - 1.0, 23))  # round-2: station trim so hull-only export decimates under 50k
    xs += [X_BOW - 1.0 + 1.0 * math.sin(0.5 * math.pi * t) for t in np.linspace(0, 1, 12)[1:]]
    xs += list(np.linspace(X_FOIL - PK_X, X_FOIL + PK_X, 12))
    xs += [-0.50]  # round-5: sample max half-beam station exactly (beam 3.375)
    xs += list(np.linspace(X_T0, X_T1, 20))
    xs += list(np.linspace(X_STERN + RF, X_STERN + 1.6, 10))
    walls = [X_T0, X_T1]
    xs = sorted(set(round(x, 5) for x in xs))
    xs = [x for x in xs if min(abs(x - w) for w in walls) > 0.025] + walls
    xs = sorted(xs)
    out = [xs[0]]
    for x in xs[1:]:
        gap = 0.012 if x > X_BOW - 0.30 else 0.045
        if x - out[-1] > gap:
            out.append(x)
    if out[-1] < X_BOW:
        out[-1] = X_BOW
    return out


def offset_ring(ring, d):
    P = np.array([[p[1], p[2]] for p in ring])
    area = 0.5 * np.sum(P[:, 0] * np.roll(P[:, 1], -1) - np.roll(P[:, 0], -1) * P[:, 1])
    out = []
    for i in range(len(P)):
        a, b = P[i - 1], P[(i + 1) % len(P)]
        t = b - a
        nt = np.linalg.norm(t)
        t = t / nt if nt > 1e-9 else np.array([1.0, 0.0])
        nrm = np.array([-t[1], t[0]]) if area > 0 else np.array([t[1], -t[0]])
        q = P[i] + d * nrm
        out.append((ring[i][0], q[0], q[1]))
    return out


def band_s(half):
    P = np.array(half)[:, 1:]
    a = np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
    z0, z1 = half[I_LIP][2], half[I_BAND][2]
    out = []
    for k in range(len(half)):
        if k <= I_LIP:
            out.append(0.30 * a[k] / max(a[I_LIP], 1e-6))
        elif k <= I_BAND:
            out.append(0.30 + 0.25 * min(max((z0 - half[k][2]) / max(z0 - z1, 1e-6), 0.0), 1.0))
        else:
            out.append(0.55 + 0.45 * (a[k] - a[I_BAND]) / max(a[-1] - a[I_BAND], 1e-6))
    return out


def band_heights(x):
    h = raw_half(x, pocket=False)
    return h[I_LIP][2] - h[I_BAND][2], h[I_LIP][2] - chine_z(x)


def build_hull(mats, parent):
    xs = stations()
    base = full_section(xs[0])
    rings, xr = [], []
    for th in np.radians([90.0, 67.5, 45.0, 22.5]):
        r = [[X_STERN + RF - RF * math.sin(th), py, pz] for _, py, pz in offset_ring(base, RF * (1 - math.cos(th)))]
        hn = len(r) // 2 + 1
        for k in range(1, hn):
            r[k][2] = min(r[k][2], r[k - 1][2])
            if k < hn - 1:
                r[len(r) - k][2] = r[k][2]
        rings.append([tuple(p) for p in r])
        xr.append(X_STERN + RF - RF * math.sin(th))
    rings += [full_section(x) for x in xs]
    xr += xs

    # Symmetrically close both stern transom and blunt bow tip with quad/tri strips -> 0 non-manifold edges!
    v, f, _, fv = loft(rings, cap_start="sym", cap_end="sym")
    n = len(rings[0])
    nh = n // 2 + 1
    kh = lambda j: j if j < nh else n - j
    pod = [pod_depth(x) > 0 or coaming(x) > 0 for x in xr]
    mi = []
    for fi, j in enumerate(fv):
        if j < 0:
            mi.append(0)
            continue
        i = fi // n
        lo, hi = sorted((kh(j), kh((j + 1) % n)))
        inpod = pod[i] or pod[i + 1]
        if hi <= ND - 1:
            if inpod and lo >= 5 and hi <= 12:
                mi.append(3)
            elif inpod and lo >= 12 and hi <= 14:
                mi.append(2)
            else:
                mi.append(1)
        elif lo >= ND - 1 and hi <= ND + 3:
            mi.append(1 if xr[i] > X_FOIL + 1.2 else 2)   # v10: no black rub rail on the white forebody
        else:
            mi.append(0)

    ob = new_obj(
        "Hull", v, f, None,
        [mats["livery"], mats["deck"], mats["trim"], mats["cockpit"]],
        mi, parent=parent, sharp_deg=48, weld_dist=5e-5,
    )
    S = [band_s(r[:nh]) for r in rings]
    me = ob.data
    uvl = me.uv_layers.new(name="UVMap")
    # v11: the weld in finalize_mesh renumbers vertices, so find each one's loft (ring, column) by position, not by index
    from mathutils import kdtree
    kd = kdtree.KDTree(len(v))
    for vi_, co in enumerate(v):
        kd.insert(co, vi_)
    kd.balance()
    src = [kd.find(vt.co)[1] for vt in me.vertices]
    for poly in me.polygons:
        if all(me.vertices[vi].co.x < X_STERN + 0.005 for vi in poly.vertices):
            for li in poly.loop_indices:
                uvl.data[li].uv = (0.0015, 0.40)
            continue
        if all(me.vertices[vi].co.x > X_BOW - 0.005 for vi in poly.vertices):
            for li in poly.loop_indices:
                uvl.data[li].uv = (0.9985, 0.25)
            continue
        port = sum(me.vertices[vi].co.y for vi in poly.vertices) >= 0
        for li in poly.loop_indices:
            vx = src[me.loops[li].vertex_index]
            ci = min(max(vx // n, 0), len(xr) - 1)
            cj = vx % n
            uu = min(max((xr[ci] - X_STERN) / LOA, 0.0015), 0.9985)
            sv = S[ci][kh(cj)]
            uvl.data[li].uv = (uu, 0.5 * sv if port else 0.5 + 0.5 * sv)
    bv = ob.modifiers.new("Bevel", "BEVEL")   # 1.5 cm satin edge highlights on coaming lips, spine, chines and the deck edge
    bv.limit_method = "ANGLE"
    bv.angle_limit = math.radians(60)
    bv.width = 0.015
    bv.segments = 2
    wn = ob.modifiers.new("WeightedNormals", "WEIGHTED_NORMAL")
    wn.keep_sharp = True
    return ob


def build_foil_pockets(mats, parent):
    """Closed manifold dark inserts inside each foil-arm pocket (0 non-manifold edges)."""
    N = 11
    verts, faces = [], []
    for side in (1, -1):
        rings = []
        for r in range(N):
            outer_row, inner_row = [], []
            for c in range(N):
                s_, t_ = 2 * c / (N - 1) - 1, 2 * r / (N - 1) - 1
                m = max(abs(s_), abs(t_))
                sc = m / max((abs(s_) ** 4 + abs(t_) ** 4) ** 0.25, 1e-9) if m > 0 else 0.0
                x = X_FOIL + 0.44 * s_ * sc
                z = foil_z() - 0.03 + 0.10 * t_ * sc
                y = side_y(x, z) - PK_D * pocket_w(x, z) + 0.006
                outer_row.append((x, side * y, z))
                inner_row.append((x, side * (y - 0.015), z))
            ring = outer_row + list(reversed(inner_row))
            if side < 0:
                ring = list(reversed(ring))
            rings.append(ring)
        pv, pf, _, _ = loft(rings, close_ring=True, cap_start=True, cap_end=True)
        off = len(verts)
        verts += pv
        faces += [tuple(idx + off for idx in fc) for fc in pf]
    ob = new_obj("FoilPockets", verts, faces, None, [mats["cockpit"]], parent=parent, sharp_deg=75)
    world_uv(ob)
    return ob


# ---------------------------------------------------------------- appendages

def foil_pivot(side):
    # pinned to the v10 cant axis (manifest pivots / sim loader); the v11 V underbody moved the hull side outboard
    return (X_FOIL, side * 0.716239, foil_z())


def pivot_empty(name, loc, parent, rot=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(e)
    e.parent = parent
    e.location = loc
    e.rotation_euler = rot
    e.empty_display_size = 0.3
    return e


def bulb(x_nose, y, z, L, R, nr=22, nc=14):
    rings = []
    for kk in range(1, nr):
        s_ = kk / nr
        r = R * math.sqrt(1 - (1 - s_ / 0.25) ** 2) if s_ < 0.25 else R * (1 - ((s_ - 0.25) / 0.75) ** 2) ** 1.4
        r = max(r, 0.003)
        rings.append([
            (x_nose - L * s_, y + r * math.cos(2 * math.pi * j / nc), z + r * math.sin(2 * math.pi * j / nc))
            for j in range(nc)
        ])
    return loft(rings, cap_start=True, cap_end=True)


def merge_mi(parts):
    v, f, uv, mi = [], [], [], []
    for (pv, pf, puv, _), m in parts:
        off = len(v)
        v += pv
        uv += puv
        f += [tuple(i + off for i in face) for face in pf]
        mi += [m(k) if callable(m) else m for k in range(len(pf))]
    return v, f, uv, mi


def t_wing(x, y, z, span, c_root, c_tip, thick, droop_deg, W=22):
    td = math.tan(math.radians(droop_deg))
    wp, wc = [], []
    for i in range(W + 1):
        q = 2 * i / W - 1
        a = abs(q)
        wp.append((x, y + q * span / 2, z - td * (a * span / 2) * (0.6 + 0.4 * a)))
        c = c_root - (c_root - c_tip) * a
        if a > 0.90:
            c *= math.sqrt(max(1 - ((a - 0.90) / 0.10) ** 2, 0.06))
        wc.append(c)
    return sweep(wp, wc, thick, le_frac=0.30, n=12)


def foil_wing(side, tip):
    """Swept T-wing with dihedral break at the bulb + separate flap (refs: front studio, foil close-up).
    Outer tip droops 0.24 m below bulb (draft 3.50), inner tip rises 0.24; tips sweep aft 0.38 m."""
    span, W = 2.50, 18
    main_path, flap_path, main_ch, flap_ch = [], [], [], []
    for i in range(W + 1):
        q = 2 * i / W - 1            # -1..1 across wing, + = port
        a = abs(q)
        so = side * q                # +1 outer tip, -1 inner tip
        y = tip[1] + q * span / 2
        z = tip[2] - 0.24 * so
        x = tip[0] + 0.06 - 0.38 * a ** 1.4
        c = 0.48 - 0.30 * a
        if a > 0.90:
            c *= math.sqrt(max(1 - ((a - 0.90) / 0.10) ** 2, 0.10))
        main_path.append((x, y, z)); main_ch.append(0.74 * c)
        flap_path.append((x - 0.40 * c, y, z - 0.018)); flap_ch.append(0.34 * c)
    main = sweep(main_path, main_ch, 0.10, le_frac=0.40, n=10)
    flap = sweep(flap_path, flap_ch, 0.07, le_frac=0.25, n=8)
    return main, flap


def build_foil(side, mats, parent):
    name = "Port" if side > 0 else "Stbd"
    piv = pivot_empty(f"Pivot_Foil_{name}", foil_pivot(side), parent)
    pz = foil_pivot(side)[2]
    # Integrator 2026-12-15: S-curve arm in front view (front studio rendering): shoulder out through
    # the topsides, bow outboard, curve back in to the bulb at y 2.518.
    # Round-4 (Grant photo + crane refs): the old curve was a shallow C (max y 2.68 at 52% of the
    # drop, lower leg near-vertical into the bulb). Real arm: pronounced shoulder arch out of the
    # topsides, upper leg held inboard longer, bow pushed lower and further out (max y ~2.84 at
    # ~68% of the drop), then a long inward diagonal sweep into the bulb with a visible elbow.
    # Pivot (cant axis) and bulb station unchanged; arm is black carbon full length (no white section).
    ty = 2.518 - abs(foil_pivot(side)[1])     # bulb offset from pivot
    tz = FOIL_TIP_Z - pz
    # Round-6 (Grant: rematch S curve to picture, round-5 was a bit off):
    # pixel centerline re-extracted from refs/grant-ac40-arm-squiggle.jpg.
    # Round-5 trace endpoints were wrong (root 36 px too low inside the hull,
    # bulb 22 px too low, crest/long-run points 13-25 px under the arm), which
    # inflated deviation to 0.289 of chord and mapped it onto the pivot->bulb
    # chord: crest arrived too early (dev peak s=0.41 of the visible arm),
    # exit tangent only 7 deg off chord, bulb approach 25 deg.
    # Corrected visible-arm profile (hull exit -> bulb): deviation peaks
    # 0.239 of chord at s=0.58, exit tangent 20 deg off chord (steep concave
    # rise), bulb tangent 36 deg (long run still descending into the bulb).
    # Ctrl below maps that profile, unscaled, onto the deployed hull-exit
    # (y 1.58, z -0.10) -> bulb chord; pre-exit points bend from the cant
    # pivot to meet the exit tangent. Crest max y ~2.88 at z ~-1.95.
    # Shape copied, canted-up pose not copied. Pivot/bulb/draft unchanged.
    ctrl = [
        (-0.42, 0.03), (0.000, 0.000), (0.420, -0.160), (0.680, -0.380),
        (0.864, -0.545), (1.026, -0.766), (1.202, -0.983), (1.447, -1.214),
        (1.693, -1.444), (1.915, -1.681), (2.080, -1.936), (2.159, -2.183),
        (2.162, -2.453), (2.102, -2.742), (2.011, -3.040), (1.931, -3.301),
        (1.889, -3.483), (ty, tz),
    ]
    # Round-8 (Grant: arm is not a smooth S, it has a bend; and top-down
    # the arms go straight out, no forward/back angling): the round-6
    # Catmull-Rom through the trace is only C1 -- tangent reversed 23 deg
    # in total, curvature jumped 1.47 /m between non-uniform rings --
    # and round-7's plan aft-sweep was wrong. Now: G2 penalized cubic
    # B-spline through the same trace (exit/crest/bulb weighted, endpoints
    # exact, crest max y ~2.87 world, uniform 86 mm rings, tangent
    # rotation monotonic, no elbow), centreline x constant so the arm
    # goes straight out in plan. Round-7 chord taper and root seating
    # below are kept; pivot/bulb/beam/draft/outline unchanged.
    wts = [1.0] * len(ctrl)
    wts[4] = 2.0
    wts[11] = wts[12] = wts[13] = 2.5
    wts[-2] = 2.0
    raw = fair_bspline_path(ctrl, nc=12, lam=0.3, weights=wts, rings=60)
    path = [(0.0, side * float(q[0]), float(q[1])) for q in raw]
    path[-1] = (0.0, side * ty, tz)
    # Chord now tapers by spanwise station, not path index: the old
    # 0.85 m root chord stayed broad past the hull exit (the paddle in
    # top view). 0.80 inside the hull -> ~0.59 at the exit -> 0.44 at
    # the bulb, so leading/trailing edges converge smoothly into the
    # housing instead of stepping at the hull side.
    ch = []
    for q in raw:
        u = min(max(float(q[0]) / ty, 0.0), 1.0)
        ch.append(0.80 - 0.36 * u ** 0.75)
    # Thickness ratio 0.14 -> 0.15 keeps absolute thickness near the
    # round-2 ref width (root ~120 mm, exit ~89 mm) despite the
    # narrower plan chord, so the front view does not go wire-thin.
    arm = sweep(path, ch, 0.15, le_frac=0.40, n=10)
    tip = path[-1]
    wing, flap = foil_wing(side, tip)
    blb = bulb(tip[0] + 0.42, tip[1], tip[2], 0.92, 0.080)
    v, f, uv, mi = merge_mi([(arm, 0), (wing, 0), (flap, 0), (blb, 0)])
    ob = new_obj(f"FoilArm_{name}", v, f, uv, [mats["foil"]], mi, parent=piv, sharp_deg=60)
    ob["appendage"] = True
    # faired canting housing: a long blister on the hull side round the arm's bearing (static, part of the hull)
    # Round-4: tucked inside the plan outline (was ymax 1.737, 49 mm past hull max 1.688, a bump in top view).
    # Round-7: shortened/narrowed to the arm root chord (x 0.45..-0.67,
    # ymax ~1.65) so its ends fair into the swept arm edges instead of
    # standing proud fore and aft of them as a notch in top view.
    px, py, pz = foil_pivot(side)
    hy = side * (side_y(px, pz) - 0.125)
    hv, hf, huv, _ = bulb(px + 0.50, hy, pz + 0.01, 1.12, 0.12, 22, 16)
    new_obj(f"FoilHousing_{name}", hv, hf, huv, [mats["cockpit"]], [0] * len(hf), parent=parent, sharp_deg=60)
    return piv


def build_rudder(mats, parent):
    zd = deck_z(X_STERN + RF)
    piv = pivot_empty("Pivot_Rudder", (X_RUD, 0, zd), parent)
    zt = RUD_TIP_Z - zd
    rk = math.tan(math.radians(3.0))
    path = [(-rk * (0.06 - z), 0, z) for z in np.linspace(0.06, zt, 16)]
    t = np.linspace(0, 1, len(path))
    blade = sweep(path, list(0.30 - 0.15 * t ** 0.8), 0.10, le_frac=0.30, n=12)   # v10: sleeker taper
    xt = path[-1][0]
    cap = tube((0, 0, 0.04), (0, 0, 0.11), 0.035, 0.028, 12)
    elev = t_wing(xt + 0.02, 0.0, zt, 1.45, 0.26, 0.09, 0.12, 3.0, W=20)
    blb = bulb(xt + 0.24, 0.0, zt, 0.58, 0.034, 18, 12)
    v, f, uv, mi = merge([(blade, 0), (cap, 1), (elev, 0), (blb, 0)])
    ob = new_obj("Rudder", v, f, uv, [mats["foil"], mats["hardware"]], mi, parent=piv, sharp_deg=60)
    ob["appendage"] = True
    # v10: rudder cassette -- a black faired box round the stock, from inside the transom to ~0.42 m above the aft
    # deck, with a raked gantry strut forward to the deck (static: the stock turns inside it)
    def rrect(x, y, z, hx, hy, r=0.05, nseg=4):
        pts = []
        for cx, cy, a0 in ((hx - r, hy - r, 0), (-hx + r, hy - r, 90), (-hx + r, -hy + r, 180), (hx - r, -hy + r, 270)):
            for k in range(nseg + 1):
                a = math.radians(a0 + 90 * k / nseg)
                pts.append((x + cx + r * math.cos(a), y + cy + r * math.sin(a), z))
        return pts
    xc = X_RUD + 0.02
    rings = [rrect(xc, 0, zd - 0.25, 0.26, 0.10), rrect(xc, 0, zd + 0.30, 0.24, 0.09), rrect(xc - 0.03, 0, zd + 0.42, 0.20, 0.08)]
    cv, cf, cuv, _ = loft(rings, close_ring=True, cap_start=True, cap_end=True)
    gv, gf, guv, _ = sweep([(xc + 0.15, 0, zd + 0.36), (xc + 0.75, 0, zd + 0.02)], [0.10, 0.14], 0.35, le_frac=0.5, n=10)
    v, f, uv, mi = merge_mi([((cv, cf, cuv, None), 0), ((gv, gf, guv, None), 0)])
    new_obj("RudderCassette", v, f, uv, [mats["trim"]], mi, parent=parent, sharp_deg=40)
    return piv


# ---------------------------------------------------------------- rig & deck gear

def stem_head():
    return (5.802469 * SX, 0.0, 1.082882)


JIB_I, JIB_J = 16.22, 4.77   # v11: reference sheet forestay height above the deck and tack forward of the mast


def sprit_tip():
    sx, _, sz = stem_head()
    return (sx + 0.42, 0.0, sz + 0.01)


def forestay_tack():
    return sprit_tip()   # integrator: jib tack at the sprit tip, not on deck


def build_boom_sails(mats, piv):
    """Boom + twin-skin main + jib, RIG_REFERENCE only (never ships hull-only).
    Local frame = mast pivot frame (raked). Twin skin: two membranes offset either
    side of centreline at the luff, closing to the leech."""
    # boom: low, from gooseneck aft ~5.4 m
    v, f, uv, _ = sweep([(0.05, 0, 0.95), (-2.6, 0, 1.02), (-5.35, 0, 1.18)],
                        [0.30, 0.26, 0.16], 0.45, le_frac=0.3, n=10)
    new_obj("Boom", v, f, uv, [mats["hardware"]], parent=piv)
    # twin-skin main: horizontal sections, luff at mast, square-ish head, roach leech
    for sgn, nm in ((1, "MainSail_Port"), (-1, "MainSail_Stbd")):
        rings = []
        for i in range(13):
            t = i / 12
            z = 1.15 + t * (MAST_LEN - 1.55)
            chord = 5.30 * (1 - t) + 1.55 * t + 0.55 * math.sin(math.pi * t)
            off = sgn * 0.17 * (1 - 0.55 * t)
            ring = []
            for j in range(9):
                u = j / 8
                x = -0.05 - chord * u
                y = off * math.sin(math.pi * min(u * 1.15, 1.0)) ** 0.7
                ring.append((x, y, z + 0.25 * u * t))
            rings.append(ring)
        v, f, uv, _ = loft(rings, close_ring=False, cap_start=False, cap_end=False)
        ob = new_obj(nm, v, f, uv, [mats["sail"]], parent=piv, sharp_deg=70)
        sol = ob.modifiers.new("Skin", "SOLIDIFY"); sol.thickness = 0.012
    # jib: forestay tack (sprit tip, world) to hounds, clew over the self-tacking car.
    # Built in world frame under root via pivot inverse at build time in build_mast caller:
    # here approximated in mast-local frame (rake 3 deg, small error acceptable for reference).
    tack = np.array(sprit_tip()) - np.array([X_MAST, 0, deck_z(X_MAST)])
    head = np.array([0.02, 0, JIB_I])
    clew = np.array([1.62 - X_MAST, 0, 1.15])
    rings = []
    for i in range(11):
        t = i / 10
        luff = tack + (head - tack) * t
        leech_top = head
        clew_t = clew + (head - clew) * t ** 1.15
        ring = []
        for j in range(7):
            u = j / 6
            p = luff + (clew_t - luff) * u
            p = p + np.array([0, 0.10 * math.sin(math.pi * u) * (1 - t), 0])
            ring.append(tuple(p))
        rings.append(ring)
    v, f, uv, _ = loft(rings, close_ring=False, cap_start=False, cap_end=False)
    ob = new_obj("JibSail", v, f, uv, [mats["sail"]], parent=piv, sharp_deg=70)
    sol = ob.modifiers.new("Skin", "SOLIDIFY"); sol.thickness = 0.010


def build_mast(mats, parent):
    piv = pivot_empty("Pivot_Mast", (X_MAST, 0, deck_z(X_MAST)), parent, (0, -MAST_RAKE, 0))
    path = [(0, 0, z) for z in np.linspace(-0.25, MAST_LEN, 30)]
    t = np.linspace(0, 1, len(path))
    # D-section 250 x 394 mm (Ancasta/McConaghy): chord 0.42 tapering, width ratio 0.60
    ch = [0.42 if tt < 0.55 else 0.42 - 0.20 * ((tt - 0.55) / 0.45) ** 1.4 for tt in t]
    v, f, uv, _ = sweep(path, ch, 0.0, le_frac=0.18, sec=dsec(14, 0.60))
    new_obj("Mast", v, f, uv, [mats["hardware"]], parent=piv)
    build_boom_sails(mats, piv)
    bpy.context.view_layer.update()
    inv = piv.matrix_world.inverted()
    loc = lambda p: tuple(inv @ Vector(p))
    parts = []
    xc = X_MAST - 0.75
    for side in (1, -1):
        yc = side * (deck_hb(xc) - 0.12)
        chain = loc((xc, yc, deck_z(xc, abs(yc)) - 0.01))
        root = (-0.08, 0.0, SPREADER_H)
        tipp = (-0.08 - SPREADER_L * math.sin(SPREADER_SWEEP), side * SPREADER_L * math.cos(SPREADER_SWEEP), SPREADER_H)
        sp = smooth_path([root, tuple(0.5 * (np.array(root) + np.array(tipp))), tipp], 4)
        parts.append((sweep(sp, list(np.linspace(0.13, 0.08, len(sp))), 0.24, le_frac=0.35, n=10), 0))
        cap = (-0.05, 0.0, MAST_LEN * 0.86)
        parts.append((tube(cap, tipp, 0.011, n=8), 0))
        parts.append((tube(tipp, chain, 0.011, n=8), 0))
        parts.append((tube((-0.05, 0.0, SPREADER_H - 0.25), chain, 0.010, n=8), 0))
    parts.append((tube((0.05, 0.0, JIB_I / math.cos(MAST_RAKE)), loc(forestay_tack()), 0.013, n=8), 0))
    v, f, uv, mi = merge(parts)
    new_obj("Rigging", v, f, uv, [mats["hardware"]], mi, parent=piv)
    return piv


def deck_pad(xc, yc, r, h):
    rings = [
        [
            (xc + rr * math.cos(a), yc + rr * math.sin(a),
             surface_z(xc + rr * math.cos(a), yc + rr * math.sin(a)) + hh)
            for a in np.linspace(0, 2 * math.pi, 14, endpoint=False)
        ]
        for rr, hh in ((r, -0.004), (r, 0.0), (0.8 * r, 0.8 * h), (0.4 * r, h), (0.04 * r, h))
    ]
    return loft(rings)


def deck_track(xc, bow, half, w=0.07, h=0.007, arch=0.0):
    rings = []
    for y in np.linspace(-half, half, 29):
        x = xc - bow * (1 - (y / half) ** 2)
        T = np.array([2 * bow * y / half ** 2, 1.0])
        T /= np.linalg.norm(T)
        N = np.array([T[1], -T[0]])
        prof = []
        for o, hh in ((-0.5, -0.004), (-0.5, 0.0), (-0.3, 0.8), (0.0, 1.0), (0.3, 0.8), (0.5, 0.0), (0.5, -0.004)):
            px, py = x + N[0] * o * w, y + N[1] * o * w
            lift = arch * (1 - (y / half) ** 2) ** 2 if hh > 0 else 0.0
            prof.append((px, py, surface_z(px, py) + (hh * h + lift if hh > 0 else hh)))
        rings.append(prof)
    return loft(rings)


def build_deck_gear(mats, parent):
    parts = []
    xt = X_STERN + 0.75
    half = deck_hb(xt) - 0.22
    parts.append((deck_track(xt, 0.10, half, w=0.09, h=0.020, arch=0.030), 0))
    for side in (1, -1):
        parts.append((deck_pad(xt - 0.10, side * (half + 0.06), 0.06, 0.008), 0))
    sx, _, _ = stem_head()
    parts.append((deck_pad(sx - 0.10, 0.0, 0.05, 0.010), 0))
    # (the old torus + spoke wheels lived here: replaced by the sculpted helm in build_helm)
    v, f, uv, mi = merge(parts)
    return new_obj("DeckGear", v, f, uv, [mats["metal"]], mi, parent=parent, weld_dist=5e-5)


def build_bowsprit(mats, parent):
    sx, _, sz = stem_head()
    v, f, uv, _ = tube((sx - 0.45, 0, sz - 0.035), sprit_tip(), 0.048, 0.030, n=12)
    return new_obj("Bowsprit", v, f, uv, [mats["hardware"]], parent=parent)


# ---------------------------------------------------------------- v14: deck & cockpit detail (AC40 helm / foredeck reference POVs)
# Hull colours stay (white / blue / black livery). The reference photos only drive texture + geometry: satin carbon cockpit tubs,
# charcoal EVA non-skid pads, a self-tacking jib track, a flush hatch, a sculpted mast collar, F1-style wheels, telemetry consoles and
# thick acrylic aero screens. Every new part hugs the built hull (ray-cast against it), so nothing floats or digs in.
from mathutils.bvhtree import BVHTree
from mathutils import Euler

_BVH = None


def set_hull_bvh(ob):
    global _BVH
    me = ob.data
    _BVH = BVHTree.FromPolygons([tuple(v.co) for v in me.vertices], [tuple(p.vertices) for p in me.polygons])


def surface_z(x, y):
    if _BVH is not None:
        hit = _BVH.ray_cast((float(x), float(y), 4.0), (0.0, 0.0, -1.0))
        if hit[0] is not None:
            return float(hit[0].z)
    pts = raw_half(x)[:ND]
    return float(np.interp(abs(y), [p[1] for p in pts], [p[2] for p in pts]))


def _kk(x):
    return (deck_hb(x) - radii(x)[0]) / DECK_N[-1]


def ycol(x, c):
    """Half-width (m, +y side) of deck column c at x, with the pod corner inset applied."""
    return deck_cols(x, _kk(x))[c]


def _vf(bm):
    bm.verts.ensure_lookup_table()
    idx = {p: i for i, p in enumerate(bm.verts)}
    v = [tuple(p.co) for p in bm.verts]
    return v, [tuple(idx[q] for q in f.verts) for f in bm.faces], [(0.0, 0.0)] * len(v), None


def rbox(c, size, rot=(0.0, 0.0, 0.0), r=0.004, seg=2):
    """Box with rounded / chamfered edges (r metres), centred on c, rotated by Euler rot."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for p in bm.verts:
        p.co.x *= size[0]
        p.co.y *= size[1]
        p.co.z *= size[2]
    if r > 0:
        bmesh.ops.bevel(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces), offset=min(r, 0.45 * min(size)),
                        segments=seg, affect="EDGES")
    M = Matrix.Translation(Vector(c)) @ Euler(rot).to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=M, verts=bm.verts)
    out = _vf(bm)
    bm.free()
    return out


def disc(c, axis, r, h, n=18):
    c, axis = np.array(c, float), np.array(axis, float)
    axis /= np.linalg.norm(axis)
    return tube(c - axis * h / 2, c + axis * h / 2, r, n=n)


def solid_grid(P, depth=0.006):
    """Closed solid from a top grid P[i][j] (CCW seen from +z): a parallel bottom grid `depth` lower (buried under the hull) and a skirt."""
    N, M = len(P), len(P[0])
    verts = [tuple(p) for row in P for p in row]
    nb = len(verts)
    verts += [(p[0], p[1], p[2] - depth) for row in P for p in row]
    ix = lambda i, j: i * M + j
    faces = [(ix(i, j), ix(i + 1, j), ix(i + 1, j + 1), ix(i, j + 1)) for i in range(N - 1) for j in range(M - 1)]
    faces += [(nb + ix(i, j + 1), nb + ix(i + 1, j + 1), nb + ix(i + 1, j), nb + ix(i, j)) for i in range(N - 1) for j in range(M - 1)]
    loop = [(i, 0) for i in range(N)] + [(N - 1, j) for j in range(1, M)] + [(i, M - 1) for i in range(N - 2, -1, -1)] + [(0, j) for j in range(M - 2, 0, -1)]
    L = len(loop)
    for k in range(L):
        a, b = ix(*loop[k]), ix(*loop[(k + 1) % L])
        faces.append((a, b, nb + b, nb + a))
    return verts, faces, [(0.0, 0.0)] * len(verts), None


def conformal_pad(x0, x1, ylo, yhi, h=0.003, ch=0.004, step=0.10):
    """Chamfered pad (h metres proud) hugging the hull top between x0..x1 and ylo(x)..yhi(x)."""
    flo = ylo if callable(ylo) else (lambda x, v=ylo: v)
    fhi = yhi if callable(yhi) else (lambda x, v=yhi: v)
    xm = 0.5 * (x0 + x1)
    L, W = x1 - x0, abs(fhi(xm) - flo(xm))
    if L < 0.05 or W < 0.04:
        return None
    cu, cv = min(ch / L, 0.2), min(ch / W, 0.2)
    us = [0.0] + list(np.linspace(cu, 1 - cu, max(2, int(L / step)) + 1)) + [1.0]
    vs = [0.0] + list(np.linspace(cv, 1 - cv, max(2, int(W / step)) + 1)) + [1.0]
    P = []
    for ui, u in enumerate(us):
        x = x0 + u * L
        lo, hi = flo(x), fhi(x)
        row = []
        for vi, v in enumerate(vs):
            y = lo + v * (hi - lo)
            edge = ui in (0, len(us) - 1) or vi in (0, len(vs) - 1)
            row.append((x, y, surface_z(x, y) + (0.0005 if edge else h)))
        P.append(row)
    if fhi(xm) < flo(xm):
        P = [row[::-1] for row in P]
    return solid_grid(P)


def outline_sweep(P, out, up, prof, close=True):
    """Sweep a closed cross-section prof[(d, h)] along the outline P: d along `out`, h along `up` per point."""
    rings = [[tuple(np.array(p) + np.array(o) * d + np.array(u) * h) for d, h in prof] for p, o, u in zip(P, out, up)]
    if close:
        rings.append(rings[0])
    return loft(rings, close_ring=True, cap_start=not close, cap_end=not close)


def xy_outward(P):
    """Outward unit normals (xy plane) of a closed outline P (any winding)."""
    A = np.array([[p[0], p[1]] for p in P])
    area = 0.5 * np.sum(A[:, 0] * np.roll(A[:, 1], -1) - np.roll(A[:, 0], -1) * A[:, 1])
    T = np.roll(A, -1, axis=0) - np.roll(A, 1, axis=0)
    T /= np.maximum(np.linalg.norm(T, axis=1, keepdims=True), 1e-9)
    N = np.stack([T[:, 1], -T[:, 0]], axis=1)
    if area < 0:
        N = -N
    return [(n[0], n[1], 0.0) for n in N]


def rrect(cx, cy, hx, hy, r, per=7):
    """Rounded-rectangle outline, CCW."""
    pts = []
    for (ccx, ccy, a0) in ((cx + hx - r, cy + hy - r, 0), (cx - hx + r, cy + hy - r, 90), (cx - hx + r, cy - hy + r, 180), (cx + hx - r, cy - hy + r, 270)):
        for k in range(per):
            a = math.radians(a0 + 90 * k / (per - 1))
            pts.append((ccx + r * math.cos(a), ccy + r * math.sin(a)))
    return pts


def world_uv(ob, per_m=1.0):
    """Planar UVs by dominant face normal, 1 UV unit = 1/per_m metres: equal texel density on every new part (parts sit at the root's origin)."""
    me = ob.data
    uvl = me.uv_layers.get("UVMap") or me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        n = poly.normal
        ax = max(range(3), key=lambda a: abs(n[a]))
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uv = (co.x, co.y) if ax == 2 else ((co.x, co.z) if ax == 1 else (co.y, co.z))
            uvl.data[li].uv = (uv[0] * per_m, uv[1] * per_m)


def add_obj(name, parts, mats_list, parent, sharp=52, weld=2e-5, uv=True):
    parts = [(p, m) for p, m in parts if p is not None]
    if not parts:
        return None
    v, f, u, mi = merge(parts)
    ob = new_obj(name, v, f, u, mats_list, mi, parent=parent, sharp_deg=sharp, weld_dist=weld)
    if uv:
        world_uv(ob)
    return ob


def pivot_matrix(name, loc, parent, cols):
    e = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(e)
    e.parent = parent
    e.location = loc
    M = Matrix([[cols[0][0], cols[1][0], cols[2][0]], [cols[0][1], cols[1][1], cols[2][1]], [cols[0][2], cols[1][2], cols[2][2]]])
    e.rotation_euler = M.to_euler()
    e.empty_display_size = 0.15
    return e


# ---- cockpit: tubs, ribs, footwell steps, coaming rails
POD_SUBS = ((X_T0, X_DIV), (X_DIV, X_T1))


def pod_loop(side):
    xs = X_T0 + (X_T1 - X_T0) * (0.5 - 0.5 * np.cos(np.linspace(0, math.pi, 48)))
    inner, outer = [], []
    for x in xs:
        yi, yo = ycol(x, 6), ycol(x, 12) + 0.012
        if yo - yi > 0.05:
            inner.append((x, side * yi))
            outer.append((x, side * yo))
    return inner + outer[::-1]


def build_cockpit_detail(mats, parent):
    carbon, pad = [], []
    for side in (1, -1):
        # coaming rail: a rolled satin-carbon lip round the whole pod rim (1.2 cm radius, rounded / bevelled)
        loop = pod_loop(side)
        P = [(x, y, surface_z(x, y)) for x, y in loop]
        prof = [(-0.006, -0.02), (-0.006, 0.004), (-0.002, 0.009), (0.006, 0.0115), (0.014, 0.009), (0.020, 0.004), (0.022, -0.004), (0.022, -0.02)]
        carbon.append((outline_sweep(P, xy_outward(P), [(0, 0, 1)] * len(P), prof), 0))
        for (xa, xb) in POD_SUBS:
            lo = lambda x, s=side: s * ycol(x, 8) if s > 0 else s * ycol(x, 10)
            hi = lambda x, s=side: s * ycol(x, 10) if s > 0 else s * ycol(x, 8)
            # cockpit sole: grippy EVA pad
            pad.append((conformal_pad(xa + 0.32, xb - 0.32, lo, hi, h=0.004, ch=0.006, step=0.16), 0))
            # footwell step: a satin-carbon tread along the outer wall (6 cm), under the crew's feet
            slo = lambda x, s=side: s * (ycol(x, 10) + 0.03) if s > 0 else s * (ycol(x, 11) - 0.03)
            shi = lambda x, s=side: s * (ycol(x, 11) - 0.03) if s > 0 else s * (ycol(x, 10) + 0.03)
            carbon.append((conformal_pad(xa + 0.45, xb - 0.45, slo, shi, h=0.06, ch=0.012, step=0.18), 0))
            # moulded cross ribs every ~0.4 m: reads as a structural monocoque, not a smooth bowl
            n = max(2, int((xb - xa - 0.5) / 0.42))
            for k in range(n):
                xr = xa + 0.30 + (xb - xa - 0.60) * (k + 0.5) / n
                rlo = lambda x, s=side: s * ycol(x, 7) if s > 0 else s * ycol(x, 11)
                rhi = lambda x, s=side: s * ycol(x, 11) if s > 0 else s * ycol(x, 7)
                carbon.append((conformal_pad(xr - 0.02, xr + 0.02, rlo, rhi, h=0.016, ch=0.005, step=0.10), 0))
            # inner-wall panel (towards the spine): shallow chamfered pocket frame
            plo = lambda x, s=side: s * (ycol(x, 6) + 0.035) if s > 0 else s * (ycol(x, 7) - 0.035)
            phi = lambda x, s=side: s * (ycol(x, 7) - 0.035) if s > 0 else s * (ycol(x, 6) + 0.035)
            carbon.append((conformal_pad(xa + 0.40, xb - 0.40, plo, phi, h=0.008, ch=0.006, step=0.18), 0))
    # integrator: moulded seat backs at pod aft ends + footrest bars (overhead ref)
    for side in (1, -1):
        for (xa, xb) in POD_SUBS:
            yc = side * 0.5 * (ycol(xb - 0.55, 7) + ycol(xb - 0.55, 11))
            z0 = surface_z(xb - 0.55, yc)
            carbon.append((rbox((xb - 0.62, yc, z0 + 0.10), (0.10, 0.52, 0.24),
                                rot=(0, math.radians(-18), 0), r=0.03, seg=2), 0))
            carbon.append((tube((xa + 0.55, yc - side * 0.22, surface_z(xa + 0.55, yc) + 0.09),
                                (xa + 0.55, yc + side * 0.22, surface_z(xa + 0.55, yc) + 0.09),
                                0.018, n=8), 0))
    add_obj("CockpitDetail", carbon, [mats["cockpit"]], parent, sharp=45)
    add_obj("CockpitPads", pad, [mats["pad"]], parent, sharp=45)


# ---- deck: non-skid pads between satin-carbon channels
def build_deck_pads(mats, parent):
    hw = lambda x: deck_hb(x)
    parts = []

    def both(x0, x1, lo, hi, h=0.003):
        for s in (1, -1):
            flo = (lambda x, f=lo: f(x)) if s > 0 else (lambda x, f=hi: -f(x))
            fhi = (lambda x, f=hi: f(x)) if s > 0 else (lambda x, f=lo: -f(x))
            parts.append((conformal_pad(x0, x1, flo, fhi, h=h, ch=0.005, step=0.22), 0))

    spine_hi = lambda x: ycol(x, 6) - 0.07
    for a, b in ((-4.15, -3.50), (-3.43, -2.78), (-2.71, -2.06), (-1.99, -1.34), (-1.27, -0.62)):
        both(a, b, lambda x: 0.045, spine_hi)
    side_lo, side_hi = (lambda x: ycol(x, 14) + 0.05), (lambda x: hw(x) - 0.13)
    for a, b in ((-4.20, -3.35), (-3.28, -2.43), (-2.36, -1.51), (-1.44, -0.62)):
        both(a, b, side_lo, side_hi)
    both(-5.60, -4.55, lambda x: 0.045, lambda x: hw(x) - 0.18)
    # integrator: foredeck pad grid removed (read as solar panels; refs show clean foredeck)
    add_obj("DeckPads", parts, [mats["pad"]], parent, sharp=45)


# ---- jib track, car, control lines
JIB_XC, JIB_BOW, JIB_HALF = 1.40 * SX, -0.22, 0.85


def jib_x(y):
    return JIB_XC - JIB_BOW * (1 - (y / JIB_HALF) ** 2)


def build_jib_track(mats, parent):
    track = [(deck_track(JIB_XC, JIB_BOW, JIB_HALF, w=0.05, h=0.016), 0)]
    for s in (1, -1):
        y = s * (JIB_HALF + 0.045)
        z = surface_z(jib_x(y), y)
        track.append((rbox((jib_x(y), y, z + 0.016), (0.075, 0.06, 0.04), r=0.007), 0))   # end stops
        track.append((disc((jib_x(y), y, z + 0.038), (0, 0, 1), 0.012, 0.012, 10), 0))
    add_obj("SelfTackingTrack", track, [mats["metal"]], parent, sharp=55)

    xc = jib_x(0.0)
    zc = surface_z(xc, 0.0) + 0.016
    piv = pivot_empty("Pivot_JibCar", (xc, 0.0, zc), parent)
    loc = lambda p: (p[0], p[1], p[2])
    car = [
        (rbox((0, 0, 0.012), (0.115, 0.17, 0.026), r=0.007), 0),
        (rbox((0, 0.085, 0.03), (0.075, 0.018, 0.04), r=0.004), 0),
        (rbox((0, -0.085, 0.03), (0.075, 0.018, 0.04), r=0.004), 0),
        (disc((0.0, 0, 0.045), (0, 1, 0), 0.034, 0.03, 16), 0),
        (rbox((-0.06, 0, 0.04), (0.03, 0.08, 0.03), r=0.005), 0),
    ]
    v, f, u, mi = merge(car)
    c = new_obj("SelfTackingCar", v, f, u, [mats["metal"]], mi, parent=piv, sharp_deg=55)
    world_uv(c)
    # low-profile control lines: car -> deck fairleads at the mast base, hugging the deck
    lines = []
    for s in (1, -1):
        for off in (-0.012, 0.012):
            a = (xc - 0.04, s * 0.03 + off)
            b = (X_MAST + 0.50, s * (0.16 + 0.05 * (1 if off > 0 else 0)))
            N = 16
            pts = []
            for k in range(N + 1):
                t = k / N
                x, y = a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t
                pts.append((x, y, surface_z(x, y) + 0.008 + 0.03 * math.sin(math.pi * t) * (1 - t) ** 0.5 * 0.0))
            for p0, p1 in zip(pts[:-1], pts[1:]):
                lines.append((tube(p0, p1, 0.0055, n=6), 0))
    add_obj("ControlLines", lines, [mats["line"]], parent, sharp=70, weld=0)  # weld merged tube rings into non-manifold edges


# ---- flush foredeck hatch
HATCH_C = (2.47, 0.0)


def build_hatch(mats, parent):
    cx, cy = HATCH_C
    carbon, dark, metal = [], [], []
    hx, hy, r = 0.31, 0.255, 0.07
    # gasket channel (dark) between the frame and the lid, frame rolled outside it
    for (a, b, prof, lst) in (
        (hx + 0.0, hy + 0.0, [(-0.004, -0.045), (-0.004, 0.0012), (0.012, 0.0012), (0.012, -0.045)], dark),
        (hx + 0.012, hy + 0.012, [(-0.002, -0.01), (-0.002, 0.0035), (0.004, 0.0055), (0.019, 0.0055), (0.025, 0.0035), (0.025, -0.01)], carbon),
    ):
        pts = rrect(cx, cy, a, b, r + (a - hx))
        P = [(x, y, surface_z(x, y)) for x, y in pts]
        lst.append((outline_sweep(P, xy_outward(P), [(0, 0, 1)] * len(P), prof), 0))
    # lid: 2 mm proud, bevelled rim, flush to the frame
    pts0 = rrect(cx, cy, hx - 0.004, hy - 0.004, r)
    rings = []
    for sc, dz in ((1.0, -0.008), (1.0, 0.0006), (0.985, 0.0028), (0.86, 0.0032), (0.66, 0.0032), (0.42, 0.0032), (0.18, 0.0032), (0.02, 0.0032)):
        rings.append([(cx + (x - cx) * sc, cy + (y - cy) * sc, surface_z(cx + (x - cx) * sc, cy + (y - cy) * sc) + dz) for x, y in pts0])
    carbon.append((loft(rings, close_ring=True, cap_start=True, cap_end=True), 0))
    # dual recessed flush twist-latches on the forward edge, hinge barrels aft
    for s in (1, -1):
        lx, ly = cx + hx - 0.075, cy + s * 0.12
        z = surface_z(lx, ly)
        dark.append((disc((lx, ly, z - 0.004), (0, 0, 1), 0.034, 0.012, 20), 0))
        metal.append((disc((lx, ly, z - 0.002), (0, 0, 1), 0.026, 0.010, 20), 0))
        metal.append((rbox((lx, ly, z + 0.0034), (0.040, 0.008, 0.002), rot=(0, 0, math.radians(35 * s)), r=0.001), 0))
        hx_, hy_ = cx - hx + 0.03, cy + s * 0.15
        metal.append((rbox((hx_, hy_, surface_z(hx_, hy_) - 0.002), (0.045, 0.06, 0.02), r=0.002), 0))
    # One hatch object: gasket/latches sit in the deck cutout, so as separate
    # objects their vertex-gap-to-hull reads detached though they touch the frame.
    add_obj("HatchFrame", [(p, 0) for p, _ in carbon] + [(p, 1) for p, _ in dark] + [(p, 2) for p, _ in metal],
            [mats["cockpit"], mats["line"], mats["metal"]], parent, sharp=50)


# ---- mast collar + exit fairleads
def build_mast_collar(mats, parent):
    xc = X_MAST - 0.06
    rings = []
    for sc, dz in ((1.00, -0.02), (1.00, 0.0), (0.95, 0.03), (0.86, 0.07), (0.80, 0.105), (0.77, 0.12)):
        ring = []
        for k in range(40):
            a = 2 * math.pi * k / 40
            c, s = math.cos(a), math.sin(a)
            e = 2.6   # superellipse: an aero fairing, not a round boss
            x = xc + 0.43 * sc * math.copysign(abs(c) ** (2 / e), c)
            y = 0.29 * sc * math.copysign(abs(s) ** (2 / e), s)
            ring.append((x, y, surface_z(x, y) + dz))
        rings.append(ring)
    parts = [(loft(rings, close_ring=True, cap_start=True, cap_end=True), 0)]
    add_obj("StepCollar", parts, [mats["cockpit"]], parent, sharp=60)
    metal, dark = [], []
    xl = X_MAST + 0.50
    for (fx, fy) in ((xl, 0.16), (xl, -0.16), (xl, 0.21), (xl, -0.21), (X_MAST - 0.56, 0.09), (X_MAST - 0.56, -0.09), (X_MAST - 0.62, 0.0)):
        z = surface_z(fx, fy)
        metal.append((disc((fx, fy, z + 0.003), (0, 0, 1), 0.026, 0.012, 16), 0))
        dark.append((disc((fx, fy, z + 0.0095), (0, 0, 1), 0.015, 0.003, 14), 0))
    add_obj("StepFairleads", metal, [mats["metal"]], parent, sharp=50)
    add_obj("StepFairleadBores", dark, [mats["line"]], parent, sharp=50)


# ---- foil hinges + hull-side fairing lips round the cant-arm pockets
def build_foil_hinges(mats, parent):
    lips, metal = [], []
    for side in (1, -1):
        zc0 = foil_z() - 0.03
        pts, outs, ups, P = [], [], [], []
        for k in range(48):
            a = 2 * math.pi * k / 48
            c, s = math.cos(a), math.sin(a)
            p = 3.2
            x = X_FOIL + 0.455 * math.copysign(abs(c) ** (2 / p), c)
            z = zc0 + 0.125 * math.copysign(abs(s) ** (2 / p), s)
            # Round-7: seat the lip 14 mm inside the hull side so the
            # pocket rim no longer traces a hard step in the plan outline.
            P.append((x, side * (side_y(x, z) - 0.014), z))
        A = np.array([[p[0], p[2]] for p in P])
        T = np.roll(A, -1, axis=0) - np.roll(A, 1, axis=0)
        T /= np.maximum(np.linalg.norm(T, axis=1, keepdims=True), 1e-9)
        N = np.stack([T[:, 1], -T[:, 0]], axis=1)
        if 0.5 * np.sum(A[:, 0] * np.roll(A[:, 1], -1) - np.roll(A[:, 0], -1) * A[:, 1]) < 0:
            N = -N
        outs = [(n[0], 0.0, n[1]) for n in N]
        ups = [(0.0, side * 1.0, 0.0)] * len(P)
        prof = [(-0.004, -0.014), (-0.004, 0.002), (0.001, 0.0075), (0.012, 0.0075), (0.016, 0.002), (0.016, -0.014)]
        lips.append((outline_sweep(P, outs, ups, prof), 0))
        # Round-7: hinge caps/clevis sat at ymax 1.725, 37 mm proud of
        # the hull outline (the black tab in Grant's top crop). Seat the
        # whole hinge inside the pocket, ymax ~1.62.
        py = side * (side_y(X_FOIL, foil_z()) - 0.085)
        for dx in (-0.40, 0.40):   # clevis ears either side of the arm root, pin through both
            metal.append((rbox((X_FOIL + dx, py - side * 0.03, foil_z()), (0.03, 0.15, 0.17), r=0.006), 0))
        metal.append((disc((X_FOIL, py - side * 0.03, foil_z()), (1, 0, 0), 0.030, 0.94, 18), 0))
        for dx in (-0.47, 0.47):
            metal.append((disc((X_FOIL + dx, py - side * 0.03, foil_z()), (1, 0, 0), 0.042, 0.012, 18), 0))
    add_obj("FoilPocketLips", lips, [mats["cockpit"]], parent, sharp=55, uv=True)
    add_obj("FoilHinges", metal, [mats["metal"]], parent, sharp=55)


# ---- aero windscreens (5 mm acrylic) + carbon flanges
def build_windscreens(mats, parent):
    H, R, C, th = 0.11, 6, 14, 0.005
    verts, faces, flange = [], [], []
    for side, XF in ((s_, xf_) for xf_ in (X_DIV - 0.02, X_T1) for s_ in (1, -1)):
        yi, yo = 0.56 * _kk(XF), 1.10 * _kk(XF)
        yc, hw = (yi + yo) / 2, (yo - yi) / 2
        front, back = [], []
        for r in range(R):
            t = r / (R - 1)
            f_row, b_row = [], []
            for c in range(C):
                uu = 2 * c / (C - 1) - 1
                h = H * max(1 - uu ** 4, 0.0) ** 0.55
                y = yc + hw * uu * (1 - 0.14 * t)
                xb = XF + 0.06 + 0.05 * (1 - uu * uu)
                x = xb - 0.28 * (h / H) * t ** 1.5
                z = surface_z(xb, side * y) - 0.004 + max(h, 0.004) * t
                f_row.append((x, side * y, z))
                b_row.append((x - th, side * y, z - th * 0.4))
            front.append(f_row)
            back.append(b_row)
        rings = [front[r] + list(reversed(back[r])) for r in range(R)]
        if side < 0:
            rings = [list(reversed(rr)) for rr in rings]
        pv, pf, _, _ = loft(rings, close_ring=True, cap_start=True, cap_end=True)
        off = len(verts)
        verts += pv
        faces += [tuple(i + off for i in fc) for fc in pf]
        # dark carbon mounting flange along the footprint (open strip, capped)
        P, O, U = [], [], []
        for c in range(C):
            uu = 2 * c / (C - 1) - 1
            xb = XF + 0.06 + 0.05 * (1 - uu * uu) - 0.0025
            y = yc + hw * uu
            P.append((xb, side * y, surface_z(xb, side * y)))
            O.append((1.0, 0.0, 0.0))
            U.append((0.0, 0.0, 1.0))
        prof = [(-0.034, -0.012), (-0.034, 0.003), (-0.028, 0.0075), (0.020, 0.0075), (0.026, 0.003), (0.026, -0.012)]
        flange.append((outline_sweep(P, O, U, prof, close=False), 0))
    ob = new_obj("Windscreens", verts, faces, None, [mats["glass"]], parent=parent, sharp_deg=70)
    world_uv(ob)
    add_obj("WindscreenFlanges", flange, [mats["cockpit"]], parent, sharp=60)
    return ob


# ---- helm: F1-style wheels, telemetry consoles, push-button pods
def make_telemetry(path, W=1024, H=768):
    from PIL import Image, ImageDraw
    im = Image.new("RGB", (W, H), (6, 9, 14))
    d = ImageDraw.Draw(im)
    fb, fm, fs = _pick_font(120), _pick_font(64), _pick_font(34)
    sh = 576   # screen region: top 576 rows (v 0.25..1); button caps below
    d.rectangle((0, 0, W - 1, sh - 1), fill=(8, 14, 24))
    d.rectangle((0, 0, W - 1, 46), fill=(14, 28, 44))
    d.text((18, 6), "FOILING   AUTO", font=fs, fill=(120, 200, 230))
    d.text((W - 190, 6), "12:41", font=fs, fill=(220, 230, 240))
    cells = (("SPD", "39.2", "KT", 70), ("TWS", "15.8", "KT", 230), ("ARS", "26.4", "KT", 390))
    for lab, val, unit, y in cells:
        d.text((22, y), lab, font=fs, fill=(130, 150, 170))
        d.text((22, y + 34), val, font=fb, fill=(245, 250, 255))
        d.text((250, y + 96), unit, font=fs, fill=(130, 150, 170))
    # two bar gauges (ride height / flap) in the middle
    for gx, lvl, col in ((470, 0.62, (60, 210, 120)), (540, 0.40, (70, 170, 240))):
        d.rectangle((gx, 90, gx + 34, 520), outline=(90, 110, 130), width=3)
        d.rectangle((gx + 4, 520 - int(426 * lvl), gx + 30, 516), fill=col)
    for lab, val, y in (("HEEL", "1.5", 70), ("FOIL RAKE", "4.1", 230), ("CANT", "24", 390)):
        d.text((640, y), lab, font=fs, fill=(130, 150, 170))
        d.text((640, y + 34), val + "°", font=fb, fill=(245, 250, 255))
    # button caps: FOIL CANT TRIM AUTO, backlit
    for i, (lab, led) in enumerate((("FOIL", (60, 220, 110)), ("CANT", (60, 220, 110)), ("TRIM", (80, 150, 255)), ("AUTO", (80, 150, 255)))):
        x0 = i * 256
        d.rectangle((x0 + 6, sh + 6, x0 + 249, H - 7), fill=(14, 18, 24), outline=(50, 60, 72), width=3)
        d.rectangle((x0 + 40, sh + 20, x0 + 216, sh + 36), fill=led)
        tw = d.textlength(lab, font=fm)
        d.text((x0 + (256 - tw) / 2, sh + 62), lab, font=fm, fill=(235, 242, 250))
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    im.save(path, optimize=True)
    return path


def _quad(P, uvr):
    (u0, v0, u1, v1) = uvr
    return list(P), [(0, 1, 2, 3)], [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], None


def build_wheel(side, mats, parent, Pw, tilt):
    name = "Port" if side > 0 else "Stbd"
    c, s = math.cos(tilt), math.sin(tilt)
    Xl, Yl, Zl = (0, -1, 0), (s, 0, c), (-c, 0, s)
    piv = pivot_matrix(f"Pivot_Wheel_{name}", Pw, parent, (Xl, Yl, Zl))
    a, b, flat = 0.150, 0.125, -0.088
    raw = []
    for k in range(96):
        ph = 2 * math.pi * k / 96
        cc, ss = math.cos(ph), math.sin(ph)
        raw.append(np.array([a * math.copysign(abs(cc) ** (2 / 2.8), cc), max(b * math.copysign(abs(ss) ** (2 / 2.8), ss), flat)]))
    pts = np.array(raw)
    for _ in range(3):
        pts = 0.25 * np.roll(pts, 1, axis=0) + 0.5 * pts + 0.25 * np.roll(pts, -1, axis=0)
    seg = np.linalg.norm(np.diff(np.vstack([pts, pts[:1]]), axis=0), axis=1)
    cum = np.concatenate([[0], np.cumsum(seg)])
    tt = np.linspace(0, cum[-1], 48, endpoint=False)
    P = np.stack([np.interp(tt, cum, np.append(pts[:, 0], pts[0, 0])), np.interp(tt, cum, np.append(pts[:, 1], pts[0, 1]))], axis=1)
    T = np.roll(P, -1, axis=0) - np.roll(P, 1, axis=0)
    T /= np.linalg.norm(T, axis=1, keepdims=True)
    Nn = np.stack([T[:, 1], -T[:, 0]], axis=1)
    if 0.5 * np.sum(P[:, 0] * np.roll(P[:, 1], -1) - np.roll(P[:, 0], -1) * P[:, 1]) < 0:
        Nn = -Nn
    rings = []
    for p, n in zip(P, Nn):
        g = 1.0 + 0.55 * math.exp(-(p[1] / 0.075) ** 2) * (abs(p[0]) / a) ** 4   # ergonomic grips at the sides
        ring = []
        for k in range(10):
            al = 2 * math.pi * k / 10
            ring.append((p[0] + n[0] * 0.0125 * g * math.cos(al), p[1] + n[1] * 0.0125 * g * math.cos(al), 0.0095 * g * math.sin(al)))
        rings.append(ring)
    rings.append(rings[0])
    rim = loft(rings, close_ring=True, cap_start=False, cap_end=False)
    carbon = [(rim, 0)]
    carbon.append((rbox((0, 0.004, 0.0), (0.27, 0.056, 0.016), r=0.005), 0))                    # centre spoke plate
    carbon.append((rbox((0, -0.05, -0.002), (0.05, 0.06, 0.020), r=0.005), 0))                 # lower bridge to the flat
    metal = [(disc((0, 0.0, 0.004), (0, 0, 1), 0.050, 0.030, 24), 1)]
    metal.append((disc((0, 0.0, 0.021), (0, 0, 1), 0.026, 0.006, 20), 1))                        # quick-release boss
    for sx in (-1, 1):                                                                            # thumb-button clusters
        for (bx, by) in ((0.098, 0.030), (0.118, 0.012), (0.098, -0.008), (0.126, 0.040)):
            metal.append((disc((sx * bx, by, 0.011), (0, 0, 1), 0.0068, 0.008, 10), 1))
    metal.append((disc((0.0, -0.040, 0.013), (0, 0, 1), 0.014, 0.010, 14), 1))                  # rotary dial
    v, f, uv, mi = merge(carbon + metal)
    ob = new_obj(f"Wheel_{name}", v, f, uv, [mats["cockpit"], mats["metal"]], mi, parent=piv, sharp_deg=55)
    world_uv(ob)
    col = tube((0, 0, -0.01), (0, 0, -0.30), 0.024, 0.030, n=14)   # steering column cowl running forward / down into the console
    cob = new_obj(f"WheelColumn_{name}", col[0], col[1], col[2], [mats["cockpit"]], [0] * len(col[1]), parent=piv, sharp_deg=60)
    return piv


def build_helm(mats, parent):
    X_W = X_DIV - 0.43   # helm on the aft crew pod, console on the divider hump
    tilt = math.radians(20.0)
    th = math.radians(-35.0)
    d = np.array([math.cos(th), 0.0, -math.sin(th)])     # up-slope of the console top, forward / up
    n = np.array([math.sin(th), 0.0, math.cos(th)])      # its normal, towards the driver (aft / up)
    u = np.array([0.0, -1.0, 0.0])                       # driver's right (facing the bow)
    body, bez, pods, caps, scr = [], [], [], [], []
    for side in (1, -1):
        yc = side * 0.5 * (ycol(X_W, 6) + ycol(X_W, 11))
        zrim = surface_z(X_W, side * (ycol(X_W, 6) - 0.03))
        Pw = np.array([X_W, yc, zrim - 0.09])
        build_wheel(side, mats, parent, tuple(Pw), tilt)
        xC = X_W + 0.40
        Ptop = np.array([xC, yc, Pw[2] - 0.02])
        body.append((rbox(Ptop - n * 0.25, (0.30, 0.50, 0.50), rot=(0, th, 0), r=0.016, seg=3), 0))   # console housing, 1.6 cm roll on the edges
        ang = (0, th, 0)
        hwid, hhgt = 0.150, 0.095
        for (du, dv, sx, sy) in ((0, hhgt + 0.012, 0.012, 2 * hwid + 0.04), (0, -hhgt - 0.012, 0.012, 2 * hwid + 0.04),
                                 (-hwid - 0.012, 0, 2 * hhgt + 0.04, 0.012), (hwid + 0.012, 0, 2 * hhgt + 0.04, 0.012)):
            c = Ptop + u * du + d * dv + n * 0.004
            bez.append((rbox(c, (sx, sy, 0.012), rot=ang, r=0.003), 0))
        q = [Ptop + u * (-hwid) + d * (-hhgt) + n * 0.0035, Ptop + u * hwid + d * (-hhgt) + n * 0.0035,
             Ptop + u * hwid + d * hhgt + n * 0.0035, Ptop + u * (-hwid) + d * hhgt + n * 0.0035]
        scr.append((_quad([tuple(p) for p in q], (0.0, 0.25, 1.0, 1.0)), 0))
        # push-button pods flanking the display: FOIL CANT (driver's left = +y) | TRIM AUTO (right)
        for k, (off, labs) in enumerate(((-0.335, (0, 1)), (0.335, (2, 3)))):
            Pp = Ptop + u * off + n * 0.002
            pods.append((rbox(Pp - n * 0.15, (0.075, 0.115, 0.30), rot=ang, r=0.007), 0))
            for j, li in enumerate(labs):
                cp = Pp + u * ((-0.027) if j == 0 else 0.027) + n * 0.0083
                hw_, hh_ = 0.0215, 0.0165
                pods.append((rbox(cp - n * 0.003, (0.036, 0.045, 0.010), rot=ang, r=0.003), 0))
                qq = [cp + u * (-hw_) + d * (-hh_) + n * 0.0026, cp + u * hw_ + d * (-hh_) + n * 0.0026,
                      cp + u * hw_ + d * hh_ + n * 0.0026, cp + u * (-hw_) + d * hh_ + n * 0.0026]
                caps.append((_quad([tuple(p) for p in qq], (li / 4 + 0.004, 0.0, (li + 1) / 4 - 0.004, 0.25)), 0))
    add_obj("HelmConsoles", body + bez + pods, [mats["cockpit"]], parent, sharp=50)
    sv, sf, su, _ = merge(scr + caps)
    me = bpy.data.meshes.new("TelemetryScreens_Mesh")   # open quads: built raw so finalize_mesh can't flip them away from the driver
    me.from_pydata([tuple(map(float, q)) for q in sv], [], sf)
    uvl = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        for li in poly.loop_indices:
            uvl.data[li].uv = su[me.loops[li].vertex_index]
    me.materials.append(mats["screen"])
    ob = bpy.data.objects.new("TelemetryScreens", me)
    bpy.context.scene.collection.objects.link(ob)
    ob.parent = parent
    return ob


# ---------------------------------------------------------------- launch livery

CYAN = (32, 196, 204)   # AC40 launch teal


def _pick_font(size):
    from PIL import ImageFont
    for path in (
        "/usr/share/fonts/opentype/inter/Inter-Black.otf",
        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf",
        "C:/Windows/Fonts/arialbd.ttf",
    ):
        if os.path.exists(path):
            return ImageFont.truetype(path, size)
    return ImageFont.load_default()


def make_livery(path, W=2048, H=1024):
    from PIL import Image, ImageDraw, ImageFilter
    u = (np.arange(W) + 0.5) / W
    v = 1.0 - (np.arange(H) + 0.5) / H
    U, V = np.meshgrid(u, v)
    port = V < 0.5
    S = np.where(port, 2 * V, 2 * V - 1)
    X = X_STERN + U * LOA
    T = np.clip((S - 0.30) / 0.25, 0, 1)
    deck = S <= 0.30
    side = (S > 0.30) & (S <= 0.55)
    xs_ = np.linspace(X_STERN, X_BOW, 256)
    bh = [band_heights(q) for q in xs_]
    ht = np.interp(X, xs_, [h[0] for h in bh])
    hc = np.interp(X, xs_, [h[1] for h in bh])
    zt = T * ht
    # launch livery (refs: AC40 launch photo): black topsides carried ~0.4 m below the chine onto the white underbody,
    # so the pattern field runs on continuous heights (zt2) across sheer -> chine -> bottom
    q = np.clip((S - 0.55) / 0.45, 0, 1)
    zt2 = np.where(S > 0.55, ht + q * 1.3, zt)
    Ym = np.where(deck, (0.30 - S) / 0.30 * 1.45, -zt2)
    paint = np.where(deck, 1.0, np.where(side, 1.0, np.clip((0.30 - q) / 0.01 + 0.5, 0, 1)))
    xb = X_FOIL + 1.20 + 0.45 * (Ym + 0.15)   # black aft to about the mast, triangle field ahead of it (launch photo)
    d = np.clip(0.5 + (xb - X) / 2.6, 0, 1)
    cell = 0.085
    hgt = cell * math.sqrt(3) / 2
    bb = Ym / hgt
    aa = X / cell - 0.5 * bb
    i0, j0 = np.floor(aa), np.floor(bb)
    fa, fb = aa - i0, bb - j0
    up = fa + fb >= 1
    l1 = np.where(up, fa + fb - 1, 1 - fa - fb)
    l2 = np.where(up, 1 - fa, fa)
    l3 = np.where(up, 1 - fb, fb)
    mb = np.minimum(np.minimum(l1, l2), l3)
    sc = np.sqrt(d)
    tri = np.clip((mb - (1 - sc) / 3) / (0.006 / hgt) + 0.5, 0, 1) * (d > 0.02)
    hsh = np.modf(np.abs(np.sin(i0 * 12.9898 + j0 * 78.233 + up * 37.719) * 43758.5453))[0]
    cyan_tri = (hsh < 0.24) & (d > 0.10) & (d < 0.76)
    solid = np.clip((d - 0.84) / 0.08, 0, 1)
    # white / pale-grey hull, black aft dissolving forward through a black + teal triangle field
    WHITE, BLACK = np.array([238, 240, 240], float), np.array([10, 12, 14], float)
    col = np.where((cyan_tri & (solid < 0.5))[..., None], np.array(CYAN, float), BLACK)
    alpha = (np.maximum(tri, solid) * paint)[..., None]
    img = WHITE * (1 - alpha) + col * alpha

    font = _pick_font(300)
    tm = Image.new("L", (2000, 560), 0)
    ImageDraw.Draw(tm).text((40, 40), "AC40", font=font, fill=255)
    tm = tm.crop(tm.getbbox()) if tm.getbbox() else tm
    th, stretch, shear, mg = 0.30, 2.0, 0.30, 0.04   # big outlined AC40 (launch photo: ~0.3 m letters)
    tw = th * tm.width / max(1, tm.height) * stretch
    PX = 600
    tm = tm.resize((max(1, int(tw * PX)), max(1, int(th * PX))), Image.LANCZOS)
    cw, chh = max(1, int((tw + th * shear + 2 * mg) * PX)), max(1, int((th + 2 * mg) * PX))
    cv = Image.new("L", (cw, chh), 0)
    cv.paste(tm, (int(mg * PX), int(mg * PX)))
    cv = cv.transform(cv.size, Image.AFFINE, (1, shear, -shear * (th + mg) * PX, 0, 1, 0), Image.BICUBIC)
    rings = [
        np.asarray(cv.filter(ImageFilter.MaxFilter(k))) > 127 if k > 1 else np.asarray(cv) > 127
        for k in (25, 21, 13, 7, 1)
    ]
    gl = np.zeros(rings[0].shape, np.uint8)
    for r_, c_ in zip(rings, (1, 2, 1, 2, 1)):
        gl[r_] = c_
    Wc, Hc = cw / PX, chh / PX
    x0, ztop = -3.95 * SX, 0.035 - mg
    lx = np.where(port, (x0 + Wc) - X, X - x0)
    ly = zt - ztop
    inside = side & (lx >= 0) & (lx < Wc) & (ly >= 0) & (ly < Hc) & (paint > 0.5)
    ci = np.clip((lx * PX).astype(int), 0, cw - 1)
    ri = np.clip((ly * PX).astype(int), 0, chh - 1)
    g = np.where(inside, gl[ri, ci], 0)
    img[g == 1] = WHITE
    img[g == 2] = BLACK
    cy = np.zeros(X.shape, bool)
    ylet = ly - mg
    for k, fx in enumerate((0.10, 0.36, 0.60, 0.86)):
        cx = mg + fx * (tw + th * shear)
        q = (lx - cx) + (ylet - th / 2) * 0.62
        w = 0.005 + 0.016 * np.clip(ylet / th, 0, 1) * (1.0 if k % 2 == 0 else 0.6)
        cy |= side & (np.abs(q) < w / 2) & (ylet > -0.025 - 0.01 * k) & (ylet < th + 0.02) & (paint > 0.5)
    za = ztop + mg + 0.58 * th
    cy |= side & (np.abs(zt - za) < 0.0045) & (X > -4.95 * SX) & (X < -1.55 * SX) & (paint > 0.5)
    img[cy] = CYAN
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    Image.fromarray(img.astype(np.uint8)).save(path, optimize=True)
    return path


def tex_material(name, img, rough, coat=0.0):
    m = material(name, (1.0, 1.0, 1.0), rough)
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    tn = nt.nodes.new("ShaderNodeTexImage")
    tn.image = img
    nt.links.new(tn.outputs["Color"], bsdf.inputs["Base Color"])
    if coat and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
        bsdf.inputs["Coat Roughness"].default_value = 0.03
    return m


# ---------------------------------------------------------------- build & CLI

def build_ac40(out_blend):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scn = bpy.context.scene
    scn.unit_settings.system = "METRIC"
    tex_dir = os.path.join(os.path.dirname(os.path.abspath(out_blend)), "textures")
    os.makedirs(tex_dir, exist_ok=True)
    img = bpy.data.images.load(make_livery(os.path.join(tex_dir, "tex_ac40_hull_basecolor.png")))
    img.pack()

    tel = bpy.data.images.load(make_telemetry(os.path.join(tex_dir, "tex_ac40_telemetry.png")))
    tel.pack()
    carbon = material("Mat_Carbon", (0.022, 0.022, 0.025), 0.46)   # satin twill carbon (smoothness 0.54; the weave is Unity's detail map)
    glass = material("Mat_Glass", (0.02, 0.025, 0.03), 0.04)
    bg = glass.node_tree.nodes["Principled BSDF"]
    bg.inputs["Alpha"].default_value = 0.14
    bg.inputs["IOR"].default_value = 1.49
    try:
        glass.surface_render_method = "BLENDED"
    except Exception:
        pass
    screen = tex_material("Mat_Screen", tel, 0.22)
    sb = screen.node_tree.nodes["Principled BSDF"]
    screen.node_tree.links.new(screen.node_tree.nodes["Image Texture"].outputs["Color"], sb.inputs["Emission Color"])
    sb.inputs["Emission Strength"].default_value = 1.0
    mats = {
        "livery": tex_material("Mat_Hull_Livery", img, 0.10, coat=1.0),
        "deck": tex_material("Mat_Deck_Livery", img, 0.45),
        "trim": material("Mat_Trim", (0.02, 0.02, 0.022), 0.32),
        "cockpit": carbon,
        "hardware": material("Mat_Hardware", (0.022, 0.022, 0.025), 0.40),
        "metal": material("Mat_Metal", (0.055, 0.057, 0.062), 0.36, 0.9),
        "pad": material("Mat_NonSkid", (0.042, 0.044, 0.047), 0.79),
        "line": material("Mat_Lines", (0.05, 0.05, 0.055), 0.62),
        "glass": glass,
        "screen": screen,
        "foil": material("Mat_Foil_Carbon", (0.028, 0.028, 0.031), 0.38),
        "sail": material("Mat_Sail", (0.72, 0.74, 0.76), 0.55),
    }
    root = bpy.data.objects.new("AC40", None)
    scn.collection.objects.link(root)

    hull = build_hull(mats, root)
    set_hull_bvh(hull)
    build_windscreens(mats, root)
    build_foil_pockets(mats, root)
    build_foil_hinges(mats, root)
    build_cockpit_detail(mats, root)
    build_deck_pads(mats, root)
    build_jib_track(mats, root)
    build_hatch(mats, root)
    build_mast_collar(mats, root)
    build_helm(mats, root)
    build_deck_gear(mats, root)
    build_rudder(mats, root)
    build_foil(1, mats, root)
    build_foil(-1, mats, root)
    build_mast(mats, root)
    build_bowsprit(mats, root)

    # Master contract collections: membership decides export intent.
    rig_names = {"Mast", "Boom", "MainSail_Port", "MainSail_Stbd", "JibSail", "Rigging"}
    cols = {}
    for cname in ("EXPORT_HULL", "RIG_REFERENCE", "PIVOTS", "REFS", "SCRATCH"):
        c = bpy.data.collections.new(cname)
        scn.collection.children.link(c)
        cols[cname] = c
    for ob in list(scn.objects):
        if ob is root:
            continue
        if ob.type == "EMPTY" and ob.name.startswith("Pivot_"):
            target = cols["PIVOTS"]
        elif ob.name in rig_names:
            target = cols["RIG_REFERENCE"]
        else:
            target = cols["EXPORT_HULL"]
        for c in list(ob.users_collection):
            c.objects.unlink(ob)
        target.objects.link(ob)

    # Round-2 cleanup: dissolve degenerate (zero-area) loft faces and fill
    # open sheet boundaries so topology counts are honest, not explained away.
    import bmesh
    for ob in list(scn.objects):
        if ob.type != "MESH":
            continue
        # Apply Hull bevel so its sliver faces are cleaned below instead of
        # appearing only in the evaluated mesh inspect/export sees.
        for mod in list(ob.modifiers):
            if mod.type == "BEVEL":
                bpy.context.view_layer.objects.active = ob
                bpy.ops.object.modifier_apply(modifier=mod.name)
        bm = bmesh.new(); bm.from_mesh(ob.data)
        if ob.name == "Hull":
            bmesh.ops.triangulate(bm, faces=bm.faces)
        # Weld seam duplicates first: unwelded duplicate verts leave boundary
        # loops (e.g. Hull transom ring) that holes_fill cannot close.
        # Tube meshes excluded: welding merges their rings into non-manifold
        # edges (see ControlLines weld=0 at build).
        if ob.name not in ("ControlLines", "Rigging"):
            bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=2e-4)
        for _pass in range(6):
            bm.faces.ensure_lookup_table()
            dead = [f for f in bm.faces if f.calc_area() < 5e-7]
            if dead:
                bmesh.ops.delete(bm, geom=dead, context="FACES_ONLY")
            bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary], sides=0)
            # Round-3: holes_fill leaves wire seam edges (zero linked faces)
            # and can create new zero-area faces; strip both so EXPORT_HULL
            # topology is genuinely clean, not explained away.
            bm.edges.ensure_lookup_table()
            wire = [e for e in bm.edges if not e.link_faces]
            if wire:
                bmesh.ops.delete(bm, geom=wire, context="EDGES")
            # Collinear seam fills (Hull transom bottom strip) are zero-area
            # n-gons; deleting reopens the seam, so collapse its boundary
            # edges to weld the two rows together instead.
            bm.faces.ensure_lookup_table()
            bad = [f for f in bm.faces if f.calc_area() < 1e-9]
            if bad:
                bmesh.ops.delete(bm, geom=bad, context="FACES_ONLY")
                bound = [e for e in bm.edges if len(e.link_faces) == 1]
                if bound:
                    bmesh.ops.collapse(bm, edges=bound)
        bm.verts.ensure_lookup_table()
        loose = [v for v in bm.verts if not v.link_edges]
        if loose:
            bmesh.ops.delete(bm, geom=loose, context="VERTS")
        bm.to_mesh(ob.data); bm.free()
        ob.data.update()
        if ob.name in ("TelemetryScreens",):
            # Open sheet/tube detail: solidify to a closed thin solid.
            mod = ob.modifiers.new("Round2Solid", "SOLIDIFY")
            mod.thickness = 0.002
            bpy.context.view_layer.objects.active = ob
            bpy.ops.object.modifier_apply(modifier=mod.name)

    bpy.context.view_layer.update()
    os.makedirs(os.path.dirname(os.path.abspath(out_blend)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out_blend, compress=True)
    print(f"@@BUILT ac40 -> {out_blend}", flush=True)


def main():
    argv = sys.argv
    if "--" in argv:
        rest = argv[argv.index("--") + 1:]
        if rest:
            build_ac40(os.path.abspath(rest[0]))
            return
    # Default output is the tracked ArtSource master; a workspace
    # master.blend shadows it in pipeline discovery (reviewer P0).
    root = os.path.abspath(os.path.join(_HERE, "..", "..", "..", "ArtSource", "blend", SLUG))
    build_ac40(os.path.join(root, "ac40_master.blend"))


if __name__ == "__main__":
    main()

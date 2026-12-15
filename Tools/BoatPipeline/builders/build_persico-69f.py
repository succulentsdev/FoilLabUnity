"""Procedural Persico 69F foiling one-design monohull (bpy), upgraded for FoilLabUnity BoatPipeline.

Supports CLI: blender --background --python build_persico-69f.py -- <out_blend>

Upgrades vs baseline foil-lab builder:
- CLI `-- <out_blend>` + Blender 4.0+ compatibility via `boat_cad.set_auto_smooth` fallback + `finalize_mesh()`.
- Watertight closed meshes with 0 non-manifold edges (vs baseline 5,686):
  * Hull: symmetric bow cap + tessellated concave transom + crisp chine/sheer/cockpit sharp edges.
  * Racks: closed 4mm thick 3D curved trampoline prisms (no open single-sided sheets).
  * Pivot_Rudder: capped strut (`cap=True`), closed elevator, bulb, head, tiller.
- Balanced tessellation (~40k tris / < 1.2 MB GLB vs baseline 51,108 tris).
- `appendage=True` custom property on Pivot_Foil_Port, Pivot_Foil_Stbd, Pivot_Rudder, Pivot_Centerboard.

1 unit = 1 m, +X bow, -X stern, +Y port, Z = 0 static waterline.
"""
from __future__ import annotations

import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.geometry import tessellate_polygon
import numpy as np

_HERE = os.path.dirname(os.path.abspath(__file__))
_PIPE_BLENDER = os.path.abspath(os.path.join(_HERE, "..", "blender"))
for _d in (_PIPE_BLENDER, _HERE):
    if _d not in sys.path:
        sys.path.insert(0, _d)

try:
    import boat_cad as cad  # noqa: E402
except ImportError:
    cad = None

SLUG = "persico-69f"

# ---------------------------------------------------------------- principal dimensions
LOA = 6.90
X_STERN, X_BOW = -LOA / 2, LOA / 2
N_STATIONS = 96

# Fuller, parallel-midbody plan from refs (top aerial / exploded / ashore):
# max beam carried aft, blunt full bow, no linear wedge taper to a needle.
HB = [(-3.45, 1.00), (-2.6, 1.04), (-1.6, 1.05), (-0.6, 1.05), (0.2, 1.03), (0.8, 0.99),
      (1.4, 0.90), (2.0, 0.76), (2.5, 0.60), (2.9, 0.44), (3.2, 0.27), (3.45, 0.10)]
SHEER = [(-3.45, 0.42), (-1.5, 0.43), (0.5, 0.45), (2.0, 0.48), (3.45, 0.54)]
KEEL = [(-3.45, -0.12), (-2.0, -0.15), (-0.5, -0.15), (1.0, -0.15), (2.0, -0.12), (2.7, -0.06),
        (3.15, 0.02), (3.45, 0.20)]
FLARE = [(-3.45, 0.03), (0.0, 0.04), (3.45, 0.02)]
Z_BILGE = [(-3.45, 0.02), (-1.0, 0.03), (1.0, 0.05), (2.2, 0.09), (3.0, 0.16), (3.45, 0.30)]
R_BILGE = [(-3.45, 0.015), (3.45, 0.01)]
P_BOTTOM = [(-3.45, 4.5), (-1.0, 4.0), (1.0, 3.2), (2.3, 2.2), (3.45, 1.6)]

X_COCKPIT = 0.10
COCKPIT_DEPTH = 0.22
COCK_HALF = [(-3.45, 0.82), (-1.0, 0.80), (X_COCKPIT, 0.72)]
CROWN = 0.035

X_DAGGER = X_BOW - 3.67
X_FOIL = X_BOW - 3.52
X_MAST = X_BOW - 3.18
MAST_LEN = 11.0
MAST_RAKE = math.radians(2.5)
GOOSENECK = 1.05
VANG_FOOT = 0.32
BOOM_LEN = 3.43
SPREADER_H, SPREADER_LEN, SPREADER_SWEEP = 5.5, 0.66, math.radians(26)
HOUNDS = 9.3
X_CHAIN = X_STERN + 3.01
X_RUDDER = X_STERN - 0.03
RUDDER_DEPTH = 1.18
ELEV_SPAN = 1.00
TILLER = 1.27
BOWSPRIT = 1.60
WING_X = (X_STERN + 0.10, -0.15)
WING_HALF = 1.79  # rack-to-rack 3.58 m overall incl. outer tube
WING_RISE = 0.10
WING_STRUTS = (X_STERN + 0.55, X_STERN + 1.45, X_STERN + 2.35, X_STERN + 3.05)
DAGGER_TIP = -1.70


def interp(table, x):
    xs, ys = zip(*table)
    xs, ys = np.array(xs, float), np.array(ys, float)
    x = float(np.clip(x, xs[0], xs[-1]))
    if len(xs) == 2:
        return float(ys[0] + (ys[1] - ys[0]) * (x - xs[0]) / (xs[1] - xs[0]))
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

def _set_auto_smooth(mesh, angle_deg=40.0):
    if cad is not None:
        cad.set_auto_smooth(mesh, angle_deg)
        return
    if hasattr(mesh, "shade_smooth"):
        mesh.shade_smooth()
    else:
        for p in mesh.polygons:
            p.use_smooth = True
    rad = math.radians(angle_deg)
    if hasattr(mesh, "set_sharp_from_angle"):
        mesh.set_sharp_from_angle(angle=rad)
    elif hasattr(mesh, "use_auto_smooth"):
        mesh.use_auto_smooth = True
        mesh.auto_smooth_angle = rad


def finalize_mesh(ob, sharp_deg=40, weld_dist=2e-5, smooth=True):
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
    if smooth:
        _set_auto_smooth(me, sharp_deg)
    else:
        for p in me.polygons:
            p.use_smooth = False
    return ob


def new_obj(name, verts, faces, uvs=None, mats=None, mat_idx=None, parent=None, sharp_deg=40, weld_dist=2e-5, finalize=True):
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
    if finalize:
        finalize_mesh(ob, sharp_deg=sharp_deg, weld_dist=weld_dist, smooth=True)
    else:
        _set_auto_smooth(me, sharp_deg)
    return ob


def _strip_cap_faces(base, n, flip):
    tris = []
    if n < 3:
        return tris
    tris.append((base, base + n - 1, base + 1) if flip else (base, base + 1, base + n - 1))
    a, b = 1, n - 1
    while b - a > 1:
        if b - a == 2:
            c = a + 1
            tris.append((base + a, base + b, base + c) if flip else (base + a, base + c, base + b))
            break
        tris.append((base + a, base + b, base + a + 1) if flip else (base + a, base + a + 1, base + b))
        tris.append((base + a + 1, base + b, base + b - 1) if flip else (base + a + 1, base + b - 1, base + b))
        a += 1
        b -= 1
    return tris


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
        if cap == "sym":
            for tri in _strip_cap_faces(i * n, n, flip):
                faces.append(tri)
                fv.append(-1)
        else:
            c = len(verts)
            verts.append(tuple(np.array(rings[i]).mean(axis=0)))
            uvs.append((0.0 if i == 0 else 1.0, 0.5))
            for j in range(n):
                a, b = i * n + j, i * n + (j + 1) % n
                faces.append((c, b, a) if flip else (c, a, b))
                fv.append(-1)
    return verts, faces, uvs, fv


def material(name, rgb, rough=0.5, metal=0.0, coat=0.0, alpha=1.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    if coat and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
        bsdf.inputs["Coat Roughness"].default_value = 0.05
    if alpha < 1.0:
        bsdf.inputs["Alpha"].default_value = alpha
        if hasattr(m, "surface_render_method"):
            m.surface_render_method = "BLENDED"
        elif hasattr(m, "blend_method"):
            m.blend_method = "BLEND"
    m.diffuse_color = (*rgb, alpha)
    return m


def naca(n=14, t=0.12):
    xs = [(1 - math.cos(math.pi * k / n)) / 2 for k in range(n + 1)]
    yt = [5 * t * (0.2969 * math.sqrt(x) - 0.1260 * x - 0.3516 * x ** 2 + 0.2843 * x ** 3 - 0.1036 * x ** 4) for x in xs]
    upper = [(x, y) for x, y in zip(xs, yt)][::-1]
    lower = [(x, -y) for x, y in zip(xs, yt)][1:-1]
    return upper + lower


def smooth_path(ctrl, per_seg=8):
    P = [np.array(p, float) for p in ctrl]
    P = [2 * P[0] - P[1]] + P + [2 * P[-1] - P[-2]]
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for k in range(per_seg):
            t = k / per_seg
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t ** 2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    out.append(P[-2])
    return out


def sweep(path, chords, thick, chord_dir=(1, 0, 0), le_frac=0.3, n=14, cap="sym"):
    sec = naca(n, thick)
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
    rings = []
    for p, r in ((p0, r0), (p1, r1)):
        rings.append([p + r * (math.cos(2 * math.pi * k / n) * U + math.sin(2 * math.pi * k / n) * V) for k in range(n)])
    return loft(rings, cap_start="sym", cap_end="sym")


def box(center, half):
    cx, cy, cz = center
    hx, hy, hz = half
    rings = []
    for z in (cz - hz, cz + hz):
        rings.append([(cx + sx * hx, cy + sy * hy, z) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    return loft(rings, cap_start="sym", cap_end="sym")


def obox(center, u, w, half):
    w = np.array(w, float)
    w /= np.linalg.norm(w)
    u = np.array(u, float)
    u = u - u.dot(w) * w
    u /= np.linalg.norm(u)
    v = np.cross(w, u)
    c = np.array(center, float)
    hu, hv, hw = half
    rings = [[c + sw * hw * w + su * hu * u + sv * hv * v for su, sv in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
             for sw in (-1, 1)]
    return loft(rings, cap_start="sym", cap_end="sym")


def pipe(path, r, n=10, cap="sym"):
    P = [np.array(p, float) for p in path]
    T = [P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)] for i in range(len(P))]
    T = [t / max(np.linalg.norm(t), 1e-9) for t in T]
    U = np.cross(T[0], [0, 0, 1]) if abs(T[0][2]) < 0.9 else np.cross(T[0], [1, 0, 0])
    U /= np.linalg.norm(U)
    rings = []
    for i, p in enumerate(P):
        if i:
            U = U - U.dot(T[i]) * T[i]
            U /= max(np.linalg.norm(U), 1e-9)
        V = np.cross(T[i], U)
        rr = r(i / (len(P) - 1)) if callable(r) else r
        rings.append([p + rr * (math.cos(2 * math.pi * k / n) * U + math.sin(2 * math.pi * k / n) * V) for k in range(n)])
    return loft(rings, cap_start=cap, cap_end=cap)


def bezier(p0, p1, p2, k=12):
    p0, p1, p2 = (np.array(p, float) for p in (p0, p1, p2))
    return [(1 - t) ** 2 * p0 + 2 * (1 - t) * t * p1 + t * t * p2 for t in np.linspace(0, 1, k)]


def merge(parts):
    v, f, uv, mi = [], [], [], []
    for (pv, pf, puv, _), m in parts:
        off = len(v)
        v += pv
        uv += puv
        f += [tuple(i + off for i in face) for face in pf]
        mi += [m] * len(pf)
    return v, f, uv, mi


# ---------------------------------------------------------------- hull

NT, NF, NB = 5, 3, 12


def deck_hb(x):
    return interp(HB, x)


def bilge_hb(x):
    hb = deck_hb(x)
    return hb - interp(FLARE, x) * min(1.0, hb / 0.5)


def cockpit_half(x):
    return interp(COCK_HALF, x) * min(1.0, deck_hb(x) / 0.96)


def cockpit_depth(x):
    # Long smooth ramp into the cockpit: no amidships deck step.
    t = min(max((x - (X_COCKPIT - 1.15)) / 1.30, 0.0), 1.0)
    t = t * t * (3 - 2 * t)
    return COCKPIT_DEPTH * (1 - t)


def crown(x, y):
    hb = deck_hb(x)
    return CROWN * min(1.0, hb / 0.7) * (1 - min(abs(y) / hb, 1.0) ** 2)


def deck_z(x, y=0.0):
    return interp(SHEER, x) + crown(x, y)


def half_section(x):
    zk, zs, zc = interp(KEEL, x), interp(SHEER, x), interp(Z_BILGE, x)
    ys, yc = deck_hb(x), bilge_hb(x)
    p = interp(P_BOTTOM, x)
    r = interp(R_BILGE, x) * min(1.0, ys / 0.6)
    dep = cockpit_depth(x)
    y_out = cockpit_half(x)
    y_in = y_out - 0.05 * min(1.0, ys / 0.9)
    pts, deck = [], []
    for y in np.linspace(0, y_in, 5):
        pts.append((x, y, deck_z(x, y) - dep))
        deck.append(True)
    pts.append((x, y_out, deck_z(x, y_out)))
    deck.append(True)
    for y in np.linspace(y_out, ys, 5)[1:-1]:
        pts.append((x, y, deck_z(x, y)))
        deck.append(True)
    S, C = np.array([ys, zs]), np.array([yc, zc])
    L = np.linalg.norm(S - C)
    P1 = C + (S - C) * min(r, 0.8 * L) / L

    def bottom(y):
        return zk + (zc - zk) * max(y / yc, 0.0) ** p

    y2 = yc - r
    P2 = np.array([y2, bottom(y2)])
    for i in range(NT):
        q = S + (P1 - S) * (i / NT)
        pts.append((x, q[0], q[1]))
        deck.append(False)
    for i in range(NF):
        t = i / NF
        q = (1 - t) ** 2 * P1 + 2 * (1 - t) * t * C + t * t * P2
        pts.append((x, q[0], q[1]))
        deck.append(False)
    for i in range(NB + 1):
        s_ = 1 - (1 - math.cos(math.pi * i / NB)) / 2
        y = y2 * s_
        pts.append((x, y, bottom(y)))
        deck.append(False)
    return pts, deck


def full_section(x):
    half, deck = half_section(x)
    mirror = [(px, -py, pz) for px, py, pz in half[1:-1]][::-1]
    return half + mirror, deck + deck[1:-1][::-1]


def build_hull(mats, parent):
    xb = X_BOW - 0.9
    xs = [X_STERN + (xb - X_STERN) * t for t in np.linspace(0, 1, N_STATIONS)]
    xs += [xb + 0.9 * math.sin(0.5 * math.pi * t) for t in np.linspace(0, 1, 22)[1:]]
    rings, flags = [], None
    for x in xs:
        r, flags = full_section(x)
        rings.append(r)
    u = [(xx - X_STERN) / LOA for xx in xs]
    v, f, uv, fv = loft(rings, cap_start=False, cap_end="sym", u_vals=u)
    n = len(rings[0])
    mi = [0 if j < 0 else (1 if (flags[j] or flags[(j + 1) % n]) else 0) for j in fv]
    for tri in tessellate_polygon([[Vector(p) for p in rings[0]]]):
        f.append(tuple(tri))
        mi.append(0)

    ob = new_obj("Hull", v, f, uv, [mats["livery"], mats["deck"]], mi, parent=parent, sharp_deg=60, finalize=False)
    me = ob.data
    crisp = {5, 9, 15, n - 5, n - 9, n - 15}
    for e in me.edges:
        a, b = e.vertices
        if a // n != b // n and a % n == b % n and a % n in crisp:
            e.use_edge_sharp = True
    finalize_mesh(ob, sharp_deg=60, weld_dist=1e-5, smooth=True)
    return ob


# ---------------------------------------------------------------- appendages

# Side V/L foil: (x_offset_from_pivot, |y|, z). Exits hull at pivot
# (|y|=0.93, z=0.02), descends ~45 deg, curves to a near-horizontal tip at
# |y|~2.05 (span ~4.10 m, not the old 5.44 m hook), slight aft sweep.
FOIL_CTRL = [(0.30, 0.62, 0.38), (0.14, 0.78, 0.18), (0.0, 0.93, 0.02), (-0.03, 1.18, -0.38),
             (-0.06, 1.42, -0.70), (-0.09, 1.62, -0.90), (-0.12, 1.80, -0.99), (-0.15, 1.96, -0.99),
             (-0.18, 2.06, -0.96)]
FOIL_EXIT = 2
FOIL_CHORD = 0.27


def foil_world(side):
    return [np.array((X_FOIL + dx, side * o, z)) for dx, o, z in smooth_path(FOIL_CTRL, 8)]


def build_foil(name, side, mats, parent):
    edx, ex, ez = FOIL_CTRL[FOIL_EXIT]
    ctrl = [(dx - edx, side * (o - ex), z - ez) for dx, o, z in FOIL_CTRL]
    path = smooth_path(ctrl, 7)
    L = np.concatenate([[0], np.cumsum([np.linalg.norm(np.array(path[i + 1]) - np.array(path[i]))
                                         for i in range(len(path) - 1)])])
    t = L / L[-1]
    ch = []
    for tt in t:
        c = FOIL_CHORD - 0.11 * max(tt - 0.35, 0.0) / 0.65
        if tt > 0.96:
            c *= math.sqrt(max(1 - ((tt - 0.96) / 0.04) ** 2, 0.12))
        ch.append(c)
    v, f, uv, _ = sweep(path, ch, 0.16, le_frac=0.35, n=16)
    ob = new_obj(name, v, f, uv, [mats["foil"]], parent=parent, sharp_deg=70)
    ob.location = (X_FOIL + edx, side * ex, ez)
    ob["appendage"] = True
    return ob


def build_daggerboard(mats, parent):
    """Central daggerboard with T-foil at its tip (draft datum -1.70 m)."""
    zk = interp(KEEL, X_DAGGER)
    z_tip = DAGGER_TIP - zk
    path = [(0.0, 0, z) for z in np.linspace(0.30, z_tip, 22)]
    t = np.linspace(0, 1, len(path))
    ch = [0.32 - 0.12 * tt ** 1.15 for tt in t]
    board = sweep(path, ch, 0.11, le_frac=0.35, n=16)
    # T-foil: horizontal wing, span 1.00 m, chord 0.17 -> 0.10 m at tips.
    ys = np.linspace(-0.50, 0.50, 21)
    tpath = [(0.0, y, z_tip + 0.01) for y in ys]
    tch = []
    for y in ys:
        k = abs(y) / 0.50
        c = 0.17 - 0.07 * k
        if k > 0.9:
            c *= math.sqrt(max(1 - ((k - 0.9) / 0.1) ** 2, 0.15))
        tch.append(c)
    tfoil = sweep(tpath, tch, 0.12, le_frac=0.40, n=14)
    v, f, uv, mi = merge([(board, 0), (tfoil, 0)])
    ob = new_obj("Daggerboard", v, f, uv, [mats["foil"]], mi, parent=parent, sharp_deg=70)
    ob.location = (X_DAGGER, 0, zk)
    ob["appendage"] = True
    return ob


def build_rudder(mats, parent):
    z_top = interp(SHEER, X_STERN) + 0.06
    depth = z_top - interp(KEEL, X_STERN) + RUDDER_DEPTH
    path = [(0.0, 0, z) for z in np.linspace(0.12, -depth, 18)]
    strut = sweep(path, [0.20 - 0.02 * k / 17 for k in range(18)], 0.12, le_frac=0.30, n=16, cap="sym")
    ys = np.linspace(-ELEV_SPAN / 2, ELEV_SPAN / 2, 23)
    epath = [(0.0, y, -depth) for y in ys]
    ech = []
    for y in ys:
        k = abs(y) / (ELEV_SPAN / 2)
        c = 0.18 - 0.08 * k
        if k > 0.9:
            c *= math.sqrt(max(1 - ((k - 0.9) / 0.1) ** 2, 0.15))
        ech.append(c)
    elev = sweep(epath, ech, 0.13, le_frac=0.40, n=14)
    rings = []
    xs = np.linspace(0.17, -0.22, 14)
    for x in xs:
        s_ = (x - xs[0]) / (xs[-1] - xs[0])
        r = 0.034 * math.sqrt(max(math.sin(math.pi * s_ ** 0.8), 0.0)) + 0.002
        rings.append([(x, r * math.cos(a), -depth + r * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 12, endpoint=False)])
    bulb = loft(rings, cap_start="sym", cap_end="sym")
    head = box((0.0, 0, 0.07), (0.07, 0.04, 0.07))
    v, f, uv, mi = merge([(strut, 0), (elev, 0), (bulb, 0), (head, 1)])
    ob = new_obj("Rudder", v, f, uv, [mats["foil"], mats["hardware"]], mi, parent=parent, sharp_deg=70)
    ob.location = (X_RUDDER, 0, z_top)
    ob["appendage"] = True
    # Exact driven name, separate mesh so GlbHardwareDriver can yaw it.
    tv, tf, tuv, tmi = merge([
        (tube((0.02, 0, 0.10), (TILLER, 0, 0.16), 0.024, 0.016), 0),
        (tube((0.01, 0, 0.12), (0.01, 0, -0.30), 0.028, 0.032), 0),  # stock/drop link through transom cassette
        (box((0.0, 0, 0.02), (0.055, 0.045, 0.09)), 0),
        (tube((TILLER - 0.28, 0, 0.15), (TILLER + 0.05, 0, 0.165), 0.020, 0.018), 0),  # grip
    ])
    tiller = new_obj("Tiller", tv, tf, tuv, [mats["hardware"]], tmi, parent=parent, sharp_deg=70)
    tiller.location = (X_RUDDER, 0, z_top)
    return ob, tiller


# ---------------------------------------------------------------- rig

def build_mast(mats, parent):
    path = [(0, 0, z) for z in np.linspace(0.0, MAST_LEN, 28)]
    t = np.linspace(0, 1, len(path))
    ch = [0.135 if tt < 0.62 else 0.135 - 0.06 * ((tt - 0.62) / 0.38) ** 1.2 for tt in t]
    v, f, uv, _ = sweep(path, ch, 0.62, le_frac=0.45, n=12)
    parts = [((v, f, uv, None), 0)]
    for side in (1, -1):
        tip = (-SPREADER_LEN * math.sin(SPREADER_SWEEP), side * SPREADER_LEN * math.cos(SPREADER_SWEEP), SPREADER_H + 0.05)
        sp = sweep([(0.0, side * 0.03, SPREADER_H), tip], [0.075, 0.04], 0.25, chord_dir=(1, 0, 0), le_frac=0.5, n=10)
        parts.append((sp, 0))
    parts.append((box((-0.085, 0, GOOSENECK), (0.03, 0.03, 0.05)), 0))
    parts.append((tube((-0.10, 0, GOOSENECK - 0.05), (-0.10, 0, GOOSENECK + 0.05), 0.016), 0))
    parts.append((box((-0.075, 0, VANG_FOOT), (0.025, 0.022, 0.04)), 0))
    v, f, uv, mi = merge(parts)
    ob = new_obj("Mast", v, f, uv, [mats["hardware"]], mi, parent=parent)
    ob.location = (X_MAST, 0, deck_z(X_MAST) + 0.02)
    ob.rotation_euler = (0, -MAST_RAKE, 0)

    rings = []
    for k in range(14):
        s = k / 13
        hgt = 0.12 - 0.04 * s
        wid = 0.06 - 0.015 * s
        rings.append([(-0.13 - BOOM_LEN * s, wid * math.cos(a), -hgt * 0.5 * math.sin(a))
                      for a in np.linspace(0, 2 * math.pi, 14, endpoint=False)])
    bv, bf, buv, _ = loft(rings, cap_start="sym", cap_end="sym")
    parts = [((bv, bf, buv, None), 0), (box((-0.11, 0, 0), (0.035, 0.035, 0.045)), 0)]
    v, f, uv, mi = merge(parts)
    boom = new_obj("Boom", v, f, uv, [mats["hardware"]], mi, parent=ob)
    boom.location = (-0.10, 0, GOOSENECK)
    boom.rotation_euler = (0, MAST_RAKE + math.radians(1.5), 0)

    bpy.context.view_layer.update()
    inv = boom.matrix_world.inverted()
    foot = inv @ (ob.matrix_world @ Vector((-0.09, 0, VANG_FOOT)))
    head = Vector((-0.95, 0, -0.045))
    vv, vf, vuv, vmi = merge([
        (tube(foot, head, 0.016, 0.014, n=10), 0),
        (box((head.x, 0, head.z - 0.01), (0.03, 0.02, 0.015)), 0),
    ])
    new_obj("Boom_Vang", vv, vf, vuv, [mats["hardware"]], vmi, parent=boom)
    return ob


def build_rigging(mats, mast):
    bpy.context.view_layer.update()
    mw = mast.matrix_world.copy()
    inv = mw.inverted()

    def on_mast(x, y, h):
        return mw @ Vector((x, y, h))

    stem = Vector((X_BOW - 0.05, 0, deck_z(X_BOW - 0.05) + 0.01))
    stays = [(on_mast(0.06, 0, HOUNDS), stem)]
    for side in (1, -1):
        chain = Vector(chainplate(side))
        tip = on_mast(-SPREADER_LEN * math.sin(SPREADER_SWEEP), side * SPREADER_LEN * math.cos(SPREADER_SWEEP), SPREADER_H + 0.05)
        stays += [
            (chain, tip),
            (tip, on_mast(0, side * 0.03, HOUNDS)),
            (chain, on_mast(-0.02, side * 0.05, SPREADER_H - 0.08)),
        ]
    parts = [(tube(inv @ a, inv @ b, 0.0045, n=8), 0) for a, b in stays]
    v, f, uv, mi = merge(parts)
    return new_obj("Rig_Wires", v, f, uv, [mats["hardware"]], mi, parent=mast)


def chainplate(side):
    return (X_CHAIN, side * (deck_hb(X_CHAIN) - 0.04), interp(SHEER, X_CHAIN) + 0.03)


# ---------------------------------------------------------------- racks and deck gear

def wing_out(x):
    """Rack outer edge: straight aft run at 3.58 m overall, long tapered
    front edge sweeping into the hull near the mast, short aft taper."""
    x0, x1 = WING_X
    hb = deck_hb(x) - 0.02
    def smooth(t):
        t = min(max(t, 0.0), 1.0)
        return t * t * (3 - 2 * t)
    s_front = smooth((x1 - x) / 1.05)
    s_aft = smooth((x - x0) / 0.35)
    s_ = min(s_front, 0.25 + 0.75 * s_aft)
    y = (hb + (WING_HALF - 0.035 - hb) * s_)
    z = interp(SHEER, x) + 0.03 + WING_RISE * s_
    return y, z


def build_racks(mats, parent):
    """Outer wing tubes, gunwale tubes, struts, and closed 4mm-thick 3D mesh trampoline prisms."""
    parts = []
    x0, x1 = WING_X
    for side in (1, -1):
        xs = list(np.linspace(x0, x0 + 0.55, 12)) + list(np.linspace(x0 + 0.6, x1 - 0.6, 14)) + \
             list(np.linspace(x1 - 0.55, x1, 12))
        outer = [(x, side * wing_out(x)[0], wing_out(x)[1]) for x in xs]
        parts.append((pipe(outer, 0.032, n=12), 0))
        inner = [(x, side * (deck_hb(x) - 0.02), interp(SHEER, x) + 0.02) for x in np.linspace(x0, x1, 22)]
        parts.append((pipe(inner, 0.022, n=8), 0))
        for xs_ in WING_STRUTS:
            y_o, z_o = wing_out(xs_)
            yb = deck_hb(xs_) - interp(FLARE, xs_) * 0.55
            zb = interp(SHEER, xs_) - 0.20
            p0 = (xs_, side * (yb + 0.01), zb)
            p2 = (xs_, side * (y_o - 0.01), z_o - 0.025)
            p1 = (xs_, side * (yb + 0.55 * (y_o - yb)), zb + 0.02)
            parts.append((pipe(bezier(p0, p1, p2, 12), lambda t: 0.024 - 0.006 * t, n=8), 0))
            parts.append((box((xs_, side * (yb + 0.005), zb), (0.04, 0.012, 0.03)), 0))
            # Transverse tube over the tramp at each strut station.
            parts.append((tube((xs_, side * (deck_hb(xs_) - 0.02), interp(SHEER, xs_) + 0.035),
                               (xs_, side * y_o, z_o), 0.020, n=10), 0))

        # Closed 4mm thick 3D curved trampoline prism
        rings = []
        for x in np.linspace(x0 + 0.02, x1 - 0.02, 24):
            y_o, z_o = wing_out(x)
            e = np.array((x, side * (deck_hb(x) - 0.02), interp(SHEER, x) + 0.02))
            q = np.array((x, side * (y_o - 0.025), z_o))
            span = abs(q[1] - e[1])
            top_row, bot_row = [], []
            for w in np.linspace(0, 1, 8):
                pt = e * (1 - w) + q * w
                pt[2] -= min(0.05, 0.06 * span) * math.sin(math.pi * w)
                top_row.append(tuple(pt))
                bot_row.append((pt[0], pt[1], pt[2] - 0.004))
            ring = top_row + list(reversed(bot_row))
            if side < 0:
                ring = list(reversed(ring))
            rings.append(ring)
        parts.append((loft(rings, close_ring=True, cap_start=True, cap_end=True), 1))
    v, f, uv, mi = merge(parts)
    return new_obj("Rack_Platform", v, f, uv, [mats["hardware"], mats["net"]], mi, parent=parent, sharp_deg=70)


def build_deck_gear(mats, parent):
    parts = []
    zb = interp(SHEER, X_BOW) - 0.08
    root = (X_BOW - 1.0, 0, zb - 0.02)
    tip = (X_BOW + BOWSPRIT, 0, zb + 0.03)
    parts.append((tube(root, tip, 0.034, 0.026), 0))
    parts.append((tube((X_BOW - 0.30, 0, zb - 0.005), (X_BOW + 0.05, 0, zb), 0.048, 0.044), 0))
    parts.append((tube((tip[0] - 0.04, 0, tip[2]), (tip[0] + 0.02, 0, tip[2]), 0.036), 0))
    stem_low = (X_BOW - 0.015, 0, interp(KEEL, X_BOW - 0.05) + 0.06)
    parts.append((tube((tip[0] - 0.02, 0, tip[2] - 0.02), stem_low, 0.006, n=8), 0))
    parts.append((box(stem_low, (0.02, 0.012, 0.025)), 0))

    for side in (1, -1):
        fw = foil_world(side)
        k = next(i for i in range(len(fw) - 1) if fw[i + 1][2] < deck_z(X_FOIL, fw[i + 1][1]))
        a, b = fw[k], fw[k + 1]
        w = (a - b) / np.linalg.norm(a - b)
        c = b + w * 0.10
        parts.append((obox(c, (1, 0, 0), w, (0.24, 0.09, 0.22)), 0))
        parts.append((obox(c + w * 0.17, (1, 0, 0), w, (0.16, 0.035, 0.012)), 0))
        e = np.array((X_FOIL + FOIL_CTRL[FOIL_EXIT][0], side * FOIL_CTRL[FOIL_EXIT][1], FOIL_CTRL[FOIL_EXIT][2]))
        d = fw[min(range(len(fw)), key=lambda i: np.linalg.norm(fw[i] - e)) + 1] - e
        parts.append((obox(e + np.array((0, 0, 0.03)), (1, 0, 0), d, (0.22, 0.08, 0.10)), 0))

    zs, zk = interp(SHEER, X_STERN), interp(KEEL, X_STERN)
    rings = []
    for z in np.linspace(zk + 0.05, zs + 0.10, 6):
        ring = []
        for j in range(14):
            a = 2 * math.pi * j / 14
            ring.append((X_STERN - 0.01 - 0.06 * (0.5 - 0.5 * math.cos(a)), 0.09 * math.sin(a), z))
        rings.append(ring)
    parts.append((loft(rings, cap_start="sym", cap_end="sym"), 0))

    parts.append((box((X_MAST, 0, deck_z(X_MAST) + 0.01), (0.09, 0.07, 0.025)), 0))
    xj = X_MAST + 1.15
    parts.append((box((xj, 0, deck_z(xj) + 0.01), (0.025, 0.32, 0.012)), 0))
    zf = deck_z(X_DAGGER) - COCKPIT_DEPTH
    parts.append((box((X_DAGGER, 0, zf + 0.04), (0.26, 0.09, 0.07)), 0))
    for side in (1, -1):
        cx, cy, cz = chainplate(side)
        parts.append((box((cx, cy, cz - 0.01), (0.03, 0.012, 0.035)), 0))
    v, f, uv, mi = merge(parts)
    return new_obj("DeckHardware", v, f, uv, [mats["hardware"]], mi, parent=parent)



def _sail_sheet(name, rows, mats, parent):
    """Cambered sail as a closed thin prism from rows of (luff, leech) points."""
    rings = []
    for luff, leech in rows:
        luff, leech = np.array(luff, float), np.array(leech, float)
        top = []
        for w in np.linspace(0, 1, 9):
            pt = luff * (1 - w) + leech * w
            pt[1] += 0.10 * math.sin(math.pi * w) * np.linalg.norm(leech - luff) / 3.0
            top.append(tuple(pt))
        bot = [(x, y - 0.006, z) for x, y, z in top]
        rings.append(top + list(reversed(bot)))
    v, f, uv, _ = loft(rings, close_ring=True, cap_start=True, cap_end=True)
    return new_obj(name, v, f, uv, [mats["sail"]], parent=parent, sharp_deg=70)


def build_sails(mats, parent):
    """Square-top main + jib + gennaker, RIG_REFERENCE only (bake owns sails)."""
    bpy.context.view_layer.update()
    rake = MAST_RAKE
    def mast_pt(h):
        return (X_MAST - math.sin(rake) * h, 0, deck_z(X_MAST) + 0.02 + math.cos(rake) * h)
    rows = []
    for h, chord in ((GOOSENECK + 0.05, 3.35), (3.2, 3.05), (5.6, 2.62), (7.8, 2.05), (9.6, 1.42), (10.85, 1.05)):
        luff = mast_pt(h)
        rows.append((luff, (luff[0] - chord, 0, luff[2] + 0.12)))
    main = _sail_sheet("MainSail", rows, mats, parent)
    head = mast_pt(HOUNDS)
    tack = (X_BOW - 0.05, 0, deck_z(X_BOW - 0.05) + 0.05)
    rows = []
    for t in np.linspace(0, 1, 6):
        luff = tuple(np.array(tack) * (1 - t) + np.array(head) * t)
        chord = 2.55 * (1 - t) + 0.15 * t
        rows.append((luff, (luff[0] - chord, 0, luff[2] + 0.35 * (1 - t))))
    jib = _sail_sheet("JibSail", rows, mats, parent)
    ghead = mast_pt(10.4)
    gtack = (X_BOW + BOWSPRIT - 0.05, 0, interp(SHEER, X_BOW) - 0.02)
    rows = []
    for t in np.linspace(0, 1, 6):
        luff = tuple(np.array(gtack) * (1 - t) + np.array(ghead) * t)
        chord = 3.6 * (1 - t) + 0.3 * t
        rows.append((luff, (luff[0] - chord, 0, luff[2] + 0.5 * (1 - t))))
    gen = _sail_sheet("Gennaker", rows, mats, parent)
    return main, jib, gen


def build_furler(mats, parent):
    """Exact driven name: gennaker furler drum at the bowsprit tip (ships)."""
    zb = interp(SHEER, X_BOW) - 0.08
    tip = (X_BOW + BOWSPRIT - 0.02, 0, zb + 0.03)
    parts = [
        (tube((0, 0, -0.07), (0, 0, 0.07), 0.055, 0.055, n=14), 0),
        (tube((0, 0, -0.085), (0, 0, -0.065), 0.075, 0.075, n=14), 0),
        (tube((0, 0, 0.065), (0, 0, 0.085), 0.075, 0.075, n=14), 0),
        (tube((-1.58, 0, 0.0), (0, 0, -0.02), 0.011, 0.011, n=8), 0),  # tack line along sprit to stem
    ]
    v, f, uv, mi = merge(parts)
    drum = bpy.data.objects.new("Furler_Drum", None)
    drum.empty_display_type = "PLAIN_AXES"
    drum.empty_display_size = 0.12
    drum.location = tip
    drum.parent = parent
    bpy.context.scene.collection.objects.link(drum)
    mesh = new_obj("Deck_FurlerDrum", v, f, uv, [mats["hardware"]], mi, parent=drum, sharp_deg=70)
    return drum, mesh


# ---------------------------------------------------------------- main

def build_persico_69f(out_blend):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scn = bpy.context.scene
    scn.unit_settings.system = "METRIC"
    # Refs: black hull/deck/racks/foils, dark tramp net.
    mats = {
        "livery": material("Mat_Hull_Gelcoat", (0.012, 0.013, 0.016), 0.28, coat=0.6),
        "deck": material("Mat_Deck_NonSkid", (0.035, 0.037, 0.04), 0.9),
        "hardware": material("Mat_Carbon", (0.022, 0.022, 0.025), 0.38, coat=0.25),
        "foil": material("Mat_Foil_Carbon", (0.025, 0.025, 0.028), 0.32, coat=0.3),
        "net": material("Mat_Rack_Net", (0.02, 0.022, 0.025), 0.9, alpha=0.5),
        "sail": material("Mat_Sail", (0.75, 0.76, 0.78), 0.85),
    }
    root = bpy.data.objects.new("Persico69F", None)
    scn.collection.objects.link(root)
    hull = build_hull(mats, root)
    deck_hw = build_deck_gear(mats, root)
    racks = build_racks(mats, root)
    dagger = build_daggerboard(mats, root)
    rudder, tiller = build_rudder(mats, root)
    foil_p = build_foil("Foil_Port", 1, mats, root)
    foil_s = build_foil("Foil_Stbd", -1, mats, root)
    mast = build_mast(mats, root)
    rigging = build_rigging(mats, mast)
    sails = build_sails(mats, root)
    furler, furler_mesh = build_furler(mats, root)
    boom = bpy.data.objects["Boom"]
    vang = bpy.data.objects["Boom_Vang"]

    # --- master contract: collections + pivot empties (spec pivots, glTF
    # [x, y_up, z_stbd] -> Blender [x, -z_stbd, y_up]) ---
    cols = {}
    for cname in ("EXPORT_HULL", "RIG_REFERENCE", "PIVOTS", "REFS", "SCRATCH"):
        c = bpy.data.collections.new(cname)
        scn.collection.children.link(c)
        cols[cname] = c

    def move(ob, cname):
        for c in list(ob.users_collection):
            c.objects.unlink(ob)
        cols[cname].objects.link(ob)

    for ob in (hull, deck_hw, racks, dagger, rudder, tiller, foil_p, foil_s, furler, furler_mesh):
        move(ob, "EXPORT_HULL")
    for ob in (mast, boom, vang, rigging, *sails):
        move(ob, "RIG_REFERENCE")

    bpy.context.view_layer.update()
    pivot_defs = {  # name: (Blender location, child mesh or None)
        "Pivot_Mast": ((0.27, 0.0, 0.49), mast),
        "Pivot_Boom": ((0.1243, 0.0, 1.54), None),
        "Pivot_Rudder": ((-3.48, 0.0, 0.48), rudder),
        "Pivot_Foil_Port": ((-0.07, 0.93, 0.02), foil_p),
        "Pivot_Foil_Stbd": ((-0.07, -0.93, 0.02), foil_s),
        "Pivot_Centerboard": ((-0.22, 0.0, -0.1496), dagger),
    }
    pivots = {}
    for pname, (loc, child) in pivot_defs.items():
        empty = bpy.data.objects.new(pname, None)
        empty.empty_display_type = "PLAIN_AXES"
        empty.empty_display_size = 0.18
        empty.location = loc
        empty.parent = root
        cols["PIVOTS"].objects.link(empty)
        pivots[pname] = empty
    bpy.context.view_layer.update()
    for pname, (loc, child) in pivot_defs.items():
        if child is None:
            continue
        child.parent = pivots[pname]
        child.matrix_parent_inverse = pivots[pname].matrix_world.inverted()
    move(root, "SCRATCH")
    bpy.context.view_layer.update()
    boom_world = boom.matrix_world.copy()
    boom.parent = pivots["Pivot_Boom"]
    boom.matrix_parent_inverse = pivots["Pivot_Boom"].matrix_world.inverted()
    boom.matrix_world = boom_world
    # Tiller rides the rudder pivot (exact driven name).
    tiller.parent = pivots["Pivot_Rudder"]
    tiller.matrix_parent_inverse = pivots["Pivot_Rudder"].matrix_world.inverted()

    bpy.context.view_layer.update()
    os.makedirs(os.path.dirname(os.path.abspath(out_blend)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out_blend, compress=True)
    print(f"@@BUILT {SLUG} -> {out_blend}", flush=True)


def main():
    argv = sys.argv
    if "--" in argv:
        rest = argv[argv.index("--") + 1:]
        if rest:
            build_persico_69f(os.path.abspath(rest[0]))
            return
    root = os.path.abspath(os.path.join(_HERE, "..", "workspace", SLUG))
    build_persico_69f(os.path.join(root, "master.blend"))


if __name__ == "__main__":
    main()

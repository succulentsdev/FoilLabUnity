"""
Hobie 14 Turbo blockout generator -> .blend master seed.

Grant adopted .blend master -> baked GLB (2026-12-15). This builder only
generates the parametric blockout seed; hand finishing happens in the master
blend (ArtSource/blend/hobie-14-turbo/H14_master.blend) and must not be
regenerated over.

Conventions: +X bow, +Y port, +Z up, Z=0 static waterline, metres.
Export set = EXPORT_HULL + PIVOTS per ArtSource/blend/README.md master
contract (collections EXPORT_HULL/RIG_REFERENCE/PIVOTS/REFS/SCRATCH).
Rig (mast/boom/sails/rigging) is reference only in RIG_REFERENCE: Unity HobieSails/HobieRig own the
animated rig, exporting spars/sails would double-rig (Hobie 16 lesson).

Target boat: Grant's Hobie 14 Turbo (refs/grant-personal/): white hulls,
single blue outboard stripe, solid orange trampoline centre+rear lacing,
silver sidebars/black padding, rainbow main 39010, yellow jib, white
rudder blades/black castings, black mast/boom.

UNVERIFIED: hull asymmetry direction. Legacy code = flat inboard / rounded
outboard; Hobie 16 audit found the opposite for the 16 and Grant's bow
photo 04 does not settle the section. Flip ASYMMETRY_DIRECTION if a bow-on
section photo or IHCA source proves otherwise; do not assume.

CLI: blender --background --python build_hobie-14-turbo.py -- <out_blend>
"""

import math
import os
import sys

import bmesh
import bpy
import numpy as np

_HERE = os.path.dirname(os.path.abspath(__file__))
_PIPE_BLENDER = os.path.abspath(os.path.join(_HERE, "..", "blender"))
for _d in (_PIPE_BLENDER, _HERE):
    if _d not in sys.path:
        sys.path.insert(0, _d)

import boat_cad as cad

# --- Principal dimensions (specs/hobie-14-turbo.json) -----------------------
LOA = 4.27
X_STERN, X_BOW = -LOA / 2, LOA / 2
BEAM_OA = 2.34
HULL_W_OUT = 0.175
HULL_W_IN = 0.165
HULL_Y = BEAM_OA / 2 - HULL_W_OUT          # 0.995 -> outer beam 2.340 exact
WATERLINE_OFFSET = 0.22                    # keel min z = -0.22 (unverified)
FRONT_BEAM_X = 0.55
REAR_BEAM_X = -1.55
TRAMP_Z = 0.32                             # round-2: lowered 40 mm vs Grant afloat photo 07 (tramp ~10 cm above sheer amidships, was 14 cm)
MAST_STEP = (FRONT_BEAM_X, 0.0, 0.35)
MAST_TOP = (0.28, 0.0, 7.16)               # spar ~6.79 m, slight rake aft
RUDDER_PIVOT_X = -2.20
RUDDER_PIVOT_Z = 0.18
RUDDER_TIP_Z = -0.55                       # draft estimate, unverified
ASYMMETRY_DIRECTION = "legacy_flat_inboard_UNVERIFIED"

N_STATIONS = 48
N_RING = 44
NOSE_R = 0.05
CROWN = 0.018

KEEL = [(-2.135, -0.030), (-1.70, -0.120), (-1.00, -0.190), (-0.30, -0.220),
        (0.40, -0.215), (1.00, -0.180), (1.50, -0.120), (1.85, -0.040),
        (2.05, 0.060), (2.135, 0.160)]
SHEER = [(-2.135, 0.300), (-1.00, 0.240), (0.00, 0.220), (1.00, 0.250),
         (1.60, 0.300), (2.00, 0.360), (2.135, 0.400)]
W_OUT = [(-2.135, 0.130), (-1.60, 0.160), (-0.60, 0.175), (0.40, 0.172),
         (1.10, 0.155), (1.70, 0.120), (2.05, 0.070), (2.135, 0.040)]
W_IN = [(-2.135, 0.125), (-1.60, 0.150), (-0.60, 0.165), (0.40, 0.162),
        (1.10, 0.148), (1.70, 0.118), (2.05, 0.075), (2.135, 0.045)]

EXPORT_COL = "EXPORT_HULL"
RIG_COL = "RIG_REFERENCE"
PIVOT_COL = "PIVOTS"
REFS_COL = "REFS"
SCRATCH_COL = "SCRATCH"


def interp(table, x):
    return cad.pchip_interp(table, float(x))


# --- Generic helpers (patterned on build_hobie-16.py) -----------------------
def _ensure_outward_normals(ob):
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    visited, islands = set(), []
    for f in bm.faces:
        if f.index in visited:
            continue
        stack, comp = [f], []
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
            verts = [v.co for v in f.verts]
            for i in range(1, len(verts) - 1):
                vol6 += verts[0].dot(verts[i].cross(verts[i + 1]))
        if vol6 < 0.0:
            bmesh.ops.reverse_faces(bm, faces=comp)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    me.update()


def new_obj(name, verts, faces, uvs=None, mats=None, mat_idx=None,
            collection=None, parent=None, smooth=True):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.validate()
    if uvs is not None:
        uvl = me.uv_layers.new(name="UVMap")
        for poly in me.polygons:
            for li in poly.loop_indices:
                uvl.data[li].uv = uvs[me.loops[li].vertex_index]
    if mats:
        for m in mats:
            me.materials.append(m)
        if mat_idx is not None:
            for p, mi in zip(me.polygons, mat_idx):
                p.material_index = mi
    cad.set_auto_smooth(me, 36.0 if smooth else 1.0)
    ob = bpy.data.objects.new(name, me)
    if collection:
        cad.link_to_collection(ob, cad.ensure_collection(collection))
    else:
        bpy.context.scene.collection.objects.link(ob)
    _ensure_outward_normals(ob)
    if parent:
        ob.parent = parent
    return ob


def loft(rings, close_ring=True, cap_start=True, cap_end=True, u_vals=None):
    nr, n = len(rings), len(rings[0])
    verts, uvs, faces, fv = [], [], [], []
    for i, r in enumerate(rings):
        u = u_vals[i] if u_vals is not None else i / (nr - 1)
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
        if cap:
            c = len(verts)
            ring = np.array(rings[i])
            verts.append(tuple(ring.mean(axis=0)))
            uvs.append((0.0 if i == 0 else 1.0, 0.5))
            for j in range(n):
                a, b = i * n + j, i * n + (j + 1) % n
                faces.append((c, b, a) if flip else (c, a, b))
                fv.append(-1)
    return verts, faces, uvs, fv


def merge_parts(parts):
    v, f, uv = [], [], []
    for pv, pf, puv, *_ in parts:
        off = len(v)
        v += pv
        uv += puv
        f += [tuple(i + off for i in face) for face in pf]
    return v, f, uv


def rounded_rect(w, h, n=20):
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        c, s = math.cos(a), math.sin(a)
        e = 2 / 6.0
        pts.append((w / 2 * math.copysign(abs(c) ** e, c),
                    h / 2 * math.copysign(abs(s) ** e, s)))
    return pts


def beam_along(p0, p1, section, stations=4):
    p0, p1 = np.array(p0, float), np.array(p1, float)
    d = p1 - p0
    length = np.linalg.norm(d)
    d /= length
    up = np.array([0, 0, 1.0])
    if abs(np.dot(up, d)) > 0.9:
        up = np.array([1.0, 0, 0])
    side = np.cross(up, d)
    side /= np.linalg.norm(side)
    up = np.cross(d, side)
    rings = []
    for t in np.linspace(0, 1, stations):
        c = p0 + d * length * t
        rings.append([tuple(c + side * a + up * b) for a, b in section])
    return loft(rings)


def tube_path(points, radius, radial=10, taper_end=1.0):
    """Swept circular tube along a polyline (arch bars, lacing, rigging)."""
    pts = [np.array(p, float) for p in points]
    rings = []
    for i, c in enumerate(pts):
        if i == 0:
            d = pts[1] - pts[0]
        elif i == len(pts) - 1:
            d = pts[-1] - pts[-2]
        else:
            d = pts[i + 1] - pts[i - 1]
        d = d / np.linalg.norm(d)
        ref = np.array([0, 0, 1.0]) if abs(d[2]) < 0.9 else np.array([1.0, 0, 0])
        side = np.cross(ref, d)
        side /= np.linalg.norm(side)
        up = np.cross(d, side)
        r = radius * (1.0 + (taper_end - 1.0) * i / max(len(pts) - 1, 1))
        rings.append([tuple(c + side * (r * math.cos(a)) + up * (r * math.sin(a)))
                      for a in np.linspace(0, 2 * math.pi, radial, endpoint=False)])
    return loft(rings)


def material(name, rgb, rough=0.45, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*rgb, 1.0)
    return m


# --- Hulls -------------------------------------------------------------------
def hull_section(x, side):
    zk, zs = interp(KEEL, x), interp(SHEER, x)
    wo, wi = interp(W_OUT, x), interp(W_IN, x)
    depth = max(zs - zk, 0.004)
    crown = CROWN * min(1.0, (wo + wi) / 0.30)
    yc = HULL_Y * side
    pts, deck = [], []
    n_side, n_fil = 14, 4
    r = min(0.028, depth * 0.2, min(wo, wi) * 0.35)

    def half(u, w, a, flare):
        return w * (1.0 - u ** a) ** 0.55 * (1.0 - flare * u)

    tf = (x - X_STERN) / LOA
    # Higher exponent = fuller/flatter side. Direction UNVERIFIED, see header.
    if ASYMMETRY_DIRECTION.startswith("legacy_flat_inboard"):
        a_out = 2.4 + (1.6 - 2.4) * tf ** 1.3
        a_in = 5.0 + (3.0 - 5.0) * tf ** 1.3
    else:  # flat_outboard (Hobie 16 finding)
        a_out = 5.0 + (3.0 - 5.0) * tf ** 1.3
        a_in = 2.4 + (1.6 - 2.4) * tf ** 1.3
    zt = zs - r
    hd = max(zt - zk, 0.002)
    for k in range(n_side):
        u = 0.5 - 0.5 * math.cos(math.pi * k / n_side)
        pts.append((x, yc + side * half(u, wo, a_out, 0.02), zt - hd * u))
        deck.append(False)
    pts.append((x, yc + side * (wo - wi) * 0.04, zk))
    deck.append(False)
    for k in range(n_side - 1, -1, -1):
        u = 0.5 - 0.5 * math.cos(math.pi * k / n_side)
        pts.append((x, yc - side * half(u, wi, a_in, 0.10), zt - hd * u))
        deck.append(False)
    for k in range(1, n_fil + 1):
        th = 0.5 * math.pi * k / n_fil
        pts.append((x, yc - side * (wi - r + r * math.cos(th)), zt + r * math.sin(th)))
        deck.append(k == n_fil)
    nd = N_RING - len(pts) - n_fil
    for k in range(1, nd + 1):
        t = k / (nd + 1)
        y = -(wi - r) + (wi + wo - 2 * r) * t
        tt = 2 * t - 1
        pts.append((x, yc + side * y, zs + crown * (1 - tt * tt) ** 0.8))
        deck.append(True)
    for k in range(n_fil, 0, -1):
        th = 0.5 * math.pi * k / n_fil
        pts.append((x, yc + side * (wo - r + r * math.cos(th)), zt + r * math.sin(th)))
        deck.append(k == n_fil)
    if side < 0:
        pts, deck = pts[::-1], deck[::-1]
    return pts, deck


def station_xs():
    t = np.linspace(0, 1, N_STATIONS)
    return X_STERN + (LOA - NOSE_R) * (1 - (1 - t) ** 1.35)


def build_hulls(mats, parent):
    all_v, all_f, all_uv, all_mi = [], [], [], []
    for side in (1, -1):
        rings, deckflags = [], None
        xs = station_xs()
        for x in xs:
            p, d = hull_section(float(x), side)
            rings.append(p)
            deckflags = d
        u_vals = [(x - X_STERN) / LOA for x in xs]
        last = np.array(rings[-1])
        c = last.mean(axis=0)
        z_cap = float(last[:, 2].max())
        for th in np.linspace(0.3, 1.45, 5):
            dx = NOSE_R * math.sin(th)
            rings.append([(c[0] + (q[0] - c[0]) * math.cos(th) + dx,
                           c[1] + (q[1] - c[1]) * math.cos(th),
                           min(z_cap, c[2] + (q[2] - c[2]) * math.cos(th) + 0.14 * dx))
                          for q in last])
            u_vals.append((c[0] + dx - X_STERN) / LOA)
        v, f, uv, fv = loft(rings, u_vals=u_vals)
        off = len(all_v)
        all_v += v
        all_uv += uv
        all_f += [tuple(i + off for i in face) for face in f]
        all_mi += [0 if j < 0 else (1 if deckflags[j] or deckflags[(j + 1) % N_RING] else 0)
                   for j in fv]
    return new_obj("Hull", all_v, all_f, all_uv,
                   [mats["gelcoat"], mats["deck"]], all_mi,
                   collection=EXPORT_COL, parent=parent)


def build_stripe_and_flange(mats, parent):
    """Blue stripe ribbon outboard only + deck flange lip tube, both hulls."""
    stripe_parts, flange_parts = [], []
    xs = np.linspace(-2.02, 2.04, 40)
    for side in (1, -1):
        yc = HULL_Y * side
        top, bot = [], []
        for x in xs:
            taper = min(1.0, (x + 2.02) / 0.35, (2.04 - x) / 0.30 + 0.25)
            zc = interp(SHEER, x) - 0.085
            half_h = 0.028 * max(taper, 0.15)
            y = yc + side * (interp(W_OUT, x) * 0.985 + 0.0025)
            top.append((x, y, zc + half_h))
            bot.append((x, y, zc - half_h))
        # Solidified stripe: closed prism, 4 mm thick inward (round-2 fix for
        # open-ribbon non-manifold edges). Outer face sits proud of hull.
        thick = 0.004
        top_in = [(x, y - side * thick, z) for x, y, z in top]
        bot_in = [(x, y - side * thick, z) for x, y, z in bot]
        verts = top + bot + top_in + bot_in
        n = len(xs)
        faces = []
        for i in range(n - 1):
            faces.append((i, i + 1, n + i + 1, n + i))                    # outer
            faces.append((2 * n + i + 1, 2 * n + i, 3 * n + i, 3 * n + i + 1))  # inner
            faces.append((i + 1, i, 2 * n + i, 2 * n + i + 1))            # top edge
            faces.append((n + i, n + i + 1, 3 * n + i + 1, 3 * n + i))    # bottom edge
        faces.append((0, n, 3 * n, 2 * n))                                # stern cap
        faces.append((n - 1, 2 * n - 1, 4 * n - 1, 2 * n - 1 + n))        # bow cap
        uvs = ([(i / (n - 1), 1) for i in range(n)] + [(i / (n - 1), 0) for i in range(n)]
               + [(i / (n - 1), 1) for i in range(n)] + [(i / (n - 1), 0) for i in range(n)])
        stripe_parts.append((verts, faces, uvs, None))
        # Flange: closed plan outline at sheer, slight overhang.
        outline = []
        for x in np.linspace(X_STERN + 0.02, X_BOW - 0.06, 34):
            outline.append((x, yc + side * (interp(W_OUT, x) - 0.002),
                            interp(SHEER, x) - 0.012))
        for x in np.linspace(X_BOW - 0.06, X_STERN + 0.02, 34):
            outline.append((x, yc - side * (interp(W_IN, x) - 0.002),
                            interp(SHEER, x) - 0.012))
        outline.append(outline[0])
        flange_parts.append(tube_path(outline, 0.011, radial=8))
    v, f, uv = merge_parts(stripe_parts)
    new_obj("Hull_Stripe", v, f, uv, [mats["stripe"]],
            collection=EXPORT_COL, parent=parent)
    v, f, uv = merge_parts(flange_parts)
    new_obj("Deck_Flange", v, f, uv, [mats["gelcoat"]],
            collection=EXPORT_COL, parent=parent)


# --- Platform: frame, trampoline, hardware -----------------------------------
def build_platform(mats, parent):
    silver, black = [], []
    # Arched front crossbar (Grant photos 01/04/08/09), straight rear bar.
    arch = [(FRONT_BEAM_X, y, TRAMP_Z + 0.055 * (1 - (y / HULL_Y) ** 2))
            for y in np.linspace(-HULL_Y - 0.04, HULL_Y + 0.04, 17)]
    silver.append(tube_path(arch, 0.034, radial=14))
    silver.append(beam_along((REAR_BEAM_X, -HULL_Y - 0.04, TRAMP_Z),
                             (REAR_BEAM_X, HULL_Y + 0.04, TRAMP_Z),
                             rounded_rect(0.055, 0.065)))
    # Traveller track on rear bar.
    black.append(beam_along((REAR_BEAM_X, -0.72, TRAMP_Z + 0.045),
                            (REAR_BEAM_X, 0.72, TRAMP_Z + 0.045),
                            rounded_rect(0.026, 0.018)))
    for s in (1, -1):
        y = HULL_Y * s
        # Sidebar silver + black padding sleeve.
        silver.append(beam_along((REAR_BEAM_X - 0.05, y, TRAMP_Z),
                                 (FRONT_BEAM_X + 0.05, y, TRAMP_Z),
                                 rounded_rect(0.045, 0.05)))
        black.append(beam_along((REAR_BEAM_X + 0.25, y, TRAMP_Z + 0.004),
                                (FRONT_BEAM_X - 0.20, y, TRAMP_Z + 0.004),
                                rounded_rect(0.058, 0.062)))
        for bx in (FRONT_BEAM_X, REAR_BEAM_X):
            # Corner casting + short pylon to hull deck.
            black.append(beam_along((bx - 0.075, y, TRAMP_Z), (bx + 0.075, y, TRAMP_Z),
                                    rounded_rect(0.105, 0.095), 2))
            deck_z = interp(SHEER, bx) + CROWN * 0.8
            black.append(beam_along((bx, y, deck_z - 0.05), (bx, y, TRAMP_Z),
                                    rounded_rect(0.11, 0.09), 3))
        # Bridle tang at bow.
        black.append(beam_along((1.98, y, interp(SHEER, 1.98) + 0.01),
                                (2.06, y, interp(SHEER, 2.05) + 0.03),
                                rounded_rect(0.03, 0.02), 2))
    # Mast step casting + dolphin striker post/rods.
    black.append(beam_along((FRONT_BEAM_X, 0, TRAMP_Z + 0.03),
                            (FRONT_BEAM_X, 0, MAST_STEP[2] + 0.03),
                            rounded_rect(0.07, 0.07), 2))
    post_bot = (FRONT_BEAM_X, 0, TRAMP_Z - 0.20)
    silver.append(beam_along((FRONT_BEAM_X, 0, TRAMP_Z), post_bot,
                             rounded_rect(0.024, 0.024)))
    for s in (1, -1):
        silver.append(tube_path([post_bot, (FRONT_BEAM_X, s * (HULL_Y - 0.10), TRAMP_Z - 0.01)],
                                0.006, radial=8))
    v, f, uv = merge_parts(silver)
    new_obj("Frame", v, f, uv, [mats["aluminum"]], collection=EXPORT_COL, parent=parent)
    v, f, uv = merge_parts(black)
    new_obj("Frame_Hardware", v, f, uv, [mats["black"]], collection=EXPORT_COL, parent=parent)


def _tramp_panel(x0, x1, y0, y1):
    nx, ny, thick = 14, 12, 0.006
    rings = []
    for i in range(nx + 1):
        u = i / nx
        xx = x0 + (x1 - x0) * u
        ring = []
        for j in range(ny + 1):
            vv = j / ny
            yy = y0 + (y1 - y0) * vv
            sag = 0.018 * math.sin(math.pi * u) * math.sin(math.pi * vv)
            ring.append((xx, yy, TRAMP_Z + 0.012 - sag))
        for j in range(ny, -1, -1):
            vv = j / ny
            yy = y0 + (y1 - y0) * vv
            sag = 0.018 * math.sin(math.pi * u) * math.sin(math.pi * vv)
            ring.append((xx, yy, TRAMP_Z + 0.012 - sag - thick))
        rings.append(ring)
    return loft(rings)


def build_trampoline(mats, parent):
    """Solid orange vinyl, two panels, centre + rear lacing gaps (Grant 08)."""
    x_front, x_rear_panel = FRONT_BEAM_X - 0.05, REAR_BEAM_X + 0.17
    y_edge = HULL_Y - 0.045
    parts = [_tramp_panel(x_rear_panel, x_front, 0.045, y_edge),
             _tramp_panel(x_rear_panel, x_front, -y_edge, -0.045)]
    v, f, uv = merge_parts(parts)
    new_obj("Trampoline", v, f, uv, [mats["tramp"]],
            collection=EXPORT_COL, parent=parent)
    # Lacing: centre zigzag + rear zigzag, dark cord.
    lace = []
    xs = np.linspace(x_rear_panel + 0.03, x_front - 0.03, 25)
    lace.append(tube_path([(x, 0.045 if i % 2 == 0 else -0.045, TRAMP_Z + 0.014)
                           for i, x in enumerate(xs)], 0.005, radial=6))
    ys = np.linspace(-y_edge + 0.03, y_edge - 0.03, 29)
    lace.append(tube_path([(REAR_BEAM_X + 0.17 if i % 2 == 0 else REAR_BEAM_X + 0.05,
                            y, TRAMP_Z + 0.014) for i, y in enumerate(ys)], 0.005, radial=6))
    v, f, uv = merge_parts(lace)
    new_obj("Trampoline_Lacing", v, f, uv, [mats["black"]],
            collection=EXPORT_COL, parent=parent)


# --- Rudders / tiller ----------------------------------------------------------
def foil_section(chord, thick, n=24):
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        xc = 0.5 * (1 + math.cos(a))
        yt = 5 * thick * (0.2969 * math.sqrt(xc) - 0.126 * xc - 0.3516 * xc**2
                          + 0.2843 * xc**3 - 0.1036 * xc**4)
        pts.append((xc * chord, math.copysign(yt * chord, math.sin(a))))
    return pts


def build_rudders(mats, parent):
    """White blades, black castings; blade parented to Pivot_Rudder_* empty."""
    tiller_ends = []
    for name, side in (("Pivot_Rudder_Port", 1), ("Pivot_Rudder_Stbd", -1)):
        y = HULL_Y * side
        # Blade in pivot-local coords: tip world z = RUDDER_TIP_Z.
        rings = []
        for k in range(22):
            t = k / 21
            chord = (0.24 + (0.15 - 0.24) * t ** 1.4) * (
                1.0 if t < 0.85 else math.sqrt(max(1 - ((t - 0.85) / 0.15) ** 2, 0.03)))
            z = 0.06 + (RUDDER_TIP_Z - RUDDER_PIVOT_Z - 0.06) * t
            xr = 0.02 + 0.05 * t
            rings.append([(xr - a, b, z) for a, b in foil_section(chord, 0.11)])
        v, f, uv, _ = loft(rings)
        blade = new_obj(name.replace("Pivot_", "") + "_Blade", v, f, uv,
                        [mats["blade"]], collection=EXPORT_COL, parent=parent)
        blade.location = (RUDDER_PIVOT_X, y, RUDDER_PIVOT_Z)
        # Casting + tiller arm (world coords).
        parts = [beam_along((RUDDER_PIVOT_X - 0.05, y, RUDDER_PIVOT_Z - 0.10),
                            (RUDDER_PIVOT_X + 0.03, y, RUDDER_PIVOT_Z + 0.16),
                            rounded_rect(0.075, 0.065)),
                 beam_along((RUDDER_PIVOT_X, y, TRAMP_Z + 0.03),
                            (-1.62, side * (HULL_Y - 0.17), TRAMP_Z + 0.03),
                            rounded_rect(0.03, 0.03))]
        v, f, uv = merge_parts(parts)
        new_obj(name.replace("Pivot_", "") + "_Casting", v, f, uv,
                [mats["black"]], collection=EXPORT_COL, parent=parent)
        tiller_ends.append((-1.62, side * (HULL_Y - 0.17), TRAMP_Z + 0.03))
    # Tiller crossbar + extension as ONE object named exactly Tiller
    # (Unity driven node; merged so gate detached check sees it attached
    # via the crossbar ends at the rudder castings).
    parts = [beam_along(tiller_ends[1], tiller_ends[0], rounded_rect(0.03, 0.03)),
             tube_path([(-1.62, 0, TRAMP_Z + 0.035), (-1.15, 0, TRAMP_Z + 0.045),
                        (-0.82, 0, TRAMP_Z + 0.04)], 0.013, radial=10)]
    v, f, uv = merge_parts(parts)
    new_obj("Tiller", v, f, uv, [mats["black"]], collection=EXPORT_COL, parent=parent)


# --- Rig reference (EXCLUDED from export) --------------------------------------
def _pick_font(size):
    from PIL import ImageFont
    for path in ("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
                 "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf"):
        if os.path.exists(path):
            return ImageFont.truetype(path, size)
    return ImageFont.load_default()


def make_main_texture(tex_dir):
    """Rainbow main: photo band fractions foot->head blue22 red18 orange20
    yellow16 blue24, 39010 in orange, Hobie 14 insignia in yellow."""
    from PIL import Image, ImageDraw
    os.makedirs(tex_dir, exist_ok=True)
    w, h = 2048, 2048
    img = Image.new("RGB", (w, h), (30, 80, 190))
    dr = ImageDraw.Draw(img)
    bands = [(0.22, (28, 78, 190)), (0.18, (215, 40, 45)), (0.20, (245, 110, 25)),
             (0.16, (250, 205, 35)), (0.24, (28, 78, 190))]  # foot -> head
    y = h
    for frac, rgb in bands:
        bh = int(h * frac)
        dr.rectangle([0, y - bh, w, y], fill=rgb)
        y -= bh
    # Panel seams at band boundaries + subtle horizontal cloth seams.
    yy = h
    for frac, _rgb in bands[:-1]:
        yy -= int(h * frac)
        dr.line([0, yy, w, yy], fill=(0, 0, 0, 90), width=3)
    # Sail numbers: bold black in orange band, with mirrored show-through
    # ghost above (as in Grant photo 07, numbers read through the cloth).
    # Sail UV maps square texture onto tall narrow triangle (~0.35 aspect):
    # pre-stretch glyphs horizontally so they read normally on the sail.
    def stretched_text(text, font, fill):
        layer = Image.new("RGBA", (w, 260), (0, 0, 0, 0))
        ImageDraw.Draw(layer).text((10, 10), text, fill=fill, font=font)
        bbox = layer.getbbox()
        layer = layer.crop(bbox)
        return layer.resize((int(layer.width * 3.1), layer.height), Image.LANCZOS)
    font_num = _pick_font(130)
    ghost = stretched_text("39010", font_num, (60, 25, 20, 105)).transpose(Image.FLIP_LEFT_RIGHT)
    img.paste(ghost, (int(w * 0.10), int(h * 0.425)), ghost)
    nums = stretched_text("39010", font_num, (12, 12, 15, 255))
    img.paste(nums, (int(w * 0.10), int(h * 0.505)), nums)
    dr = ImageDraw.Draw(img)
    # Hobie flying-H style insignia + 14 badge in yellow band (drawn mark,
    # not a traced logo): swept H strokes.
    cx, cy, sc = w * 0.46, h * 0.285, 150
    for pts, wd in [([(cx-sc, cy+sc*0.5), (cx-sc*0.2, cy-sc*0.55), (cx+sc*0.55, cy-sc*0.55)], 34),
                    ([(cx-sc*0.75, cy+sc*0.15), (cx+sc*0.95, cy+sc*0.15)], 30),
                    ([(cx+sc*0.35, cy-sc*0.5), (cx+sc*0.1, cy+sc*0.55), (cx+sc*1.05, cy+sc*0.55)], 34)]:
        dr.line(pts, fill=(12, 12, 15), width=wd, joint="curve")
    dr.ellipse([cx+sc*1.25, cy-sc*0.75, cx+sc*1.75, cy-sc*0.25], outline=(12,12,15), width=8)
    dr.text((cx+sc*1.33, cy-sc*0.68), "14", fill=(12, 12, 15), font=_pick_font(64))
    path = os.path.join(tex_dir, "tex_hobie-14-turbo_main_basecolor.png")
    img.save(path)
    return path


def image_material(name, path, rough=0.55):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    bsdf.inputs["Roughness"].default_value = rough
    tex = nt.nodes.new("ShaderNodeTexImage")
    im = bpy.data.images.load(path, check_existing=True)
    im.pack()
    tex.image = im
    uvn = nt.nodes.new("ShaderNodeUVMap")
    uvn.uv_map = "UVMap"
    nt.links.new(uvn.outputs["UV"], tex.inputs["Vector"])
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    m.diffuse_color = (1, 1, 1, 1)
    return m


def _sail_grid(name, luff_bot, luff_top, clew, mat, parent, camber=0.10):
    nu, nv = 16, 20
    verts, uvs, faces = [], [], []
    for j in range(nv + 1):
        vv = j / nv
        luff = np.array(luff_bot) * (1 - vv) + np.array(luff_top) * vv
        leech = np.array(clew) * (1 - vv) + np.array(luff_top) * vv
        for i in range(nu + 1):
            uu = i / nu
            p = luff * (1 - uu) + leech * uu
            p = p.copy()
            p[1] += camber * math.sin(math.pi * uu) * math.sin(math.pi * min(vv * 1.15, 1))
            verts.append(tuple(p))
            uvs.append((uu, vv))
    for j in range(nv):
        for i in range(nu):
            a = j * (nu + 1) + i
            faces.append((a, a + 1, a + nu + 2, a + nu + 1))
    ob = new_obj(name, verts, faces, uvs, [mat], collection=RIG_COL, parent=parent)
    ob.data.materials[0].use_nodes = True
    return ob


def build_rig_reference(mats, parent, tex_dir):
    black = mats["black"]
    # Mast + boom (black, Grant's boat).
    v, f, uv, _ = tube_path([MAST_STEP, (0.42, 0, 3.8), MAST_TOP], 0.036,
                            radial=14, taper_end=0.55)
    new_obj("Mast_Reference", v, f, uv, [black], collection=RIG_COL, parent=parent)
    boom_a, boom_b = (0.50, 0, 0.86), (-1.72, 0, 0.93)
    v, f, uv, _ = tube_path([boom_a, boom_b], 0.030, radial=12)
    new_obj("Boom_Reference", v, f, uv, [black], collection=RIG_COL, parent=parent)
    # Sails.
    main_mat = image_material("Mat_Sail_Main_39010", make_main_texture(tex_dir))
    _sail_grid("Mainsail_Reference", (0.52, 0, 0.88), MAST_TOP, boom_b, main_mat, parent)
    _sail_grid("Jib_Reference", (1.92, 0, 0.52), (0.44, 0, 5.85), (-0.18, 0, 1.02),
               mats["jib"], parent, camber=0.07)
    # Jib window patch, low aft.
    win = [(0.28, 0.035, 0.86), (0.72, 0.045, 0.98), (0.66, 0.04, 1.22), (0.30, 0.03, 1.08)]
    new_obj("JibWindow_Reference", win, [(0, 1, 2, 3)],
            [(0, 0), (1, 0), (1, 1), (0, 1)], [mats["window"]],
            collection=RIG_COL, parent=parent, smooth=False)
    # Standing rigging + trapeze + furler drum (reference tubes).
    lines = []
    tack = (1.92, 0, 0.52)
    lines.append([(0.44, 0, 5.85), tack])                       # forestay
    for s in (1, -1):
        lines.append([tack, (2.04, s * HULL_Y, 0.40)])          # bridles
        lines.append([(0.36, 0, 6.35), (FRONT_BEAM_X, s * HULL_Y, TRAMP_Z)])  # shrouds
        lines.append([(0.38, 0, 6.10), (-0.55, s * (HULL_Y + 0.05), 1.05)])   # trapeze
    parts = [tube_path(p, 0.0055, radial=6) for p in lines]
    parts.append(beam_along((1.92, 0, 0.40), (1.92, 0, 0.56), rounded_rect(0.055, 0.055), 2))
    v, f, uv = merge_parts(parts)
    new_obj("Rigging_Reference", v, f, uv, [mats["wire"]],
            collection=RIG_COL, parent=parent)


# --- Assembly ------------------------------------------------------------------
def build_hobie_14_turbo(out_blend):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scn = bpy.context.scene
    scn.unit_settings.system = "METRIC"
    scn["boat_slug"] = "hobie-14-turbo"
    scn["export_collections"] = EXPORT_COL + "," + PIVOT_COL
    scn["excluded_collections"] = RIG_COL
    scn["asymmetry_direction"] = ASYMMETRY_DIRECTION
    scn["source"] = "Blockout seed from build_hobie-14-turbo.py; hand-finish in master, do not regenerate over hand work."

    # Master contract collections, exact names, contract order.
    export_col = cad.ensure_collection(EXPORT_COL)
    rig_col = cad.ensure_collection(RIG_COL)
    cad.ensure_collection(PIVOT_COL)
    refs_col = cad.ensure_collection(REFS_COL)
    cad.ensure_collection(SCRATCH_COL)
    rig_col.hide_render = False  # visible for progress screenshots, excluded at export
    # REFS measurement guides (never exported).
    for gname, gloc in (("Guide_Waterline_Centre", (0, 0, 0)),
                        ("Guide_Bow_Tip", (X_BOW, 0, interp(SHEER, X_BOW))),
                        ("Guide_Stern_Tip", (X_STERN, 0, interp(SHEER, X_STERN)))):
        guide = bpy.data.objects.new(gname, None)
        guide.location = gloc
        guide.empty_display_type = "PLAIN_AXES"
        guide.empty_display_size = 0.25
        cad.link_to_collection(guide, refs_col)

    mats = {
        "gelcoat": material("Mat_Hull_Gelcoat", (0.94, 0.95, 0.96), rough=0.20),
        "deck": material("Mat_Deck", (0.92, 0.93, 0.94), rough=0.55),
        "stripe": material("Mat_Stripe_Blue", (0.05, 0.30, 0.72), rough=0.25),
        "aluminum": material("Mat_Aluminum", (0.72, 0.74, 0.76), rough=0.35, metal=0.85),
        "black": material("Mat_Black_Anodized", (0.05, 0.055, 0.06), rough=0.40, metal=0.55),
        "tramp": material("Mat_Trampoline_Orange", (0.80, 0.07, 0.008), rough=0.42),  # deepened 2026-12-15: Grant vinyl median sRGB ~(0.94,0.42,0.22) in photos 06/08/09 -> linear ~(0.87,0.15,0.04); old (0.88,0.30,0.03) rendered pale/yellow
        "blade": material("Mat_Rudder_Blade", (0.94, 0.94, 0.93), rough=0.28),
        "jib": material("Mat_Jib_Yellow", (0.98, 0.78, 0.08), rough=0.60),
        "window": material("Mat_Jib_Window", (0.65, 0.75, 0.80), rough=0.15),
        "wire": material("Mat_Rigging_Wire", (0.25, 0.26, 0.28), rough=0.40, metal=0.8),
    }

    root = bpy.data.objects.new("Hobie14Turbo", None)
    cad.link_to_collection(root, export_col)

    build_hulls(mats, root)
    build_stripe_and_flange(mats, root)
    build_platform(mats, root)
    build_trampoline(mats, root)
    build_rudders(mats, root)
    tex_dir = os.path.join(os.path.dirname(out_blend), "textures")
    build_rig_reference(mats, root, tex_dir)

    # Pivot empties from spec (glTF coords -> Blender via boat_cad).
    pivots_gltf = {
        "Pivot_Mast": [0.55, 0.35, 0.0],
        "Pivot_Boom": [0.50, 0.86, 0.0],
        "Pivot_Rudder_Port": [RUDDER_PIVOT_X, RUDDER_PIVOT_Z, -HULL_Y],
        "Pivot_Rudder_Stbd": [RUDDER_PIVOT_X, RUDDER_PIVOT_Z, HULL_Y],
    }
    cad.place_pivots(pivots_gltf, parent=root, loa=LOA, collection=PIVOT_COL)

    # Tag export membership for the exporter/reviewer.
    for ob in bpy.data.objects:
        cols = {c.name for c in ob.users_collection}
        ob["export"] = bool(cols & {EXPORT_COL, PIVOT_COL})
        if RIG_COL in cols:
            ob["export"] = False

    bpy.context.view_layer.update()
    # Report export-set bounds.
    pts = []
    for ob in bpy.data.objects:
        if ob.type == "MESH" and ob.get("export"):
            pts += [ob.matrix_world @ v.co for v in ob.data.vertices]
    if pts:
        xs = [p.x for p in pts]; ys = [p.y for p in pts]; zs = [p.z for p in pts]
        print(f"EXPORT bounds x[{min(xs):.3f},{max(xs):.3f}] "
              f"y[{min(ys):.3f},{max(ys):.3f}] z[{min(zs):.3f},{max(zs):.3f}] "
              f"LOA={max(xs)-min(xs):.3f} beam={max(ys)-min(ys):.3f}")
    os.makedirs(os.path.dirname(out_blend), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out_blend)
    print(f"Built Hobie 14 Turbo blockout saved to: {out_blend}")


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not args:
        raise SystemExit("Usage: blender --background --python build_hobie-14-turbo.py -- <out_blend>")
    build_hobie_14_turbo(os.path.abspath(args[0]))


if __name__ == "__main__":
    main()

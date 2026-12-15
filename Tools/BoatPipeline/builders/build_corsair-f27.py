"""
LEGACY: the F27 source of truth is now ArtSource/blend/corsair-f27/F27_master.blend (edit it in Blender, export with
export_glb.py). This script only produced the first bake of that file; do not use it for further changes.

Corsair F-27 detail upgrade (HDRP branch).

The original procedural source for this boat was never checked in, so this builder starts from the shipped base glb
(Tools/BoatPipeline/base/corsair-f27-base.glb) and upgrades it in place: gelcoat / non-skid separation, tiller +
extension, traveler, cleats, clutches, companionway, running rigging, net lacing + grommets, fold hinges, chainplates
and bow hardware, with the F27_* material set.  Frame: +X bow, +Y port, +Z up, Z=0 static waterline (README contract).

  blender --background --python build_corsair-f27.py -- <base.glb> <out.glb> [out.blend]
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

ARGS = sys.argv[sys.argv.index("--") + 1:]
BASE, OUT = ARGS[0], ARGS[1]
OUT_BLEND = ARGS[2] if len(ARGS) > 2 else None

# --------------------------------------------------------------------------------------------- scene / materials
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=BASE)
OB = bpy.data.objects
ROOT = OB["CorsairF27"]
bpy.context.view_layer.update()


def bsdf(m):
    return m.node_tree.nodes["Principled BSDF"]


def set_in(b, names, v):
    for n in names:
        if n in b.inputs:
            b.inputs[n].default_value = v
            return


def new_mat(name, rgb, rough, metal=0.0, coat=0.0, image=None):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = bsdf(m)
    b.inputs["Base Color"].default_value = (*rgb, 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    set_in(b, ("Coat Weight", "Clearcoat"), coat)
    set_in(b, ("Coat Roughness", "Clearcoat Roughness"), 0.03)
    if image is not None:
        t = m.node_tree.nodes.new("ShaderNodeTexImage")
        t.image = image
        m.node_tree.links.new(t.outputs["Color"], b.inputs["Base Color"])
    return m


def gen_image(name, w, h, fn):
    img = bpy.data.images.new(name, w, h, alpha=False)
    px = []
    for j in range(h):
        for i in range(w):
            px.extend(fn(i / w, j / h) + (1.0,))
    img.pixels = px
    img.pack()
    return img


def wood_px(u, v):   # laminated varnished mahogany: long grain along u, three glue lines across v
    g = 0.5 + 0.5 * math.sin(v * 140 + math.sin(u * 9) * 2.0) * (0.6 + 0.4 * math.sin(u * 31 + v * 7))
    lam = 0.55 if min(abs(v - 0.33), abs(v - 0.66)) < 0.012 else 1.0
    r = (0.36 + 0.12 * g) * lam
    return (r, r * 0.46, r * 0.17)


def braid_px(rgb):
    def f(u, v):   # diagonal twill, +-14 %
        s = 0.86 + 0.28 * (0.5 + 0.5 * math.sin((u * 8 + v * 8) * math.tau))
        return (rgb[0] * s, rgb[1] * s, rgb[2] * s)
    return f


MAT = {}
MAT["gel"] = new_mat("F27_WhiteGelcoat", (0.90, 0.91, 0.90), 0.12, 0.0, 1.0)             # smoothness 0.88
MAT["skid"] = new_mat("F27_GreyNonSkid", (0.66, 0.68, 0.69), 0.77, 0.0, 0.0)              # smoothness 0.23
MAT["wood"] = new_mat("F27_VarnishedWood", (1, 1, 1), 0.15, 0.0, 1.0, gen_image("f27_wood", 256, 64, wood_px))
MAT["metal"] = new_mat("F27_BrushedMetal", (0.78, 0.79, 0.80), 0.28, 0.9)                 # smoothness 0.72
MAT["glass"] = new_mat("F27_TintedGlass", (0.02, 0.03, 0.04), 0.06, 0.1, 1.0)
MAT["anod"] = new_mat("F27_BlackAnodized", (0.03, 0.03, 0.035), 0.35, 0.8)
MAT["inter"] = new_mat("F27_CabinInterior", (0.012, 0.012, 0.015), 0.92)
MAT["step"] = new_mat("F27_CabinInteriorLit", (0.10, 0.10, 0.11), 0.85)
for tag, rgb in (("White", (0.86, 0.86, 0.82)), ("Red", (0.75, 0.06, 0.05)), ("Blue", (0.05, 0.20, 0.72)),
                 ("Yellow", (0.88, 0.70, 0.04)), ("Black", (0.05, 0.05, 0.055))):
    MAT["line" + tag] = new_mat("F27_BraidedLines" if tag == "White" else f"F27_BraidedLines_{tag}", (1, 1, 1), 0.9,
                                image=gen_image(f"f27_braid_{tag}", 64, 64, braid_px(rgb)))

# retarget the base model's materials onto the F27_* set; the tramp weave keeps its alpha-cut image material
RENAME = {"Livery_Hull": "gel", "Livery_Beams": "gel", "Deck_NonSkid": "gel", "Hardware_Metal": "metal",
          "Mast_Alloy": "metal", "Rigging_Wire": "metal", "Cabin_Glass": "glass", "Rope": "lineWhite",
          "Net_Webbing": "lineBlack"}
for o in OB:
    if o.type != "MESH":
        continue
    for i, s in enumerate(o.material_slots):
        if s.material and s.material.name in RENAME:
            s.material = MAT[RENAME[s.material.name]]
tm = bpy.data.materials["Trampoline_Mesh"]
tm.name = "F27_TrampolineMesh"
b = bsdf(tm)
b.inputs["Roughness"].default_value = 0.82   # smoothness ~0.18
b.inputs["Metallic"].default_value = 0.0
for n in tm.node_tree.nodes:   # black webbing weave
    if n.type == "TEX_IMAGE" and n.image is not None:
        mix = tm.node_tree.nodes.new("ShaderNodeMix")
        mix.data_type = "RGBA"; mix.blend_type = "MULTIPLY"
        mix.inputs["Factor"].default_value = 1.0
        mix.inputs[7].default_value = (0.05, 0.05, 0.055, 1.0)
        tm.node_tree.links.new(n.outputs["Color"], mix.inputs[6])
        tm.node_tree.links.new(mix.outputs[2], b.inputs["Base Color"])


# ------------------------------------------------------------------------------------------------ mesh helpers
def smooth(me, deg=38):
    me.shade_smooth()
    try:
        me.set_sharp_from_angle(angle=math.radians(deg))
    except Exception:
        pass


def planar_uv(bm, scale=2.0):
    """Uniform texel density: one UV unit = 1/scale metres, projected along each face's dominant axis."""
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        a, b_ = [(1, 2), (0, 2), (0, 1)][ax]
        for l in f.loops:
            c = l.vert.co
            l[uv].uv = (c[a] * scale, c[b_] * scale)


def finish(name, bm, mats, parent=None, local=False, loc=(0, 0, 0), uv_scale=2.0, sm=True, plane_uv=True):
    if plane_uv:
        planar_uv(bm, uv_scale)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    if sm:
        smooth(me)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    o.location = loc
    par = parent or ROOT
    o.parent = par
    if not local:   # mesh coords are world coords: cancel the parent's transform
        o.matrix_parent_inverse = par.matrix_world.inverted()
    return o


def empty(name, loc, parent=None):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = "PLAIN_AXES"; e.empty_display_size = 0.1
    bpy.context.scene.collection.objects.link(e)
    e.location = loc
    par = parent or ROOT
    e.parent = par
    e.matrix_parent_inverse = par.matrix_world.inverted()
    bpy.context.view_layer.update()
    return e


def box(bm, c, size, mi=0, rot=None, bevel=0.0):
    r = bmesh.ops.create_cube(bm, size=1.0)
    vs = r["verts"]
    m = Matrix.Translation(c)
    if rot is not None:
        m = m @ rot
    m = m @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    bmesh.ops.transform(bm, matrix=m, verts=vs)
    fs = list({f for v in vs for f in v.link_faces})
    for f in fs:
        f.material_index = mi
    if bevel > 0:
        es = list({e for v in vs for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=es, offset=bevel, segments=2, affect="EDGES")
    return fs


def align(d):
    return Vector(d).normalized().to_track_quat("Z", "Y").to_matrix().to_4x4()


def cyl(bm, p0, p1, r0, r1=None, seg=10, mi=0, caps=True):
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    r = bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=seg, radius1=r0,
                              radius2=r0 if r1 is None else r1, depth=d.length)
    m = Matrix.Translation((p0 + p1) / 2) @ align(d)
    bmesh.ops.transform(bm, matrix=m, verts=r["verts"])
    fs = list({f for v in r["verts"] for f in v.link_faces})
    for f in fs:
        f.material_index = mi
    return fs


def tube(bm, pts, r, seg=5, mi=0, caps=True):
    """Sweep a seg-gon of radius r along the polyline pts."""
    rings = []
    n = len(pts)
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
        up = Vector((0, 0, 1)) if abs(t.z) < 0.95 else Vector((1, 0, 0))
        a = t.cross(up).normalized(); bb = t.cross(a).normalized()
        rr = r(i / max(1, n - 1)) if callable(r) else r
        rings.append([bm.verts.new(p + (a * math.cos(k / seg * math.tau) + bb * math.sin(k / seg * math.tau)) * rr) for k in range(seg)])
    fs = []
    for i in range(n - 1):
        for k in range(seg):
            f = bm.faces.new((rings[i][k], rings[i][(k + 1) % seg], rings[i + 1][(k + 1) % seg], rings[i + 1][k]))
            f.material_index = mi; fs.append(f)
    if caps:
        for ring, flip in ((rings[0], True), (rings[-1], False)):
            f = bm.faces.new(ring[::-1] if flip else ring); f.material_index = mi; fs.append(f)
    return fs


def torus(bm, c, R, r, axis=(0, 0, 1), seg=10, tseg=5, mi=0):
    m = Matrix.Translation(c) @ align(axis)
    rings = []
    for i in range(seg):
        a = i / seg * math.tau
        cen = Vector((math.cos(a) * R, math.sin(a) * R, 0))
        rad = Vector((math.cos(a), math.sin(a), 0))
        rings.append([bm.verts.new(m @ (cen + (rad * math.cos(k / tseg * math.tau) + Vector((0, 0, 1)) * math.sin(k / tseg * math.tau)) * r)) for k in range(tseg)])
    for i in range(seg):
        for k in range(tseg):
            f = bm.faces.new((rings[i][k], rings[i][(k + 1) % tseg], rings[(i + 1) % seg][(k + 1) % tseg], rings[(i + 1) % seg][k]))
            f.material_index = mi


_KEEP = []


def world_bvh(names):
    bm = bmesh.new()
    for n in names:
        o = OB[n]
        t = bmesh.new(); t.from_mesh(o.data); t.transform(o.matrix_world)
        t.verts.ensure_lookup_table()
        off = len(bm.verts)
        for v in t.verts:
            bm.verts.new(v.co)
        bm.verts.ensure_lookup_table()
        for f in t.faces:
            bm.faces.new([bm.verts[off + v.index] for v in f.verts])
        t.free()
    bm.normal_update()
    t = BVHTree.FromBMesh(bm)
    _KEEP.append(bm)   # the BVH references the bmesh, keep it alive
    return t


def hit(bvh, x, y, z0=4.0):
    h = bvh.ray_cast(Vector((x, y, z0)), Vector((0, 0, -1)))
    return (h[0], h[1]) if h[0] is not None else (None, None)


# --------------------------------------------------------------------------------- 1. hull: carve the companionway
hull = OB["Hull"]
bm = bmesh.new(); bm.from_mesh(hull.data)
slot = {s.material.name: i for i, s in enumerate(hull.material_slots)}
gel_i = min(i for i, s in enumerate(hull.material_slots) if s.material.name == "F27_WhiteGelcoat")
glass_i = slot["F27_TintedGlass"]
CX0, CX1, CY, CZ0, CZ1 = -0.84, -0.58, 0.29, 0.57, 1.27   # companionway cutter box (wall slab x range, half width, sill, head)
near = [f for f in bm.faces if any(CX0 - 0.1 < v.co.x < CX1 + 0.1 and abs(v.co.y) < CY + 0.4 and CZ0 - 0.2 < v.co.z < CZ1 + 0.2 for v in f.verts)]
for co, no in (((0, CY, 0), (0, 1, 0)), ((0, -CY, 0), (0, 1, 0)), ((0, 0, CZ0), (0, 0, 1)), ((0, 0, CZ1), (0, 0, 1))):
    geom = list({g for f in near if f.is_valid for g in [f] + list(f.edges) + list(f.verts)})
    bmesh.ops.bisect_plane(bm, geom=geom, plane_co=co, plane_no=no, dist=1e-5)
    near = [f for f in bm.faces if any(CX0 - 0.1 < v.co.x < CX1 + 0.1 and abs(v.co.y) < CY + 0.4 and CZ0 - 0.2 < v.co.z < CZ1 + 0.2 for v in f.verts)]
kill = []
for f in bm.faces:
    c = f.calc_center_median()
    if f.material_index == glass_i and -0.77 < c.x < -0.68 and abs(c.y) < 0.27:
        kill.append(f)   # the flat black companionway sticker
    elif CX0 < c.x < CX1 and abs(c.y) < CY and CZ0 < c.z < CZ1:
        kill.append(f)   # the aft bulkhead panel behind it
bmesh.ops.delete(bm, geom=list(set(kill)), context="FACES")
bm.to_mesh(hull.data); bm.free()
# every Deck_NonSkid slot face now reads gelcoat (the slot kept for index stability); grey panels are rebuilt below

# ----------------------------------------------- 0. outrigger layout from the F27 plan view (measured, then applied)
# Plan: floats run x -3.25..3.15 (6.4 m, not 7.6), straight akas at x -2.30 (aft) and +1.46 (fwd), nets only between the
# akas (no forward bow nets).  Measured on the base model: ama x -3.55..4.05; fwd aka x 2.03 straight; aft aka sweeps
# x -1.36 (hull) .. -1.87 (float) as cx = -1.36 - 0.34*(|y|-1).
AKA_F, AKA_A = 1.46, -2.30
AMA0, AMA1, AMA_L0, AMA_L1 = -3.25, 3.15, -3.55, 4.05


def ama_x(x):
    return AMA0 + (x - AMA_L0) * (AMA1 - AMA0) / (AMA_L1 - AMA_L0)


def aft_shift(y):
    return AKA_A - (-1.36 - 0.34 * (abs(y) - 1.0))


def move_obj(o, fn):
    me = o.data; mw = o.matrix_world; mwi = mw.inverted()
    for v in me.vertices:
        p = mw @ v.co
        v.co = mwi @ fn(p)
    me.update()


for side in ("Port", "Stbd"):
    move_obj(OB[f"Ama_{side}"], lambda p: Vector((ama_x(p.x), p.y, p.z)))
    move_obj(OB[f"Aka_{side}"], lambda p: Vector((p.x + (aft_shift(p.y) if p.x < 0.3 else AKA_F - 2.03), p.y, p.z)))
    move_obj(OB[f"Strut_{side}_Aft"], lambda p: Vector((p.x + aft_shift(p.y), p.y, p.z)))
    move_obj(OB[f"Strut_{side}_Fwd"], lambda p: Vector((p.x + (AKA_F - 2.03), p.y, p.z)))
    move_obj(OB[f"Decal_{side}"], lambda p: Vector((ama_x(p.x), p.y, p.z)))   # same remap as the float so the lettering stays on the hull skin
    def tramp(p):
        t = min(max((p.x + 1.69) / 3.57, 0.0), 1.0)
        return Vector((p.x + aft_shift(p.y) * (1 - t) + (AKA_F - 2.03) * t, p.y, p.z))
    for nm in (f"Trampoline_{side}", f"TrampEdge_{side}"):
        move_obj(OB[nm], tramp)
    for nm in (f"BowNet_{side}", f"BowNetEdge_{side}"):
        bpy.data.objects.remove(OB[nm], do_unlink=True)
rg = OB["Bowsprit"]   # bridle wires to the float tips follow the shortened floats
move_obj(rg, lambda p: Vector((ama_x(p.x) if (p.x > 3.3 and abs(p.y) > 2.0) else p.x, p.y, p.z)))

BV = world_bvh(["Hull", "Ama_Port", "Ama_Stbd"])


# --------------------------------------------------------------------------------- 2. grey non-skid inset panels
def ax_list(a, b, r, step=0.06):
    s = {round(a + r * k / 4, 4) for k in range(5)} | {round(b - r * k / 4, 4) for k in range(5)}
    n = max(1, int((b - a - 2 * r) / step))
    s |= {round(a + r + (b - a - 2 * r) * i / n, 4) for i in range(n + 1)}
    return sorted(s)


def pad(name_, x0, x1, y0, y1, r, bvh=BV, lift=0.0035, min_nz=0.55, parent=None):
    """Conformal rounded-rectangle pad: grid mapped square->rounded rect, dropped onto the deck by ray, edge feathered."""
    cx, cy, hx, hy = (x0 + x1) / 2, (y0 + y1) / 2, (x1 - x0) / 2, (y1 - y0) / 2
    r = min(r, hx * 0.9, hy * 0.9)
    xs, ys = ax_list(-hx, hx, r), ax_list(-hy, hy, r)
    ax_, ay_ = hx - r, hy - r
    bm = bmesh.new()
    grid = {}
    for i, X in enumerate(xs):
        for j, Y in enumerate(ys):
            ox, oy = X - max(-ax_, min(ax_, X)), Y - max(-ay_, min(ay_, Y))
            d = math.hypot(ox, oy)
            if d > 1e-9:
                k = max(abs(ox), abs(oy)) / d
                ox, oy = ox * k, oy * k
            x, y = cx + max(-ax_, min(ax_, X)) + ox, cy + max(-ay_, min(ay_, Y)) + oy
            p, n = hit(bvh, x, y)
            if p is None or n.z < min_nz:
                continue
            dist = min(hx - abs(X), hy - abs(Y))
            lf = lift * min(1.0, 0.15 + dist / 0.014)
            grid[(i, j)] = bm.verts.new(p + n * lf)
    for i in range(len(xs) - 1):
        for j in range(len(ys) - 1):
            q = [grid.get((i, j)), grid.get((i + 1, j)), grid.get((i + 1, j + 1)), grid.get((i, j + 1))]
            if None not in q:
                bm.faces.new(q)
    if not bm.faces:
        bm.free(); return None
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f.normal.z < 0:
            f.normal_flip()
    return finish(name_, bm, [MAT["skid"]], parent=parent, uv_scale=2.0, sm=True)


PADS = [
    # name, x0, x1, y0, y1, corner radius
    ("NonSkid_CockpitSole", -2.22, -0.88, -0.50, 0.50, 0.07),
    ("NonSkid_BenchLid_Port", -2.36, -1.30, 0.64, 0.97, 0.05),
    ("NonSkid_BenchLid_Stbd", -2.36, -1.30, -0.97, -0.64, 0.05),
    ("NonSkid_CoamingCap_Port", -1.26, -0.80, 0.64, 0.98, 0.05),
    ("NonSkid_CoamingCap_Stbd", -1.26, -0.80, -0.98, -0.64, 0.05),
    ("NonSkid_AftDeck", -3.86, -2.55, -0.62, 0.62, 0.08),
    ("NonSkid_SideDeck_Port", -0.10, 1.35, 0.66, 0.95, 0.05),
    ("NonSkid_SideDeck_Stbd", -0.10, 1.35, -0.95, -0.66, 0.05),
    ("NonSkid_CabinTop", 0.12, 1.02, -0.27, 0.27, 0.07),
    ("NonSkid_Foredeck", 1.95, 3.25, -0.36, 0.36, 0.09),
    ("NonSkid_AmaDeck_Port", -1.0, 2.4, 2.55, 2.77, 0.06),
    ("NonSkid_AmaDeck_Stbd", -1.0, 2.4, -2.77, -2.55, 0.06),
]
pad_objs = [pad(*p) for p in PADS]
for p, o in zip(PADS, pad_objs):
    if o is None:
        print("[f27] pad skipped (no deck under it):", p[0])
    elif p[0].startswith("NonSkid_AmaDeck"):   # ride the float so the pad folds with it
        par = OB["Pivot_Fold_Port" if p[0].endswith("Port") else "Pivot_Fold_Stbd"]
        o.parent = par; o.matrix_parent_inverse = par.matrix_world.inverted()


def deck_z(x, y):
    p, _ = hit(BV, x, y)
    return p.z if p is not None else 0.9


# ---------------------------------------------------------------------------------------- 3. tiller + extension
prud = OB["Pivot_Rudder"]
rh = OB["Rudder_Head"]
bm = bmesh.new(); bm.from_mesh(rh.data)
seen, comps = set(), []
for f in bm.faces:   # delete the old white tiller bar + its hinge hardware (loose parts that start aft of the head cap)
    if f.index in seen:
        continue
    st, c = [f], []
    seen.add(f.index)
    while st:
        a = st.pop(); c.append(a)
        for e in a.edges:
            for g in e.link_faces:
                if g.index not in seen:
                    seen.add(g.index); st.append(g)
    comps.append(c)
dead = []
for c in comps:
    xs_ = [v.co.x for f in c for v in f.verts]; zs_ = [v.co.z for f in c for v in f.verts]
    if min(zs_) > 0.9 and max(xs_) > -4.1:
        dead += c
bmesh.ops.delete(bm, geom=dead, context="FACES")
bm.to_mesh(rh.data); bm.free()

TP = prud.matrix_world.translation.copy()            # stock axis
TILLER = empty("Tiller", Vector((TP.x, 0, 1.03)), parent=prud)   # rotates about the vertical stock axis
tz = 1.03
bm = bmesh.new()
spine = []
N = 18
for i in range(N + 1):
    t = i / N
    spine.append(Vector((TP.x + 0.02 + 1.55 * t, 0, tz + 0.045 * math.sin(t * math.pi * 0.5) + 0.012 * t)))


def wood_section(bm, pts):
    """Rounded laminated section: 0.050 x 0.040 at the head tapering to 0.030 x 0.026 at the tip, UV along the grain."""
    uv = bm.loops.layers.uv.verify()
    rings = []
    for i, p in enumerate(pts):
        t = i / (len(pts) - 1)
        w, h = 0.025 - 0.010 * t, 0.020 - 0.007 * t
        ring = []
        for k in range(8):
            a = k / 8 * math.tau
            ring.append(bm.verts.new(p + Vector((0, math.copysign(abs(math.cos(a)) ** 0.6, math.cos(a)) * w, math.copysign(abs(math.sin(a)) ** 0.6, math.sin(a)) * h))))
        rings.append(ring)
    for i in range(len(pts) - 1):
        for k in range(8):
            f = bm.faces.new((rings[i][k], rings[i][(k + 1) % 8], rings[i + 1][(k + 1) % 8], rings[i + 1][k]))
            f.material_index = 0
            for l in f.loops:
                idx = rings[i].index(l.vert) if l.vert in rings[i] else rings[i + 1].index(l.vert)
                l[uv].uv = (pts.index(next(p for p in pts if (l.vert.co - p).length < 0.05)) / len(pts) * 4, idx / 8)
    for ring, flip in ((rings[0], True), (rings[-1], False)):
        f = bm.faces.new(ring[::-1] if flip else ring)
        for l in f.loops:
            l[uv].uv = (0, 0)


wood_section(bm, spine)
t_arm = finish("Tiller_Wood", bm, [MAT["wood"]], parent=TILLER, plane_uv=False)
# stainless cheek plates + bolts either side of the head
bm = bmesh.new()
for sgn in (1, -1):
    box(bm, (TP.x + 0.14, sgn * 0.0335, tz + 0.012), (0.26, 0.004, 0.058), bevel=0.0015)
    for dx in (0.06, 0.20):
        cyl(bm, (TP.x + dx, sgn * 0.0315, tz + 0.012), (TP.x + dx, sgn * 0.040, tz + 0.012), 0.008, seg=8)
cyl(bm, (TP.x, 0, tz - 0.05), (TP.x, 0, tz + 0.06), 0.011, seg=10)   # stock pin
finish("Tiller_CheekPlates", bm, [MAT["metal"]], parent=TILLER)
# hinged hiking stick: stainless universal joint, black anodized tube, rubber-black grip, end knob
ex0 = spine[-1] + Vector((0.01, 0, 0.012))
ed = Vector((math.cos(math.radians(22)), 0, math.sin(math.radians(22))))
bm = bmesh.new()
cyl(bm, ex0 + Vector((0, -0.022, 0)), ex0 + Vector((0, 0.022, 0)), 0.011, seg=10, mi=0)        # joint pin
box(bm, ex0 + Vector((0.012, 0, 0)), (0.040, 0.034, 0.030), mi=0, bevel=0.004)                 # joint block
finish("Tiller_Joint", bm, [MAT["metal"]], parent=TILLER)
bm = bmesh.new()
cyl(bm, ex0 + ed * 0.03, ex0 + ed * 0.78, 0.0115, seg=12, mi=0)
cyl(bm, ex0 + ed * 0.78, ex0 + ed * 0.99, 0.0165, seg=12, mi=0)
cyl(bm, ex0 + ed * 0.99, ex0 + ed * 1.01, 0.020, 0.012, seg=12, mi=0)
finish("Tiller_Extension", bm, [MAT["anod"]], parent=TILLER)

# ----------------------------------------------------------------------- 4. traveler, cam cleats, clutches, winch tops
TRX, TRZ = -1.55, 0.835   # x matches the MainSheet deck station (DeckLayouts corsairF27)
bm = bmesh.new()
box(bm, (TRX, 0, TRZ), (0.075, 1.30, 0.020), bevel=0.004)          # recessed track bar spanning the cockpit
for sgn in (1, -1):
    box(bm, (TRX, sgn * 0.66, TRZ - 0.010), (0.09, 0.05, 0.05), bevel=0.006)   # end stops
    cyl(bm, (TRX, sgn * 0.62, TRZ + 0.01), (TRX, sgn * 0.62, TRZ + 0.035), 0.012, seg=8)
finish("Traveler_Track", bm, [MAT["anod"]], parent=ROOT)
CAR = empty("Traveler_Car", Vector((TRX, 0, TRZ + 0.010)))
bm = bmesh.new()
box(bm, (0, 0, 0.012), (0.11, 0.095, 0.030), bevel=0.006)
box(bm, (0, 0, 0.040), (0.045, 0.050, 0.030), bevel=0.005)
cyl(bm, (0.0, -0.030, 0.075), (0.0, 0.030, 0.075), 0.034, seg=14)                                # mainsheet block sheave
box(bm, (0, 0, 0.058), (0.020, 0.075, 0.022), bevel=0.004)
finish("Traveler_Car_Hardware", bm, [MAT["metal"]], parent=CAR, local=True)
bm = bmesh.new()
cyl(bm, (0.0, -0.024, 0.075), (0.0, 0.024, 0.075), 0.036, 0.036, seg=14)
finish("Traveler_Block_Sheave", bm, [MAT["anod"]], parent=CAR, local=True)
# twin cam cleats aft of the primary winches, on the coamings
bm_b, bm_m = bmesh.new(), bmesh.new()
for sgn in (1, -1):
    for dy in (-0.045, 0.045):
        cx, cy = -1.40, sgn * (0.80 + dy)
        z0 = 0.800
        box(bm_b, (cx, cy, z0 + 0.010), (0.085, 0.036, 0.020), bevel=0.006)
        for s2 in (-1, 1):
            cyl(bm_m, (cx + s2 * 0.020, cy, z0 + 0.024), (cx + s2 * 0.020, cy, z0 + 0.050), 0.011, 0.008, seg=8)
finish("CamCleats_Base", bm_b, [MAT["anod"]], parent=ROOT)
finish("CamCleats_Jaws", bm_m, [MAT["metal"]], parent=ROOT)
# cabin-top rope clutch banks (3-wide) flanking the companionway, and a halyard winch each side
bm_b, bm_m = bmesh.new(), bmesh.new()
for sgn in (1, -1):
    for k in range(3):
        cx, cy = -0.26 - 0.0 * k, sgn * (0.31 + 0.055 * k)
        z0 = deck_z(cx, cy) - 0.004
        box(bm_b, (cx, cy, z0 + 0.016), (0.085, 0.045, 0.032), bevel=0.006)
        cyl(bm_m, (cx, cy - 0.012, z0 + 0.034), (cx, cy + 0.012, z0 + 0.034), 0.010, seg=8)
finish("Clutches_Base", bm_b, [MAT["anod"]], parent=ROOT)
finish("Clutches_Levers", bm_m, [MAT["metal"]], parent=ROOT)
bm = bmesh.new()
for sgn in (1, -1):   # stainless self-tailing flange + star cap on the coaming primaries, plus a halyard winch aft of the mast
    for wx, wy, wz in ((-1.10, sgn * 0.74, 1.03), (-0.50, sgn * 0.46, 1.46)):
        cyl(bm, (wx, wy, wz - 0.012), (wx, wy, wz + 0.006), 0.076, 0.070, seg=16)
        cyl(bm, (wx, wy, wz + 0.006), (wx, wy, wz + 0.028), 0.044, 0.040, seg=16)
        cyl(bm, (wx, wy, wz + 0.028), (wx, wy, wz + 0.040), 0.020, 0.016, seg=10)
        torus(bm, (wx, wy, wz + 0.012), 0.062, 0.006, seg=16, tseg=5)
finish("Winch_SelfTailers", bm, [MAT["metal"]], parent=ROOT)

# --------------------------------------------------------------------------------------------- 5. companionway
cwx, cwy0, cwy1, cwz0, cwz1 = -0.72, -0.31, 0.31, 0.58, 1.27
bm = bmesh.new()
# dark shadowed cabin: open-front box behind the carved bulkhead, faces pointing INTO the box
x_back = -0.12
quad = lambda a, b, c, d: bm.faces.new([bm.verts.new(v) for v in (a, b, c, d)])
y0, y1, z0, z1 = cwy0 - 0.06, cwy1 + 0.06, cwz0 - 0.04, cwz1 + 0.03
quad((cwx, y0, z0), (cwx, y0, z1), (x_back, y0, z1), (x_back, y0, z0))       # port wall  (normal +y)
quad((cwx, y1, z0), (x_back, y1, z0), (x_back, y1, z1), (cwx, y1, z1))       # stbd wall  (normal -y)
quad((cwx, y0, z1), (cwx, y1, z1), (x_back, y1, z1), (x_back, y0, z1))       # roof (normal -z)
quad((cwx, y0, z0), (x_back, y0, z0), (x_back, y1, z0), (cwx, y1, z0))       # floor (normal +z)
quad((x_back, y0, z0), (x_back, y0, z1), (x_back, y1, z1), (x_back, y1, z0))  # bulkhead (normal -x)
for f in bm.faces:
    f.material_index = 0
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
for f in bm.faces:   # make sure each face looks into the box
    if (f.calc_center_median() - Vector(((cwx + x_back) / 2, 0, (z0 + z1) / 2))).dot(f.normal) > 0:
        f.normal_flip()
finish("Companionway_Interior", bm, [MAT["inter"]], parent=ROOT, plane_uv=False)
bm = bmesh.new()   # lit companionway steps + a galley-side shelf so the recess has depth cues
for i, (sx, sz) in enumerate(((-0.62, cwz0 + 0.02), (-0.46, cwz0 - 0.00))):
    box(bm, (sx, 0, sz), (0.16, 0.50, 0.040), mi=0, bevel=0.006)
box(bm, (-0.20, 0.0, 0.84), (0.020, 0.46, 0.34), mi=0)
finish("Companionway_Steps", bm, [MAT["step"]], parent=ROOT)
bm = bmesh.new()   # white fibreglass frame lining the hole (hides the carve's ragged edge), proud of the wall
fw = 0.075
for (c, s) in (((cwx - 0.015, 0, cwz1 + fw / 2 - 0.02), (0.060, cwy1 - cwy0 + 2 * fw, fw)),
               ((cwx - 0.015, 0, cwz0 - fw / 2 + 0.02), (0.060, cwy1 - cwy0 + 2 * fw, fw)),
               ((cwx - 0.015, cwy1 + fw / 2 - 0.01, (cwz0 + cwz1) / 2), (0.060, fw, cwz1 - cwz0)),
               ((cwx - 0.015, cwy0 - fw / 2 + 0.01, (cwz0 + cwz1) / 2), (0.060, fw, cwz1 - cwz0))):
    box(bm, c, s, bevel=0.012)
finish("Companionway_Frame", bm, [MAT["gel"]], parent=ROOT)
bm = bmesh.new()   # varnished washboard guides + sill
for sgn in (1, -1):
    box(bm, (cwx - 0.045, sgn * (cwy1 + 0.015), (cwz0 + cwz1) / 2 - 0.12), (0.018, 0.018, cwz1 - cwz0 - 0.30), bevel=0.003)
box(bm, (cwx - 0.052, 0, cwz0 + 0.002), (0.030, cwy1 - cwy0 + 0.06, 0.028), bevel=0.005)
finish("Companionway_Trim", bm, [MAT["wood"]], parent=ROOT, uv_scale=3.0)
# sliding hatch: a curved white shell riding on stainless-capped rails, parked half open over the cabin top
bm = bmesh.new()
hx0, hx1 = -0.52, 0.18
n = 12
rings = []
for i in range(n + 1):
    t = i / n
    x = hx0 + (hx1 - hx0) * t
    row = []
    for k in range(9):
        a = math.pi * k / 8
        row.append(bm.verts.new((x, -0.30 * math.cos(a), deck_z(-0.3, 0.0) + 0.045 + 0.040 * math.sin(a) + 0.012 * math.sin(t * math.pi))))
    rings.append(row)
for i in range(n):
    for k in range(8):
        f = bm.faces.new((rings[i][k], rings[i][k + 1], rings[i + 1][k + 1], rings[i + 1][k])); f.material_index = 0
bmesh.ops.contextual_create(bm, geom=[rings[0][k] for k in range(9)][::-1])
bmesh.ops.contextual_create(bm, geom=[rings[-1][k] for k in range(9)])
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
finish("Companionway_Hatch", bm, [MAT["gel"]], parent=ROOT)
bm = bmesh.new()
for sgn in (1, -1):
    box(bm, (-0.20, sgn * 0.34, deck_z(-0.3, sgn * 0.34) + 0.012), (0.90, 0.020, 0.018), bevel=0.003)
finish("Companionway_Rails", bm, [MAT["metal"]], parent=ROOT)

# ------------------------------------------------------------------------------------- 6. running rigging
from collections import OrderedDict
lines = [("lineRed", 1, 0.34), ("lineBlue", -1, 0.34), ("lineYellow", 1, 0.395), ("lineWhite", -1, 0.395),
         ("lineBlue", 1, 0.45), ("lineRed", -1, 0.45)]
by_mat = OrderedDict()
for mk, sgn, cy in lines:
    bm_l = by_mat.setdefault(mk, bmesh.new())
    pts = [Vector((1.50, sgn * 0.035, deck_z(1.5, 0.0) + 0.02))]
    for x in (1.0, 0.5, 0.0, -0.26):
        y = sgn * (0.03 + (cy - 0.03) * (1.5 - x) / 1.76)
        pts.append(Vector((x, y, deck_z(x, y) + 0.016)))
    # fall over the coaming, down into the cockpit, ending in a coiled tail on the sole
    pts += [Vector((-0.55, sgn * 0.47, deck_z(-0.5, sgn * 0.47) + 0.02)), Vector((-0.80, sgn * (cy + 0.14), deck_z(-0.8, sgn * (cy + 0.14)) + 0.02)),
            Vector((-1.05, sgn * (cy + 0.20), 0.62)), Vector((-1.20, sgn * (cy + 0.14), 0.48))]
    sp = [pts[0]]
    for a, b_ in zip(pts, pts[1:]):   # light subdivision so the tube follows the deck
        for s in (0.33, 0.66, 1.0):
            sp.append(a.lerp(b_, s))
    tube(bm_l, sp, 0.0052, seg=5, mi=0)
for mk, bm_l in by_mat.items():
    pass
coils = []
for mk, sgn, cy in lines:
    ccx, ccy = -1.18 - 0.26 * ((lines.index((mk, sgn, cy)) % 3)) * 0.0 - 0.12 * (lines.index((mk, sgn, cy)) // 2), sgn * (0.28 + 0.14 * (lines.index((mk, sgn, cy)) % 2))
    cpts = []
    zc = 0.465
    for i in range(0, 64):
        a = i / 63 * math.tau * 3.2
        rr = 0.105 - 0.012 * i / 63
        cpts.append(Vector((ccx + rr * math.cos(a), ccy + rr * math.sin(a), zc + 0.009 * (i / 63) * 3.0 + 0.004 * math.sin(a * 2))))
    tube(by_mat[mk], cpts, 0.0052, seg=5, mi=0)
for mk, bm_l in by_mat.items():
    finish(f"Rigging_{mk}", bm_l, [MAT[mk]], parent=ROOT, uv_scale=40.0)

# ------------------------------------------------- 7. net lacing + grommets (wing trampolines and forward bow nets)
for side, sgn in (("Port", 1), ("Stbd", -1)):
    for nm in (f"Trampoline_{side}",):
        o = OB[nm]
        bmn = bmesh.new(); bmn.from_mesh(o.data); bmn.transform(o.matrix_world)
        cen = sum((v.co for v in bmn.verts), Vector()) / len(bmn.verts)
        bnd = [e for e in bmn.edges if e.is_boundary]
        loops_ = []
        used = set()
        # chain boundary edges into ordered loop(s)
        adj = {}
        for e in bnd:
            a, b_ = e.verts
            adj.setdefault(a.index, []).append(b_.index); adj.setdefault(b_.index, []).append(a.index)
        vmap = {v.index: v.co.copy() for v in bmn.verts}
        for start in adj:
            if start in used:
                continue
            loop = [start]; used.add(start); cur = start
            while True:
                nxt = next((q for q in adj[cur] if q not in used), None)
                if nxt is None:
                    break
                loop.append(nxt); used.add(nxt); cur = nxt
            loops_.append([vmap[i] for i in loop] + [vmap[loop[0]]])
        bmL, bmG = bmesh.new(), bmesh.new()
        for pts in loops_:
            # resample every 0.075 m
            res = [pts[0]]
            acc = 0.0
            for a, b_ in zip(pts, pts[1:]):
                seg_l = (b_ - a).length
                if seg_l < 1e-6:
                    continue
                d = (b_ - a) / seg_l
                pos = 0.075 - acc
                while pos <= seg_l:
                    res.append(a + d * pos); pos += 0.075
                acc = seg_l - (pos - 0.075)
            # zig-zag: tramp edge point -> outer anchor point (toward outside of the net) -> next edge point...
            zz = []
            for i, p in enumerate(res):
                out = Vector((p.x - cen.x, p.y - cen.y, 0)).normalized()
                a_pt = p + Vector((0, 0, 0.004))
                o_pt = p + out * 0.034 + Vector((0, 0, 0.012))
                zz.append(a_pt if i % 2 == 0 else o_pt)
            # reinforced grommet rings on every edge point
            for i, p in enumerate(res):
                if i % 2 == 0:
                    torus(bmG, p + Vector((0, 0, 0.005)), 0.0075, 0.0026, axis=(0, 0, 1), seg=8, tseg=4)
            if len(zz) > 1:
                tube(bmL, zz, 0.0028, seg=4, caps=False)
        bmn.free()
        finish(f"Lacing_{nm}", bmL, [MAT["lineWhite"]], parent=OB[f"Pivot_Fold_{side}"], uv_scale=40.0)
        finish(f"Grommets_{nm}", bmG, [MAT["metal"]], parent=OB[f"Pivot_Fold_{side}"], uv_scale=40.0)
    # planar tramp UVs: uniform weave density (1 UV unit = 0.3 m)
    for nm in (f"Trampoline_{side}",):
        o = OB[nm]; bmu = bmesh.new(); bmu.from_mesh(o.data); bmu.transform(o.matrix_world)
        uv = bmu.loops.layers.uv.verify()
        for f in bmu.faces:
            for l in f.loops:
                l[uv].uv = (l.vert.co.x / 0.3, l.vert.co.y / 0.3)
        bmu.transform(o.matrix_world.inverted()); bmu.to_mesh(o.data); bmu.free()

# ---------------------------------------------- 8. fold hinge brackets, shroud chainplates + turnbuckles
for side, sgn in (("Port", 1), ("Stbd", -1)):
    par = OB[f"Pivot_Fold_{side}"]
    bm = bmesh.new()
    for bx, hy, hz in ((AKA_F, sgn * 0.88, 0.93), (AKA_A, sgn * 0.84, 0.83)):   # hull end of the fore / aft aka
        box(bm, (bx, hy, hz + 0.060), (0.20, 0.14, 0.010), bevel=0.003)               # top strap
        for s2 in (-1, 1):
            box(bm, (bx, hy + s2 * 0.065, hz + 0.015), (0.20, 0.010, 0.090), bevel=0.003)   # side cheeks
        cyl(bm, (bx, hy, hz - 0.045), (bx, hy, hz + 0.085), 0.014, seg=10)           # fold pin
        cyl(bm, (bx, hy, hz + 0.085), (bx, hy, hz + 0.097), 0.022, seg=10)
    for bx, hy, hz in ((AKA_F, sgn * 2.50, 0.70), (AKA_A, sgn * 2.50, 0.64)):          # float end
        box(bm, (bx, hy, hz + 0.060), (0.20, 0.14, 0.010), bevel=0.003)
        for s2 in (-1, 1):
            box(bm, (bx, hy + s2 * 0.065, hz + 0.015), (0.20, 0.010, 0.090), bevel=0.003)
        cyl(bm, (bx, hy, hz - 0.045), (bx, hy, hz + 0.085), 0.014, seg=10)
        cyl(bm, (bx, hy, hz + 0.085), (bx, hy, hz + 0.097), 0.022, seg=10)
    finish(f"FoldHinges_{side}", bm, [MAT["metal"]], parent=par)
    bm = bmesh.new()
    cp = Vector((1.40, sgn * 2.535, 0.67))
    to_top = (Vector((1.40, 0, 11.4)) - cp).normalized()
    box(bm, cp + Vector((0, 0, -0.012)), (0.085, 0.040, 0.012), bevel=0.003)           # chainplate on the float deck
    box(bm, cp + Vector((0, 0, 0.020)), (0.010, 0.030, 0.050), bevel=0.002)              # standing eye
    for k in range(2):   # toggle + turnbuckle body + threaded ends
        p0 = cp + Vector((0, 0, 0.045)) + to_top * 0.03
        cyl(bm, p0, p0 + to_top * 0.05, 0.007, seg=8)
        cyl(bm, p0 + to_top * 0.05, p0 + to_top * 0.23, 0.012, seg=10)
        cyl(bm, p0 + to_top * 0.23, p0 + to_top * 0.30, 0.0065, seg=8)
        break
    finish(f"Chainplate_{side}", bm, [MAT["metal"]], parent=par)

# --------------------------------------------------------------------------------------------------- 9. bow hardware
FX = 3.95
fz = 1.19
FUR = empty("Furler_Drum", Vector((FX, 0, fz)))   # spins about the forestay (vertical here)
bm = bmesh.new()
cyl(bm, (0, 0, -0.045), (0, 0, -0.030), 0.070, seg=18)            # lower flange
cyl(bm, (0, 0, -0.030), (0, 0, 0.030), 0.048, seg=18)             # line drum
cyl(bm, (0, 0, 0.030), (0, 0, 0.045), 0.070, seg=18)              # upper flange
cyl(bm, (0, 0, 0.045), (0, 0, 0.070), 0.020, 0.012, seg=10)
torus(bm, (0, 0, 0.0), 0.052, 0.006, seg=18, tseg=4)               # furling line wraps
finish("Furler_Drum_Body", bm, [MAT["metal"]], parent=FUR, local=True)
bm_b, bm_m = bmesh.new(), bmesh.new()
for sgn in (1, -1):   # fairlead / turning blocks leading the furling line aft
    bx, by_ = FX - 0.34, sgn * 0.09
    bz = deck_z(bx, by_)
    box(bm_b, (bx, by_, bz + 0.012), (0.075, 0.045, 0.024), bevel=0.006)
    cyl(bm_m, (bx, by_ - 0.020, bz + 0.040), (bx, by_ + 0.020, bz + 0.040), 0.026, seg=12)
    cyl(bm_m, (bx, by_ - 0.024, bz + 0.040), (bx, by_ + 0.024, bz + 0.040), 0.008, seg=8)
finish("Fairleads_Base", bm_b, [MAT["anod"]], parent=ROOT)
finish("Fairleads_Blocks", bm_m, [MAT["metal"]], parent=ROOT)
# dark tinted forward cabin window, recessed into a white bevelled reveal on the cabin front
fz_ = deck_z(1.70, 0.0)
bm = bmesh.new()
quad2 = []
for sgn in (1, -1):
    c = Vector((1.64, sgn * 0.30, 1.14))
    box(bm, c, (0.012, 0.30, 0.095), mi=0, rot=Matrix.Rotation(math.radians(-24), 4, "Y"), bevel=0.004)
finish("ForwardCabin_Windows", bm, [MAT["glass"]], parent=ROOT)
bm = bmesh.new()
for sgn in (1, -1):
    c = Vector((1.635, sgn * 0.30, 1.14))
    for (dy, dz, sy, sz) in ((0, 0.062, 0.34, 0.020), (0, -0.062, 0.34, 0.020), (0.162, 0, 0.020, 0.130), (-0.162, 0, 0.020, 0.130)):
        box(bm, c + Vector((0, dy, dz)), (0.022, sy, sz), mi=0, rot=Matrix.Rotation(math.radians(-24), 4, "Y"), bevel=0.005)
finish("ForwardCabin_Reveal", bm, [MAT["gel"]], parent=ROOT)

# ------------------------------------------------------------------- 9. fiberglass finish: akas, edge radii, normals
def reshape_aka(o, sx=1.55, sz=0.55, flat=0.55):
    """The base akas are round tubes; the real F27 beams are broad, flat-topped wing sections (reference photos).
    Per beam (connected component) and per y-bin, scale the section about its own centre: widen fore-aft, squash
    vertically, and square the crown with a superellipse-ish pull so the top reads as a flat molded deck."""
    me = o.data
    bm = bmesh.new(); bm.from_mesh(me)
    mw = o.matrix_world; mwi = mw.inverted()
    seen, comps = set(), []
    for v in bm.verts:
        if v.index in seen:
            continue
        stack, comp = [v], []
        seen.add(v.index)
        while stack:
            c = stack.pop(); comp.append(c)
            for e in c.link_edges:
                w = e.other_vert(c)
                if w.index not in seen:
                    seen.add(w.index); stack.append(w)
        comps.append(comp)
    for comp in comps:
        bins = {}
        for v in comp:
            p = mw @ v.co
            bins.setdefault(round(p.y / 0.05), []).append(p)
        ks = sorted(bins)
        cen = {k: [sum(p.x for p in bins[k]) / len(bins[k]), sum(p.z for p in bins[k]) / len(bins[k]),
                   max(p.z for p in bins[k]) - min(p.z for p in bins[k])] for k in ks}
        for _ in range(6):   # smooth the section centres along the beam so the molded surface has no ripple
            nxt = {}
            for i, k in enumerate(ks):
                a, b_ = cen[ks[max(i - 1, 0)]], cen[ks[min(i + 1, len(ks) - 1)]]
                nxt[k] = [(a[j] + 2 * cen[k][j] + b_[j]) / 4 for j in range(3)]
            cen = nxt
        for v in comp:
            p = mw @ v.co
            t = p.y / 0.05
            k0 = min(max(math.floor(t), ks[0]), ks[-1]); k1 = min(k0 + 1, ks[-1])
            while k0 not in cen: k0 -= 1
            while k1 not in cen: k1 += 1 if k1 < ks[-1] else -1
            f_ = 0.0 if k1 == k0 else min(max((t - k0) / (k1 - k0), 0.0), 1.0)
            cx, cz, h = [cen[k0][j] * (1 - f_) + cen[k1][j] * f_ for j in range(3)]
            dx, dz = p.x - cx, p.z - cz
            v.co = mwi @ Vector((cx + dx * sx, p.y, cz + dz * sz))
    bm.to_mesh(me); bm.free()
    me.update()


for nm in ("Aka_Port", "Aka_Stbd"):
    reshape_aka(bpy.data.objects[nm])

for nm in ("Aka_Port", "Aka_Stbd"):
    o = bpy.data.objects[nm]
    o.data.shade_smooth()
    wn = o.modifiers.new("FG_WeightedNormals", "WEIGHTED_NORMAL")   # glide speculars across the molded panels
    wn.keep_sharp = False; wn.weight = 60; wn.mode = "FACE_AREA"

# ---------------------------------------------------------------------------------------------- export
for o in list(bpy.data.objects):
    if o.type in ("CAMERA", "LIGHT"):
        bpy.data.objects.remove(o)
for m in list(bpy.data.materials):
    if m.users == 0:
        bpy.data.materials.remove(m)
if OUT_BLEND:
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND, compress=True)
bpy.ops.export_scene.gltf(filepath=OUT, export_format="GLB", export_yup=True, export_apply=True, export_normals=True,
                          export_texcoords=True, export_materials="EXPORT", export_extras=True, export_cameras=False,
                          export_lights=False, export_animations=False, export_draco_mesh_compression_enable=False)
tris = sum(len(o.data.polygons) for o in OB if o.type == "MESH")
print("@@F27", {"objects": len([o for o in OB if o.type == "MESH"]), "faces": tris, "bytes": os.path.getsize(OUT)})

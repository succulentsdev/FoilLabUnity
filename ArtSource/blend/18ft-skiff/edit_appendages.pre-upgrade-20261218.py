"""Rebuild 18ft Skiff appendages: centreboard + case, rudder + gantry + tiller + tiller extension.

blender -b <in.blend> -P edit_appendages.py -- <out.blend>

Idempotent: deletes only OWNED objects, rebuilds, relinks. Hull is queried by BVH raycast
(object `Hull`) so the parts re-fit when the hull is rebuilt. Frame: +X bow, +Y port, Z=0 waterline.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

OWNED = ("Centreboard_Blade", "CaseTrunk", "Rudder_Blade", "RudderGantry", "Tiller", "Tiller_Extension")

# ---- tunables (sources in report)
CB_X = -0.25           # spec pivot kept (stern-quarter photo sb2022_0053: board ~46% from stern)
CB_CHORD_ROOT = 0.30
CB_CHORD_TIP = 0.27   # estimate from photos
CB_THICK = 0.085       # t/c
DRAFT_TIP_Z = -1.53    # spec draft 1.53 below waterline
CASE_ABOVE_FLOOR = 0.11
BOARD_ABOVE_CASE = 0.05

RUDDER_AFT_OF_TRANSOM = 0.50   # Wikipedia: rudder hung ~500 mm aft of hull
MOVE_RUDDER_PIVOT = True       # legacy spec pivot x=-3.395 is 0.65 m aft of transom
RUD_TIP_Z = -1.05
RUD_CHORD_ROOT = 0.24
RUD_CHORD_TIP = 0.17
RUD_THICK = 0.09

out = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
scn = bpy.context.scene


# ------------------------------------------------------------------ hull query
hull = bpy.data.objects["Hull"]
dg = bpy.context.evaluated_depsgraph_get()
bvh = BVHTree.FromObject(hull, dg)


def ray(o, d):
    loc, _n, _i, _dist = bvh.ray_cast(Vector(o), Vector(d))
    return loc


def deck_z(x, y=0.0):
    p = ray((x, y, 3.0), (0, 0, -1))
    return p.z if p else 0.45


def bottom_z(x, y=0.0):
    p = ray((x, y, -3.0), (0, 0, 1))
    return p.z if p else -0.13


def transom_x(z):
    p = ray((-4.5, 0, z), (1, 0, 0))
    return p.x if p else -2.743


def half_beam(x, z):
    p = ray((x, 2.0, z), (0, -1, 0))
    return p.y if p else 0.4


# ------------------------------------------------------------------ mesh helpers
class M:
    def __init__(self):
        self.v, self.f, self.m = [], [], []

    def add(self, verts, faces, mat):
        o = len(self.v)
        self.v += [tuple(p) for p in verts]
        self.f += [tuple(i + o for i in fc) for fc in faces]
        self.m += [mat] * len(faces)

    def loft(self, rings, mat, cap0=True, cap1=True):
        n = len(rings[0])
        verts = [p for r in rings for p in r]
        faces = []
        for k in range(len(rings) - 1):
            for i in range(n):
                j = (i + 1) % n
                faces.append((k * n + i, k * n + j, (k + 1) * n + j, (k + 1) * n + i))
        if cap0:
            faces.append(tuple(reversed(range(n))))
        if cap1:
            faces.append(tuple((len(rings) - 1) * n + i for i in range(n)))
        self.add(verts, faces, mat)

    def tube(self, a, b, r, mat, n=10, rw=None):
        a, b = Vector(a), Vector(b)
        d = (b - a)
        if d.length < 1e-6:
            return
        d.normalize()
        up = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
        u = d.cross(up).normalized()
        w = d.cross(u).normalized()
        rings = []
        for p in (a, b):
            rw_ = r if rw is None else rw
            rings.append([p + u * (math.cos(2 * math.pi * i / n) * r) + w * (math.sin(2 * math.pi * i / n) * rw_)
                          for i in range(n)])
        self.loft(rings, mat)

    def box(self, c, sx, sy, sz, mat):
        x, y, z = c
        hx, hy, hz = sx / 2, sy / 2, sz / 2
        vs = [(x + a * hx, y + b * hy, z + cc * hz) for a in (-1, 1) for b in (-1, 1) for cc in (-1, 1)]
        fs = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
        self.add(vs, fs, mat)


def naca(chord, tc, n=13):
    """Closed symmetric section, LE at +x (x=chord), sharp TE at x=0. CCW loop."""
    xs = [0.5 * (1 - math.cos(math.pi * i / n)) for i in range(n + 1)]  # TE(0)->LE(1)
    def yt(x):
        return 5 * tc * (0.2969 * math.sqrt(x) - 0.1260 * x - 0.3516 * x ** 2 + 0.2843 * x ** 3 - 0.1036 * x ** 4)
    upper = [(x * chord, yt(x) * chord) for x in xs]            # TE -> LE along +y side
    lower = [(x * chord, -yt(x) * chord) for x in reversed(xs[1:-1])]  # LE -> TE along -y side
    return upper + lower


def blade_rings(zs, le_x, chord, tc, rounded_tip=True, tip_round=0.0):
    """zs: list of z (top->bottom). le_x(z), chord(z) functions."""
    rings = []
    for k, z in enumerate(zs):
        c = chord(z)
        t = tc
        if rounded_tip and k == len(zs) - 1:
            c, t = c * 0.12, tc * 0.5
        elif rounded_tip and tip_round > 0:
            # elliptical tip corner over the last tip_round metres of span
            dz = z - zs[-1]
            if dz < tip_round:
                c *= max(math.sqrt(max(1 - ((tip_round - dz) / tip_round) ** 2, 0.0)), 0.12)
        lx = le_x(z)
        sec = naca(c, t)
        rings.append([(lx - c + px, py, z) for px, py in sec])
    return rings


def make_obj(name, mesh, mats, collection, parent=None, loc=(0, 0, 0)):
    me = bpy.data.meshes.new(name)
    me.from_pydata(mesh.v, [], mesh.f)
    for mt in mats:
        me.materials.append(mt)
    me.update()
    for p, mi in zip(me.polygons, mesh.m):
        p.material_index = mi
        p.use_smooth = True
    ob = bpy.data.objects.new(name, me)
    collection.objects.link(ob)
    if parent:
        ob.parent = parent
    ob.location = loc
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    # sharpen hard edges (angle) by auto-smooth substitute: mark flat where very sharp is skipped; UV
    bpy.context.view_layer.objects.active = ob
    for o in bpy.context.selected_objects:
        o.select_set(False)
    ob.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.01)
    bpy.ops.object.mode_set(mode="OBJECT")
    ob.select_set(False)
    return ob


# ------------------------------------------------------------------ cleanup
for n in OWNED:
    ob = bpy.data.objects.get(n)
    if ob:
        me = ob.data
        bpy.data.objects.remove(ob, do_unlink=True)
        if me and me.users == 0:
            bpy.data.meshes.remove(me)

mat_foil = bpy.data.materials.get("Mat_Foil") or bpy.data.materials.new("Mat_Foil")
mat_carb = bpy.data.materials.get("Mat_Carbon") or bpy.data.materials.new("Mat_Carbon")
mat_paint = bpy.data.materials.get("Mat_Hull_Paint") or bpy.data.materials.new("Mat_Hull_Paint")


def col(name):
    c = bpy.data.collections.get(name)
    if c is None:
        c = bpy.data.collections.new(name)
        parent = bpy.data.collections.get("EXPORT_HULL") or scn.collection
        parent.children.link(c)
    return c


col_app, col_hw = col("Appendages"), col("Hardware")

# ------------------------------------------------------------------ centreboard
pcb = bpy.data.objects["Pivot_Centerboard"]
kz = bottom_z(CB_X)
floor = deck_z(CB_X)
pcb.location = (CB_X, 0.0, kz)
bpy.context.view_layer.update()

tip_local = DRAFT_TIP_Z - kz           # negative
case_top_w = floor + CASE_ABOVE_FLOOR
board_top_w = case_top_w + BOARD_ABOVE_CASE
top_local = board_top_w - kz
span = -tip_local


def cb_chord(z):
    if z >= 0:
        return CB_CHORD_ROOT
    t = min(-z / span, 1.0)
    return CB_CHORD_ROOT + (CB_CHORD_TIP - CB_CHORD_ROOT) * t


def cb_le(z):
    zc = min(z, 0)
    t = -zc / span
    return 0.15 + 0 * t   # vertical leading edge


zs = [top_local, top_local - 0.02, 0.35, 0.0]
zs += [-span * (i / 12) ** 1.15 for i in range(1, 13)]
zs = sorted(set(round(z, 5) for z in zs), reverse=True)
mb = M()
mb.loft(blade_rings(zs, cb_le, cb_chord, CB_THICK, tip_round=0.22), 0)
# T-handle / head cap on top of the board (above the case, class rule 10d)
mb.box((cb_le(0) - 0.05, 0, top_local - 0.01), 0.05, 0.034, 0.03, 1)  # small handle block
cb = make_obj("Centreboard_Blade", mb, [mat_foil, mat_carb], col_app, parent=pcb)

# case trunk (static, in hull frame)
cx, cL, cW = CB_X - 0.01, 0.44, 0.07
mc = M()
rings = []
z0 = kz + 0.02
for k in range(6):
    z = z0 + (case_top_w - z0) * k / 5
    fil = max(0.0, 1.0 - (z - floor) / 0.05) if z > floor else 1.0
    fil = fil ** 2
    L, W = cL + 0.06 * fil, cW + 0.05 * fil
    r = []
    for i in range(24):
        a = 2 * math.pi * i / 24
        c_, s_ = math.cos(a), math.sin(a)
        # rounded-rect via superellipse
        e = 0.35
        r.append((cx + L / 2 * math.copysign(abs(c_) ** e, c_), W / 2 * math.copysign(abs(s_) ** e, s_), z))
    rings.append(r)
mc.loft(rings, 1, cap0=False, cap1=False)
# rim lip + slot dark cap
rim = [(cx + (cL / 2 + 0.008) * math.copysign(abs(math.cos(2 * math.pi * i / 24)) ** 0.35, math.cos(2 * math.pi * i / 24)),
        (cW / 2 + 0.008) * math.copysign(abs(math.sin(2 * math.pi * i / 24)) ** 0.35, math.sin(2 * math.pi * i / 24)),
        case_top_w) for i in range(24)]
rim2 = [(p[0], p[1], case_top_w + 0.008) for p in rim]
mc.loft([rim, rim2], 1, cap0=False, cap1=False)
make_obj("CaseTrunk", mc, [mat_paint, mat_carb], col_app)

# ------------------------------------------------------------------ rudder
prud = bpy.data.objects["Pivot_Rudder"]
zref = 0.10
xt = transom_x(zref)
tdeck = max(deck_z(xt + 0.03), 0.2)
if MOVE_RUDDER_PIVOT:
    px = xt - RUDDER_AFT_OF_TRANSOM
    pz = tdeck + 0.13
    prud.location = (px, 0.0, pz)
else:
    px, pz = prud.location.x, prud.location.z
bpy.context.view_layer.update()

# blade (local frame: origin on stock axis)
rt_top = 0.12 - pz                      # blade top at world z=0.12
rtip = RUD_TIP_Z - pz
rspan = rt_top - rtip


def r_chord(z):
    t = (rt_top - z) / rspan
    return RUD_CHORD_ROOT + (RUD_CHORD_TIP - RUD_CHORD_ROOT) * t


def r_le(z):
    t = (rt_top - z) / rspan
    return 0.07 + 0 * t


rzs = [rt_top - rspan * (i / 14) ** 1.1 for i in range(15)]
mr = M()
mr.loft(blade_rings(rzs, r_le, r_chord, RUD_THICK, tip_round=0.18), 0)
# white stock and short rudder head box (visible in sb2022_IMG_0063)
mr.tube((0, 0, rt_top - 0.02), (0, 0, -0.07), 0.024, 0, 14)
mr.box((0.0, 0, -0.035), 0.10, 0.075, 0.12, 0)
make_obj("Rudder_Blade", mr, [mat_foil], col_app, parent=prud)

# tiller: flat oval 40 x 25 mm (child of Pivot_Rudder; origin on stock axis)
mt = M()
mt.tube((-0.02, 0, 0.0), (0.05, 0, 0.0), 0.020, 0, 10, rw=0.0125)
TL = 0.85
pts = [(0.05 + TL * s, 0, 0.0 + 0.03 * s ** 2) for s in (0, 0.25, 0.5, 0.75, 1.0)]
for a, b in zip(pts[:-1], pts[1:]):
    mt.tube(a, b, 0.020, 0, 12, rw=0.0125)
tiller = make_obj("Tiller", mt, [mat_carb], col_hw, parent=prud)

# extension: universal joint then long carbon tube; pivots with rudder (child of Tiller)
jt = Vector(pts[-1])
me_ = M()
me_.box(tuple(jt), 0.035, 0.035, 0.035, 0)
EXT = 1.2
end = Vector((jt.x + EXT * math.cos(math.radians(8)), 0.0, jt.z + EXT * math.sin(math.radians(8))))
me_.tube(jt, end, 0.0105, 0, 10)
me_.tube(end - Vector((0.18, 0, 0.018)), end, 0.0145, 0, 10)  # grip sleeve
ext = make_obj("Tiller_Extension", me_, [mat_carb], col_hw, parent=tiller)

# ------------------------------------------------------------------ gantry (static, hull colour, 6 members)
mg = M()
ztop = deck_z(xt + 0.04)
hb_top = max(half_beam(xt + 0.04, ztop - 0.05), 0.25)
zlow = bottom_z(xt + 0.04) + 0.06
hb_low = max(half_beam(xt + 0.04, zlow), 0.05)
R_SLV = 0.032
R_ARM = 0.020          # 40 mm tubes
zu = pz - 0.10         # upper bearing
zl = zlow + 0.02       # lower bearing
for z in (zu, zl):     # members 1-2: bearing sleeves on the stock axis
    mg.tube((px, 0, z - 0.05), (px, 0, z + 0.05), R_SLV, 0, 14)
for s in (1, -1):      # members 3-4: upper arms, transom top corners -> upper bearing
    mg.tube((xt + 0.01, s * min(hb_top - 0.05, 0.38), ztop + 0.01), (px + 0.015, s * 0.02, zu), R_ARM, 0, 10)
for s in (1, -1):      # members 5-6: lower arms, transom bottom corners -> lower bearing
    mg.tube((xt + 0.01, s * min(hb_low + 0.02, 0.16), zlow), (px + 0.015, s * 0.02, zl), R_ARM, 0, 10)
make_obj("RudderGantry", mg, [mat_paint], col_hw)

bpy.context.view_layer.update()
tris = 0
for n in OWNED:
    o = bpy.data.objects[n]
    tris += sum(len(p.vertices) - 2 for p in o.data.polygons)
print("APP tris", tris)
print("APP centreboard pivot", tuple(pcb.location), "tip z", DRAFT_TIP_Z, "top z", board_top_w, "case top", case_top_w,
      "floor", floor, "keel z", kz)
print("APP rudder pivot", tuple(prud.location), "transom x", xt, "deck@transom", tdeck, "ztop", ztop, "zlow", zlow)
bpy.ops.wm.save_as_mainfile(filepath=out)

"""Rebuild 18ft Skiff appendages: daggerboard + case + gaskets, cassette rudder + gantry + tiller + extension.

blender -b <in.blend> -P edit_appendages.py -- <out.blend>

Idempotent: deletes only OWNED objects, rebuilds, relinks. Hull is queried by BVH raycast
(object `Hull`) so the parts re-fit when the hull is rebuilt. Frame: +X bow, +Y port, Z=0 waterline.
Pivot_Centerboard / Pivot_Rudder are READ, never moved (asserted to 1 mm at the end).

Sources (class rules ArtSource/VenueProps/2018-19-18ft-skiff-design-rules.pdf; photos in
Tools/BoatPipeline/workspace/18ft-skiff/refs/web):
  one centreboard + one rudder, daggerboard top above cockpit floor, chamfer <= 150 mm top front (rule F.3.3)
  sb2022_IMG_0063: white rudder blade on a stern gantry bolted to the transom, tiller + long extension
  sb2022_IMG_0202: white board, narrow high-aspect planform, case rising through the floor
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

OWNED = ("Centreboard_Blade", "CaseTrunk", "Rudder_Blade", "RudderGantry", "Tiller", "Tiller_Extension")

# ---- tunables
CB_X = -0.25            # spec pivot x (board mid-root-chord)
CB_CHORD_ROOT = 0.32
CB_CHORD_TIP = 0.19     # taper ~0.6 (high-aspect daggerboard)
CB_TC = 0.085           # NACA 00(8.5) symmetric
CB_LE_ROOT = 0.16       # LE local x at root (+X is bow)
CB_RAKE_DEG = 3.0       # LE rakes aft toward the tip
DRAFT_TIP_Z = -1.53     # spec draft 1.53 below waterline
CASE_ABOVE_FLOOR = 0.11
BOARD_ABOVE_CASE = 0.085
TIP_ELL = 0.30          # elliptical tip over last 0.30 m of span

RUD_TIP_Z = -1.05
RUD_CHORD_ROOT = 0.24
RUD_CHORD_TIP = 0.165
RUD_TC = 0.10
RUD_LE = 0.07           # LE ahead of stock axis (stock at ~29% chord)
RUD_RAKE_DEG = 6.0

out = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
src = os.path.abspath(bpy.data.filepath) if bpy.data.filepath else ""
assert not out.lower().endswith("18ft-skiff_master.blend"), "refuse to write the master"
scn = bpy.context.scene

PIVOT_NAMES = ("Pivot_Centerboard", "Pivot_Rudder")
pivot0 = {n: bpy.data.objects[n].location.copy() for n in PIVOT_NAMES}

# ------------------------------------------------------------------ hull query
hull = bpy.data.objects["Hull"]
dg = bpy.context.evaluated_depsgraph_get()
bvh = BVHTree.FromObject(hull, dg)


def ray(o, d):
    loc, n, _i, _dist = bvh.ray_cast(Vector(o), Vector(d))
    return loc, n


def deck_z(x, y=0.0):
    p, _ = ray((x, y, 3.0), (0, 0, -1))
    return p.z if p else 0.45


def bottom_z(x, y=0.0):
    p, _ = ray((x, y, -3.0), (0, 0, 1))
    return p.z if p else -0.13


def transom_x(z):
    p, _ = ray((-4.5, 0, z), (1, 0, 0))
    return p.x if p else -2.743


def half_beam(x, z):
    p, _ = ray((x, 2.0, z), (0, -1, 0))
    return p.y if p else 0.4


def transom_hit(y, z):
    """Transom skin point + outward (aft-facing) normal at (y, z); climbs a little if the ray misses."""
    for k in range(12):
        p, n = ray((-4.5, y, z + 0.01 * k), (1, 0, 0))
        if p:
            n = Vector(n).normalized()
            if n.x > 0:
                n = -n
            return p, n
    return Vector((transom_x(z), y, z)), Vector((-1, 0, 0))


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

    def torus(self, rings_by_profile, mat):
        """rings_by_profile[k] = closed path of points for profile vertex k; closed in both directions."""
        K = len(rings_by_profile)
        n = len(rings_by_profile[0])
        verts = [p for r in rings_by_profile for p in r]
        faces = []
        for k in range(K):
            k2 = (k + 1) % K
            for i in range(n):
                j = (i + 1) % n
                faces.append((k * n + i, k * n + j, k2 * n + j, k2 * n + i))
        self.add(verts, faces, mat)

    def sweep(self, pts, rad_u, rad_w, mat, n=14, lat=(0, 1, 0), cap0=True, cap1=True):
        """Elliptical sweep along polyline pts; rad_u along `lat`, rad_w perpendicular (in the bend plane)."""
        lat = Vector(lat)
        rings = []
        P = [Vector(p) for p in pts]
        for k, p in enumerate(P):
            a = P[max(k - 1, 0)]
            b = P[min(k + 1, len(P) - 1)]
            d = (b - a).normalized()
            w = lat.cross(d).normalized()
            ru = rad_u(k / (len(P) - 1)) if callable(rad_u) else rad_u
            rw = rad_w(k / (len(P) - 1)) if callable(rad_w) else rad_w
            rings.append([p + lat * (math.cos(2 * math.pi * i / n) * ru) + w * (math.sin(2 * math.pi * i / n) * rw)
                          for i in range(n)])
        self.loft(rings, mat, cap0, cap1)

    def tube(self, a, b, r0, mat, n=12, r1=None, rw=None):
        a, b = Vector(a), Vector(b)
        d = b - a
        if d.length < 1e-6:
            return
        d.normalize()
        up = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
        u = d.cross(up).normalized()
        w = d.cross(u).normalized()
        r1 = r0 if r1 is None else r1
        rings = []
        for p, r in ((a, r0), (b, r1)):
            rw_ = r if rw is None else rw * r / r0
            rings.append([p + u * (math.cos(2 * math.pi * i / n) * r) + w * (math.sin(2 * math.pi * i / n) * rw_)
                          for i in range(n)])
        self.loft(rings, mat)

    def prism(self, c, nrm, up, pts2d, th0, th1, mat):
        """Extrude a 2D outline (u,w in the plane normal to nrm) from th0 to th1 along nrm, centred on c."""
        nrm = Vector(nrm).normalized()
        up = Vector(up)
        u = up - nrm * up.dot(nrm)
        if u.length < 1e-6:
            u = Vector((0, 1, 0))
        u.normalize()
        w = nrm.cross(u).normalized()
        c = Vector(c)
        rings = [[c + nrm * t + u * px + w * py for px, py in pts2d] for t in (th0, th1)]
        self.loft(rings, mat)

    def box(self, c, sx, sy, sz, mat):
        self.prism(c, (0, 0, 1), (1, 0, 0), rrect(sx, sy, min(sx, sy) * 0.12, 2), -sz / 2, sz / 2, mat)


def rrect(w, h, r, seg=3):
    """Rounded rectangle outline (CCW), half-sizes w/2, h/2, corner radius r."""
    r = min(r, w / 2 - 1e-5, h / 2 - 1e-5)
    pts = []
    for (cx, cy, a0) in ((w / 2 - r, h / 2 - r, 0), (-w / 2 + r, h / 2 - r, 90), (-w / 2 + r, -h / 2 + r, 180),
                         (w / 2 - r, -h / 2 + r, 270)):
        for s in range(seg + 1):
            a = math.radians(a0 + 90 * s / seg)
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts


def circ(r, n=16):
    return [(r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n)) for i in range(n)]


def foil_loop(chord, tc, N=22):
    """Symmetric NACA 4-digit-thickness section, closed TE. LE at local x=0 -> returned s positions are
    (x_from_LE, y); caller maps x -> le_x - x. CCW seen from +z when LE is at +X. 2N points."""
    def yt(x):
        return 5 * tc * (0.2969 * math.sqrt(x) - 0.1260 * x - 0.3516 * x ** 2 + 0.2843 * x ** 3 - 0.1036 * x ** 4)
    ss = [0.5 * (1 - math.cos(math.pi * i / N)) for i in range(N + 1)]       # LE(0) -> TE(1)
    up = [(s * chord, yt(s) * chord) for s in ss]                             # +y side
    lo = [(s * chord, -yt(s) * chord) for s in reversed(ss[1:-1])]            # -y side back to LE
    return up + lo


def loop_normals(pts2):
    """Outward 2D unit normals of a CCW closed loop where x grows toward the *aft* (s) direction; the caller
    mirrors x, so compute for already-mapped (x,y) CCW loops."""
    n = len(pts2)
    out_ = []
    for i in range(n):
        a, b = pts2[i - 1], pts2[(i + 1) % n]
        tx, ty = b[0] - a[0], b[1] - a[1]
        l = math.hypot(tx, ty) or 1
        out_.append((ty / l, -tx / l))
    return out_


def foil_rings(zs, le_x, chord, tc, rake_fn=None):
    rings = []
    for z in zs:
        c = chord(z)
        t = tc(z) if callable(tc) else tc
        lx = le_x(z)
        pts = [(lx - s, y) for s, y in foil_loop(c, t)]
        rings.append([(px, py, z) for px, py in pts])
    return rings


def station(zs, span_top, span_tip, ell):
    """Elliptical tip factor: 1 above the tip zone, sqrt(1-(d/L)^2) in it (d measured from zone start)."""
    out_ = {}
    for z in zs:
        d = (span_tip + ell) - z      # >0 inside tip zone
        if d <= 0:
            out_[z] = 1.0
        else:
            out_[z] = max(math.sqrt(max(1 - ((d) / ell) ** 2, 0.0)), 0.0)
    return out_


def finish(name, mesh, mats, collection, parent=None, loc=(0, 0, 0), bevel=0.0012):
    me = bpy.data.meshes.new(name)
    me.from_pydata(mesh.v, [], mesh.f)
    slots = list(dict.fromkeys(mesh.m))
    for s in slots:
        me.materials.append(mats[s])
    me.update()
    for p, mname in zip(me.polygons, mesh.m):
        p.material_index = slots.index(mname)
    ob = bpy.data.objects.new(name, me)
    collection.objects.link(ob)
    if parent:
        ob.parent = parent
    ob.location = loc

    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-7, edges=bm.edges)
    zero = [f for f in bm.faces if f.calc_area() < 1e-10]
    if zero:
        bmesh.ops.delete(bm, geom=zero, context="FACES")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()

    for o in bpy.context.selected_objects:
        o.select_set(False)
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    if bevel > 0:
        md = ob.modifiers.new("bev", "BEVEL")
        md.width = bevel
        md.segments = 1
        md.limit_method = "ANGLE"
        md.angle_limit = math.radians(50)
        with bpy.context.temp_override(object=ob, active_object=ob):
            bpy.ops.object.modifier_apply(modifier=md.name)
    # sharp edges by angle, smooth the rest, weighted normals
    bm = bmesh.new()
    bm.from_mesh(me)
    for e in bm.edges:
        e.smooth = not (len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(40))
    for f in bm.faces:
        f.smooth = True
    bm.to_mesh(me)
    bm.free()
    wn = ob.modifiers.new("wn", "WEIGHTED_NORMAL")
    wn.keep_sharp = True
    wn.weight = 50
    with bpy.context.temp_override(object=ob, active_object=ob):
        bpy.ops.object.modifier_apply(modifier=wn.name)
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


def mat(name, col, metal=0.0, rough=0.5, coat=0.0):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = m.node_tree.nodes.get("Principled BSDF")
        if b:
            b.inputs["Base Color"].default_value = (*col, 1)
            b.inputs["Metallic"].default_value = metal
            b.inputs["Roughness"].default_value = rough
        m.diffuse_color = (*col, 1)
    return m


MATS = {
    "foil": mat("Mat_Foil_Composite", (0.86, 0.87, 0.89), 0.0, 0.22),
    "carb": mat("Mat_Carbon_Twill", (0.018, 0.018, 0.02), 0.0, 0.28),
    "ss": mat("Mat_Stainless", (0.72, 0.73, 0.75), 1.0, 0.28),
    "rub": mat("Mat_Rubber", (0.025, 0.025, 0.025), 0.0, 0.85),
    "paint": bpy.data.materials.get("Mat_Hull_Paint") or mat("Mat_Hull_Paint", (0.9, 0.9, 0.9), 0.0, 0.3),
}


def col(name):
    c = bpy.data.collections.get(name)
    if c is None:
        c = bpy.data.collections.new(name)
        parent = bpy.data.collections.get("EXPORT_HULL") or scn.collection
        parent.children.link(c)
    return c


col_app, col_hw = col("Appendages"), col("Hardware")

# ================================================================== CENTREBOARD
pcb = bpy.data.objects["Pivot_Centerboard"]
kz = pcb.location.z                     # pivot is the keel-line origin (kept)
floor = deck_z(CB_X)
case_top_w = floor + CASE_ABOVE_FLOOR
board_top_w = case_top_w + BOARD_ABOVE_CASE
top_local = board_top_w - kz
case_top_l = case_top_w - kz
tip_local = DRAFT_TIP_Z - kz
span = -tip_local
rake = math.tan(math.radians(CB_RAKE_DEG))


def tipfac(z):
    d = (tip_local + TIP_ELL) - z
    return 1.0 if d <= 0 else math.sqrt(max(1 - (d / TIP_ELL) ** 2, 0.0))


def cb_chord(z):
    t = min(max(-z / span, 0.0), 1.0)
    c = CB_CHORD_ROOT + (CB_CHORD_TIP - CB_CHORD_ROOT) * t
    return c * max(tipfac(z), 0.02) ** 0.9


def cb_le(z):
    zc = min(z, 0.0)
    t = -zc / span
    le = CB_LE_ROOT - rake * (-zc)
    # elliptical tip: sweep the LE aft as chord shrinks (raked/elliptic tip)
    le -= 0.6 * (cb_chord_raw(z) - cb_chord(z))
    # top chamfer on the front (class rule F.3.3 allows <= 150 mm): 45 deg over the top 0.05 m
    ch = top_local - 0.05
    if z > ch:
        le -= (z - ch)
    return le


def cb_chord_raw(z):
    t = min(max(-z / span, 0.0), 1.0)
    return CB_CHORD_ROOT + (CB_CHORD_TIP - CB_CHORD_ROOT) * t


# sections: dense near the tip, plus the top chamfer
zs = {top_local, top_local - 0.05, top_local - 0.2, case_top_l, 0.06, 0.0}
for i in range(1, 31):
    zs.add(-span * (i / 30) ** 1.0)
for i in range(1, 14):
    zs.add(tip_local + TIP_ELL * (1 - math.cos(math.pi / 2 * i / 13)))
zs.add(tip_local + 0.001)
zs = sorted(set(round(z, 5) for z in zs), reverse=True)
zs = [z for z in zs if z >= tip_local - 1e-6]
zs[-1] = tip_local
mb = M()
rings = foil_rings(zs, cb_le, lambda z: max(cb_chord(z), 0.006), CB_TC)
mb.loft(rings, "foil")
# top cap: carbon cap block following the root section, with the chamfered front
cap_c = (cb_le(top_local) - CB_CHORD_ROOT * 0.5 + 0.02, 0, top_local + 0.012)
mb.prism(cap_c, (0, 0, 1), (1, 0, 0), rrect(CB_CHORD_ROOT * 0.9, CB_CHORD_ROOT * CB_TC + 0.004, 0.012, 3),
         -0.014, 0.014, "carb")
# stopper pin through the blade just above the case seal + rubber bumpers
pin_x = cb_le(0) - CB_CHORD_ROOT * 0.45
pin_z = case_top_l + 0.014
mb.tube((pin_x, -0.052, pin_z), (pin_x, 0.052, pin_z), 0.0055, "ss", 12)
for s in (-1, 1):
    mb.tube((pin_x, s * 0.052, pin_z), (pin_x, s * 0.0415, pin_z), 0.0125, "rub", 14)
# T handle on the cap: two stainless posts + rubber grip bar along X
gx = cap_c[0]
gz = top_local + 0.026
for dx in (-0.065, 0.065):
    mb.tube((gx + dx, 0, gz), (gx + dx, 0, gz + 0.034), 0.0055, "ss", 10)
mb.tube((gx - 0.095, 0, gz + 0.040), (gx + 0.095, 0, gz + 0.040), 0.0135, "rub", 16)
cb = finish("Centreboard_Blade", mb, MATS, col_app, parent=pcb, bevel=0.0)

# ------------------------------------------------------------------ case trunk + gaskets (static, hull frame)
cx_ = CB_X - 0.01
slot_L, slot_W = 0.35, 0.038
mc = M()
slot = [(cx_ + px, py) for px, py in rrect(slot_L, slot_W, 0.017, 5)]
slot_n = loop_normals(slot)
z0 = floor - 0.03
ztop_w = case_top_w
prof = [(0.0, z0), (0.072, z0), (0.072, floor), (0.050, floor + 0.005), (0.034, floor + 0.018),
        (0.022, floor + 0.045), (0.016, floor + 0.080), (0.016, ztop_w - 0.003), (0.0135, ztop_w),
        (0.0025, ztop_w), (0.0, ztop_w - 0.003)]
mc.torus([[(p[0] + n[0] * o, p[1] + n[1] * o, z) for p, n in zip(slot, slot_n)] for o, z in prof], "paint")
# slot liner (dark) lining the inner wall
liner = [(-0.0006, ztop_w - 0.003), (-0.0016, ztop_w - 0.003), (-0.0016, floor - 0.02), (-0.0006, floor - 0.02)]
mc.torus([[(p[0] + n[0] * o, p[1] + n[1] * o, z) for p, n in zip(slot, slot_n)] for o, z in liner], "carb")


def gasket(path, zc, prof_oz, mat_):
    nrm = loop_normals(path)
    mc.torus([[(p[0] + n[0] * o, p[1] + n[1] * o, zc + dz) for p, n in zip(path, nrm)] for o, dz in prof_oz], mat_)


# blade outline at a given local z, in hull frame
def blade_loop_world(zloc):
    c = cb_chord(zloc)
    return [(pcb.location.x + (cb_le(zloc) - s), y) for s, y in foil_loop(c, CB_TC)]


# rubber slot seal at the case top (wiper that closes the 6 mm gap round the blade)
bl_top = blade_loop_world(case_top_l)
gasket(bl_top, ztop_w, [(0.0015, -0.002), (0.022, -0.002), (0.024, 0.001), (0.018, 0.005), (0.007, 0.008),
                        (0.0015, 0.008)], "rub")
# hull-exit gasket where the blade leaves the keel (pivot origin z = keel line)
bl_keel = blade_loop_world(0.0)
gasket(bl_keel, kz, [(0.0015, -0.006), (0.020, -0.006), (0.024, -0.003), (0.024, 0.001), (0.014, 0.006),
                     (0.004, 0.010), (0.0015, 0.010)], "rub")
casetrunk = finish("CaseTrunk", mc, MATS, col_app)

# ================================================================== RUDDER (cassette on transom gantry)
prud = bpy.data.objects["Pivot_Rudder"]
px, pz = prud.location.x, prud.location.z
zref = 0.10
xt = transom_x(zref)

ztop = deck_z(xt + 0.04)
zlow = bottom_z(xt + 0.04) + 0.06
zu = pz - 0.10          # upper gantry bearing (world z)
zl = zlow + 0.02        # lower gantry bearing
head_lo = zl + 0.075 - pz           # local z of cassette head bottom / top
head_hi = zu - 0.075 - pz
blade_top = head_hi - 0.03
rtip = RUD_TIP_Z - pz
rspan = blade_top - rtip
rrake = math.tan(math.radians(RUD_RAKE_DEG))


def r_raw(z):
    t = (blade_top - z) / rspan
    return RUD_CHORD_ROOT + (RUD_CHORD_TIP - RUD_CHORD_ROOT) * t


def r_chord(z):
    d = (rtip + 0.20) - z
    f = 1.0 if d <= 0 else math.sqrt(max(1 - (d / 0.20) ** 2, 0.0))
    return max(r_raw(z) * f ** 0.9, 0.006)


def r_le(z):
    return RUD_LE - rrake * (blade_top - z) - 0.5 * (r_raw(z) - r_chord(z))


rzs = [blade_top, blade_top - 0.03] + [blade_top - rspan * (i / 22) for i in range(1, 23)]
rzs += [rtip + 0.20 * (1 - math.cos(math.pi / 2 * i / 14)) for i in range(1, 15)]
rzs = sorted(set(round(z, 5) for z in rzs if z >= rtip), reverse=True)
rzs = [z for z in rzs if abs(z - rtip) > 1e-4]
rzs.append(rtip)
mr = M()
mr.loft(foil_rings(rzs, r_le, r_chord, RUD_TC), "foil")
# cassette head: closed carbon box = blade section offset outward by the wall, so the head is centred on the
# blade chord/thickness, its front/back faces sit just outside the LE/TE, and the blade root is hidden inside.
HEAD_WALL = 0.006
head_rings = []
for k in range(6):
    z = head_lo + (head_hi - head_lo) * k / 5
    c_ = r_chord(z)
    pts2 = [(r_le(z) - sx, y) for sx, y in foil_loop(c_, RUD_TC)]
    nn = loop_normals(pts2)
    head_rings.append([(p_[0] + n_[0] * HEAD_WALL, p_[1] + n_[1] * HEAD_WALL, z) for p_, n_ in zip(pts2, nn)])
mr.loft(head_rings, "carb")
# stainless cheek bolts through both cheeks at max thickness (30% chord), heads on the outer skin
zb = (head_lo + head_hi) / 2
for zz in (zb - 0.055, zb + 0.055):
    bx = r_le(zz) - 0.30 * r_chord(zz)
    hy = RUD_TC * 0.6 * r_chord(zz) / 2 + 0.0 + HEAD_WALL
    hy = 0.06 * r_chord(zz) + HEAD_WALL
    mr.tube((bx, -hy - 0.004, zz), (bx, hy + 0.004, zz), 0.0065, "ss", 12)
    for sg in (-1, 1):
        mr.tube((bx, sg * (hy - 0.001), zz), (bx, sg * (hy + 0.0075), zz), 0.0115, "ss", 14)
# stock: stainless tube from head to the tiller clamp, through the upper bearing
mr.tube((0, 0, head_hi - 0.01), (0, 0, 0.026), 0.0165, "ss", 16)
# lower pintle stub under the cassette (runs in the lower gantry sleeve)
mr.tube((0, 0, zl - pz - 0.04), (0, 0, head_lo + 0.01), 0.0145, "ss", 16)
# rudder head collar + bearing washers
for zz in (zu - pz - 0.055, zu - pz + 0.055, zl - pz - 0.055):
    mr.tube((0, 0, zz - 0.005), (0, 0, zz + 0.005), 0.0235, "ss", 16)
rb = finish("Rudder_Blade", mr, MATS, col_app, parent=prud, bevel=0.0)

# ------------------------------------------------------------------ tiller (carbon, child of Pivot_Rudder)
TL = 0.86
tpts = [(0.045 + TL * s, 0, 0.012 + 0.035 * s ** 2) for s in [i / 12 for i in range(13)]]
mt = M()
# stock clamp: stainless cuff around the stock + tiller root block
mt.tube((0, 0, -0.026), (0, 0, 0.032), 0.0275, "ss", 20)
mt.prism((0.03, 0, 0.006), (0, 0, 1), (1, 0, 0), rrect(0.07, 0.034, 0.012, 3), -0.022, 0.022, "ss")
for s in (-1, 1):   # clamp bolt heads
    mt.tube((0.03, s * 0.017, 0.006), (0.03, s * 0.026, 0.006), 0.007, "ss", 10)
# tiller body: oval 38 x 27 root, tapering to 29 x 21 at the joint
mt.sweep(tpts, lambda t: 0.0135 - 0.0035 * t, lambda t: 0.0185 - 0.0050 * t, "carb", n=16)
# universal joint, tiller half: collar + vertical pin axis
jt = Vector(tpts[-1])
mt.tube(jt - Vector((0.012, 0, 0)), jt + Vector((0.020, 0, 0.0005)), 0.0165, "ss", 16)
mt.tube(jt + Vector((0.035, 0, -0.028)), jt + Vector((0.035, 0, 0.028)), 0.0045, "ss", 10)
for sgn in (-1, 1):
    mt.tube(jt + Vector((0.035, 0, sgn * 0.0245)), jt + Vector((0.035, 0, sgn * 0.0305)), 0.0085, "ss", 12)
# the two fork ears
for sgn in (-1, 1):
    mt.prism(jt + Vector((0.027, 0, sgn * 0.016)), (0, 0, 1), (1, 0, 0), rrect(0.034, 0.020, 0.008, 3),
             -0.004, 0.004, "ss")
tiller = finish("Tiller", mt, MATS, col_hw, parent=prud)

# ------------------------------------------------------------------ tiller extension (child of Tiller)
ang = math.radians(8)
dirv = Vector((math.cos(ang), 0, math.sin(ang)))
jc = jt + Vector((0.035, 0, 0))                    # UJ centre
me_ = M()
me_.box(tuple(jc), 0.030, 0.030, 0.030, "ss")                         # UJ cross block
me_.tube(jc + Vector((0, -0.024, 0)), jc + Vector((0, 0.024, 0)), 0.0045, "ss", 10)   # horizontal pin
for s in (-1, 1):
    me_.tube(jc + Vector((0, s * 0.0235, 0)), jc + Vector((0, s * 0.0285, 0)), 0.0085, "ss", 12)
EXT = 1.25
e0 = jc + dirv * 0.010
e1 = jc + dirv * EXT
me_.tube(e0, e0 + dirv * 0.04, 0.0145, "ss", 16)                     # ferrule
me_.tube(e0 + dirv * 0.04, e1, 0.0115, "carb", 16, r1=0.0098)       # carbon extension tube (taper)
g0 = e1 - dirv * 0.24                                                 # grip
me_.tube(g0, e1, 0.0150, "rub", 18)
for k in range(8):                                                    # grip ribs
    gp = g0 + dirv * (0.02 + k * 0.028)
    me_.tube(gp, gp + dirv * 0.006, 0.0164, "rub", 18)
me_.tube(e1, e1 + dirv * 0.012, 0.0125, "rub", 16)                    # end cap
ext = finish("Tiller_Extension", me_, MATS, col_hw, parent=tiller)

# ------------------------------------------------------------------ gantry (static, tubes on pads on the transom)
mg = M()
R_ARM = 0.0205
R_SLV = 0.032


def pad(y, z, mat_pad="ss"):
    """Flat pad plate + 4 bolt heads on the transom skin; returns the outer-face centre."""
    p, n = transom_hit(y, z)
    up = Vector((0, 0, 1))
    mg.prism(p, n, up, rrect(0.095, 0.085, 0.014, 3), -0.004, 0.009, mat_pad)
    u = (up - n * up.dot(n)).normalized()
    w = n.cross(u).normalized()
    for sx in (-1, 1):
        for sy in (-1, 1):
            q = p + n * 0.009 + u * (sx * 0.031) + w * (sy * 0.028)
            mg.tube(q, q + n * 0.005, 0.0055, "ss", 8)
    return p + n * 0.009


def sleeve(z, with_bush=True):
    mg.tube((px, 0, z - 0.048), (px, 0, z + 0.048), R_SLV, "paint", 20)
    mg.tube((px, 0, z - 0.054), (px, 0, z + 0.054), 0.0205, "ss", 16)     # bush protrudes
    for dz in (-0.048, 0.048):                                          # bearing flanges
        mg.tube((px, 0, z + dz - 0.004), (px, 0, z + dz + 0.004), 0.0385, "ss", 20)


sleeve(zu)
sleeve(zl)
yu = min(max(half_beam(xt + 0.04, ztop - 0.05), 0.25) - 0.06, 0.36)
yl = min(max(half_beam(xt + 0.04, zlow), 0.05) + 0.03, 0.17)
for s in (1, -1):
    a = pad(s * yu, ztop - 0.045)
    b = Vector((px + 0.012, s * 0.016, zu))
    mg.tube(a, b, R_ARM, "paint", 14)
for s in (1, -1):
    a = pad(s * yl, zlow + 0.035)
    b = Vector((px + 0.012, s * 0.016, zl))
    mg.tube(a, b, R_ARM, "paint", 14)
# vertical cross-brace between the two sleeves' arms (keeps sleeves in line, lands on the sleeves)
mg.tube((px + 0.03, 0, zl + 0.05), (px + 0.03, 0, zu - 0.05), 0.016, "paint", 12)
gantry = finish("RudderGantry", mg, MATS, col_hw)

# ================================================================== checks
bpy.context.view_layer.update()
for n in PIVOT_NAMES:
    d = (bpy.data.objects[n].location - pivot0[n]).length
    assert d < 0.001, f"{n} moved {d*1000:.2f} mm"
assert tiller.parent is prud, "Tiller must stay a child of Pivot_Rudder"
print("APP pivot assertion PASS (<1 mm):", {n: tuple(round(c, 4) for c in bpy.data.objects[n].location) for n in PIVOT_NAMES})

tris = 0
for n in OWNED:
    o = bpy.data.objects[n]
    t = sum(len(p.vertices) - 2 for p in o.data.polygons)
    tris += t
    print("APP tris", n, t)
print("APP tris total", tris)
print("APP board: root chord", CB_CHORD_ROOT, "tip chord", CB_CHORD_TIP, "t/c", CB_TC, "span below keel pivot", round(span, 3),
      "top world z", round(board_top_w, 3), "case top", round(case_top_w, 3), "floor", round(floor, 3), "keel z", round(kz, 3))
print("APP rudder: root chord", RUD_CHORD_ROOT, "tip chord", RUD_CHORD_TIP, "t/c", RUD_TC, "tip z", RUD_TIP_Z, "pivot", tuple(prud.location),
      "transom x", round(xt, 3), "zu", round(zu, 3), "zl", round(zl, 3))
bpy.ops.wm.save_as_mainfile(filepath=out)

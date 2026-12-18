"""Bow spars + modelled rig for 18ft-skiff_master.blend (idempotent, Blender 5.x). Upgrade 2026-12-18.

blender -b <in.blend> -P edit_rig.py -- <out.blend>

OWNED objects are deleted and rebuilt every run (see OWNED):
  EXPORT_HULL/Hardware : Bowsprit, Bob_Strut, Prod, Prod_Fittings, Pole_Wires   (ship with the hull)
  EXPORT_RIG           : Glb* nodes. These ship in the GLB.
        under Pivot_Mast : GlbMast, GlbMastHead, GlbMastBase, GlbMastHounds, GlbSpreaders, GlbSpreaderFittings,
                           GlbShrouds, GlbForestay, GlbTrapezeWires, GlbTrapezeHandles, GlbRiggingTerminals
        under Pivot_Boom : GlbBoom, GlbBoomHardware, GlbBoomBlocks, GlbBoomLines,
                           GlbMainsail, GlbSailBattenEnds, GlbSailCorners, GlbSailHeadboard
        under Pivot_Jib  : GlbJib, GlbJibBattenEnds, GlbJibCorners, GlbJibSheet
  RIG_REFERENCE        : Mast, Boom, Spreaders, Sail_Main, Sail_Jib (share mesh data with Glb nodes), Rig_Standing (all wires joined) - never ship,
                         Sail_Spinnaker (reference only, parked in SCRATCH)

Pivots: Pivot_Mast / Pivot_Boom keep their master world positions (asserted <= 1 mm vs NOTES.md) but are now given IDENTITY
rotation (the 3 deg mast rake is carried in the mast mesh) so Unity can yaw Pivot_Boom about its local vertical.  Pivot_Jib is
a new empty at the jib tack, identity rotation.  Every Glb mesh is authored in pivot-local space (parent inverse = identity,
object transform identity): local = world - pivot position.

Sails (GlbMainsail / GlbJib): closed double skin (1.8 mm apart), camber bulges to Blender -Y (= glTF +Z, starboard) at rest,
UV U = chord fraction (luff 0 -> leech 1), V = height fraction (foot 0 -> head 1).

Class-rule numbers (2018 rules v2.2): bowsprit <= 0.75 m fwd of stem, forestay <= 0.60 m fwd of stem,
spinnaker pole tip 3.75-3.80 m fwd of stem, bobstay on stem 0.100-0.130 m above keel line, chainplates
<= 1.81 m apart, No.1 mast 10.225 m above sheer at the step.
"""
import math
import os
import sys

import bpy
import bmesh
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

V = Vector
cos, sin, pi, radians = math.cos, math.sin, math.pi, math.radians

GLB_NODES = (  # (name, parent pivot, reference twin or None)
    ("GlbMast", "Pivot_Mast", None),
    ("GlbMastHead", "Pivot_Mast", None), ("GlbMastBase", "Pivot_Mast", None), ("GlbMastHounds", "Pivot_Mast", None),
    ("GlbSpreaders", "Pivot_Mast", "Spreaders"), ("GlbSpreaderFittings", "Pivot_Mast", None),
    ("GlbShroudPort", "Pivot_Mast", None), ("GlbShroudStbd", "Pivot_Mast", None), ("GlbForestay", "Pivot_Mast", None),
    ("GlbTrapezeWirePort", "Pivot_Mast", None), ("GlbTrapezeWireStbd", "Pivot_Mast", None), ("GlbTrapezeHandles", "Pivot_Mast", None),
    ("GlbRiggingTerminals", "Pivot_Mast", None),
    ("GlbBoom", "Pivot_Boom", "Boom"), ("GlbBoomHardware", "Pivot_Boom", None), ("GlbBoomBlocks", "Pivot_Boom", None),
    ("GlbBoomLines", "Pivot_Boom", None),
    ("GlbMainsail", "Pivot_Boom", "Sail_Main"), ("GlbSailBattenEnds", "Pivot_Boom", None),
    ("GlbSailCorners", "Pivot_Boom", None), ("GlbSailHeadboard", "Pivot_Boom", None),
    ("GlbJib", "Pivot_Jib", "Sail_Jib"), ("GlbJibBattenEnds", "Pivot_Jib", None),
    ("GlbJibCorners", "Pivot_Jib", None), ("GlbJibSheet", "Pivot_Jib", None),
)
OWNED = ("Bowsprit_Pole", "Bowsprit", "Spinnaker_Pole", "Prod", "Prod_Fittings", "Bob_Strut", "Bob_Wire", "Pole_Wires", "Mast",
         "Boom", "Rig_Standing", "Spreaders", "Sail_Main", "Sail_Jib", "Sail_Spinnaker") + tuple(n for n, _, _ in GLB_NODES)

# ---- parameters -----------------------------------------------------------------------------
PIVOT_MAST_NOTES = V((0.300, 0.0, 0.490))   # NOTES.md "Pivot drift" values (Blender xyz)
PIVOT_BOOM_NOTES = V((0.249, 0.0, 1.469))
MAST_H = 10.225               # No.1 rig, above sheer at step
MAST_RAKE = radians(3.0)      # aft rake of the mast from vertical (photos 140319/Andoo show 3-5 deg incl. boat pitch)
BOOM_LEN = 3.35               # boom aft of the gooseneck; end ~0.2 m aft of the transom (photos 140319, tech2)
HOUND_FR = 0.70               # shroud / forestay hound as a fraction of mast length
SPREADER_FR = (0.32, 0.54)    # two spreader pairs (tech2 / Andoo photos show two swept-aft pairs, upper one shorter)
TRAP_FR = (0.61, 0.64, 0.67)  # trapeze tangs (3 crew), per side
TRAP_RING_Z = (1.40, 1.52, 1.64)   # rings at hiking height
SPIN_FWD = 3.78               # removable prod tip fwd of stem (rules v3.08: 3.75-3.80)
SPRIT_FWD = 0.63              # fixed bowsprit fwd of stem (rules v3.08: 0.60-0.65)
STAY_FWD = 0.58               # forestay / jib tack fwd of stem (<= 0.60)
BOB_ABOVE_KEEL = 0.115        # bobstay meets stem above keel line (rule 0.100-0.130)
CP_HALF_MAX = 0.905           # chainplates <= 1.81 m apart
SAIL_SPINNAKER_VISIBLE = False  # built but hidden in renders/viewport by default
CAMBER_DIR = -1.0             # sails belly to -Y (starboard) at rest = glTF +Z

scn = bpy.context.scene
out = os.path.abspath(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else None


# ---- mesh builder ---------------------------------------------------------------------------
def frames(path):
    n = len(path)
    T = [(path[min(i + 1, n - 1)] - path[max(i - 1, 0)]).normalized() for i in range(n)]
    t = T[0]
    ref = V((0, 0, 1)) if abs(t.z) < 0.9 else V((1, 0, 0))
    nrm = (ref - ref.dot(t) * t).normalized()
    Ns, Bs = [], []
    for i in range(n):
        t = T[i]
        nrm = nrm - nrm.dot(t) * t
        if nrm.length < 1e-6:
            nrm = t.orthogonal()
        nrm.normalize()
        Ns.append(nrm.copy())
        Bs.append(t.cross(nrm).normalized())
    return T, Ns, Bs


def basis_from(d, up_hint=V((0, 0, 1))):
    d = V(d).normalized()
    up = up_hint if abs(d.dot(up_hint)) < 0.95 else V((1, 0, 0))
    u = d.cross(up).normalized()
    w = u.cross(d).normalized()
    return u, w


class Mb:
    def __init__(self):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")

    def face(self, vs, mat=0, uvs=None):
        try:
            f = self.bm.faces.new(vs)
        except ValueError:
            return None
        f.material_index = mat
        f.smooth = True
        if uvs:
            for lp, uv in zip(f.loops, uvs):
                lp[self.uv].uv = uv
        return f

    def cap(self, verts, pts, mat):
        c = sum(pts, V()) / len(pts)
        e1 = (pts[0] - c)
        r = max(e1.length, 1e-6)
        e1.normalize()
        n = (pts[1] - c).cross(pts[0] - c)
        if n.length < 1e-12:
            return
        e2 = n.normalized().cross(e1)
        self.face(verts, mat, [(0.5 + (p - c).dot(e1) / (2 * r), 0.5 + (p - c).dot(e2) / (2 * r)) for p in pts])

    def loft(self, rings, mat=0, wrap=False, caps=(True, True), uvf=None):
        vs = [[self.bm.verts.new(p) for p in r] for r in rings]
        n = len(rings[0])
        last = len(rings) if wrap else len(rings) - 1
        for i in range(last):
            i2 = (i + 1) % len(rings)
            for j in range(n):
                j2 = (j + 1) % n
                self.face((vs[i][j], vs[i][j2], vs[i2][j2], vs[i2][j]), mat,
                          [uvf(i, j), uvf(i, j + 1), uvf(i + 1, j + 1), uvf(i + 1, j)] if uvf else None)
        if not wrap:
            if caps[0]:
                self.cap(vs[0], rings[0], mat)
            if caps[1]:
                self.cap(list(reversed(vs[-1])), list(reversed(rings[-1])), mat)
        return vs

    def tube(self, path, r0, r1=None, sides=8, mat=0, caps=True, metric=0.1, flat=1.0):
        """Round (flat=1) or oval (b semi-axis = r*flat) tube along a polyline; r0/r1 scalars or per-point lists."""
        pts = [V(p) for p in path]
        n = len(pts)
        RA = list(r0) if isinstance(r0, (list, tuple)) else [r0] * n
        r1 = r0 if r1 is None else r1
        if not isinstance(r0, (list, tuple)) and r1 is not None and not isinstance(r1, (list, tuple)):
            RA = [r0 + (r1 - r0) * i / max(n - 1, 1) for i in range(n)]
        T, Ns, Bs = frames(pts)
        rings = [[pts[i] + Ns[i] * (RA[i] * cos(2 * pi * j / sides)) + Bs[i] * (RA[i] * flat * sin(2 * pi * j / sides))
                  for j in range(sides)] for i in range(n)]
        ln = [0.0]
        for i in range(1, n):
            ln.append(ln[-1] + (pts[i] - pts[i - 1]).length)

        def uvf(i, j):
            return (j / sides, ln[min(i, n - 1)] / metric)
        return self.loft(rings, mat, caps=(caps, caps), uvf=uvf)

    def ring(self, center, normal, R, r, nseg=14, sides=6, mat=0):
        """Torus: major radius R about `normal`, tube radius r."""
        e1, e2 = basis_from(normal)
        rings = []
        for k in range(nseg):
            ph = 2 * pi * k / nseg
            rad = e1 * cos(ph) + e2 * sin(ph)
            c = V(center) + rad * R
            rings.append([c + rad * (r * cos(2 * pi * j / sides)) + V(normal).normalized() * (r * sin(2 * pi * j / sides))
                          for j in range(sides)])
        self.loft(rings, mat, wrap=True,
                  uvf=lambda i, j: (j / sides, (i % nseg) / nseg * 2 * pi * R / 0.05))

    def box(self, center, size, axes=None, mat=0, bevel=0.0, seg=1):
        """size = (sx, sy, sz) along axes (3 unit vectors, default world)."""
        m = bmesh.new()
        bmesh.ops.create_cube(m, size=1.0)
        if bevel > 0:
            for v in m.verts:
                v.co = V((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
            bmesh.ops.bevel(m, geom=list(m.edges), offset=min(bevel, min(size) * 0.45), segments=seg, affect="EDGES")
        else:
            for v in m.verts:
                v.co = V((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
        M = Matrix.Identity(3) if axes is None else Matrix((axes[0], axes[1], axes[2])).transposed()
        mm = {}
        for v in m.verts:
            mm[v] = self.bm.verts.new(M @ v.co + V(center))
        for f in m.faces:
            nf = self.face([mm[v] for v in f.verts], mat)
            if nf:
                for lp in nf.loops:
                    p = lp.vert.co
                    lp[self.uv].uv = (p.x / 0.1 + p.z / 0.1, p.y / 0.1 + p.z / 0.07)
        m.free()

    def disc(self, center, axis, r, h, sides=16, mat=0, r2=None):
        axis = V(axis).normalized()
        a, b = V(center) - axis * h / 2, V(center) + axis * h / 2
        u, w = basis_from(axis)
        r2 = r if r2 is None else r2
        rings = [[a + u * (r * cos(2 * pi * j / sides)) + w * (r * sin(2 * pi * j / sides)) for j in range(sides)],
                 [b + u * (r2 * cos(2 * pi * j / sides)) + w * (r2 * sin(2 * pi * j / sides)) for j in range(sides)]]
        self.loft(rings, mat, uvf=lambda i, j: (j / sides, i * h / 0.05))

    def finish(self, sharp_deg=50):
        bm = self.bm
        bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-6)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        lonely = [v for v in bm.verts if not v.link_faces]
        if lonely:
            bmesh.ops.delete(bm, geom=lonely, context="VERTS")
        for f in bm.faces:
            f.smooth = True
        for e in bm.edges:
            if len(e.link_faces) == 2 and e.calc_face_angle(0) > radians(sharp_deg):
                e.smooth = False


def emit(name, mb, mats, col, parent=None, origin=V((0, 0, 0)), sharp=50):
    """Mesh verts are WORLD space; converted to parent-local by translation (pivots have identity rotation)."""
    mb.finish(sharp)
    if isinstance(origin, bpy.types.Object):
        bpy.context.view_layer.update()
        mb.bm.transform(origin.matrix_world.inverted())
    else:
        mb.bm.transform(Matrix.Translation(-V(origin)))
    me = bpy.data.meshes.new(name)
    mb.bm.to_mesh(me)
    mb.bm.free()
    for m in mats:
        me.materials.append(m)
    for p in me.polygons:
        p.use_smooth = True
    me.update()
    ob = bpy.data.objects.new(name, me)
    col.objects.link(ob)
    if parent is not None:
        ob.parent = parent
        ob.matrix_parent_inverse = Matrix.Identity(4)
    return ob


def twin(name, src, col, parent):
    ob = bpy.data.objects.new(name, src.data)
    col.objects.link(ob)
    ob.parent = parent
    ob.matrix_parent_inverse = Matrix.Identity(4)
    return ob


# ---- scene helpers --------------------------------------------------------------------------
def ensure_col(name, parent_name=None):
    c = bpy.data.collections.get(name)
    if c is None:
        c = bpy.data.collections.new(name)
        ((bpy.data.collections.get(parent_name) if parent_name else None) or scn.collection).children.link(c)
    return c


def mat(name, color, rough=0.5, metal=0.0, coat=0.0, backface=None):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    if b:
        b.inputs["Base Color"].default_value = color
        b.inputs["Roughness"].default_value = rough
        b.inputs["Metallic"].default_value = metal
        if coat and "Coat Weight" in b.inputs:
            b.inputs["Coat Weight"].default_value = coat
    m.diffuse_color = color
    if backface is not None:
        m.use_backface_culling = backface
    return m


def clear_owned():
    for n in OWNED:
        ob = bpy.data.objects.get(n)
        if ob:
            data = ob.data
            bpy.data.objects.remove(ob, do_unlink=True)
            if data is not None and data.users == 0:
                bpy.data.meshes.remove(data)


# ---- hull queries ---------------------------------------------------------------------------
hull = bpy.data.objects["Hull"]
bvh = BVHTree.FromObject(hull, bpy.context.evaluated_depsgraph_get())


def ray(o, d):
    return bvh.ray_cast(V(o), V(d), 50.0)[0]


def stem_profile():
    zs = [i * 0.005 for i in range(400, -140, -1)]  # 2.0 m down to -0.7 m
    prof = []
    for z in zs:
        h = ray((8, 0, z), (-1, 0, 0))
        if h is not None:
            prof.append((z, h.x))
    z_top, x_top = prof[0]
    stem_x = max(x for _, x in prof if _ >= z_top - 0.06)
    keel_z = min(v.co.z for v in hull.data.vertices)   # keel line = lowest point of the hull (rule: bobstay 0.100-0.130 above it)
    # bobstay foot on the stem face: its lowest edge (strut half thickness 0.014 below the anchor) sits BOB_ABOVE_KEEL above the
    # local hull bottom at the stem (same definition measure_model.py uses); solved by marching up the stem face.
    zb = keel_z + BOB_ABOVE_KEEL
    for k in range(0, 700):
        zt = keel_z + k * 0.002
        hf = ray((8, 0, zt), (-1, 0, 0))
        if hf is None:
            continue
        hbot = bvh.ray_cast(V((hf.x - 0.005, 0, -5.0)), V((0, 0, 1)), 50.0)[0]
        if hbot is not None and (zt - 0.014) - hbot.z >= BOB_ABOVE_KEEL:
            zb = zt
            break
    hb = ray((8, 0, zb), (-1, 0, 0))
    return z_top, stem_x, keel_z, (hb.x if hb else stem_x - 0.1), zb


def deck_at(x, y=0.0):
    h = ray((x, y, 5.0), (0, 0, -1))
    return h.z if h is not None else None


# ---- materials ------------------------------------------------------------------------------
clear_owned()
col_hw = ensure_col("Hardware", "EXPORT_HULL")
col_rig = ensure_col("RIG_REFERENCE")
col_piv = ensure_col("PIVOTS")
col_glb = ensure_col("EXPORT_RIG")
m_carbon = mat("Mat_Carbon_Twill", (0.018, 0.018, 0.020, 1), 0.28, 0.0, coat=0.6)
m_steel = mat("Mat_Stainless", (0.74, 0.75, 0.77, 1), 0.28, 1.0)
m_wire = mat("Mat_Wire_Stainless", (0.60, 0.61, 0.63, 1), 0.35, 1.0)
m_rope = mat("Mat_Rope", (0.90, 0.88, 0.80, 1), 0.8, 0.0)
m_main = mat("Mat_Sail_Main", (0.045, 0.047, 0.052, 1), 0.62, backface=False)
m_jib = mat("Mat_Sail_Jib", (0.045, 0.047, 0.052, 1), 0.62, backface=False)
m_batt = mat("Mat_Sail_Batten", (0.030, 0.030, 0.033, 1), 0.5, backface=False)
m_tape = mat("Mat_Sail_Tape", (0.085, 0.088, 0.092, 1), 0.65, backface=False)
m_spin = mat("Mat_Sail_Spinnaker", (0.95, 0.95, 0.95, 1), 0.6, backface=False)
m_hullp = mat("Mat_Hull_Paint", (0.9, 0.9, 0.9, 1), 0.3) if "Mat_Hull_Paint" not in bpy.data.materials else bpy.data.materials["Mat_Hull_Paint"]

z_top, stem_x, keel_z, bob_x, bob_z = stem_profile()
report = {"stem_x": stem_x, "stem_top_z": z_top, "keel_line_z_at_stem": keel_z}

# --- chainplates (owned by edit_wings: read only)
cp_ob = bpy.data.objects.get("Chainplates")
cp_x, cp_y, cp_z = 0.28, CP_HALF_MAX, 0.51
if cp_ob is not None:
    _bb = [cp_ob.matrix_world @ V(c) for c in cp_ob.bound_box]
    cp_x = sum(b.x for b in _bb) / 8
    _pv = [(cp_ob.matrix_world @ v.co) for v in cp_ob.data.vertices]
    _yp = [p.y for p in _pv if p.y > 0.05]
    cp_y = min((min(_yp) + max(_yp)) / 2 if _yp else CP_HALF_MAX, CP_HALF_MAX)   # eye = middle of the +Y plate
    cp_z = sum(b.z for b in _bb) / 8
cpx0, cpy0, cpz0 = cp_x, cp_y, cp_z
report["chainplate_x"], report["chainplate_halfspan"], report["chainplate_z"] = cp_x, cp_y, cp_z

# =============================================================================================
# BOW SPARS (EXPORT_HULL/Hardware): kept as the rule-checked iteration, with modelled fittings
# =============================================================================================
sprit_root = V((stem_x - 0.35, 0, z_top - 0.005))
sprit_tip = V((stem_x + SPRIT_FWD - 0.035, 0, z_top - 0.035))  # cap adds +0.035 -> overall tip = SPRIT_FWD
bob_anchor = V((bob_x - 0.025, 0, bob_z))
RECT_TOP = [(-0.027, -0.022), (0.027, -0.022), (0.027, 0.022), (-0.027, 0.022)]
RECT_STRUT = [(-0.040, -0.014), (0.040, -0.014), (0.040, 0.014), (-0.040, 0.014)]


def prof_tube(mb, p0, p1, prof0, scale1=1.0, mat_i=0):
    p0, p1 = V(p0), V(p1)
    u, w = basis_from(p1 - p0)
    r0 = [p0 + u * x + w * y for x, y in prof0]
    r1 = [p1 + u * x * scale1 + w * y * scale1 for x, y in prof0]
    mb.loft([r0, r1], mat_i, uvf=lambda i, j: (j / 4, i * (p1 - p0).length / 0.3))


mb = Mb()
prof_tube(mb, sprit_root, sprit_tip, RECT_TOP, 0.85)
mb.tube([sprit_tip + V((-0.02, 0, 0)), sprit_tip + V((0.035, 0, 0))], 0.030, sides=14)   # tip / jib tack fitting
mb.tube([sprit_tip, sprit_tip + V((0, 0, 0.055))], 0.012, sides=8)
emit("Bowsprit", mb, [m_hullp], col_hw)
def strut_lowest(anchor):
    t = Mb()
    prof_tube(t, anchor + V((-0.005, 0, 0)), sprit_tip + V((0, 0, -0.012)), RECT_STRUT)
    low = min((v.co.copy() for v in t.bm.verts), key=lambda c: c.z)
    t.bm.free()
    return low


# fine-tune the foot so the strut's lowest vertex is BOB_ABOVE_KEEL above the local hull bottom under it
for _it in range(12):
    _low = strut_lowest(bob_anchor)
    _hb = bvh.ray_cast(V((_low.x, 0, -5.0)), V((0, 0, 1)), 50.0)[0]
    _err = (_low.z - (_hb.z if _hb else keel_z)) - BOB_ABOVE_KEEL
    if abs(_err) < 0.0005:
        break
    _z = bob_anchor.z - _err
    _hf = ray((8, 0, _z), (-1, 0, 0))
    bob_anchor = V(((_hf.x if _hf else bob_anchor.x + 0.025) - 0.025, 0, _z))   # root buried 25 mm in the stem so the foot meets it
report["bob_low_above_local_bottom"] = (_low.z - (_hb.z if _hb else keel_z))
mb = Mb()
prof_tube(mb, bob_anchor + V((-0.005, 0, 0)), sprit_tip + V((0, 0, -0.012)), RECT_STRUT)
emit("Bob_Strut", mb, [m_hullp], col_hw, sharp=30)

PROD_ANGLE = radians(5.0)
pole_root = V((stem_x - 0.50, 0, 0))
pole_tip = V((stem_x + SPIN_FWD - 0.035, 0, 0))  # cap adds +0.035 -> overall tip = SPIN_FWD
z_at_tip_sprit = sprit_tip.z + 0.022 + 0.030 + 0.012
pole_root.z = z_at_tip_sprit - math.tan(PROD_ANGLE) * (sprit_tip.x - pole_root.x)
pole_tip.z = pole_root.z + math.tan(PROD_ANGLE) * (pole_tip.x - pole_root.x)
mb = Mb()
dpole = (pole_tip - pole_root)
path = [pole_root.lerp(pole_tip, k / 10) for k in range(11)]
mb.tube(path, [0.032 - 0.010 * (k / 10) for k in range(11)], sides=16, mat=0, metric=0.25)
mb.tube([pole_tip - V((0.03, 0, 0)), pole_tip + V((0.035, 0, 0))], 0.030, sides=14)
emit("Prod", mb, [m_carbon], col_hw)

# stainless fittings: prod end collar + wire eye, guide ring at the bowsprit tip, bobstay foot plate on the stem
mb = Mb()
mb.tube([pole_tip - V((0.06, 0, -0.0)), pole_tip - V((0.015, 0, 0))], 0.034, sides=14, mat=0)
mb.ring(pole_tip + V((-0.04, 0, -0.035)), V((0, 1, 0)), 0.014, 0.0035, nseg=12, sides=6)
mb.ring(sprit_tip + V((0.0, 0, 0.056)), V((0, 1, 0)), 0.018, 0.004, nseg=12, sides=6)
mb.box(bob_anchor + V((0.037, 0, 0)), (0.016, 0.10, 0.045), mat=0, bevel=0.004)
mb.ring(bob_anchor + V((0.065, 0, 0)), V((0, 1, 0)), 0.016, 0.0035, nseg=12, sides=6)
emit("Prod_Fittings", mb, [m_steel], col_hw)

wires = [(pole_tip + V((-0.04, 0, -0.03)), bob_anchor + V((0.065, 0, 0.0)), 3)]
for s in (1, -1):
    wires.append((pole_tip + V((-0.04, 0, -0.03)), V((cpx0 + 0.55, s * cpy0, cpz0 + 0.02)), 5))
mb = Mb()
for a, b, nseg in wires:
    mb.tube([a.lerp(b, k / nseg) for k in range(nseg + 1)], 0.0033, sides=6)
emit("Pole_Wires", mb, [m_wire], col_hw)

# =============================================================================================
# PIVOTS (positions kept; identity rotation)
# =============================================================================================
piv_mast = bpy.data.objects.get("Pivot_Mast") or bpy.data.objects.new("Pivot_Mast", None)
piv_boom = bpy.data.objects.get("Pivot_Boom") or bpy.data.objects.new("Pivot_Boom", None)
piv_jib = bpy.data.objects.get("Pivot_Jib") or bpy.data.objects.new("Pivot_Jib", None)
for p in (piv_mast, piv_boom, piv_jib):
    if p.name not in col_piv.objects:
        col_piv.objects.link(p)
    p.empty_display_type = "ARROWS"
    p.empty_display_size = 0.15
bpy.context.view_layer.update()
old_mast = piv_mast.matrix_world.translation.copy()
old_boom = piv_boom.matrix_world.translation.copy()
if (old_mast - PIVOT_MAST_NOTES).length > 0.0015 or (old_boom - PIVOT_BOOM_NOTES).length > 0.0015:
    print("RIG WARNING master pivots differ from NOTES.md:", tuple(old_mast), tuple(old_boom))
piv_mast.parent = None
piv_mast.rotation_mode = "XYZ"
piv_mast.rotation_euler = (0, 0, 0)
piv_mast.scale = (1, 1, 1)
piv_mast.location = old_mast
piv_boom.parent = piv_mast
piv_boom.matrix_parent_inverse = Matrix.Identity(4)
piv_boom.rotation_mode = "XYZ"
piv_boom.rotation_euler = (0, -MAST_RAKE, 0)   # local up = mast axis (pitch-only: local XY stays on the centreline plane)
piv_boom.scale = (1, 1, 1)
piv_boom.location = old_boom - old_mast
stay_tack = V((stem_x + STAY_FWD, 0, sprit_tip.z + 0.0))
piv_jib.parent = None
piv_jib.rotation_mode = "XYZ"
piv_jib.rotation_euler = (0, 0, 0)
piv_jib.location = stay_tack
piv_jib.rotation_euler = (0, 0, 0)   # set to the forestay line in the jib section
bpy.context.view_layer.update()
assert (piv_mast.matrix_world.translation - old_mast).length < 0.001
assert (piv_boom.matrix_world.translation - old_boom).length < 0.001
step = piv_mast.matrix_world.translation.copy()
step_z = step.z
sheer_at_step = deck_at(step.x) or 0.47
report["pivot_mast_old"], report["pivot_boom_old"] = tuple(old_mast), tuple(old_boom)
report["pivot_mast_new"], report["pivot_boom_new"] = tuple(piv_mast.matrix_world.translation), tuple(piv_boom.matrix_world.translation)

# mast frame
ax = V((-sin(MAST_RAKE), 0, cos(MAST_RAKE)))   # mast axis, aft rake
fw = V((cos(MAST_RAKE), 0, sin(MAST_RAKE)))    # mast forward (perpendicular to axis)
L = (MAST_H - (step_z - sheer_at_step)) / cos(MAST_RAKE)  # axis length so the mast head is MAST_H above sheer
report["mast_axis_length"] = L
report["mast_top_above_sheer"] = (step + ax * L).z - sheer_at_step


def A(s, fwd=0.0, side=0.0):
    """Point on the (raked) mast axis at distance s from the step, offset fwd along the mast forward / side along Y."""
    return step + ax * s + fw * fwd + V((0, side, 0))


def taper(s):
    t = s / L
    return 1.0 if t < 0.50 else max(1.0 - 0.55 * ((t - 0.50) / 0.50) ** 1.4, 0.3)


MAST_CHORD, MAST_WIDTH = 0.125, 0.078


def mast_pt(s, a, b):
    return A(s) + fw * a + V((0, b, 0))


def mast_section(chord, width, n=28):
    pts = []
    for k in range(n):
        a = 2 * pi * k / n
        c, sn = cos(a), sin(a)
        pts.append(((0.40 if c >= 0 else 0.60) * chord * c, width / 2 * sn * (1 + min(c, 0) * 0.30)))
    return pts


BANDT = 0.004


def mast_band(mb_, s, h, t=BANDT, mat=0, n=28):
    """Moulded band wrapping the oval mast section (closed, t proud of the spar)."""
    rings = []
    for ss in (s - h / 2, s + h / 2):
        tp = taper(ss)
        rings.append([mast_pt(ss, a, b) for a, b in mast_section(MAST_CHORD * tp + 2 * t, MAST_WIDTH * tp + 2 * t, n)])
    mb_.loft(rings, mat, uvf=lambda i, j: (j / n, i * h / 0.1))


def yside(ss, t=BANDT):
    return (MAST_WIDTH * taper(ss) + 2 * t) / 2


def xfront(ss, t=BANDT):
    return 0.4 * (MAST_CHORD * taper(ss) + 2 * t)


def eye(mb_, ss, sgn, normal, R, r, boss_len):
    """Through-bolted eye on the side of the band: round boss out of the band, then a ring. Returns the ring centre."""
    out_dir = V((0, sgn, 0))
    base = A(ss, 0.0, sgn * yside(ss))
    outer = base + out_dir * boss_len
    mb_.tube([base - out_dir * 0.008, outer], r * 2.2, sides=10)
    c = outer + out_dir * R * 0.9
    mb_.ring(c, normal, R, r, nseg=12, sides=6)
    return c


# ---- GlbMast --------------------------------------------------------------------------------
mb = Mb()
NR = 72
rings = []
svals = []
for k in range(NR):
    s = L * (k / (NR - 1)) ** 1.0
    svals.append(s)
    tp = taper(s)
    rings.append([mast_pt(s, a, b) for a, b in mast_section(MAST_CHORD * tp, MAST_WIDTH * tp)])
mb.loft(rings, 0, uvf=lambda i, j: (j / 28, svals[min(i, NR - 1)] / 0.35))
emit("GlbMast", mb, [m_carbon], col_glb, piv_mast, step)

# ---- masthead / hounds / base ---------------------------------------------------------------
mb = Mb()
sT = L
tpT = taper(sT)
mast_band(mb, sT - 0.08, 0.16, 0.007)   # moulded cap band flush on the oval section
for sd in (1, -1):
    mb.disc(A(sT - 0.06, -0.075 * tpT, sd * 0.0), V((0, 1, 0)), 0.026, 0.012, sides=18, mat=0)  # halyard sheave aft
mb.box(A(sT - 0.07, -0.060 * tpT), (0.055, 0.030, 0.085), axes=(fw, V((0, 1, 0)), ax), mat=0, bevel=0.004)
mb.ring(A(sT - 0.02, 0.045 * tpT), V((0, 1, 0)), 0.020, 0.0045, nseg=12, sides=6)                  # masthead forestay/spin eye
mb.tube([A(sT + 0.012), A(sT + 0.06)], 0.004, sides=8)                                                # vane post
mb.tube([A(sT + 0.06, -0.012), A(sT + 0.06, 0.04)], 0.0025, sides=6)
emit("GlbMastHead", mb, [m_steel], col_glb, piv_mast, step)

mb = Mb()
mast_band(mb, 0.20, 0.40, 0.006)   # step sleeve
mb.box(A(0.03), (0.17, 0.12, 0.03), axes=(fw, V((0, 1, 0)), ax), mat=0, bevel=0.004)
mb.tube([A(0.30, 0.040), A(0.30, 0.052)], 0.007, sides=10)   # boss under the vang eye
mb.ring(A(0.30, 0.055), V((0, 1, 0)), 0.016, 0.004, nseg=12, sides=6)
emit("GlbMastBase", mb, [m_steel], col_glb, piv_mast, step)

H_S = HOUND_FR * L
tpH = taper(H_S)
mb = Mb()
mast_band(mb, H_S, 0.11, 0.004)                      # moulded hound band
FT = A(H_S, xfront(H_S) + 0.010)                       # forestay boss end; ring centre = FT + fw*0.012
mb.tube([A(H_S, xfront(H_S) - 0.006), FT], 0.008, sides=10)
mb.ring(FT + fw * 0.012, V((0, 1, 0)), 0.014, 0.0035, nseg=12, sides=6)
HOUND_EYE = {}
for sd in (1, -1):
    HOUND_EYE[sd] = eye(mb, H_S - 0.02, sd, V((1, 0, 0)), 0.013, 0.0035, 0.010)
for fr in TRAP_FR:
    mast_band(mb, fr * L, 0.035, 0.004)
TRAP_EYE = {}
for sd in (1, -1):
    for fr in TRAP_FR:
        TRAP_EYE[(sd, fr)] = eye(mb, fr * L, sd, V((1, 0, 0)), 0.010, 0.003, 0.008)
emit("GlbMastHounds", mb, [m_steel], col_glb, piv_mast, step)

# ---- shroud geometry (cap shroud over both spreader tips down to the chainplate) ----------------
shroud_paths = {}
spreader_defs = []   # (s_frac, side, root, tip)
for sd in (1, -1):
    Hs = HOUND_EYE[sd]
    CP = V((cp_x, sd * cp_y, cp_z))
    path = [Hs]
    for fr, defl in zip(reversed(SPREADER_FR), (0.10, 0.11)):   # upper tip first
        zsp = A(fr * L).z
        t = (Hs.z - zsp) / (Hs.z - CP.z)
        lp = Hs + (CP - Hs) * t
        tip = V((lp.x - 0.02, lp.y + sd * defl, zsp))
        path.append(tip)
        spreader_defs.append((fr, sd, A(fr * L, -0.004, 0.0), tip))
    path.append(CP)
    shroud_paths[sd] = path

# ---- spreaders (carbon, swept aft slightly, ends capped) + stainless collars/tips
mb = Mb()
mf = Mb()
for fr, sd, root, tip in spreader_defs:
    dirv = (tip - root)
    ln = dirv.length
    pts = [root.lerp(tip, k / 6) for k in range(7)]
    wd = [0.016 - 0.006 * (k / 6) for k in range(7)]
    mb.tube(pts, wd, sides=14, mat=0, flat=0.55, metric=0.1)
    tp_ = taper(fr * L)
    # collar / root fitting on the mast
    mast_band(mf, fr * L, 0.07, 0.005)
    # tip cap with wire deflection ring
    mf.tube([tip - dirv.normalized() * 0.020, tip + dirv.normalized() * 0.012], 0.0115, sides=12, mat=0)
    mf.ring(tip + V((0, 0, 0.004)), V((0, 0, 1)), 0.0085, 0.0028, nseg=10, sides=6)
emit("GlbSpreaders", mb, [m_carbon], col_glb, piv_mast, step)
emit("GlbSpreaderFittings", mf, [m_steel], col_glb, piv_mast, step)

# ---- shrouds: one object per side, separate wires (hound -> upper tip -> lower tip -> chainplate), swage terminals + turnbuckles
mt = Mb()
ref_wires = Mb()      # Rig_Standing (reference twin): every wire in one mesh, never ships
for sd, nm in ((1, "GlbShroudPort"), (-1, "GlbShroudStbd")):
    mb = Mb()
    path = shroud_paths[sd]
    for a_, b_ in zip(path[:-1], path[1:]):
        mb.tube([a_, b_], 0.0032, sides=6, metric=0.2)
        ref_wires.tube([a_, b_], 0.0032, sides=6, metric=0.2)
    CP = path[-1]
    dwn = (path[-2] - CP).normalized()
    # lower terminal: turnbuckle body + toggle on the chainplate eye
    mt.tube([CP + dwn * 0.015, CP + dwn * 0.145], 0.0075, sides=10, mat=0)
    mt.tube([CP, CP + dwn * 0.03], 0.0055, sides=10, mat=0)
    mt.ring(CP + dwn * 0.145, V((1, 0, 0)), 0.007, 0.0025, nseg=8, sides=5)
    # upper swage terminal at the hound tang
    up_ = (path[1] - path[0]).normalized()
    mt.tube([path[0], path[0] + up_ * 0.06], 0.0058, sides=10, mat=0)
    emit(nm, mb, [m_wire], col_glb, piv_mast, step)
emit("GlbRiggingTerminals", mt, [m_steel], col_glb, piv_mast, step)

# ---- forestay (hound -> bowsprit tip, jib tack) ---------------------------------------------------
mb = Mb()
FS = FT + fw * 0.012
mb.tube([FS.lerp(stay_tack, k / 4) for k in range(5)], 0.0038, sides=6, metric=0.3)
ref_wires.tube([FS.lerp(stay_tack, k / 4) for k in range(5)], 0.0038, sides=6, metric=0.3)
emit("GlbForestay", mb, [m_wire], col_glb, piv_mast, step)

# ---- trapeze wires + rings/handles ---------------------------------------------------------------
mh = Mb()
for sd, nm in ((1, "GlbTrapezeWirePort"), (-1, "GlbTrapezeWireStbd")):
    mw = Mb()
    for k, fr in enumerate(TRAP_FR):
        tpz = taper(fr * L)
        top = TRAP_EYE[(sd, fr)]
        ring_c = V((top.x + 0.12 + 0.10 * k, sd * (1.02 + 0.04 * k), TRAP_RING_Z[k]))
        pts = [top.lerp(ring_c + V((0, 0, 0.06)), t / 4) for t in range(5)]
        mw.tube(pts, 0.0028, sides=6, metric=0.3)
        mh.tube([top, top + (pts[1] - pts[0]).normalized() * 0.045], 0.0045, sides=8)   # swage terminal at the tang
        mh.ring(ring_c, V((1, 0, 0)), 0.036, 0.0045, nseg=16, sides=6)                           # handle ring (vertical plane across the boat)
        mh.tube([ring_c + V((0, 0, 0.036)), ring_c + V((0, 0, 0.075))], 0.0045, sides=6)           # shackle stub up to the wire
        mh.tube([ring_c + V((0, 0, -0.036)), ring_c + V((0, 0, -0.30))], 0.012, sides=10, mat=0)   # grip
    emit(nm, mw, [m_wire], col_glb, piv_mast, step)
emit("GlbTrapezeHandles", mh, [m_rope], col_glb, piv_mast, step)
_rs = emit("Rig_Standing", ref_wires, [m_wire], col_rig, piv_mast, step)

# =============================================================================================
# BOOM  (pivot-local frame; Pivot_Boom world position = gooseneck on the mast axis)
# =============================================================================================
bp = piv_boom.matrix_world.translation.copy()


def B(x, y, z):
    """Boom-local (x aft negative, level) -> world."""
    return bp + V((x, y, z))


BOOM_X0 = -0.045
BOOM_H0, BOOM_W0 = 0.052, 0.036   # half height / half width at the gooseneck end
mb = Mb()
rings = []
NB = 30
for k in range(NB):
    t = k / (NB - 1)
    sc = 1.0 - 0.30 * t ** 2.0
    x = BOOM_X0 - BOOM_LEN * t
    rings.append([B(x, BOOM_W0 * sc * cos(2 * pi * j / 22), BOOM_H0 * sc * sin(2 * pi * j / 22)) for j in range(22)])
mb.loft(rings, 0, uvf=lambda i, j: (j / 22, (BOOM_LEN * i / (NB - 1)) / 0.35))
emit("GlbBoom", mb, [m_carbon], col_glb, piv_boom, piv_boom)

# boom hardware: gooseneck, end cap, clew slide, vang lug, outhaul cleat, mainsheet cluster cleat/eyes
mb = Mb()
mb.box(B(0.040, 0, -0.005), (0.11, 0.075, 0.11), mat=0, bevel=0.008)                     # gooseneck body on the mast
mb.tube([B(0.060, 0, -0.07), B(0.060, 0, 0.09)], 0.016, sides=12)                         # gooseneck pin
mb.box(B(BOOM_X0 - 0.02, 0, 0), (0.05, 0.085, 0.115), mat=0, bevel=0.006)                # boom front collar
mb.box(B(-BOOM_LEN + 0.015, 0, -0.005), (0.07, 0.07, 0.08), mat=0, bevel=0.006)          # boom end cap / sheave box
mb.box(B(-0.50, 0, -0.058), (0.10, 0.045, 0.030), mat=0, bevel=0.004)                    # vang lug
mb.ring(B(-0.50, 0, -0.085), V((0, 1, 0)), 0.014, 0.0035, nseg=10, sides=6)
mb.box(B(-1.65, 0, -0.050), (0.08, 0.05, 0.022), mat=0, bevel=0.003)                     # outhaul cleat base
mb.box(B(-2.35, 0, -0.045), (0.09, 0.05, 0.022), mat=0, bevel=0.003)                     # mainsheet cluster eye base
mb.box(B(-BOOM_LEN + 0.19, 0, 0.0), (0.06, 0.08, 0.09), mat=0, bevel=0.005)              # clew slide car
mb.ring(B(-BOOM_LEN + 0.19, 0, 0.0) + V((0, 0, 0.05)), V((0, 1, 0)), 0.016, 0.004, nseg=10, sides=6)
emit("GlbBoomHardware", mb, [m_steel], col_glb, piv_boom, piv_boom)


def block(mb_, mb_body, c, down=V((0, 0, -1)), size=(0.050, 0.026, 0.060), sheaves=1):
    """Rope block with side plates, sheave and swivel eye; `down` points to the load end."""
    d = V(down).normalized()
    side = V((0, 1, 0))
    fwd = side.cross(d).normalized()
    mb_body.box(c, (size[0], size[1], size[2]), axes=(fwd, side, d), mat=0, bevel=0.005)
    mb_body.disc(c, side, size[2] * 0.42, size[1] * 1.15, sides=16, mat=0)
    mb_body.ring(c - d * (size[2] * 0.62), V((0, 1, 0)), 0.012, 0.003, nseg=10, sides=5)


mblk = Mb()
mln = Mb()
# vang: boom lug (upper block) to mast foot (lower block); 4-part tackle
vang_top = B(-0.50, 0, -0.145)
mast_foot = A(0.30, 0.055)
vang_bot = mast_foot + V((0.02, 0, 0.0))
v_ax = (vang_bot - vang_top).normalized()
block(mblk, mblk, vang_top + v_ax * 0.0, down=v_ax)
block(mblk, mblk, vang_bot - v_ax * 0.0 + V((0, 0, 0)), down=-v_ax)
for off in (-0.012, 0.012):
    mln.tube([vang_top + V((0, off, 0)) + v_ax * 0.03, vang_bot + V((0, off, 0)) - v_ax * 0.03], 0.0045, sides=6, mat=0, metric=0.1)
mln.tube([vang_bot + V((0.0, 0.012, 0.0)) - v_ax * 0.03, vang_bot + V((0.06, 0.03, 0.08)), vang_bot + V((0.15, 0.06, 0.14))], 0.0045, sides=6)

# outhaul: clew car -> along boom underside -> cleat; tail forward
out_pts = [B(-BOOM_LEN + 0.19, 0, -0.04), B(-BOOM_LEN + 0.60, 0, -0.058), B(-1.65, 0.0, -0.062), B(-1.40, 0.03, -0.085), B(-1.2, 0.05, -0.18)]
mln.tube(out_pts, 0.0035, sides=6, metric=0.2)

# mainsheet: boom-end block and cluster block on the boom; the falls end a short way below (deck block is the hull pass's)
bend = B(-BOOM_LEN + 0.10, 0, -0.100)
bclu = B(-2.35, 0, -0.100)
block(mblk, mblk, bend, down=V((0, 0, -1)), size=(0.052, 0.028, 0.065))
block(mblk, mblk, bclu, down=V((0, 0, -1)), size=(0.052, 0.028, 0.065))
for yo in (-0.010, 0.010):
    mln.tube([bclu + V((0.0, yo, -0.045)), bclu + V((-0.15, yo, -0.060)), bend + V((0.0, yo, -0.045))], 0.0045, sides=6, metric=0.2)
fall = [bclu + V((0.0, 0.0, -0.04)), bclu + V((0.01, 0.012, -0.16)), bclu + V((0.02, 0.02, -0.28))]
mln.tube(fall, 0.0055, sides=6)
mln.tube([fall[-1], fall[-1] + V((0.0, 0.0, -0.03))], 0.011, sides=8)    # stopper knot
fall2 = [bend + V((0.0, 0.0, -0.04)), bend + V((-0.01, -0.012, -0.14)), bend + V((-0.02, -0.02, -0.22))]
mln.tube(fall2, 0.0055, sides=6)
mln.tube([fall2[-1], fall2[-1] + V((0.0, 0.0, -0.03))], 0.011, sides=8)
emit("GlbBoomBlocks", mblk, [m_steel], col_glb, piv_boom, piv_boom)
emit("GlbBoomLines", mln, [m_rope], col_glb, piv_boom, piv_boom)

# =============================================================================================
# MAINSAIL
# =============================================================================================
HEAD_BELOW_TOP = 0.28
tack_z = bp.z + BOOM_H0 + 0.001
clew_x = bp.x + BOOM_X0 - BOOM_LEN + 0.06
clew_z = bp.z + BOOM_H0 * (1 - 0.30 * ((BOOM_LEN - 0.06) / BOOM_LEN) ** 2) + 0.001
head_z = (step + ax * L).z - HEAD_BELOW_TOP
ROACH = 0.04
C_HEAD = 1.35
BATTENS_MAIN = [0.09 + 0.12 * i for i in range(8)]
SEAMS_MAIN = [0.03 + 0.12 * i for i in range(8)]
SEAM_W = 0.0011     # half width in h: 8.9 m luff -> ~20 mm seam tape
SEAM_WJ = 0.0014


def luff_pt(z):
    sa = (z - step_z) / cos(MAST_RAKE)
    return A(sa, -0.015 * taper(sa))   # luff almost on the mast axis: it barely moves when the boom yaws about the axis


def smooth(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


def roach_shape(h):
    return (max(h, 0.0) ** 0.7) * (1 - h ** 6) / 0.70


c0_main = luff_pt(tack_z).x - clew_x


def main_chord(h):
    return c0_main + (C_HEAD - c0_main) * h + ROACH * roach_shape(h)


def main_draft(h):
    return 0.012 + 0.085 * smooth(h / 0.18) - 0.030 * h


def camber_shape(s):
    return 1 - ((0.40 - s) / 0.40) ** 2 if s <= 0.40 else max(1 - ((s - 0.40) / 0.60) ** 2, 0.0)


def main_S(h, s):
    z = tack_z + h * (head_z - tack_z)
    lp = luff_pt(z)
    th = radians(0.8 + 11.0 * h ** 1.5)
    c = main_chord(h)
    p = V((lp.x - cos(th) * s * c, CAMBER_DIR * sin(th) * s * c, z))
    p.y += CAMBER_DIR * main_draft(h) * c * camber_shape(s)
    p.z += (clew_z - tack_z) * s * (1 - h) ** 3
    return p


def make_sail(name, S, rows, cols, cell_mat, pocket, patch, mats, col, parent, origin):
    nr, nc = len(rows), len(cols)
    P = [[S(h, s) for s in cols] for h in rows]
    nrm = [[None] * nc for _ in range(nr)]
    for i in range(nr):
        for j in range(nc):
            i0, i1, j0, j1 = max(i - 1, 0), min(i + 1, nr - 1), max(j - 1, 0), min(j + 1, nc - 1)
            dh = P[i1][j] - P[i0][j]
            ds = P[i][j1] - P[i][j0]
            n = ds.cross(dh).normalized()
            if n.y < 0:
                n = -n
            nrm[i][j] = n
    mb_ = Mb()
    bm = mb_.bm
    HT = 0.0009
    Av = [[None] * nc for _ in range(nr)]
    Bv = [[None] * nc for _ in range(nr)]
    for i in range(nr):
        for j in range(nc):
            h, s = rows[i], cols[j]
            pt = patch(h, s)
            pk = pocket(h, s)
            Av[i][j] = bm.verts.new(P[i][j] + nrm[i][j] * (HT + pt))
            Bv[i][j] = bm.verts.new(P[i][j] - nrm[i][j] * (HT + pt + pk))
    for i in range(nr - 1):
        for j in range(nc - 1):
            hc, sc = (rows[i] + rows[i + 1]) / 2, (cols[j] + cols[j + 1]) / 2
            mi = cell_mat(hc, sc)
            uvs = [(cols[j], rows[i]), (cols[j], rows[i + 1]), (cols[j + 1], rows[i + 1]), (cols[j + 1], rows[i])]
            mb_.face((Av[i][j], Av[i + 1][j], Av[i + 1][j + 1], Av[i][j + 1]), mi, uvs)
            mb_.face((Bv[i][j + 1], Bv[i + 1][j + 1], Bv[i + 1][j], Bv[i][j]), mi, uvs[::-1])
    for i in range(nr - 1):                     # luff and leech rim
        for j in (0, nc - 1):
            uvs = [(cols[j], rows[i]), (cols[j], rows[i + 1]), (cols[j], rows[i + 1]), (cols[j], rows[i])]
            mb_.face((Av[i][j], Av[i + 1][j], Bv[i + 1][j], Bv[i][j]), 1, uvs)
    for j in range(nc - 1):                     # foot and head rim
        for i in (0, nr - 1):
            uvs = [(cols[j], rows[i]), (cols[j + 1], rows[i]), (cols[j + 1], rows[i]), (cols[j], rows[i])]
            mb_.face((Av[i][j], Av[i][j + 1], Bv[i][j + 1], Bv[i][j]), 1, uvs)
    ob = emit(name, mb_, mats, col, parent, origin, sharp=80)
    return ob


def merged(vals, extra):
    return sorted(set(round(v, 5) for v in list(vals) + list(extra) if -1e-9 <= v <= 1 + 1e-9))


# ---- main: grid lines -----------------------------------------------------------------------
PW = 0.0035      # half height of a batten pocket (h)
rows = [k * 0.04 for k in range(26)] + [1.0]
for hb in BATTENS_MAIN:
    rows += [hb - PW, hb - PW * 0.55, hb, hb + PW * 0.55, hb + PW]
for hs in SEAMS_MAIN:
    rows += [hs - SEAM_W, hs, hs + SEAM_W]
rows += [0.0035, 0.02, 0.025, 0.9965, 0.975]
rows = merged([], rows)
cols = [k * 0.04 for k in range(26)] + [1.0]
cols += [0.007, 0.012, 0.03, 0.05, 0.14, 0.86, 0.93, 0.96, 0.985, 0.9925]
cols = merged([], cols)


def main_cell(hc, sc):
    for hb in BATTENS_MAIN:
        if abs(hc - hb) < PW and 0.012 <= sc <= 0.985:
            return 2
    if sc < 0.007 or sc > 0.9925 or hc < 0.0035 or hc > 0.9965:
        return 1
    for hs in SEAMS_MAIN:
        if abs(hc - hs) < SEAM_W:
            return 1
    if (hc < 0.025 and sc < 0.05) or (hc < 0.02 and sc > 0.93) or (hc > 0.975 and sc > 0.05):
        return 1
    return 0


def main_pocket(h, s):
    for hb in BATTENS_MAIN:
        d = abs(h - hb)
        if d <= PW + 1e-9:
            ramp = smooth((s - 0.012) / 0.018) * smooth((0.985 - s) / 0.025)
            return 0.0048 * (1 - (d / PW) ** 2) * ramp
    return 0.0


def main_patch(h, s):
    if (h <= 0.025 and s <= 0.05) or (h <= 0.02 and s >= 0.93) or (h >= 0.975 and s >= 0.05):
        return 0.0007
    return 0.0


ob_main = make_sail("GlbMainsail", main_S, rows, cols, main_cell, main_pocket, main_patch, [m_main, m_tape, m_batt], col_glb, piv_boom, piv_boom)

# sail measurements
tack = main_S(0, 0)
head = main_S(1, 0)
clew = main_S(0, 1)
head_leech = main_S(1, 1)
main_area = 0.0
NA, NS = 160, 80
for i in range(NA):
    for j in range(NS):
        p00, p10, p01 = main_S(i / NA, j / NS), main_S((i + 1) / NA, j / NS), main_S(i / NA, (j + 1) / NS)
        main_area += (p10 - p00).cross(p01 - p00).length
        p11 = main_S((i + 1) / NA, (j + 1) / NS)
        main_area += (p10 - p11).cross(p01 - p11).length
main_area /= 2.0
leech_len = 0.0
for i in range(100):
    leech_len += (main_S((i + 1) / 100, 1) - main_S(i / 100, 1)).length
report["main_luff"] = (head - tack).length
report["main_foot"] = (clew - tack).length
report["main_leech"] = leech_len
report["main_head_width"] = (head_leech - head).length
report["main_area_m2"] = main_area
report["main_roach_max"] = max(ROACH * roach_shape(h / 100) for h in range(101))

# batten ends sticking out of the leech + corner rings + headboard
mb = Mb()
for hb in BATTENS_MAIN:
    a = main_S(hb, 0.975)
    b = main_S(hb, 1.0)
    d = (b - a).normalized()
    nrm_ = (main_S(hb + 0.002, 1.0) - main_S(hb - 0.002, 1.0)).cross(d).normalized()
    if nrm_.y < 0:
        nrm_ = -nrm_
    off = -nrm_ * 0.0052
    mb.tube([a + off, b + off + d * 0.020], 0.0058, sides=10, mat=0, metric=0.1)
    mb.tube([b + off + d * 0.008, b + off + d * 0.028], 0.0070, sides=10, mat=0)
emit("GlbSailBattenEnds", mb, [m_carbon], col_glb, piv_boom, piv_boom)

mb = Mb()
for (h, s, nrm_axis) in ((0.0, 0.012, V((0, 1, 0))), (0.0, 0.995, V((0, 1, 0))), (1.0, 0.012, V((0, 1, 0)))):
    p = main_S(h, s)
    mb.ring(p + V((0, 0, 0.012 if h == 0.0 else -0.012)), nrm_axis, 0.020, 0.0042, nseg=14, sides=6)
    mb.disc(p, V((0, 1, 0)), 0.012, 0.016, sides=14)
emit("GlbSailCorners", mb, [m_steel], col_glb, piv_boom, piv_boom)

mb = Mb()
p0 = main_S(0.9895, 0.0)
p1 = main_S(0.9895, 1.0)
dd = (p1 - p0)
chord_len = dd.length
dirn = dd.normalized()
ctr_ = (p0 + p1) / 2
ax_ = (dirn, V((0, 1, 0)), dirn.cross(V((0, 1, 0))).normalized())
mb.box(ctr_ + V((0, 0, 0)), (chord_len * 0.80, 0.0075, 0.045), axes=ax_, mat=0, bevel=0.0015)
emit("GlbSailHeadboard", mb, [m_carbon], col_glb, piv_boom, piv_boom)

# =============================================================================================
# JIB  (Pivot_Jib at the tack; luff along the forestay)
# =============================================================================================
JIB_HEAD_FR = 0.936
FSd = FS - stay_tack
_d = FSd.normalized()
piv_jib.rotation_euler = (0, math.atan2(_d.x, _d.z), 0)   # local up runs tack -> forestay head (pitch only)
bpy.context.view_layer.update()
_perp = V((-_d.z, 0, _d.x)).normalized()                   # aft-pointing normal to the forestay in the XZ plane
jib_tack = stay_tack + _perp * 0.005
jib_head = stay_tack + FSd * JIB_HEAD_FR + _perp * 0.005
jib_clew = V((0.52, 0, 0.88))
BATTENS_JIB = [0.30, 0.55, 0.78]
SEAMS_JIB = [0.05 + 0.15 * i for i in range(6)]


def jib_S(h, s):
    lp = jib_tack.lerp(jib_head, h)
    E = jib_clew.lerp(jib_head, h) + V((0.0, 0.0, 0.0))
    E.x -= 0.13 * sin(pi * h) ** 0.9 - 0.022 * smooth(h / 0.15) * (1 - h)   # leech roach (battened), tack end mild hollow
    p = lp.lerp(E, s)
    chord = (E - lp).length
    dr = (0.040 + 0.065 * smooth(h / 0.30)) * (1 - 0.30 * h) if h > 0 else 0.04
    p.y = CAMBER_DIR * (dr * chord * camber_shape(s) + 0.25 * h ** 1.5 * s ** 1.5)
    return p


rowsj = [k * 0.05 for k in range(21)]
for hb in BATTENS_JIB:
    rowsj += [hb - PW, hb - PW * 0.55, hb, hb + PW * 0.55, hb + PW]
for hs in SEAMS_JIB:
    rowsj += [hs - SEAM_WJ, hs, hs + SEAM_WJ]
rowsj += [0.0035, 0.04, 0.9965, 0.96]
rowsj = merged([], rowsj)
colsj = [k * 0.05 for k in range(21)] + [0.008, 0.015, 0.12, 0.16, 0.70, 0.74, 0.88, 0.92, 0.985, 0.992]
colsj = merged([], colsj)


def jib_cell(hc, sc):
    for hb in BATTENS_JIB:
        if abs(hc - hb) < PW and 0.70 <= sc <= 0.985:
            return 2
    if sc < 0.008 or sc > 0.992 or hc < 0.0035 or hc > 0.9965:
        return 1
    for hs in SEAMS_JIB:
        if abs(hc - hs) < SEAM_WJ:
            return 1
    if (hc < 0.04 and (sc < 0.12 or sc > 0.88)) or (hc > 0.96 and sc < 0.16):
        return 1
    return 0


def jib_pocket(h, s):
    for hb in BATTENS_JIB:
        d = abs(h - hb)
        if d <= PW + 1e-9:
            return 0.0042 * (1 - (d / PW) ** 2) * smooth((s - 0.70) / 0.04) * smooth((0.985 - s) / 0.03)
    return 0.0


def jib_patch(h, s):
    if (h <= 0.04 and (s <= 0.12 or s >= 0.88)) or (h >= 0.96 and s <= 0.16):
        return 0.0007
    return 0.0


ob_jib = make_sail("GlbJib", jib_S, rowsj, colsj, jib_cell, jib_pocket, jib_patch, [m_jib, m_tape, m_batt], col_glb, piv_jib, piv_jib)
jt, jh, jc = jib_S(0, 0), jib_S(1, 0), jib_S(0, 1)
jib_area = 0.0
for i in range(120):
    for j in range(60):
        p00, p10, p01 = jib_S(i / 120, j / 60), jib_S((i + 1) / 120, j / 60), jib_S(i / 120, (j + 1) / 60)
        p11 = jib_S((i + 1) / 120, (j + 1) / 60)
        jib_area += ((p10 - p00).cross(p01 - p00).length + (p10 - p11).cross(p01 - p11).length) / 2
report["jib_luff"] = (jh - jt).length
report["jib_foot"] = (jc - jt).length
report["jib_leech"] = sum((jib_S((i + 1) / 100, 1) - jib_S(i / 100, 1)).length for i in range(100))
report["jib_area_m2"] = jib_area

mb = Mb()
for hb in BATTENS_JIB:
    a, b = jib_S(hb, 0.72), jib_S(hb, 1.0)
    d = (b - a).normalized()
    nrm_ = (jib_S(hb + 0.002, 1.0) - jib_S(hb - 0.002, 1.0)).cross(d).normalized()
    if nrm_.y < 0:
        nrm_ = -nrm_
    off = -nrm_ * 0.0048
    mb.tube([jib_S(hb, 0.975) + off, b + off + d * 0.016], 0.0050, sides=10, mat=0)
    mb.tube([b + off + d * 0.006, b + off + d * 0.022], 0.0060, sides=10, mat=0)
emit("GlbJibBattenEnds", mb, [m_carbon], col_glb, piv_jib, piv_jib)

mb = Mb()
# tack: shackle to the bowsprit tip fitting; head: halyard eye; clew: plate + ring for the sheet
for h, s, dz in ((0.0, 0.008, 0.015), (1.0, 0.008, -0.015)):
    p = jib_S(h, s)
    mb.ring(p + V((0, 0, dz)), V((0, 1, 0)), 0.016, 0.0038, nseg=12, sides=6)
    mb.disc(p, V((0, 1, 0)), 0.010, 0.014, sides=12)
cl = jib_S(0.0, 0.992)
mb.box(cl, (0.060, 0.008, 0.050), axes=(V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))), mat=0, bevel=0.003)
mb.ring(cl + V((0.03, 0, -0.012)), V((0, 1, 0)), 0.018, 0.0042, nseg=12, sides=6)
mb.tube([cl + V((0.0, -0.006, 0)), cl + V((0.0, 0.006, 0))], 0.012, sides=14)
emit("GlbJibCorners", mb, [m_steel], col_glb, piv_jib, piv_jib)

# jib sheet: clew ring -> fairlead on the leeward (-Y) deck edge, then a short tail; mirrored by Unity per tack
mb = Mb()
fl_y = -0.64
fl_x = 0.90
fl_z = (deck_at(fl_x, fl_y) or 0.50) + 0.045
start = cl + V((0.045, 0, -0.012))
mid = V((start.x - 0.03, start.y * 0.6 + fl_y * 0.4, (start.z + fl_z) * 0.5))
pts = [start, V((start.x - 0.05, -0.06, start.z - 0.20)), V((fl_x + 0.18, fl_y * 0.5, (start.z + fl_z) * 0.5 - 0.10)),
       V((fl_x + 0.06, fl_y, fl_z + 0.05)), V((fl_x - 0.12, fl_y, fl_z)), V((fl_x - 0.45, fl_y + 0.02, fl_z - 0.02))]
mb.tube(pts, 0.0045, sides=8, mat=0, metric=0.15)
mb.box(V((fl_x, fl_y, fl_z - 0.02)), (0.05, 0.035, 0.04), mat=1, bevel=0.004)   # fairlead block (stainless slot)
emit("GlbJibSheet", mb, [m_rope, m_steel], col_glb, piv_jib, piv_jib)

# =============================================================================================
# SPINNAKER (reference only; parked in SCRATCH)
# =============================================================================================
tack_s = pole_tip + V((0.0, 0, 0.0))
head_s = A(0.90 * L, 0.10)
clew_s = V((0.55, CAMBER_DIR * 1.55, 1.30))
mbs = Mb()
NU, NV = 34, 22
Vg = [[None] * (NV + 1) for _ in range(NU + 1)]
for i in range(NU + 1):
    u = i / NU
    for j in range(NV + 1):
        v = j / NV
        Lu = tack_s.lerp(head_s, u)
        Fu = clew_s.lerp(head_s, u)
        Fu += V((0, CAMBER_DIR * 0.9 * sin(pi * u) ** 0.8, 0)) + V((-0.25 * sin(pi * u), 0, 0))
        p = Lu.lerp(Fu, v)
        chord = (Fu - Lu).length
        belly = 0.30 * chord * sin(pi * v) ** 1.1 * (1 - u ** 3) ** 0.5
        p.x += belly * 0.55
        p.y += CAMBER_DIR * belly * 0.55
        Vg[i][j] = mbs.bm.verts.new(p)
for i in range(NU):
    for j in range(NV):
        mbs.face((Vg[i][j], Vg[i + 1][j], Vg[i + 1][j + 1], Vg[i][j + 1]), 0, [(j / NV, i / NU), (j / NV, (i + 1) / NU), ((j + 1) / NV, (i + 1) / NU), ((j + 1) / NV, i / NU)])
sp_me = bpy.data.meshes.new("Sail_Spinnaker")
for f in mbs.bm.faces:
    f.smooth = True
mbs.bm.to_mesh(sp_me)
mbs.bm.free()
sp_me.materials.append(m_spin)
_sp = bpy.data.objects.new("Sail_Spinnaker", sp_me)
ensure_col("SCRATCH").objects.link(_sp)
_sp.hide_render = not SAIL_SPINNAKER_VISIBLE
_sp.hide_viewport = not SAIL_SPINNAKER_VISIBLE

# =============================================================================================
# reference twins (share mesh data), tri counts, report
# =============================================================================================
for name, par, ref in GLB_NODES:
    if ref:
        twin(ref, bpy.data.objects[name], col_rig, bpy.data.objects[par])
# reference "Mast": mast + spreaders joined (look-dev / audit convenience; the shipped nodes stay separate)
_bmj = bmesh.new()
_bmj.from_mesh(bpy.data.objects["GlbMast"].data)
_bmj.from_mesh(bpy.data.objects["GlbSpreaders"].data)
_mej = bpy.data.meshes.new("Mast")
_bmj.to_mesh(_mej)
_bmj.free()
_mej.materials.append(m_carbon)
for _p in _mej.polygons:
    _p.material_index = 0
    _p.use_smooth = True
_obj = bpy.data.objects.new("Mast", _mej)
col_rig.objects.link(_obj)
_obj.parent = piv_mast
_obj.matrix_parent_inverse = Matrix.Identity(4)
bpy.context.view_layer.update()


# ---- proofs: rest rotations, mirror, luff gap under +/-25 deg yaw about each pivot's OWN local up -------------------
from mathutils import Quaternion
YAW_TEST = 25.0
_saved = {pv.name: (pv.rotation_mode, pv.rotation_euler.copy(), pv.rotation_quaternion.copy()) for pv in (piv_boom, piv_jib)}
_rest = {pv.name: pv.rotation_euler.to_quaternion() for pv in (piv_boom, piv_jib)}
for pv in (piv_boom, piv_jib):
    q = pv.matrix_world.to_quaternion()
    ycol = pv.matrix_world.to_3x3().col[1]
    assert abs(ycol.x) < 1e-6 and abs(abs(ycol.y) - 1) < 1e-6 and abs(ycol.z) < 1e-6, "pivot local Y left the centreline plane"
    report[pv.name + "_rest_quat_blender_wxyz"] = tuple(round(x, 6) for x in (q.w, q.x, q.y, q.z))
    report[pv.name + "_rest_quat_gltf_xyzw"] = tuple(round(x, 6) for x in (q.x, q.z, -q.y, q.w))
    report[pv.name + "_rest_euler_deg"] = tuple(round(math.degrees(a), 4) for a in pv.rotation_euler)


def set_yaw(pv, deg):
    pv.rotation_mode = "QUATERNION"
    pv.rotation_quaternion = _rest[pv.name] @ Quaternion((0, 0, 1), radians(deg))   # localRotation = rest * yaw
    bpy.context.view_layer.update()


def wpos(ob):
    return [ob.matrix_world @ v.co for v in ob.data.vertices]


def luff_idx(ob):
    uvl = ob.data.uv_layers["UVMap"].data
    return sorted({lp.vertex_index for lp in ob.data.loops if uvl[lp.index].uv.x < 1e-6})


def line_dist(pt, o, d):
    v = pt - o
    return (v - d * v.dot(d)).length


MAIN_SET = [bpy.data.objects[n] for n in ("GlbMainsail", "GlbSailBattenEnds", "GlbSailCorners", "GlbSailHeadboard")]
JIB_SET = [bpy.data.objects[n] for n in ("GlbJib", "GlbJibBattenEnds", "GlbJibCorners", "GlbJibSheet")]
lm, lj = bpy.data.objects["GlbMainsail"], bpy.data.objects["GlbJib"]
im, ij = luff_idx(lm), luff_idx(lj)
for pv, objs in ((piv_boom, MAIN_SET), (piv_jib, JIB_SET)):
    set_yaw(pv, 0.0)
    rest_all = {o.name: wpos(o) for o in objs}
    d_rest = None
    for yaw in (YAW_TEST, -YAW_TEST):
        # unmirrored at +yaw vs mirrored at -yaw must be exact mirror images across y = 0
        set_yaw(pv, yaw)
        pa = {o.name: wpos(o) for o in objs}
        if yaw == YAW_TEST:
            pa_pos = pa
        else:
            pass
    set_yaw(pv, -YAW_TEST)
    for o in objs:
        o.scale = (1, -1, 1)
    bpy.context.view_layer.update()
    pb = {o.name: wpos(o) for o in objs}
    err = max(abs(a.x - b.x) + abs(a.y + b.y) + abs(a.z - b.z) for o in objs for a, b in zip(pa_pos[o.name], pb[o.name]))
    report[pv.name + "_mirror_check_max_err_m"] = err
    assert err < 1e-5, ("mirror", pv.name, err)
    for o in objs:
        o.scale = (1, 1, 1)
    set_yaw(pv, 0.0)

stay_dir = (FS - stay_tack).normalized()
for nm, pv, ob, idx, o_, d_ in (("main_luff_vs_mast", piv_boom, lm, im, step, ax), ("jib_luff_vs_forestay", piv_jib, lj, ij, stay_tack, stay_dir)):
    set_yaw(pv, 0.0)
    p0 = [wpos(ob)[i] for i in idx]
    d0 = [line_dist(p, o_, d_) for p in p0]
    worst_disp, worst_dd = 0.0, 0.0
    for yaw in (YAW_TEST, -YAW_TEST):
        set_yaw(pv, yaw)
        pp = [wpos(ob)[i] for i in idx]
        worst_disp = max(worst_disp, max((a - b).length for a, b in zip(pp, p0)))
        worst_dd = max(worst_dd, max(abs(line_dist(p, o_, d_) - dd) for p, dd in zip(pp, d0)))
    set_yaw(pv, 0.0)
    report[nm + "_max_dist_from_axis_m"] = max(d0)
    report[nm + "_max_displacement_vs_rest_m"] = worst_disp
    report[nm + "_max_axis_dist_change_m"] = worst_dd
for pv in (piv_boom, piv_jib):
    pv.rotation_mode, pv.rotation_euler, pv.rotation_quaternion = _saved[pv.name]
bpy.context.view_layer.update()
assert report["jib_luff_vs_forestay_max_dist_from_axis_m"] < 0.01 and report["main_luff_vs_mast_max_displacement_vs_rest_m"] < 0.01


def tris(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


tot = 0
for name, par, ref in GLB_NODES:
    ob = bpy.data.objects[name]
    assert ob.parent.name == par
    assert all(abs(c) < 1e-9 for c in ob.location) and ob.scale == V((1, 1, 1)) and all(abs(a) < 1e-9 for a in ob.rotation_euler)
    t = tris(ob)
    tot += t
    bb = [ob.matrix_world @ V(c) for c in ob.bound_box]
    print("RIG %-20s %-11s tris %6d  x %.3f..%.3f  y %.3f..%.3f  z %.3f..%.3f" % (
        name, par, t, min(b.x for b in bb), max(b.x for b in bb), min(b.y for b in bb), max(b.y for b in bb),
        min(b.z for b in bb), max(b.z for b in bb)))
hw = sum(tris(bpy.data.objects[n]) for n in ("Bowsprit", "Bob_Strut", "Prod", "Prod_Fittings", "Pole_Wires"))
print("RIG GLB rig tris", tot, " bow-spar hardware tris", hw, " total rig", tot + hw)
print("RIG pole_tip_fwd_of_stem %.3f  sprit_fwd %.3f  stay_fwd %.3f" % (
    pole_tip.x + 0.035 - stem_x, sprit_tip.x + 0.035 - stem_x, stay_tack.x - stem_x))
print("RIG bobstay_above_keel %.3f" % (bob_anchor.z - keel_z))
print("RIG mast_rake_deg %.2f spreaders:" % math.degrees(MAST_RAKE),
      [(round(fr * L, 2), sd, round((tip - root).length, 3)) for fr, sd, root, tip in spreader_defs if sd == 1])
print("RIG hound_height_above_step %.3f  trapeze tangs %s" % (H_S, [round(f * L, 2) for f in TRAP_FR]))
print("RIG boom len %.3f from pivot, end x %.3f (transom -2.743)" % (BOOM_LEN + BOOM_X0, bp.x + BOOM_X0 - BOOM_LEN))
for k, v in report.items():
    print("RIG", k, v)
if out:
    bpy.ops.wm.save_as_mainfile(filepath=out)

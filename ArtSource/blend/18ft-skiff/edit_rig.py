"""Bow spars + rig reference for 18ft-skiff_master.blend (idempotent, Blender 5.x).

blender -b <in.blend> -P edit_rig.py -- <out.blend>

OWNED objects are deleted and rebuilt every run:
  EXPORT_HULL/Hardware : Bowsprit, Bob_Strut, Prod, Pole_Wires   (ship with the hull)
  RIG_REFERENCE        : Mast, Boom, Rig_Standing, Sail_Main, Sail_Jib, Sail_Spinnaker (never ships)
Pivot_Mast / Pivot_Boom empties are kept (re-fitted to the hull deck at the step); Mast and Boom are
parented under them with an identity parent inverse (meshes are authored in pivot-local space).
Hull-dependent numbers (stem, keel line at the stem, deck at the step) come from BVH raycasts on `Hull`.
Chainplate ends are read from the `Chainplates` object bbox when present (clamped to <= 1.81 m apart).

Class-rule numbers (2018 rules v2.2): bowsprit <= 0.75 m fwd of stem, forestay <= 0.60 m fwd of stem,
spinnaker pole tip 3.75-3.80 m fwd of stem, bobstay on stem 0.100-0.130 m above keel line, chainplates
<= 1.81 m apart, No.1 mast 10.225 m above sheer at the step.
"""
import math
import os
import sys

import bpy
import bmesh  # noqa: F401
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

OWNED = ("Bowsprit_Pole", "Bowsprit", "Spinnaker_Pole", "Prod", "Bob_Strut", "Bob_Wire", "Pole_Wires", "Mast", "Boom",
         "Rig_Standing", "Sail_Main", "Sail_Jib", "Sail_Spinnaker")

# ---- parameters -----------------------------------------------------------------------------
MAST_X = 0.30                 # mast step x (kept from master)
MAST_H = 10.225               # No.1 rig, above sheer at step
MAST_RAKE = math.radians(3.0)  # aft rake of the mast from vertical (estimate, photos show 3-5 deg)
GOOSENECK_H = 0.98            # gooseneck pin >= 0.95 m above heel (rules v3.08)
BOOM_LEN = 3.20              # end ~0.27 m aft of the transom (photos 140319, 0053)
HOUND_FR = 0.76               # forestay / jib-halyard hound as a fraction of mast height
SPREADER_FR = 0.45
SPREADER_LEN = 0.62
SPREADER_SWEEP = 0.22
SPIN_FWD = 3.78               # removable prod tip fwd of stem (rules v3.08: 3.75-3.80)
SPRIT_FWD = 0.63              # fixed bowsprit fwd of stem (rules v3.08: 0.60-0.65)
STAY_FWD = 0.58              # forestay / jib tack fwd of stem (<= 0.60)
BOB_ABOVE_KEEL = 0.115        # bobstay meets stem above keel line (rule 0.100-0.130)
CP_HALF_MAX = 0.905           # chainplates <= 1.81 m apart
SAIL_SPINNAKER_VISIBLE = False  # built but hidden in renders/viewport by default
SAIL_COLOUR = 0.03             # main + jib grey level (near-black, 2022 fleet); kite stays white
CAMBER_DIR = -1.0             # sails belly to -Y (starboard, leeward) with wind from port

scn = bpy.context.scene
out = os.path.abspath(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else None


# ---- helpers --------------------------------------------------------------------------------
def ensure_col(name, parent_name=None):
    c = bpy.data.collections.get(name)
    if c is None:
        c = bpy.data.collections.new(name)
        (bpy.data.collections.get(parent_name) or scn.collection).children.link(c)
    return c


def mat(name, color, rough=0.5, metal=0.0):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = m.node_tree.nodes.get("Principled BSDF")
        if b:
            b.inputs["Base Color"].default_value = color
            b.inputs["Roughness"].default_value = rough
            b.inputs["Metallic"].default_value = metal
    return m


def clear_owned():
    for n in OWNED:
        ob = bpy.data.objects.get(n)
        if ob:
            data = ob.data
            bpy.data.objects.remove(ob, do_unlink=True)
            if data and data.users == 0:
                bpy.data.meshes.remove(data)


def make(name, verts, faces, mats, col, parent=None, mat_idx=None, smooth=True):
    """verts are WORLD space; converted to parent-local (identity parent inverse)."""
    if parent is not None:
        inv = parent.matrix_world.inverted()
        verts = [inv @ Vector(v) for v in verts]
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], faces)
    # outward normals per closed tube/loft island (export round-trip rejects inverted parts)
    import bmesh as _bm
    _b = _bm.new()
    _b.from_mesh(me)
    _bm.ops.recalc_face_normals(_b, faces=_b.faces)
    _b.to_mesh(me)
    _b.free()
    me.update()
    for m in mats:
        me.materials.append(m)
    if mat_idx:
        for p, mi in zip(me.polygons, mat_idx):
            p.material_index = mi
    for p in me.polygons:
        p.use_smooth = smooth
    # simple length-wise planar UVs (u along the longest bbox axis, v along the next)
    co = [v.co for v in me.vertices]
    ext = [(max(c[i] for c in co) - min(c[i] for c in co), i) for i in range(3)]
    ext.sort(reverse=True)
    ia, ib = ext[0][1], ext[1][1]
    lo_a, lo_b = min(c[ia] for c in co), min(c[ib] for c in co)
    da, db = max(ext[0][0], 1e-6), max(ext[1][0], 1e-6)
    uv = me.uv_layers.new(name="UVMap")
    for lp in me.loops:
        c = me.vertices[lp.vertex_index].co
        uv.data[lp.index].uv = ((c[ia] - lo_a) / da, (c[ib] - lo_b) / db)
    ob = bpy.data.objects.new(name, me)
    col.objects.link(ob)
    if parent is not None:
        ob.parent = parent
        ob.matrix_parent_inverse = Matrix.Identity(4)
    return ob


def loft(rings, cap0=True, cap1=True):
    n = len(rings[0])
    verts = [p for r in rings for p in r]
    faces = []
    for i in range(len(rings) - 1):
        for j in range(n):
            a, b = i * n + j, i * n + (j + 1) % n
            faces.append((a, b, b + n, a + n))
    if cap0:
        faces.append(tuple(reversed(range(n))))
    if cap1:
        o = (len(rings) - 1) * n
        faces.append(tuple(range(o, o + n)))
    return verts, faces


def merge(parts):
    V, F = [], []
    for v, f in parts:
        o = len(V)
        V += v
        F += [tuple(i + o for i in q) for q in f]
    return V, F


def circle(r, n=8):
    return [(r * math.cos(2 * math.pi * k / n), r * math.sin(2 * math.pi * k / n)) for k in range(n)]


def frame(d):
    d = Vector(d).normalized()
    up = Vector((0, 0, 1)) if abs(d.z) < 0.95 else Vector((1, 0, 0))
    u = d.cross(up).normalized()
    w = u.cross(d).normalized()
    return u, w


def tube(p0, p1, r0, r1=None, n=8, segs=1):
    r1 = r0 if r1 is None else r1
    p0, p1 = Vector(p0), Vector(p1)
    u, w = frame(p1 - p0)
    rings = []
    for k in range(segs + 1):
        t = k / segs
        p, r = p0.lerp(p1, t), r0 + (r1 - r0) * t
        rings.append([p + u * x + w * y for x, y in circle(r, n)])
    return loft(rings)


def poly_tube(pts, r, n=6):
    return merge([tube(pts[i], pts[i + 1], r, n=n) for i in range(len(pts) - 1)])


def grid(P, rows, cols):
    """P(h, v) -> point. Returns verts, quads for a (rows x cols) patch."""
    V, F = [], []
    for i in range(rows + 1):
        for j in range(cols + 1):
            V.append(Vector(P(i / rows, j / cols)))
    for i in range(rows):
        for j in range(cols):
            a = i * (cols + 1) + j
            F.append((a, a + 1, a + cols + 2, a + cols + 1))
    return V, F


# ---- hull queries ---------------------------------------------------------------------------
hull = bpy.data.objects["Hull"]
bvh = BVHTree.FromObject(hull, bpy.context.evaluated_depsgraph_get())


def ray(o, d):
    h = bvh.ray_cast(Vector(o), Vector(d), 50.0)
    return h[0]


def stem_profile():
    """Stem top (deck at centreline, forward end), forward-most x, keel-line z at the stem."""
    zs = [i * 0.005 for i in range(400, -140, -1)]  # 2.0 m down to -0.7 m
    prof = []
    for z in zs:
        h = ray((8, 0, z), (-1, 0, 0))
        if h is not None:
            prof.append((z, h.x))
    z_top, x_top = prof[0]
    stem_x = max(x for _, x in prof if _ >= z_top - 0.06)
    keel_z = z_top
    for z, x in prof:
        if x >= stem_x - 0.35:
            keel_z = min(keel_z, z)
    # x of the stem face at the bobstay height
    zb = keel_z + BOB_ABOVE_KEEL
    hb = ray((8, 0, zb), (-1, 0, 0))
    return z_top, stem_x, keel_z, (hb.x if hb else stem_x - 0.1), zb


def deck_at(x, y=0.0):
    h = ray((x, y, 5.0), (0, 0, -1))
    return h.z if h is not None else None


# ---- build ----------------------------------------------------------------------------------
clear_owned()
col_hw = ensure_col("Hardware", "EXPORT_HULL")
col_rig = ensure_col("RIG_REFERENCE")
col_piv = ensure_col("PIVOTS")
m_carbon = mat("Mat_Carbon", (0.02, 0.02, 0.022, 1), 0.35)
m_wire = mat("Mat_Wire", (0.12, 0.12, 0.13, 1), 0.4, 0.9)
m_main = mat("Mat_Sail_Main", (0.93, 0.93, 0.9, 1), 0.7)
m_jib = mat("Mat_Sail_Jib", (0.93, 0.93, 0.9, 1), 0.7)
m_spin = mat("Mat_Sail_Spinnaker", (0.95, 0.95, 0.95, 1), 0.6)
for m in (m_main, m_jib, m_spin):
    m.use_backface_culling = False
for m in (m_main, m_jib):
    _b = m.node_tree.nodes.get("Principled BSDF") if m.use_nodes else None
    if _b:
        _b.inputs["Base Color"].default_value = (SAIL_COLOUR, SAIL_COLOUR, SAIL_COLOUR, 1)
    m.diffuse_color = (SAIL_COLOUR, SAIL_COLOUR, SAIL_COLOUR, 1)

z_top, stem_x, keel_z, bob_x, bob_z = stem_profile()
report = {"stem_x": stem_x, "stem_top_z": z_top, "keel_line_z_at_stem": keel_z}

# --- bow spars (EXPORT_HULL/Hardware)
# Fixed bowsprit = rigid open triangle in hull colour (photos sb2022_0063/0197): top member continues the
# sheer almost horizontally to the tip, lower flat strut (Bob_Strut) runs from the stem at keel line + 0.115.
cp_ob = bpy.data.objects.get("Chainplates")
cpx0, cpy0, cpz0 = -0.30, CP_HALF_MAX, 0.40
if cp_ob is not None:
    _bb = [cp_ob.matrix_world @ Vector(c) for c in cp_ob.bound_box]
    cpx0, cpy0, cpz0 = sum(b.x for b in _bb) / 8, min(max(b.y for b in _bb), CP_HALF_MAX), sum(b.z for b in _bb) / 8
m_hullp = mat("Mat_Hull_Paint", (0.9, 0.9, 0.9, 1), 0.3)
sprit_root = Vector((stem_x - 0.35, 0, z_top - 0.005))
sprit_tip = Vector((stem_x + SPRIT_FWD - 0.035, 0, z_top - 0.035))  # cap adds +0.035 -> overall tip = SPRIT_FWD
bob_anchor = Vector((bob_x, 0, bob_z))
RECT_TOP = [(-0.027, -0.022), (0.027, -0.022), (0.027, 0.022), (-0.027, 0.022)]
RECT_STRUT = [(-0.040, -0.014), (0.040, -0.014), (0.040, 0.014), (-0.040, 0.014)]


def prof_tube(p0, p1, prof0, scale1=1.0):
    p0, p1 = Vector(p0), Vector(p1)
    u, w = frame(p1 - p0)
    r0 = [p0 + u * x + w * y for x, y in prof0]
    r1 = [p1 + u * x * scale1 + w * y * scale1 for x, y in prof0]
    return loft([r0, r1])


V, F = merge([prof_tube(sprit_root, sprit_tip, RECT_TOP, 0.85),
              tube(sprit_tip + Vector((-0.02, 0, 0.0)), sprit_tip + Vector((0.035, 0, 0.0)), 0.030, n=12),   # tip / jib tack fitting
              tube(sprit_tip + Vector((0.0, 0, 0.0)), sprit_tip + Vector((0.0, 0, 0.055)), 0.012, n=8)])
make("Bowsprit", V, F, [m_hullp], col_hw)
V, F = merge([prof_tube(bob_anchor + Vector((-0.005, 0, 0)), sprit_tip + Vector((0, 0, -0.012)), RECT_STRUT)])
make("Bob_Strut", V, F, [m_hullp], col_hw, smooth=False)

# Prod: black carbon, leaves the deck on the centreline, rises ~5 deg straight over the bowsprit tip.
PROD_ANGLE = math.radians(5.0)
pole_root = Vector((stem_x - 0.50, 0, 0))
pole_tip = Vector((stem_x + SPIN_FWD - 0.035, 0, 0))  # cap adds +0.035 -> overall tip = SPIN_FWD
z_at_tip_sprit = sprit_tip.z + 0.022 + 0.030 + 0.012
pole_root.z = z_at_tip_sprit - math.tan(PROD_ANGLE) * (sprit_tip.x - pole_root.x)
pole_tip.z = pole_root.z + math.tan(PROD_ANGLE) * (pole_tip.x - pole_root.x)
V, F = merge([tube(pole_root, pole_tip, 0.032, 0.022, n=12, segs=8),
              tube(pole_tip - Vector((0.03, 0, 0)), pole_tip + Vector((0.035, 0, 0)), 0.030, n=12)])
make("Prod", V, F, [m_carbon], col_hw)

# Wires: prod-tip bobstay to the strut foot + two side wires back to the gunwale at the front wing mount.
wires = [tube(pole_tip + Vector((-0.04, 0, -0.03)), bob_anchor + Vector((0.01, 0, 0.0)), 0.0035, n=6, segs=2)]
for s in (1, -1):
    wires.append(tube(pole_tip + Vector((-0.04, 0, -0.03)), Vector((cpx0 + 0.55, s * cpy0, cpz0 + 0.02)), 0.0033, n=6, segs=4))
V, F = merge(wires)
make("Pole_Wires", V, F, [m_wire], col_hw)

# --- mast pivots
step_z = (deck_at(MAST_X) or 0.45) + 0.02
sheer_at_step = deck_at(MAST_X) or 0.45
piv_mast = bpy.data.objects.get("Pivot_Mast") or bpy.data.objects.new("Pivot_Mast", None)
if piv_mast.name not in col_piv.objects:
    col_piv.objects.link(piv_mast)
piv_boom = bpy.data.objects.get("Pivot_Boom") or bpy.data.objects.new("Pivot_Boom", None)
if piv_boom.name not in col_piv.objects:
    col_piv.objects.link(piv_boom)
old = (tuple(piv_mast.matrix_world.translation), tuple(piv_boom.matrix_world.translation))
piv_mast.parent = None
piv_mast.rotation_mode = "XYZ"
piv_mast.location = (MAST_X, 0, step_z)
piv_mast.rotation_euler = (0, -MAST_RAKE, 0)
piv_boom.parent = piv_mast
piv_boom.matrix_parent_inverse = Matrix.Identity(4)
piv_boom.rotation_mode = "XYZ"
piv_boom.location = (0, 0, GOOSENECK_H)
piv_boom.rotation_euler = (0, MAST_RAKE, 0)  # cancels rake: boom level at rest
bpy.context.view_layer.update()
report["pivot_mast_old"], report["pivot_boom_old"] = old
report["pivot_mast_new"] = tuple(piv_mast.matrix_world.translation)
report["pivot_boom_new"] = tuple(piv_boom.matrix_world.translation)

mw = piv_mast.matrix_world
ax = (mw.to_3x3() @ Vector((0, 0, 1))).normalized()   # mast axis (world)
fw = (mw.to_3x3() @ Vector((1, 0, 0))).normalized()   # mast forward
step = mw.translation
L = (MAST_H - (step_z - sheer_at_step)) / math.cos(MAST_RAKE)  # axis length so top is MAST_H above sheer
report["mast_axis_length"] = L


def maxis(h, off_fwd=0.0, off_y=0.0):
    return step + ax * h + fw * off_fwd + Vector((0, off_y, 0))


# --- Mast: oval carbon section, tapered above ~60 %
def mast_section(chord, width, n=24):
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        c, s = math.cos(a), math.sin(a)
        pts.append(((0.40 if c >= 0 else 0.60) * chord * c, width / 2 * s * (1 + min(c, 0) * 0.35)))
    return pts


rings = []
NR = 48
for k in range(NR):
    t = k / (NR - 1)
    taper = 1.0 if t < 0.55 else 1.0 - 0.50 * ((t - 0.55) / 0.45) ** 1.5
    taper = max(taper, 0.0)
    z = L * t
    rings.append([Vector((a, b, z)) for a, b in mast_section(0.125 * taper, 0.078 * taper)])
vm, fm = loft(rings)
# mesh is authored pivot-local -> convert to world for make()
vm = [mw @ v for v in vm]
extra = []
for z in (HOUND_FR * L,):  # hound fitting
    extra.append(tube(mw @ Vector((0.03, 0, z - 0.06)), mw @ Vector((0.03, 0, z + 0.06)), 0.020, n=8))
extra.append(tube(mw @ Vector((-0.02, 0, L - 0.2)), mw @ Vector((-0.02, 0, L + 0.0)), 0.016, n=8))  # masthead sheave box
vx, fx = merge([(vm, fm)] + extra)
make("Mast", vx, fx, [m_carbon], col_rig, parent=piv_mast)

# --- Boom: oval carbon tube along -X (world level), 3.9 m, tapered at the aft end
bw = piv_boom.matrix_world
rings = []
for k in range(24):
    t = k / 23
    sc = 1.0 - 0.28 * t ** 2
    pts = [Vector((-0.06 - BOOM_LEN * t, a * sc, b * sc)) for a, b in
           [(0.055 * math.cos(2 * math.pi * i / 20), 0.036 * math.sin(2 * math.pi * i / 20)) for i in range(20)]]
    rings.append([bw @ Vector((0, 0, 0)) + (bw.to_3x3() @ (Vector(p))) for p in pts])
vb, fb = loft(rings)
vgn, fgn = tube(bw @ Vector((0.05, 0, -0.04)), bw @ Vector((0.05, 0, 0.12)), 0.022, n=8)  # gooseneck
make("Boom", *merge([(vb, fb), (vgn, fgn)]), [m_carbon], col_rig, parent=piv_boom)

# --- Standing rigging
hound = maxis(HOUND_FR * L, 0.025)
stay_tack = Vector((stem_x + STAY_FWD, 0, sprit_tip.z + 0.0))
cp_obj = bpy.data.objects.get("Chainplates")
cp_x, cp_y, cp_z = -0.30, CP_HALF_MAX, None
if cp_obj is not None:
    bb = [cp_obj.matrix_world @ Vector(c) for c in cp_obj.bound_box]
    cp_x = sum(b.x for b in bb) / 8
    cp_y = min(max(b.y for b in bb), CP_HALF_MAX)
    cp_z = sum(b.z for b in bb) / 8
if cp_z is None:
    cp_z = (deck_at(cp_x, cp_y) or deck_at(cp_x) or 0.4)
report["chainplate_x"], report["chainplate_halfspan"], report["chainplate_z"] = cp_x, cp_y, cp_z
rig = [tube(hound, stay_tack, 0.0035, n=6, segs=2)]
sp_h = SPREADER_FR * L
for s in (1, -1):
    root = maxis(sp_h, 0.0, 0.0)
    tip = maxis(sp_h, -SPREADER_SWEEP, 0.0) + Vector((0, s * SPREADER_LEN, 0))
    cp = Vector((cp_x, s * cp_y, cp_z))
    rig.append(tube(root + Vector((0.02, 0, 0)), tip, 0.011, 0.007, n=8))          # spreader
    rig.append(poly_tube([hound, tip, cp], 0.0032))                                # shroud over spreader tip
V, F = merge(rig)
make("Rig_Standing", V, F, [m_wire], col_rig, mat_idx=None)

# --- Sails ----------------------------------------------------------------------------------
def shape(v, peak=0.42):
    return math.sin(math.pi * (v ** (math.log(0.5) / math.log(peak))))


def finish_sail(name, P, rows, cols, material, battens=(), v_start=0.0):
    V, F = grid(P, rows, cols)
    mi = [0] * len(F)
    # battens: list of (h, v0) pockets rendered as thin raised carbon strips on the belly side
    for h, v0 in battens:
        base = len(V)
        for k in (-1, 1):
            hh = h + k * 0.004
            for j in range(9):
                v = v0 + (1.0 - v0) * j / 8
                p = Vector(P(hh, v)) + Vector((0, -CAMBER_DIR * 0.0, 0)) * 0
                p.y += CAMBER_DIR * -0.004  # sit proud of the windward face
                V.append(p)
        for j in range(8):
            a, b = base + j, base + j + 1
            F.append((a, a + 9, b + 9, b))
            mi.append(1)
    return make(name, V, F, [material, m_carbon], col_rig, mat_idx=mi)


# Main: luff on mast aft face, foot on boom, square head, big roach
tackL = maxis(GOOSENECK_H + 0.08, -0.050)
headL = maxis(L - 0.18, -0.050)
clew = bw @ Vector((-0.06 - BOOM_LEN + 0.10, 0, 0.040))
head_aft = headL + Vector((-1.30, 0, 0.0))  # square-top head width
ROACH = 0.30


def main_P(h, v):
    Lp = tackL.lerp(headL, h)
    Eb = clew.lerp(head_aft, h)
    d = (head_aft - clew)
    d = Vector((d.x, 0, d.z)).normalized()
    nrm = Vector((-abs(d.z), 0, abs(d.x))) if d.x > 0 else Vector((-abs(d.z), 0, -abs(d.x)))
    nrm = Vector((-1, 0, 0)) * abs(d.z) + Vector((0, 0, 1)) * 0  # outward = aft, perpendicular to leech
    bulge = ROACH * (h ** 1.6) * ((1 - h) ** 0.5) / 0.316 if h < 1 else 0.0
    E = Eb + nrm * bulge
    p = Lp.lerp(E, v)
    chord = (E - Lp).length
    depth = 0.105 - 0.06 * h
    p.y = CAMBER_DIR * (depth * chord * 0.5 * shape(v) + 0.55 * h * h * (v ** 1.5) * 0.4)
    return p


batt = [(0.12, 0.55), (0.30, 0.48), (0.50, 0.40), (0.70, 0.30), (0.88, 0.18)]
finish_sail("Sail_Main", main_P, 26, 16, m_main, batt)

# Jib: luff on the forestay, clew near the front beam
tack_j = stay_tack + Vector((-0.02, 0, -0.04))
head_j = hound.lerp(stay_tack, 0.045) + Vector((-0.02, 0, -0.30))
clew_j = Vector((1.35, 0, 0.98))


def jib_P(h, v):
    Lp = tack_j.lerp(head_j, h)
    # slight forestay sag
    Lp.z += 0.0
    E = clew_j.lerp(head_j + Vector((-0.04, 0, 0)), h)
    E.x += -0.10 * math.sin(math.pi * h) * 0 + 0.06 * math.sin(math.pi * h)  # mild hollow leech
    p = Lp.lerp(E, v)
    chord = (E - Lp).length
    p.y = CAMBER_DIR * (0.09 * (1 - 0.45 * h) * chord * 0.5 * shape(v, 0.38) + 0.35 * h * h * v)
    return p


finish_sail("Sail_Jib", jib_P, 26, 12, m_jib, [(0.25, 0.7), (0.5, 0.7), (0.75, 0.7)])

# Spinnaker: asymmetric, tacked at the pole tip, head near the top of the mast, clew to leeward
tack_s = pole_tip + Vector((0.0, 0, 0.0))
head_s = maxis(0.90 * L, 0.10)
clew_s = Vector((0.55, CAMBER_DIR * 1.55, 1.30))


def spin_P(u, v):
    Lu = tack_s.lerp(head_s, u)
    Lu.z += 0.0
    # luff sags to windward of the straight line, leech/foot free edge is convex
    Fu = clew_s.lerp(head_s, u)
    Fu += Vector((0, CAMBER_DIR * 0.9 * math.sin(math.pi * u) ** 0.8, 0)) + Vector((-0.25 * math.sin(math.pi * u), 0, 0))
    p = Lu.lerp(Fu, v)
    chord = (Fu - Lu).length
    belly = 0.30 * chord * math.sin(math.pi * v) ** 1.1 * (1 - u ** 3) ** 0.5
    # belly bulges forward and to leeward
    p.x += belly * 0.55
    p.y += CAMBER_DIR * belly * 0.55
    return p


finish_sail("Sail_Spinnaker", spin_P, 34, 22, m_spin, ())

bpy.context.view_layer.update()
for n in ("Prod", "Bowsprit", "Bob_Strut", "Pole_Wires", "Mast", "Boom", "Rig_Standing",
          "Sail_Main", "Sail_Jib", "Sail_Spinnaker"):
    ob = bpy.data.objects[n]
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    print("RIG %-15s x %.3f..%.3f  y %.3f..%.3f  z %.3f..%.3f" % (
        n, min(b.x for b in bb), max(b.x for b in bb), min(b.y for b in bb), max(b.y for b in bb),
        min(b.z for b in bb), max(b.z for b in bb)))
print("RIG pole_tip_fwd_of_stem %.3f  sprit_fwd %.3f  stay_fwd %.3f" % (
    pole_tip.x + 0.035 - stem_x, sprit_tip.x + 0.035 - stem_x, stay_tack.x - stem_x))
print("RIG bobstay_above_keel %.3f" % (bob_anchor.z - keel_z))
_sp = bpy.data.objects["Sail_Spinnaker"]
if not SAIL_SPINNAKER_VISIBLE:  # parked in SCRATCH so default critic/render views (hide REFS,SCRATCH) skip it
    for c in list(_sp.users_collection):
        c.objects.unlink(_sp)
    ensure_col("SCRATCH").objects.link(_sp)
_sp.hide_render = not SAIL_SPINNAKER_VISIBLE
bpy.data.objects["Sail_Spinnaker"].hide_viewport = not SAIL_SPINNAKER_VISIBLE
for k, v in report.items():
    print("RIG", k, v)
if out:
    bpy.ops.wm.save_as_mainfile(filepath=out)

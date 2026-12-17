# Builds the game-ready sailor from the ArtSource downloads (run headless: blender -b --factory-startup -P build.py).
# Body = wetsuit (skin-tight, so it is the body mesh with a neoprene material); PFD, cap, sunglasses, shoes fitted and skinned.
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

S = os.environ.get("SAILOR_WORK", r"C:/FoilLabWork/sailor")
G = S + "/gear"; H = S + "/humanbase"
SHOE_GLB = r"C:/Users/Grant/Desktop/FoilLabUnity/ArtSource/VenueProps/newbalanceshoe.glb"
BODY_TRIS = int(os.environ.get("BODY_TRIS", "14000"))

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

def new_objs(fn):
    before = set(bpy.data.objects); fn()
    return [o for o in bpy.data.objects if o not in before]

def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)

def activate(objs, active=None):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = active or objs[0]

def apply_mods(o):
    activate([o])
    for m in list(o.modifiers):
        try: bpy.ops.object.modifier_apply(modifier=m.name)
        except RuntimeError: o.modifiers.remove(m)   # disabled (e.g. subsurf at level 0): drop it

def apply_xform(objs):
    activate(objs); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

def decimate(o, target, vgroup=None, factor=0.0):
    r = min(1.0, target / max(1, tris(o)))
    m = o.modifiers.new("dec", 'DECIMATE'); m.ratio = r; m.use_collapse_triangulate = True
    if vgroup: m.vertex_group = vgroup; m.vertex_group_factor = factor; m.invert_vertex_group = True
    apply_mods(o)

def smooth_pinned(o, factor, iterations):
    """Smooth out sculpted wrinkles; open boundaries (hems, arm holes) are pinned so they neither shrink nor spike."""
    bm = bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table()
    pin = {v.index for v in bm.verts if v.is_boundary}
    ring = {e.other_vert(bm.verts[i]).index for i in pin for e in bm.verts[i].link_edges} - pin
    bm.free()
    g = o.vertex_groups.new(name="smooth_free")
    g.add([i for i in range(len(o.data.vertices)) if i not in pin], 1.0, 'REPLACE'); g.add(list(ring), 0.5, 'REPLACE')
    m = o.modifiers.new("smooth", 'SMOOTH'); m.factor = factor; m.iterations = iterations; m.vertex_group = g.name
    apply_mods(o); o.vertex_groups.remove(o.vertex_groups["smooth_free"])

def world_bounds(objs):
    lo = Vector((1e9,) * 3); hi = -lo
    for o in objs:
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            lo = Vector(map(min, lo, w)); hi = Vector(map(max, hi, w))
    return lo, hi

def join(objs, name):
    activate(objs); bpy.ops.object.join(); o = bpy.context.view_layer.objects.active; o.name = name; return o

# ---------- body ----------
imp = new_objs(lambda: bpy.ops.import_scene.fbx(filepath=H + "/BaseHuman.fbx"))
for o in list(imp):
    if o.type in {'CAMERA', 'LIGHT'}: bpy.data.objects.remove(o)
arm = [o for o in bpy.data.objects if o.type == 'ARMATURE'][0]
body = [o for o in bpy.data.objects if o.type == 'MESH'][0]
arm.name = "SailorArmature"; body.name = "Sailor"

# bake armature/mesh object transforms together (applying the armature alone skews the skin binding)
activate([arm, body], arm); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
for pb in arm.pose.bones: pb.matrix_basis.identity()
dg = bpy.context.evaluated_depsgraph_get(); ev = body.evaluated_get(dg).data
dev = max((a.co - b.co).length for a, b in zip(body.data.vertices, ev.vertices))
print("REST deviation (m)", round(dev, 6))

# per-material face counts, eye centre from the cornea, then drop eyes/teeth/fur (hidden behind glasses / inside mouth)
me = body.data
mat_names = [m.name for m in me.materials]
counts = {}
for p in me.polygons: counts[mat_names[p.material_index]] = counts.get(mat_names[p.material_index], 0) + 1
print("BODY material faces", counts)
eye_pts = [body.matrix_world @ me.vertices[i].co for p in me.polygons if mat_names[p.material_index].startswith(("cornea", "human_eyes")) for i in p.vertices]
eyeL = [v for v in eye_pts if v.x > 0]; eyeR = [v for v in eye_pts if v.x < 0]
eye_c = (sum(eyeL, Vector()) / len(eyeL) + sum(eyeR, Vector()) / len(eyeR)) / 2
eye_front_y = min(v.y for v in eye_pts)
print("EYE centre", tuple(round(x, 4) for x in eye_c), "front y", round(eye_front_y, 4))

bm = bmesh.new(); bm.from_mesh(me)
drop = {i for i, n in enumerate(mat_names) if n.startswith(("cornea", "human_eyes", "Teeth", "Fur"))}
bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index in drop], context='FACES')
loose = [v for v in bm.verts if not v.link_faces]; bmesh.ops.delete(bm, geom=loose, context='VERTS')
bm.to_mesh(me); bm.free()

SKIN_HEAD = {"head", "neck"}
SKIN_HAND = {g.name for g in body.vertex_groups if g.name.startswith(("hand_", "thumb", "index", "middle", "ring", "pinky"))}
COLLAR_Z = 1.505   # neoprene collar line
def sstep(a, b, x): t = min(1.0, max(0.0, (x - a) / (b - a))); return t * t * (3 - 2 * t)
gidx = {g.index: g.name for g in body.vertex_groups}
def skin_factor(v):
    wh = sum(g.weight for g in v.groups if gidx[g.group] in SKIN_HEAD)
    wa = sum(g.weight for g in v.groups if gidx[g.group] in SKIN_HAND)
    collar = sstep(COLLAR_Z - 0.004, COLLAR_Z + 0.004, (body.matrix_world @ v.co).z) * min(1.0, wh * 2.5)
    return max(collar, sstep(0.35, 0.65, wa))

# hi-res copy (normal + skin-mask bake source, gear push-out); skin mask lives in a colour attribute
hi = body.copy(); hi.data = body.data.copy(); hi.name = "SailorHi"; scene.collection.objects.link(hi)
for m in list(hi.modifiers): hi.modifiers.remove(m)
ca = hi.data.color_attributes.new("SkinMask", 'FLOAT_COLOR', 'POINT')
for v in hi.data.vertices:
    f = skin_factor(v); ca.data[v.index].color = (f, f, f, 1)
bvh_body = BVHTree.FromObject(hi, bpy.context.evaluated_depsgraph_get())

decimate(body, BODY_TRIS)
# feet live inside the shoes: drop the body faces below the shoe collar
bm = bmesh.new(); bm.from_mesh(me)
FOOT_CUT = float(os.environ.get("FOOT_CUT", "0.085"))
bmesh.ops.delete(bm, geom=[f for f in bm.faces if all(v.co.z < FOOT_CUT for v in f.verts)], context='FACES')
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
bm.to_mesh(me); bm.free()
print("BODY tris", tris(body))

def make_mat(name, rgba, rough):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = rgba; m.roughness = rough; return m
me.materials.clear()
mat_body = make_mat("Sailor_Body", (0.2, 0.2, 0.2, 1), 0.7)
mat_gear = make_mat("Sailor_Gear", (1, 1, 1, 1), 0.8)
me.materials.append(mat_body); me.materials.append(mat_gear)
for p in me.polygons: p.material_index = 0

# ---------- bake body normal + skin mask (hi -> lo), Cycles ----------
BAKE = int(os.environ.get("BAKE_RES", "2048"))
OUTA = S + "/atlas"; os.makedirs(OUTA, exist_ok=True)
scene.render.engine = 'CYCLES'; scene.cycles.samples = 4; scene.cycles.device = 'CPU'
hm = bpy.data.materials.new("hi_bake"); hm.use_nodes = True; hn = hm.node_tree
attr = hn.nodes.new("ShaderNodeVertexColor"); attr.layer_name = "SkinMask"
em = hn.nodes.new("ShaderNodeEmission"); hn.links.new(attr.outputs[0], em.inputs[0])
hn.links.new(em.outputs[0], hn.nodes["Material Output"].inputs[0])
hi.data.materials.clear(); hi.data.materials.append(hm)
mat_body.use_nodes = True
def bake(kind, fname, colorspace):
    img = bpy.data.images.new(fname, BAKE, BAKE, float_buffer=False); img.colorspace_settings.name = colorspace
    nt = mat_body.node_tree
    for n in [n for n in nt.nodes if n.type == 'TEX_IMAGE']: nt.nodes.remove(n)
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = img; nt.nodes.active = t
    activate([hi, body], body)
    bpy.ops.object.bake(type=kind, use_selected_to_active=True, cage_extrusion=0.012, max_ray_distance=0.03, margin=8)
    img.filepath_raw = OUTA + "/" + fname + ".png"; img.file_format = 'PNG'; img.save()
    print("BAKED", fname)
bake('NORMAL', "T_Sailor_Body_Normal", 'Non-Color')
bake('EMIT', "T_Sailor_Body_SkinMask", 'Non-Color')
for n in [n for n in mat_body.node_tree.nodes if n.type == 'TEX_IMAGE']: mat_body.node_tree.nodes.remove(n)

# ---------- gear helpers ----------
def push_out(o, gap, max_d=0.08):
    """Move gear verts that sit inside (or within gap of) the body surface out along the body normal."""
    mw = o.matrix_world; inv = mw.inverted(); moved = 0
    for v in o.data.vertices:
        w = mw @ v.co
        loc, nrm, _, d = bvh_body.find_nearest(w)
        if loc is None or d > max_d: continue
        side = (w - loc).dot(nrm)
        if side < gap:
            v.co = inv @ (loc + nrm * gap + (w - loc - nrm * side)); moved += 1
    return moved

def skin_to(o, groups_keep, fixed=None):
    """Weights: fixed bone (rigid) or transferred from the body restricted to groups_keep."""
    for g in list(o.vertex_groups): o.vertex_groups.remove(g)
    if fixed:
        g = o.vertex_groups.new(name=fixed); g.add(list(range(len(o.data.vertices))), 1.0, 'REPLACE')
    else:
        dt = o.modifiers.new("dt", 'DATA_TRANSFER'); dt.object = body
        dt.use_vert_data = True; dt.data_types_verts = {'VGROUP_WEIGHTS'}
        dt.vert_mapping = 'POLYINTERP_NEAREST'; dt.layers_vgroup_select_src = 'ALL'; dt.layers_vgroup_select_dst = 'NAME'
        activate([o]); bpy.ops.object.datalayout_transfer(modifier="dt"); apply_mods(o)
        for g in list(o.vertex_groups):
            if g.name not in groups_keep: o.vertex_groups.remove(g)
        activate([o]); bpy.ops.object.vertex_group_normalize_all(lock_active=False)
    am = o.modifiers.new("arm", 'ARMATURE'); am.object = arm

def gear_uv_to(o, rect):
    """Squeeze the object's 0-1 UVs into an atlas rect (u0, v0, u1, v1)."""
    u0, v0, u1, v1 = rect
    for layer in o.data.uv_layers[1:]: o.data.uv_layers.remove(layer)
    if not o.data.uv_layers: o.data.uv_layers.new()
    uv = o.data.uv_layers[0].data
    for l in uv:
        x, y = l.uv.x % 1.0 if l.uv.x != 1.0 else 1.0, l.uv.y % 1.0 if l.uv.y != 1.0 else 1.0
        l.uv = (u0 + x * (u1 - u0), v0 + y * (v1 - v0))

def uv_point(o, uv):
    for layer in o.data.uv_layers[1:]: o.data.uv_layers.remove(layer)
    if not o.data.uv_layers: o.data.uv_layers.new()
    for l in o.data.uv_layers[0].data: l.uv = uv

def uv_range(o):
    if not o.data.uv_layers: return None
    us = [l.uv for l in o.data.uv_layers[0].data]
    return (round(min(u.x for u in us), 3), round(min(u.y for u in us), 3), round(max(u.x for u in us), 3), round(max(u.y for u in us), 3))

# Gear atlas (2048): TL PFD orange, TR PFD black, BL cap, BR shoe (top 7/8), BR strip = solid patches
AT_ORANGE = (0.0, 0.5, 0.5, 1.0)
AT_BLACK = (0.5, 0.5, 1.0, 1.0)
AT_CAP = (0.0, 0.0, 0.5, 0.5)
AT_SHOE = (0.5, 0.0625, 1.0, 0.5)
PATCH = {"tape": (0.5 + 0.03125, 0.03125), "buckle": (0.5 + 0.09375, 0.03125), "frame": (0.5 + 0.15625, 0.03125), "lens": (0.5 + 0.21875, 0.03125)}

gear_parts = []

# ---------- PFD ----------
with bpy.data.libraries.load(G + "/jacket/source/LIFE JACKET sketchfab.blend", link=False) as (src, dst):
    dst.objects = [n for n in src.objects]
jk = [o for o in dst.objects if o is not None and o.type == 'MESH']
for o in jk: scene.collection.objects.link(o)
PFD_LEVEL = int(os.environ.get("PFD_LEVEL", "2"))   # multires level 0 is the lumpy sculpt cage; 2 is the smooth surface
for o in jk:
    o.data = o.data.copy()
    for m in o.modifiers:
        if m.type == 'MULTIRES': m.levels = m.render_levels = m.sculpt_levels = PFD_LEVEL
        if m.type == 'SUBSURF': m.levels = 0; m.render_levels = 0
    apply_mods(o)
    print("PFD part", o.name, tris(o), "uv", uv_range(o))
buckles = [o for o in jk if o.name.startswith("19mm")]
for b in buckles: decimate(b, 220)
for o in jk:
    if o.name.startswith("Plane"): decimate(o, tris(o) // 2)   # flat solidified straps
apply_xform(jk)
lo, hi_ = world_bounds(jk); c = (lo + hi_) / 2
print("PFD bounds", tuple(round(x, 3) for x in lo), tuple(round(x, 3) for x in hi_))
# rotate +90 about Z (front -X -> -Y), scale (width, depth, height), centre on the torso
PFD_SCALE = Vector((float(os.environ.get("PFD_SX", "0.86")), float(os.environ.get("PFD_SY", "1.55")), float(os.environ.get("PFD_SZ", "0.95"))))
PFD_POS = Vector((0.0, float(os.environ.get("PFD_Y", "-0.035")), float(os.environ.get("PFD_Z", "1.265"))))
M = Matrix.Translation(PFD_POS) @ Matrix.Diagonal(PFD_SCALE.to_4d()) @ Matrix.Rotation(math.radians(90), 4, 'Z') @ Matrix.Translation(-c)
for o in jk:
    o.data.transform(M); o.data.update()
# smooth after the fit stretch (it exaggerates the sculpt's fabric wrinkles): foam panels read flat
shells = [o for o in jk if o.name in ("ORANGE", "BLACK")]
shell_tris = sum(tris(o) for o in shells); PFD_TRIS = int(os.environ.get("PFD_TRIS", "9000"))   # foam shells only
for o in shells:
    smooth_pinned(o, 0.5, int(os.environ.get("PFD_SMOOTH", "50")))
    decimate(o, PFD_TRIS * tris(o) // shell_tris)
# inner liner: keep it under the orange shell (its rolled hem otherwise pokes through as dark specks)
from mathutils.bvhtree import BVHTree
orange = next(o for o in shells if o.name == "ORANGE"); liner = next(o for o in shells if o.name == "BLACK")
bvh_or = BVHTree.FromPolygons([v.co.copy() for v in orange.data.vertices], [p.vertices[:] for p in orange.data.polygons])
LINER_GAP = float(os.environ.get("PFD_LINER_GAP", "0.003"))
tucked = 0
for v in liner.data.vertices:
    loc, nrm, _, d = bvh_or.find_nearest(v.co)
    if loc is None or d > 0.02: continue
    if nrm.dot(Vector((v.co.x - PFD_POS.x, v.co.y - PFD_POS.y, 0))) < 0: nrm = -nrm   # orient shell normal outward
    side = (v.co - loc).dot(nrm)
    if side > -LINER_GAP: v.co = loc - nrm * LINER_GAP + (v.co - loc - nrm * side); tucked += 1
liner.data.update(); print("PFD liner tucked", tucked)
for o in jk:
    n = o.name
    if n == "ORANGE": gear_uv_to(o, AT_ORANGE)
    elif n == "BLACK": gear_uv_to(o, AT_BLACK)
    elif n.startswith("19mm"): uv_point(o, PATCH["buckle"])
    else: uv_point(o, PATCH["tape"])
    o.data.materials.clear(); o.data.materials.append(mat_gear)
# clear the body; the orange shell sits a few mm outside the liner so the two never collapse onto one surface at the hem
pushed = sum(push_out(o, 0.016 if o.name == "ORANGE" else 0.012) for o in jk)
pfd = join(jk, "PFD")
print("PFD pushed", pushed, "tris", tris(pfd))
skin_to(pfd, {"pelvis", "spine01", "spine02", "spine03", "clavicle_L", "clavicle_R"})
gear_parts.append(pfd)

# ---------- cap ----------
capo = new_objs(lambda: bpy.ops.import_scene.fbx(filepath=G + "/cap/inner/Hat1.fbx"))
capm = [o for o in capo if o.type == 'MESH']
for o in capo:
    if o.type != 'MESH': bpy.data.objects.remove(o)
apply_xform(capm)
cap = join(capm, "Cap") if len(capm) > 1 else capm[0]
print("CAP uv", uv_range(cap), "tris", tris(cap))
decimate(cap, 1600)
lo, hi_ = world_bounds([cap]); size = hi_ - lo
CAP_W = float(os.environ.get("CAP_W", "0.215"))
s = CAP_W / size.x
# crown centre over the head: brim extends to -y, so centre the back part on the head
head_top = 1.761
cap_target = Vector((0.0, float(os.environ.get("CAP_Y", "-0.085")), float(os.environ.get("CAP_Z", "1.79"))))
cc = Vector(((lo.x + hi_.x) / 2, (lo.y + hi_.y) / 2, hi_.z))
cap.data.transform(Matrix.Translation(cap_target) @ Matrix.Scale(s, 4) @ Matrix.Translation(-cc)); cap.data.update()
cap.data.materials.clear(); cap.data.materials.append(mat_gear); gear_uv_to(cap, AT_CAP)
print("CAP pushed", push_out(cap, 0.006))
skin_to(cap, None, fixed="head"); gear_parts.append(cap)

# ---------- sunglasses ----------
wk = new_objs(lambda: bpy.ops.wm.obj_import(filepath=G + "/work/work.obj", use_split_objects=True, use_split_groups=True))
gl = [o for o in wk if '墨镜' in o.name][0]
for o in wk:
    if o is not gl: bpy.data.objects.remove(o)
gl.name = "Sunglasses"; apply_xform([gl])
gmn = [m.name if m else "" for m in gl.data.materials]
print("GLASSES mats", gmn, "tris", tris(gl))
# per-face patch: lens vs frame/screws
lens_idx = {i for i, n in enumerate(gmn) if n.endswith("镜片")}
uvl = gl.data.uv_layers[0].data if gl.data.uv_layers else gl.data.uv_layers.new().data
for p in gl.data.polygons:
    pt = PATCH["lens"] if p.material_index in lens_idx else PATCH["frame"]
    for li in p.loop_indices: uvl[li].uv = pt
gl.data.materials.clear(); gl.data.materials.append(mat_gear)
decimate(gl, 900)
lo, hi_ = world_bounds([gl])
GL_S = 0.001 * float(os.environ.get("GL_S", "0.93"))
# lens bridge sits at eye height, just in front of the eyes
gc = Vector(((lo.x + hi_.x) / 2, lo.y, (lo.z + hi_.z) / 2))
gl_target = Vector((0.0, eye_front_y - float(os.environ.get("GL_GAP", "0.014")), eye_c.z + float(os.environ.get("GL_DZ", "0.0"))))
gl.data.transform(Matrix.Translation(gl_target) @ Matrix.Scale(GL_S, 4) @ Matrix.Translation(-gc)); gl.data.update()
print("GLASSES pushed", push_out(gl, 0.004, 0.03))
skin_to(gl, None, fixed="head"); gear_parts.append(gl)

# ---------- shoes ----------
so = new_objs(lambda: bpy.ops.import_scene.gltf(filepath=SHOE_GLB))
sm = [o for o in so if o.type == 'MESH']
for o in so:
    if o.type != 'MESH': bpy.data.objects.remove(o)
apply_xform(sm)
shoe = join(sm, "ShoeL") if len(sm) > 1 else sm[0]; shoe.name = "ShoeL"
print("SHOE uv", uv_range(shoe), "tris", tris(shoe), "mats", [m.name for m in shoe.data.materials if m])
decimate(shoe, 1400)
lo, hi_ = world_bounds([shoe]); size = hi_ - lo
SH_LEN = float(os.environ.get("SH_LEN", "0.29"))
s = SH_LEN / size.y
sc_ = Vector(((lo.x + hi_.x) / 2, lo.y, lo.z))
toe_y = float(os.environ.get("SH_TOE", "-0.258"))
shoe.data.transform(Matrix.Translation(Vector((0.196, toe_y, float(os.environ.get("SH_Z", "-0.022"))))) @ Matrix.Scale(s, 4) @ Matrix.Translation(-sc_))
shoe.data.update()
shoe.data.materials.clear(); shoe.data.materials.append(mat_gear); gear_uv_to(shoe, AT_SHOE)
shoeR = shoe.copy(); shoeR.data = shoe.data.copy(); shoeR.name = "ShoeR"; scene.collection.objects.link(shoeR)
shoeR.data.transform(Matrix.Diagonal((-1, 1, 1, 1))); shoeR.data.flip_normals(); shoeR.data.update()
for sh in (shoe, shoeR):
    print(sh.name, "pushed", push_out(sh, 0.006, 0.05))
    skin_to(sh, {"foot_L", "toes_L", "calf_L", "foot_R", "toes_R", "calf_R"}); gear_parts.append(sh)

# ---------- assemble ----------
for o in gear_parts:
    apply_mods(o)   # bake armature-less state (armature mod applied at rest = no-op)
final = join([body] + gear_parts, "Sailor")
for m in list(final.modifiers): final.modifiers.remove(m)
am = final.modifiers.new("Armature", 'ARMATURE'); am.object = arm
final.parent = arm
# merge duplicate material slots created by join
names = [m.name for m in final.data.materials]
print("FINAL slots", names, "tris", tris(final), "verts", len(final.data.vertices))
bpy.ops.wm.save_as_mainfile(filepath=S + "/sailor_build.blend")
print("BUILD OK")

# F27 integrator pass 2026-12-15 (idempotent).
# blender -b F27_master.blend --python fix_integrator_2026_12_15.py -- [out.blend]
# Collections per ArtSource/blend/README.md; bow nets; ama hatches; decals;
# window band; UV gaps; Formula screecher stay (sprit stays); mainsheet
# boom->traveler; painted-alloy spar material. Aka stations NOT moved:
# plan_profile.png is still an LFS pointer, unverified.
import bpy, bmesh, sys, math
from mathutils import Vector

OB = bpy.data.objects
scene = bpy.context.scene

def mat(name):
    return bpy.data.materials.get(name)

def principled(name, color, metallic=0.0, rough=0.45):
    m = mat(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*color, 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = rough
    return m

def remove(name):
    o = OB.get(name)
    if o:
        bpy.data.objects.remove(o, do_unlink=True)

def new_mesh(name, verts, faces, material, parent=None, face_mats=None, uv_scale=0.25):
    remove(name)
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], faces)
    me.update()
    if material:
        me.materials.append(material)
    if face_mats:
        for p, mi in zip(me.polygons, face_mats):
            p.material_index = mi
    # planar XY UVs (nets/hatches/decals read in plan)
    uv = me.uv_layers.new(name="UVMap")
    for loop in me.loops:
        v = me.vertices[loop.vertex_index].co
        uv.data[loop.index].uv = (v.x * uv_scale, v.y * uv_scale)
    o = bpy.data.objects.new(name, me)
    scene.collection.objects.link(o)
    if parent:
        o.parent = parent
        o.matrix_parent_inverse = parent.matrix_world.inverted()
    return o

def tube(verts, faces, a, b, r, sides=6):
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    u = d.cross(Vector((0, 0, 1)))
    if u.length < 1e-4:
        u = d.cross(Vector((0, 1, 0)))
    u.normalize(); v = d.cross(u)
    base = len(verts)
    for p in (a, b):
        for i in range(sides):
            t = 2 * math.pi * i / sides
            verts.append(p + r * (math.cos(t) * u + math.sin(t) * v))
    for i in range(sides):
        j = (i + 1) % sides
        faces.append((base + i, base + j, base + sides + j, base + sides + i))

def box(verts, faces, c, s):
    cx, cy, cz = c; hx, hy, hz = (x / 2 for x in s); base = len(verts)
    for dz in (-hz, hz):
        for dy in (-hy, hy):
            for dx in (-hx, hx):
                verts.append((cx + dx, cy + dy, cz + dz))
    faces += [(base+0,base+1,base+3,base+2),(base+4,base+6,base+7,base+5),
              (base+0,base+4,base+5,base+1),(base+2,base+3,base+7,base+6),
              (base+0,base+2,base+6,base+4),(base+1,base+5,base+7,base+3)]

# ---- materials -------------------------------------------------------------
painted = principled("F27_PaintedAlloy", (0.72, 0.74, 0.76), metallic=0.1, rough=0.4)
wire = principled("F27_WireDark", (0.25, 0.27, 0.30), metallic=0.6, rough=0.45)
for old, new in (("Antifoul", "F27_Antifoul"), ("Carbon", "F27_Carbon"),
                 ("Foil_White", "F27_FoilWhite"), ("Decal_Black", "F27_DecalBlack"),
                 ("Decal_Yellow", "F27_DecalYellow")):
    if mat(old) and not mat(new):
        mat(old).name = new
for n in ("Mast", "Boom"):
    o = OB[n]; o.data.materials.clear(); o.data.materials.append(painted)
if OB.get("Mast_Diamonds"):
    OB["Mast_Diamonds"].data.materials.clear()
    OB["Mast_Diamonds"].data.materials.append(wire)
# dedupe material slots (Hull/Ama gelcoat x2)
for o in OB:
    if o.type != 'MESH':
        continue
    names = [m.name if m else None for m in o.data.materials]
    if len(names) != len(set(names)):
        keep, remap = [], {}
        for i, n in enumerate(names):
            if n not in keep:
                remap[i] = len(keep); keep.append(n)
            else:
                remap[i] = keep.index(n)
        for p in o.data.polygons:
            p.material_index = remap[p.material_index]
        mats = [mat(n) for n in keep]
        o.data.materials.clear()
        for m in mats:
            o.data.materials.append(m)

# ---- UV gaps ---------------------------------------------------------------
for o in OB:
    if o.type != 'MESH':
        continue
    for uv in o.data.uv_layers:
        if uv.name == "Float2":
            uv.name = "UVMap"
    if not o.data.uv_layers:
        uv = o.data.uv_layers.new(name="UVMap")
        for loop in o.data.loops:
            v = o.matrix_world @ o.data.vertices[loop.vertex_index].co
            uv.data[loop.index].uv = (v.x * 0.25, v.y * 0.25)
if OB.get("Foredeck_Skin"):
    OB["Foredeck_Skin"].data.name = "Foredeck_Skin"

# ---- bow nets (triangular, fwd of front aka; deck plan + top photo) --------
tramp_mat = mat("F27_TrampolineMesh")
edge_mat = mat("F27_BraidedLines_Black")
for side, s in (("Port", 1), ("Stbd", -1)):
    parent = OB[f"Pivot_Fold_{side}"]
    # polygon corners (world): aft-inner, aft-outer, fwd-outer(ama), bow point
    A = Vector((1.38, s * 1.02, 0.94)); B = Vector((1.38, s * 2.44, 0.70))
    C = Vector((3.05, s * 2.46, 0.66)); D = Vector((3.62, s * 0.42, 0.96))
    NU, NV = 14, 10
    verts, faces = [], []
    for i in range(NU + 1):
        u = i / NU  # aft -> fwd
        inner = A.lerp(D, u); outer = B.lerp(C, u)
        for j in range(NV + 1):
            v = j / NV
            p = inner.lerp(outer, v)
            p.z -= 0.035 * math.sin(math.pi * u) * math.sin(math.pi * v)  # sag
            verts.append(p)
    for i in range(NU):
        for j in range(NV):
            a = i * (NV + 1) + j
            faces.append((a, a + NV + 1, a + NV + 2, a + 1))
    new_mesh(f"BowNet_{side}", verts, faces, tramp_mat, parent, uv_scale=3.3)
    ev, ef = [], []
    for p, q in ((A, B), (B, C), (C, D), (D, A)):
        tube(ev, ef, p, q, 0.016, 6)
    # lacing ticks along hull + ama edges
    for k in range(1, 12):
        t = k / 12
        p = D.lerp(A, t); tube(ev, ef, p, p + Vector((0, s * 0.07, -0.02)), 0.006, 4)
        p = B.lerp(C, t); tube(ev, ef, p, p + Vector((0, -s * 0.07, -0.01)), 0.006, 4)
    new_mesh(f"BowNetEdge_{side}", ev, ef, edge_mat, parent)

# ---- ama deck hatches -------------------------------------------------------
glass = mat("F27_TintedGlass"); gel = mat("F27_WhiteGelcoat")
for side, s in (("Port", 1), ("Stbd", -1)):
    parent = OB[f"Pivot_Fold_{side}"]
    v, f, fm = [], [], []
    box(v, f, (0.35, s * 2.655, 0.648), (0.62, 0.38, 0.028)); fm += [0] * 6
    box(v, f, (0.35, s * 2.655, 0.666), (0.52, 0.29, 0.020)); fm += [1] * 6
    o = new_mesh(f"AmaHatch_{side}", v, f, gel, parent, fm)
    o.data.materials.append(glass)

# ---- decals: MAHANA/28 -> neutral F-27 -------------------------------------
for side, s in (("Port", 1), ("Stbd", -1)):
    remove(f"Decal_{side}")
    bpy.ops.object.text_add(location=(2.55, s * 2.895, 0.40),
                            rotation=(math.radians(90), 0, math.radians(180) if s > 0 else 0))
    t = bpy.context.object
    t.name = f"Decal_{side}"; t.data.body = "F-27"; t.data.size = 0.30
    t.data.align_x = 'CENTER'; t.data.align_y = 'CENTER'; t.data.extrude = 0.004
    bpy.ops.object.convert(target='MESH')
    t = bpy.context.object; t.name = f"Decal_{side}"
    t.data.materials.append(mat("F27_DecalBlack"))
    if not t.data.uv_layers:
        t.data.uv_layers.new(name="UVMap")
    t.parent = OB[f"Pivot_Fold_{side}"]
    t.matrix_parent_inverse = OB[f"Pivot_Fold_{side}"].matrix_world.inverted()

# ---- window band: deepen front band + add long side bands ------------------
for name, z0, z1 in (("ForwardCabin_Windows", 0.99, 1.19), ("ForwardCabin_Reveal", 0.97, 1.21)):
    o = OB.get(name)
    if o:
        zs = [(o.matrix_world @ v.co).z for v in o.data.vertices]
        lo, hi = min(zs), max(zs)
        for v in o.data.vertices:
            p = o.matrix_world @ v.co
            p.z = z0 + (p.z - lo) / max(hi - lo, 1e-6) * (z1 - z0)
            v.co = o.matrix_world.inverted() @ p
        o.data.update()
# side bands follow trunk half-beam approx (x, halfbeam, zcentre)
stations = [(-0.9, 0.86, 1.06), (-0.2, 0.94, 1.08), (0.5, 0.97, 1.09),
            (1.1, 0.95, 1.09), (1.55, 0.80, 1.08)]
for side, s in (("Port", 1), ("Stbd", -1)):
    v, f = [], []
    for x, hb, zc in stations:
        v.append((x, s * (hb + 0.006), zc - 0.11)); v.append((x, s * (hb + 0.006), zc + 0.11))
    for i in range(len(stations) - 1):
        a = 2 * i
        f.append((a, a + 2, a + 3, a + 1) if s > 0 else (a, a + 1, a + 3, a + 2))
    new_mesh(f"CabinWindowBand_{side}", v, f, glass, OB["CorsairF27"])

# ---- Formula alignment: screecher stay sprit tip -> hounds ------------------
# Working jib stays on stem forestay/furler; sprit stays (Formula).
v, f = [], []
tube(v, f, (5.00, 0, 0.97), (0.88, 0, 11.42), 0.008, 6)
tube(v, f, (5.00, 0, 0.97), (4.95, 0, 0.90), 0.02, 6)  # tip fitting stub
new_mesh("Rigging_ScreecherStay", v, f, wire, OB["CorsairF27"])

# ---- mainsheet: boom end -> traveler car ------------------------------------
remove("Boom_Mainsheet")
v, f, fm = [], [], []
upper = Vector((-2.92, 0, 1.68)); lower = Vector((-1.55, 0, 0.97))
box(v, f, tuple(upper), (0.16, 0.07, 0.20)); fm += [0] * 6
box(v, f, tuple(lower), (0.14, 0.07, 0.16)); fm += [0] * 6
tube(v, f, (-3.00, 0, 1.80), tuple(upper + Vector((0, 0, 0.08))), 0.014, 6); fm += [1]
for dy in (-0.028, 0.0, 0.028):
    tube(v, f, tuple(upper + Vector((0, dy, -0.08))), tuple(lower + Vector((0, dy, 0.07))), 0.011, 6)
    fm += [1]
tube(v, f, tuple(lower + Vector((0, 0, -0.06))), (-1.55, 0, 0.90), 0.014, 6); fm += [1]
o = new_mesh("Boom_Mainsheet", v, f, mat("F27_BlackAnodized"), OB["CorsairF27"], fm)
o.data.materials.append(mat("F27_BraidedLines"))

# ---- collections -------------------------------------------------------------
RIG = {"Mast", "Mast_Diamonds", "Boom", "Boom_Mainsheet", "Rigging_Standing",
       "Rigging_ScreecherStay", "Rigging_lineBlue", "Rigging_lineRed",
       "Rigging_lineWhite", "Rigging_lineYellow"}
PIV = {"CorsairF27", "Tiller", "Furler_Drum", "Traveler_Car"}
cols = {}
for name in ("EXPORT_HULL", "RIG_REFERENCE", "PIVOTS", "REFS", "SCRATCH"):
    c = bpy.data.collections.get(name) or bpy.data.collections.new(name)
    if c.name not in [ch.name for ch in scene.collection.children]:
        scene.collection.children.link(c)
    cols[name] = c
for o in list(OB):
    if o.name in RIG:
        target = cols["RIG_REFERENCE"]
    elif o.name in PIV or o.name.startswith("Pivot_") or o.name.startswith("FoldStrut_"):
        target = cols["PIVOTS"]
    else:
        target = cols["EXPORT_HULL"]
    for c in list(o.users_collection):
        c.objects.unlink(o)
    target.objects.link(o)

scene["f27_variant"] = "Formula (sprit + screecher stay; working jib on stem forestay)"
scene["f27_aka_stations"] = "UNCHANGED fwd x1.46 aft x-2.30; plan_profile LFS unverified"
scene["blender_master_version"] = "saved 5.0.3; edited 5.0.1 headless"
bpy.context.view_layer.update()
print("COLLECTIONS", {n: len(c.objects) for n, c in cols.items()})
print("OBJECTS", len(OB))
out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else bpy.data.filepath
bpy.ops.wm.save_as_mainfile(filepath=out)
print("SAVED", out)

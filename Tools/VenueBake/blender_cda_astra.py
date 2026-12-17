"""Runs INSIDE Blender (see export_cda_astra.py, which calls it): Astra's Sailborne-CDA.blend -> Foil Lab Unity assets.

Writes (to the out dir, default Assets/StreamingAssets/landmarks/cda-astra/):
  cda-astra-structures.glb   every authored building / dock / beach / prop, vertices already in Unity world coordinates
                             (pipeline-local E,N,Z -> the CDA web frame x0.7 -> Unity: X = wx, Y = 0.7 z, Z = -wz; the glb is loaded at the origin)
  cda-astra-trees.glb        the authored Quiet Pine / broadleaf trees, same coordinates
  cda-astra-protos.glb       unit-height prototypes (full + decimated LOD) of the authored trees, for the scatter
  cda-astra-scatter.bytes    the blend's Trees scatter points (web frame) minus the ones the authored trees replace
  cda-astra.json             manifest: affine, footprint hulls (web frame) with a kind each, prototypes, counts

Run from export_cda_astra.py; do not run by hand.
"""
import bpy, bmesh, json, math, re, sys, struct
import numpy as np
from mathutils import Matrix, Vector

argv = sys.argv[sys.argv.index("--") + 1:]
AFF = json.load(open(argv[0]))
OUT = argv[1]
S = 0.7
a, b, c, d, tx, tz = (AFF[k] for k in ("a", "b", "c", "d", "tx", "tz"))   # web wx = aE + bN + tx, wz = cE + dN + tz (already x0.7)
# (E, N, z, 1) -> (-X, -Z, Y) with X = wx, Z = -wz, Y = S z: Blender coordinates that the glTF exporter + glTFast turn into Unity world
TO_UNITY_BLENDER = Matrix(((-a, -b, 0, -tx), (c, d, 0, tz), (0, 0, S, 0), (0, 0, 0, 1)))

SKIP_PREFIX = ("Terrain_", "Water_", "OSM_Roads", "Trees", "Tree_", "Buildings")
SKIP_EXACT = {"CDA_Link_marina-occupancy-review-only"}   # a 37k-tri occupancy sample that overlaps the authored marina rows
TREE_RE = re.compile(r"(pine|conifer|deciduous|broadleaf|tree)", re.I)
DOCK_RE = re.compile(r"(dock|slip|marina|float|pier|boardwalk|landing|gangway|guidepost|bridge|arch|ramp|cover|cedars|restaurant|bw_|seaplane|blackwell|hagadone_m)", re.I)
GROUND_RE = re.compile(r"(sand|beach|promenade|steps|walk|green|stone|fence|return|waterline)", re.I)


def kind_of(owner_name, coll_name):
    n = owner_name + " " + coll_name
    if TREE_RE.search(n): return "tree"
    if DOCK_RE.search(n): return "dock"
    if GROUND_RE.search(n): return "ground"
    return "building"


def web(E, N): return (a * E + b * N + tx, c * E + d * N + tz)


dg = bpy.context.evaluated_depsgraph_get()
stage = bpy.data.collections.new("astra_stage"); bpy.context.scene.collection.children.link(stage)
objs = {"structures": [], "trees": []}
hulls = []
n_inst = 0


def hull2d(pts):
    pts = sorted(set(map(tuple, np.round(pts, 2).tolist())))
    if len(pts) <= 2: return pts
    def cross(o, p, q): return (p[0] - o[0]) * (q[1] - o[1]) - (p[1] - o[1]) * (q[0] - o[0])
    lo = []
    for p in pts:
        while len(lo) >= 2 and cross(lo[-2], lo[-1], p) <= 0: lo.pop()
        lo.append(p)
    up = []
    for p in reversed(pts):
        while len(up) >= 2 and cross(up[-2], up[-1], p) <= 0: up.pop()
        up.append(p)
    return lo[:-1] + up[:-1]



_flat = {}


def flatten_big_textures(me):
    """A few roof materials sample the 8192 px terrain imagery (core_texture, 100 MB as a png): swap them for a flat colour of its average."""
    for i, mat in enumerate(me.materials):
        if mat is None or not mat.use_nodes: continue
        big = [n.image for n in mat.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image and max(n.image.size) >= 4096]
        if not big: continue
        key = mat.name
        if key not in _flat:
            im = big[0].copy(); im.scale(64, 64)
            px = np.array(im.pixels[:], np.float32).reshape(-1, 4); col = px[:, :3].mean(0)
            bpy.data.images.remove(im)
            fm = bpy.data.materials.new("astra_flat_" + key); fm.use_nodes = True
            bsdf = fm.node_tree.nodes.get("Principled BSDF")
            bsdf.inputs["Base Color"].default_value = (float(col[0]), float(col[1]), float(col[2]), 1.0); bsdf.inputs["Roughness"].default_value = 0.85
            _flat[key] = fm
        me.materials[i] = _flat[key]

seen = {}
tree_locs = []   # pipeline (E, N) of every authored tree, to drop the scatter points they replace
for inst in dg.object_instances:
    ob = inst.object
    if ob.type != 'MESH': continue
    owner = inst.parent.original if (inst.is_instance and inst.parent) else ob.original
    if owner.name.startswith(SKIP_PREFIX) or owner.name in SKIP_EXACT: continue
    if owner.hide_render or owner.hide_viewport or ob.hide_render: continue
    if ob.original.name.startswith(SKIP_PREFIX): continue
    coll = owner.instance_collection.name if owner.instance_collection else ""
    kind = kind_of(owner.name, coll)
    me = bpy.data.meshes.new_from_object(ob, preserve_all_data_layers=True, depsgraph=dg)
    if len(me.polygons) == 0: bpy.data.meshes.remove(me); continue
    flatten_big_textures(me)
    wm = inst.matrix_world.copy()
    v = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", v); v = v.reshape(-1, 3)
    w = (np.c_[v, np.ones(len(v))] @ np.array(wm).T)[:, :3]
    if kind == "tree" and len(me.polygons) >= 600:
        deciduous = bool(re.search(r"deciduous|broadleaf", owner.name + coll, re.I))
        key = (re.sub(r"\.\d+$", "", ob.data.name), len(me.polygons), deciduous)
        seen.setdefault(key, []).append((wm, me.copy()))
    me.transform(TO_UNITY_BLENDER @ wm)
    new = bpy.data.objects.new(ob.name, me); stage.objects.link(new)
    group = "trees" if kind == "tree" else "structures"
    objs[group].append(new); n_inst += 1
    xy = np.array([web(E, N) for E, N in w[:, :2]])
    if kind == "tree":
        c0 = w[:, :2].mean(0); tree_locs.append((float(c0[0]), float(c0[1]), float(w[:, 2].max() - w[:, 2].min())))
    elif len(xy) >= 3:
        h = hull2d(xy)
        if len(h) >= 3:
            hulls.append({"name": owner.name, "kind": kind, "hull": [round(float(v), 2) for xz in h for v in xz], "z0": round(float(w[:, 2].min()), 1), "z1": round(float(w[:, 2].max()), 1)})
print("ASTRA instances", n_inst, {k: len(v) for k, v in objs.items()}, "hulls", len(hulls))


def export(objlist, name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objlist: o.select_set(True)
    bpy.context.view_layer.objects.active = objlist[0]
    path = OUT + "/" + name
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=False,
                              export_materials='EXPORT', export_image_format='AUTO', export_cameras=False, export_lights=False,
                              export_animations=False, export_extras=False, export_texcoords=True, export_normals=True)
    print("ASTRA wrote", path)


export(objs["structures"], "cda-astra-structures.glb")
if objs["trees"]: export(objs["trees"], "cda-astra-trees.glb")

# ---- scatter points -------------------------------------------------------------------------------------------------------------
t = bpy.data.objects["Trees"].data
n = len(t.vertices)
P = np.empty(n * 3, np.float32); t.vertices.foreach_get("co", P); P = P.reshape(-1, 3)
sc = np.empty(n, np.float32); t.attributes["scale"].data.foreach_get("value", sc)
rt = np.empty(n, np.float32); t.attributes["rot"].data.foreach_get("value", rt)
vr = np.empty(n, np.int32); t.attributes["variant"].data.foreach_get("value", vr)
keep = np.ones(n, bool)
for E, N, hh in tree_locs:   # an authored tree replaces the scatter point under it (its own source point, or any within 3 m)
    keep &= (P[:, 0] - E) ** 2 + (P[:, 1] - N) ** 2 > 3.0 ** 2
wx = a * P[:, 0] + b * P[:, 1] + tx; wz = c * P[:, 0] + d * P[:, 1] + tz
with open(OUT + "/cda-astra-scatter.bytes", "wb") as f:
    k = int(keep.sum())
    f.write(b"FLAT"); f.write(struct.pack("<II", 1, k))
    rec = np.zeros(k, dtype=[("x", "<f4"), ("z", "<f4"), ("h", "<f4"), ("rot", "<f4"), ("var", "<u4")])
    rec["x"] = wx[keep]; rec["z"] = wz[keep]; rec["h"] = sc[keep]; rec["rot"] = rt[keep]; rec["var"] = vr[keep]
    f.write(rec.tobytes())
print("ASTRA scatter", int(keep.sum()), "of", n, "variants", np.bincount(vr[keep]).tolist(), "height m", float(sc.min()), float(np.median(sc)), float(sc.max()))

# ---- prototypes: unique authored tree meshes, unit height, trunk base at the origin, a full and a decimated level -------------------
protos = []
pstage = []
for i, (key, lst) in enumerate(sorted(seen.items(), key=lambda kv: (kv[0][2], -len(kv[1])))):
    if len([p for p in protos if p["deciduous"] == key[2]]) >= (3 if key[2] else 8): continue
    print('ASTRA proto candidate', key, len(lst))
    wm, me = lst[0]
    me = me.copy(); me.transform(wm)
    v = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", v); v = v.reshape(-1, 3)
    lo = v.min(0); hi = v.max(0); height = float(hi[2] - lo[2])
    if height < 3: bpy.data.meshes.remove(me); continue
    base = Matrix.Translation((-(lo[0] + hi[0]) / 2, -(lo[1] + hi[1]) / 2, -lo[2]))
    me.transform(Matrix.Scale(1.0 / height, 4) @ base)
    pid = "astra_%s_%d" % ("broadleaf" if key[2] else "conifer", len(protos))
    for lod, ratio in ((0, 1.0), (1, 0.14)):
        m2 = me.copy()
        o2 = bpy.data.objects.new("%s_lod%d" % (pid, lod), m2); stage.objects.link(o2)
        if ratio < 1:
            bpy.context.view_layer.objects.active = o2
            md = o2.modifiers.new("dec", 'DECIMATE'); md.ratio = ratio
        pstage.append(o2)
    protos.append({"id": pid, "height": round(height, 2), "deciduous": key[2], "tris": len(me.polygons), "source": key[0], "uses": len(lst)})
if pstage:
    # apply the decimate modifiers through the evaluated depsgraph
    dg2 = bpy.context.evaluated_depsgraph_get()
    for o in pstage:
        if o.modifiers:
            em = bpy.data.meshes.new_from_object(o.evaluated_get(dg2)); o.modifiers.clear(); o.data = em
    export(pstage, "cda-astra-protos.glb")
print("ASTRA protos", protos)

man = {"version": 1, "affine": AFF, "hulls": hulls, "protos": protos, "scatter": int(keep.sum()), "authoredTrees": len(objs["trees"]),
       "structures": [o.name for o in objs["structures"]][:2000]}
json.dump(man, open(OUT + "/cda-astra.json", "w"))
print("ASTRA done")

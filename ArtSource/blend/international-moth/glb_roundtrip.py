"""GLB audit. python -I glb_roundtrip.py <model.glb> <out.json>   (pure python: parses the glTF JSON chunk)
and  blender --background --python glb_roundtrip.py -- <model.glb> <out.json> [--spec spec.json]   (re-import: bounds, tris, pivots)"""
import sys, json, struct, os
def read_json(path):
    b = open(path, "rb").read(); magic, ver, ln = struct.unpack("<III", b[:12]); off = 12
    while off < ln:
        cl, ct = struct.unpack("<II", b[off:off + 8]); off += 8
        if ct == 0x4E4F534A: return json.loads(b[off:off + cl].decode("utf8"))
        off += cl
def tree(g):
    nodes = g["nodes"]; par = {}
    for i, n in enumerate(nodes):
        for c in n.get("children", []): par[c] = i
    def path(i): return (path(par[i]) + "/" if i in par else "") + nodes[i].get("name", "node%d" % i)
    return {path(i): {"t": [round(x, 4) for x in nodes[i].get("translation", [0, 0, 0])], "r": [round(x, 4) for x in nodes[i].get("rotation", [0, 0, 0, 1])],
                      "s": [round(x, 4) for x in nodes[i].get("scale", [1, 1, 1])], "mesh": nodes[i].get("mesh") is not None} for i in range(len(nodes))}
def mats(g):
    out = {}
    for m in g.get("materials", []):
        p = m.get("pbrMetallicRoughness", {})
        out[m.get("name")] = {"baseColorTexture": "baseColorTexture" in p, "baseColorFactor": [round(x, 3) for x in p.get("baseColorFactor", [1, 1, 1, 1])],
                              "metallicFactor": p.get("metallicFactor", 1.0), "roughnessFactor": p.get("roughnessFactor", 1.0),
                              "mrTexture": "metallicRoughnessTexture" in p, "normalTexture": "normalTexture" in m, "occlusionTexture": "occlusionTexture" in m,
                              "alphaMode": m.get("alphaMode", "OPAQUE"), "ext": sorted(m.get("extensions", {}).keys())}
    return out
def tris(g):
    t = 0
    for me in g.get("meshes", []):
        for p in me["primitives"]:
            if "indices" in p: t += g["accessors"][p["indices"]]["count"] // 3
    return t
if "--" not in sys.argv:
    p, o = sys.argv[1], sys.argv[2]; g = read_json(p)
    d = {"file": p, "bytes": os.path.getsize(p), "extensionsUsed": g.get("extensionsUsed"), "tris": tris(g), "nodes": tree(g), "materials": mats(g),
         "images": len(g.get("images", [])), "up_axis_note": "glTF is +Y up by definition"}
    json.dump(d, open(o, "w"), indent=1); print("wrote", o, "nodes", len(d["nodes"]), "tris", d["tris"], "bytes", d["bytes"])
else:
    import bpy, numpy as np
    a = sys.argv[sys.argv.index("--") + 1:]; glb, o = a[0], a[1]
    spec = json.load(open(a[a.index("--spec") + 1])) if "--spec" in a else {}
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=glb)
    pts = []; t = 0; names = []
    for ob in bpy.context.scene.objects:
        if ob.type == "MESH":
            names.append(ob.name); me = ob.data; me.calc_loop_triangles(); t += len(me.loop_triangles)
            pts += [tuple(ob.matrix_world @ v.co) for v in me.vertices]
    P = np.array(pts); mn, mx = P.min(0), P.max(0)
    to_g = lambda p: (p[0], p[2], -p[1])
    pv = {}
    for ob in bpy.context.scene.objects:
        if ob.name.startswith(("Pivot_",)): pv[ob.name] = [round(c, 4) for c in to_g(ob.matrix_world.translation)]
    res = {"blender_import_tris": t, "bounds_blender_min": [round(float(x), 4) for x in mn], "bounds_blender_max": [round(float(x), 4) for x in mx],
           "bounds_gltf_size_xyz": [round(float(mx[0] - mn[0]), 4), round(float(mx[2] - mn[2]), 4), round(float(mx[1] - mn[1]), 4)],
           "bounds_gltf_min": [round(float(x), 4) for x in to_g(mn)] , "pivots_gltf": pv, "mesh_objects": len(names)}
    if spec.get("pivots"):
        res["pivot_delta_vs_spec_mm"] = {k: round(1000 * max(abs(pv[k][i] - spec["pivots"][k][i]) for i in range(3)), 2) for k in spec["pivots"] if k in pv}
        res["pivots_missing"] = [k for k in spec["pivots"] if k not in pv]
    json.dump(res, open(o, "w"), indent=1); print(json.dumps(res, indent=1))

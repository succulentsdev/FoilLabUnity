# Hull-only GLB export per ArtSource/blend/README.md master contract.
# blender -b ArtSource/blend/corsair-f27/F27_master.blend --python export_glb.py -- <out.glb> [--full] [--tri-budget N]
# Default: EXPORT_HULL + PIVOTS only (Unity class bake owns animated spars/sails),
# decimated on this in-memory export copy to the tri budget (master untouched).
# --full: whole scene (studio/reference only, never register; no decimation).
import bpy, sys
args = sys.argv[sys.argv.index("--") + 1:]
out = args[0]
full = "--full" in args
tri_budget = 50000
if "--tri-budget" in args:
    tri_budget = int(args[args.index("--tri-budget") + 1])

# Small hardware keeps topology; large shells/nets/grommet fields absorb collapse.
PROTECT_TOKENS = ("tiller", "furler", "winch", "cleat", "clutch", "hinge",
                  "chainplate", "traveler", "step_casting", "fairlead", "decal")

def tris(ob):
    return sum(max(1, len(p.vertices) - 2) for p in ob.data.polygons) if ob.type == 'MESH' else 0

def decimate_to_budget(objects, budget):
    meshes = [o for o in objects if o.type == 'MESH']
    total = sum(tris(o) for o in meshes)
    print(f"DECIMATE tris_in={total} budget={budget}")
    if budget <= 0 or total <= budget:
        return total
    protected = [o for o in meshes if tris(o) < 500 or
                 any(t in o.name.lower() for t in PROTECT_TOKENS)]
    targets = [o for o in meshes if o not in protected]
    protected_tris = sum(tris(o) for o in protected)
    for attempt in range(4):
        target_tris = sum(tris(o) for o in targets)
        total = protected_tris + target_tris
        if total <= budget or target_tris == 0:
            break
        ratio = max(0.02, min(0.98, (budget - protected_tris) / float(target_tris)))
        print(f"DECIMATE attempt={attempt} ratio={ratio:.4f} protected={protected_tris} targets={target_tris}")
        for ob in targets:
            if tris(ob) < 200:
                continue
            bpy.ops.object.select_all(action='DESELECT')
            ob.select_set(True)
            bpy.context.view_layer.objects.active = ob
            try:
                mod = ob.modifiers.new("ExportDecimate", "DECIMATE")
                mod.decimate_type = "COLLAPSE"
                mod.ratio = ratio
                mod.use_collapse_triangulate = True
                bpy.ops.object.modifier_apply(modifier=mod.name)
            except Exception as exc:
                print(f"decimate skipped on {ob.name}: {exc}")
    total = sum(tris(o) for o in meshes)
    print(f"DECIMATE tris_out={total} budget={budget} protected={[o.name for o in protected]}")
    if total > budget:
        raise SystemExit(f"decimation failed: {total} tris > budget {budget}")
    return total

if full:
    selected = list(bpy.data.objects)
else:
    keep = set()
    for cname in ("EXPORT_HULL", "PIVOTS"):
        col = bpy.data.collections.get(cname)
        if col is None:
            raise SystemExit(f"missing collection {cname}; run fix_integrator_2026_12_15.py first")
        keep.update(o.name for o in col.objects)
    for o in bpy.data.objects:
        if o.name in keep:
            p = o.parent
            while p:
                keep.add(p.name); p = p.parent
    rig_leaks = sorted(n for n in keep if n in
                       {"Mast", "Boom", "MainSail", "Jib", "Screecher",
                        "Rigging_Standing", "Rigging_ScreecherStay"})
    if rig_leaks:
        raise SystemExit(f"rig objects in hull-only export set: {rig_leaks}")
    selected = [o for o in bpy.data.objects if o.name in keep]
    decimate_to_budget(selected, tri_budget)
bpy.ops.object.select_all(action='DESELECT')
for o in selected:
    o.select_set(True)
bpy.context.view_layer.objects.active = selected[0] if selected else None
print("EXPORTING", len(selected), "objects:", sorted(o.name for o in selected))
bpy.ops.export_scene.gltf(
    filepath=out, export_format="GLB", use_selection=True,
    export_yup=True, export_apply=True, export_normals=True,
    export_texcoords=True, export_materials="EXPORT", export_extras=True,
    export_cameras=False, export_lights=False, export_animations=False,
    export_draco_mesh_compression_enable=True)
print("WROTE", out)

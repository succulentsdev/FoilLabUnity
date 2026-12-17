# Hobie 16 corner castings (L shaped): mirror each fore-aft about its pylon axis.
# Rear castings' arms must point across the boat and FORWARD; front castings' across and BACKWARD (were the opposite).
# Run: blender -b H16_master.blend --python this.py -- out.blend [out.glb]
import bpy, bmesh, sys
FRONT_X, REAR_X = 0.49, -1.52
ob = bpy.data.objects["Frame"]
bm = bmesh.new(); bm.from_mesh(ob.data)
seen, isl = set(), []
for f0 in bm.faces:
    if f0.index in seen: continue
    st, fs = [f0], []; seen.add(f0.index)
    while st:
        c = st.pop(); fs.append(c)
        for e in c.edges:
            for n in e.link_faces:
                if n.index not in seen: seen.add(n.index); st.append(n)
    isl.append(fs)
done = 0
for fs in isl:
    if {f.material_index for f in fs} != {1}: continue
    vs = {v for f in fs for v in f.verts}
    if len(vs) <= 200: continue
    cx = sum(v.co.x for v in vs) / len(vs)
    bx = FRONT_X if cx > -0.5 else REAR_X
    for v in vs: v.co.x = 2 * bx - v.co.x
    bmesh.ops.reverse_faces(bm, faces=fs)
    done += 1
print("castings mirrored", done)
assert done == 4
bm.to_mesh(ob.data); bm.free(); ob.data.update()
a = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.save_as_mainfile(filepath=a[0])
if len(a) > 1:
    RIG = {"Boom", "JibSail", "MainSail", "Mast", "Rigging"}
    for o in bpy.data.objects: o.select_set(o.name not in RIG)
    bpy.data.objects["Hull"]["boatSpec"] = '{"name": "Hobie 16", "slug": "hobie-16", "classId": "hobie16", "type": "catamaran", "loa": 5.04, "beam": 2.41, "waterlineOffsetY": 0.245}'
    bpy.ops.export_scene.gltf(filepath=a[1], export_format="GLB", use_selection=True, export_extras=True,
                              export_draco_mesh_compression_enable=True, export_image_format="AUTO", export_apply=True)

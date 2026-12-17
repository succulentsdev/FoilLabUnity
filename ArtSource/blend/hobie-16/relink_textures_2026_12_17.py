# Relink H16_master's images to ArtSource/blend/hobie-16/textures (and textures/pbr, pulled out of the 1bdee8a GLB).
# They pointed into %TEMP% build folders; once those were cleaned, GLB re-exports silently dropped every texture
# (hull livery decals included). Run: blender -b H16_master.blend --python this.py -- [out.glb]
import bpy, os, sys
here = os.path.dirname(bpy.data.filepath)
for im in bpy.data.images:
    name = os.path.basename(bpy.path.abspath(im.filepath).replace("\\", "/"))
    for sub in ("textures", "textures/pbr"):
        p = os.path.join(here, sub, name)
        if os.path.exists(p):
            im.filepath = bpy.path.relpath(p); im.reload(); break
    print("IMG", im.name, im.filepath, im.size[:])
bpy.ops.wm.save_mainfile()
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if argv:   # the shipped GLB: everything but the rig and sails (Unity builds its own), custom properties as extras
    RIG = {"Boom", "JibSail", "MainSail", "Mast", "Rigging"}
    for o in bpy.data.objects: o.select_set(o.name not in RIG)
    bpy.data.objects["Hull"]["boatSpec"] = '{"name": "Hobie 16", "slug": "hobie-16", "classId": "hobie16", "type": "catamaran", "loa": 5.04, "beam": 2.41, "waterlineOffsetY": 0.245}'   # as Tools/BoatPipeline export_boat.py stamps it
    bpy.ops.export_scene.gltf(filepath=argv[0], export_format="GLB", use_selection=True, export_extras=True,
                              export_draco_mesh_compression_enable=True, export_image_format="AUTO", export_apply=True)

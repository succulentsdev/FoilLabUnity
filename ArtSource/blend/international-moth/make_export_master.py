"""Derive the temporary export blend: the master minus every object the old hull-only export stripped (rig-classified) EXCEPT the Glb* rig nodes and
pivots, so Tools/BoatPipeline export can run with --no-hull-only and ship the rig as Glb* nodes only.
  blender --background <master> --python make_export_master.py -- <out.blend>"""
import bpy, sys, importlib.util
sp = importlib.util.spec_from_file_location("inspect_model", "C:/Users/Grant/Desktop/FoilLabUnity/FoilLab-hdrp/Tools/BoatPipeline/blender/inspect_model.py")
im = importlib.util.module_from_spec(sp); sp.loader.exec_module(im)
out = sys.argv[sys.argv.index("--") + 1]
gone = []
for o in list(bpy.data.objects):
    if o.name.startswith(("Glb", "Pivot_")) or o.name == "InternationalMoth": continue
    if o.type == "MESH" and im.classify_object(o) == "rig":
        gone.append(o.name); bpy.data.objects.remove(o, do_unlink=True)
print("REMOVED", len(gone), gone)
bpy.ops.wm.save_as_mainfile(filepath=out, compress=True)

"""Boom-swing test of the GLB rig nodes. GLB_RIG=1 blender --background <blend> --python rig_swing_views.py -- <blend> <abs outdir> [--samples 48]
Draws only the Glb* nodes (they hang off Pivot_Mast / Pivot_Boom), yaws Pivot_Boom about its vertical axis (Unity: local +Y) by -30, 0, +30 deg and
mirrors GlbMainsail in Y (= Unity localScale.z = -1) for the port case. Blender -Y = glTF +Z = starboard, so yaw -30 swings the boom to starboard."""
import bpy, os, sys, math, importlib.util
os.environ["GLB_RIG"] = "1"
here = os.path.dirname(os.path.abspath(__file__))
sp = importlib.util.spec_from_file_location("rv", os.path.join(here, "render_views.py")); rv = importlib.util.module_from_spec(sp); sp.loader.exec_module(rv)
a = sys.argv[sys.argv.index("--") + 1:]; out = os.path.abspath(a[1]); os.makedirs(out, exist_ok=True)
samples = int(a[a.index("--samples") + 1]) if "--samples" in a else 48
sc = bpy.context.scene
rv.set_visibility(); rv.build_studio(sc); rv.configure_render(sc, {"samples": samples, "cpu": False})
pb = bpy.data.objects["Pivot_Boom"]; sail = bpy.data.objects["GlbMainsail"]
assert abs(pb.rotation_euler.z) < 1e-6
CASES = (("swing_stbd_30_unmirrored", -30.0, 1.0), ("swing_rest_0", 0.0, 1.0), ("swing_port_30_mirrored", 30.0, -1.0), ("swing_port_30_NOT_mirrored_WRONG", 30.0, 1.0))
views = {"top": dict(kind="ORTHO", loc=(0.0, 0.0, 40.0), target=(0.0, 0.0, 0.0), width=6.8, up=(0, 1, 0)) if False else rv.VIEWS["02_top"],
         "hero": rv.VIEWS["05_hero"], "stern": rv.VIEWS["04_stern"]}
for cname, yaw, sy in CASES:
    pb.rotation_euler = (0, 0, math.radians(yaw)); sail.scale = (1, sy, 1); bpy.context.view_layer.update()
    for vn, v in views.items():
        if cname.endswith("WRONG") and vn != "top": continue
        cam = rv.make_camera(vn, v); sc.camera = cam
        sc.render.filepath = os.path.join(out, "%s_%s.png" % (cname, vn)); bpy.ops.render.render(write_still=True); print("WROTE", sc.render.filepath)
        bpy.data.objects.remove(cam, do_unlink=True)

"""QA close-up renders (perspective, boat frame, metres). Same studio as render_views.py.
  blender --background <blend> --python detail_views.py -- <blend> <absolute outdir> [--views d01,d02] [--samples 48]"""
import bpy, sys, os, importlib.util
from mathutils import Vector
spec = importlib.util.spec_from_file_location("rv", os.path.join(os.path.dirname(os.path.abspath(__file__)), "render_views.py"))
rv = importlib.util.module_from_spec(spec); spec.loader.exec_module(rv)
DETAILS = {
    "d01_sail_window":  dict(kind="PERSP", loc=(-3.4, -3.6, 2.4), target=(-0.3, 0.0, 2.0), lens=40.0),
    "d02_gantry_rudder": dict(kind="PERSP", loc=(-3.9, -1.6, 0.55), target=(-1.95, 0.0, 0.1), lens=50.0),
    "d03_bow_wand":     dict(kind="PERSP", loc=(3.6, -2.0, 0.7), target=(1.9, 0.0, 0.1), lens=50.0),
    "d04_wing_tramp":   dict(kind="PERSP", loc=(-0.2, -3.2, 2.4), target=(-0.9, -0.55, 0.8), lens=45.0),
    "d05_cockpit_deck": dict(kind="PERSP", loc=(0.4, -0.9, 1.25), target=(-0.2, 0.0, 0.36), lens=45.0),
    "d06_hounds_mast":  dict(kind="PERSP", loc=(1.8, -2.2, 5.5), target=(0.45, 0.0, 5.3), lens=50.0),
    "d07_main_foil":    dict(kind="PERSP", loc=(1.5, -1.3, -0.75), target=(0.25, 0.0, -1.05), lens=50.0),
    "d09_transom":      dict(kind="PERSP", loc=(-3.3, -1.5, 0.75), target=(-1.75, 0.0, 0.15), lens=50.0),
    "d10_tramp_closeup": dict(kind="PERSP", loc=(-0.78, -0.55, 1.55), target=(-0.85, -0.55, 0.75), lens=50.0),
    "d08_wing_tip":     dict(kind="PERSP", loc=(-2.6, -2.5, 1.6), target=(-1.0, -1.05, 1.1), lens=50.0),
}
def main():
    a = sys.argv[sys.argv.index("--") + 1:]
    out = os.path.abspath(a[1]); os.makedirs(out, exist_ok=True)
    only = a[a.index("--views") + 1].split(",") if "--views" in a else None
    samples = int(a[a.index("--samples") + 1]) if "--samples" in a else 48
    sc = bpy.context.scene
    rv.set_visibility(); rv.build_studio(sc); rv.configure_render(sc, {"samples": samples, "cpu": False})
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    for name, v in DETAILS.items():
        if only and not any(name.startswith(p) for p in only): continue
        cam = rv.make_camera(name, v); sc.camera = cam
        sc.render.filepath = os.path.join(out, name + ".png"); bpy.ops.render.render(write_still=True); print("WROTE", sc.render.filepath)
        bpy.data.objects.remove(cam, do_unlink=True)
if __name__ == "__main__": main()

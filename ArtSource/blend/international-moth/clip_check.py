"""Highlight-clipping check. blender --background <blend> --python clip_check.py -- <png dir> <out.json> <view names...>
Renders a flat Workbench object-ID mask with the same camera as each render (foil group, hull) and reports the share of
masked pixels whose 8-bit value is >= 254 in all channels (blown white)."""
import bpy, sys, os, json, importlib.util, numpy as np
here = os.path.dirname(os.path.abspath(__file__))
def load(n):
    sp = importlib.util.spec_from_file_location(n, os.path.join(here, n + ".py")); m = importlib.util.module_from_spec(sp); sp.loader.exec_module(m); return m
rv = load("render_views"); dv = load("detail_views")
a = sys.argv[sys.argv.index("--") + 1:]; pngdir, out = os.path.abspath(a[0]), a[1]; names = a[2:]
FOIL = ["Foil_Main", "Foil_Flap_Main", "Foil_Rudder", "Foil_Flap_Rudder", "Daggerboard", "Rudder"]
GROUPS = {"foil": FOIL, "hull": ["Hull"]}
sc = bpy.context.scene; rv.set_visibility()
allv = dict(rv.VIEWS); allv.update(dv.DETAILS)
for o in bpy.data.objects:
    if o.type == "LIGHT": o.hide_render = True
sc.render.engine = "BLENDER_WORKBENCH"; sc.render.resolution_x, sc.render.resolution_y = 1920, 1080
sc.display.shading.light = "FLAT"; sc.display.shading.color_type = "OBJECT"; sc.display.render_aa = "OFF"
sc.view_settings.view_transform = "Standard"; sc.render.film_transparent = False
w = bpy.data.worlds.new("mask"); w.color = (0, 0, 0); sc.world = w
from PIL import Image
res = {}
for name in names:
    v = allv[name]
    res[name] = {}
    for g, objs in GROUPS.items():
        for o in bpy.data.objects:
            if o.type == "MESH": o.color = (1, 1, 1, 1) if o.name in objs else (0, 0, 0, 1)
        cam = rv.make_camera(name, v); sc.camera = cam
        if name.startswith("d"): sc.render.resolution_x, sc.render.resolution_y = 1600, 900
        else: sc.render.resolution_x, sc.render.resolution_y = 1920, 1080
        mp = os.path.join(os.environ.get("TEMP", "."), "mask_%s_%s.png" % (name, g)); sc.render.filepath = mp
        bpy.ops.render.render(write_still=True); bpy.data.objects.remove(cam, do_unlink=True)
        mask = np.array(Image.open(mp).convert("L")) > 127
        pp = os.path.join(pngdir, ("detail/" if name.startswith("d") else "") + name + ".png")
        img = np.array(Image.open(pp).convert("RGB"))
        if img.shape[:2] != mask.shape: res[name][g] = "size mismatch"; continue
        n = int(mask.sum()); clip = int((mask & (img >= 254).all(-1)).sum())
        res[name][g] = {"pixels": n, "clipped": clip, "pct": round(100.0 * clip / max(n, 1), 3), "mean_lum": round(float(img[mask].mean()), 1) if n else None}
        print("CLIP", name, g, res[name][g])
json.dump(res, open(out, "w"), indent=1)

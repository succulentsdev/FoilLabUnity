"""Stage 3a (Blender python): EXR -> npy (H,W,4 float32, top row first). Usage: -- first last"""
import bpy, sys, os, numpy as np
OUT = r"D:\FoilLabHullRollBake"
a = sys.argv[sys.argv.index("--") + 1:]
for f in ([int(x) for x in os.environ['FRAMES'].split(',')] if os.environ.get('FRAMES') else range(int(a[0]), int(a[1]) + 1)):
    for n in ("right", "left", "top", "bottom", "back", "front"):
        p = os.path.join(OUT, "render", f"f{f:02d}_{n}.exr")
        if not os.path.exists(p): continue
        im = bpy.data.images.load(p); im.colorspace_settings.name = "Non-Color"
        w, h = im.size
        px = np.array(im.pixels[:], np.float32).reshape(h, w, 4)[::-1]
        np.save(os.path.join(OUT, "render", f"f{f:02d}_{n}.npy"), px)
        bpy.data.images.remove(im)

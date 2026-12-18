"""Water-level check renders: Astra's structures + cda-waterfront glbs. blender -b --python render_views.py -- <outdir>"""
import bpy, sys, os, glob
sys.path.insert(0, os.environ.get("RENDER_LIB", os.path.dirname(os.path.abspath(__file__))))
from render_lib import *
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=os.path.join(ROOT, "Assets/StreamingAssets/landmarks/cda-astra/cda-astra-structures.glb"))
for f in glob.glob(os.path.join(ROOT, "Assets/StreamingAssets/landmarks/cda-waterfront/*.glb")): bpy.ops.import_scene.gltf(filepath=f)
setup_world(); water(900, 100)
views = {"boardwalk_300m": ((900, -150), (1040, 120, 12)), "boardwalk_close": ((1000, -40), (1040, 60, 6)), "city_beach_200m": ((760, 20), (760, 235, 6)), "ip_beach_250m": ((900, 60), (880, 215, 6))}
out = sys.argv[sys.argv.index("--") + 1]
for k, (f, t) in views.items():
    for o in list(bpy.data.objects):
        if o.type == "CAMERA": bpy.data.objects.remove(o)
    cam(f, t, lens=40 if "close" not in k else 28); render(os.path.join(out, k + ".png"), "BLENDER_WORKBENCH")

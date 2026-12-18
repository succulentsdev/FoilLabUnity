"""blender -b cougar_bay_master.blend --python render_cougar.py -- <outdir>: quick look renders (water plane, sun, sky)."""
import bpy, json, math, os, sys
from mathutils import Vector
out = sys.argv[sys.argv.index("--") + 1]; os.makedirs(out, exist_ok=True)
HERE = os.path.dirname(os.path.abspath(__file__)); D = json.load(open(os.path.join(HERE, "data", "cougar.json")))
sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = 24; sc.cycles.use_denoising = True
sc.render.resolution_x, sc.render.resolution_y = 1500, 700
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.45, 0.6, 0.85, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 1.0
bpy.ops.mesh.primitive_plane_add(size=6000, location=(-2900, -1000, 0)); wp = bpy.context.object
m = bpy.data.materials.new("water"); m.use_nodes = True; bs = m.node_tree.nodes["Principled BSDF"]; bs.inputs["Base Color"].default_value = (0.03, 0.06, 0.09, 1); bs.inputs["Roughness"].default_value = 0.05
wp.data.materials.append(m)
bpy.ops.object.light_add(type='SUN', rotation=(math.radians(50), 0, math.radians(140))); bpy.context.object.data.energy = 4
V = {"channel": ((-2905, -1035, 1.6), (-2985, -1150, 1.0)), "lagoon": ((-2840, -910, 2.0), (-2990, -1060, 0.5)), "pilings": ((-2690, -860, 1.8), (-2800, -700, 1.5)),
     "overview": ((-2600, -1250, 90), (-2900, -950, 0))}
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.lens = 24; cam.data.clip_end = 8000
for k, (p, t) in V.items():
    if len(sys.argv) > sys.argv.index("--") + 2 and k not in sys.argv[sys.argv.index("--") + 2:]: continue
    cam.location = p; cam.rotation_euler = (Vector(t) - Vector(p)).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(out, k + ".png"); bpy.ops.render.render(write_still=True); print("RENDERED", k)

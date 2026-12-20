"""NCM pass (both bakes): camera-space normal + clear-water mask, one render per frame (no lights, geometry identical to the RLT/BBF renders).
Reads mesh_ncm/fNN.npz (v, f, aer) and writes render/fNN_ncm.exr + fNN_ncm.npy (H,W,4 float32, top row first, premultiplied by alpha).
  D:\\Blender\\blender.exe --background --python render_ncm.py -- spray|hull first last samples res      (env FRAMES=a,b,c overrides first/last)
Emission-only material: R,G = camera-space normal x (screen right), y (screen up) * 0.5 + 0.5; B = 1 - aeration (vertex attribute 'aer'); film alpha = coverage.
Resumes: skips frames whose npy exists (use ncm_retry.sh for CUDA crashes).
"""
import bpy, sys, os, numpy as np
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
OUT = {"spray": r"D:\FoilLabSprayBake", "hull": r"D:\FoilLabHullRollBake"}[a[0]]
f0, f1, SAMPLES, RES = int(a[1]), int(a[2]), int(a[3]), int(a[4])
L = 0.40
os.makedirs(os.path.join(OUT, "render"), exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = "CYCLES"
cy = sc.cycles
cy.samples = SAMPLES; cy.use_denoising = False
cy.max_bounces = 0; cy.transparent_max_bounces = 0
prefs = bpy.context.preferences.addons["cycles"].preferences
for t in ("OPTIX", "CUDA"):
    try:
        prefs.compute_device_type = t; prefs.get_devices(); break
    except Exception: pass
for d in prefs.devices: d.use = d.type != "CPU"
cy.device = "GPU"
sc.render.resolution_x = sc.render.resolution_y = RES
sc.render.resolution_percentage = 100
sc.render.film_transparent = True
sc.render.image_settings.file_format = "OPEN_EXR"
sc.render.image_settings.color_depth = "32"
sc.render.image_settings.color_mode = "RGBA"
sc.view_settings.view_transform = "Raw"; sc.view_settings.look = "None"
sc.display_settings.display_device = "sRGB"
sc.world = bpy.data.worlds.new("w"); sc.world.use_nodes = True
sc.world.node_tree.nodes["Background"].inputs[1].default_value = 0

cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam)
cam.data.type = "ORTHO"; cam.data.ortho_scale = L
cam.location = (0, -1, 0); cam.rotation_euler = (1.5707963, 0, 0)
sc.camera = cam

mat = bpy.data.materials.new("ncm"); mat.use_nodes = True
nt = mat.node_tree; nt.nodes.clear()
out = nt.nodes.new("ShaderNodeOutputMaterial"); em = nt.nodes.new("ShaderNodeEmission"); em.inputs["Strength"].default_value = 1.0
geo = nt.nodes.new("ShaderNodeNewGeometry")
vt = nt.nodes.new("ShaderNodeVectorTransform"); vt.vector_type = "NORMAL"; vt.convert_from = "WORLD"; vt.convert_to = "CAMERA"
sep = nt.nodes.new("ShaderNodeSeparateXYZ")
nt.links.new(geo.outputs["Normal"], vt.inputs["Vector"]); nt.links.new(vt.outputs[0], sep.inputs[0])
def enc(src):
    m = nt.nodes.new("ShaderNodeMath"); m.operation = "MULTIPLY_ADD"; m.inputs[1].default_value = 0.5; m.inputs[2].default_value = 0.5
    nt.links.new(src, m.inputs[0]); return m.outputs[0]
at = nt.nodes.new("ShaderNodeAttribute"); at.attribute_type = "GEOMETRY"; at.attribute_name = "aer"
inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0; inv.use_clamp = True
nt.links.new(at.outputs["Fac"], inv.inputs[1])
cx = nt.nodes.new("ShaderNodeCombineXYZ")
nt.links.new(enc(sep.outputs["X"]), cx.inputs["X"]); nt.links.new(enc(sep.outputs["Y"]), cx.inputs["Y"]); nt.links.new(inv.outputs[0], cx.inputs["Z"])
nt.links.new(cx.outputs[0], em.inputs["Color"]); nt.links.new(em.outputs[0], out.inputs["Surface"])

FR = [int(x) for x in os.environ["FRAMES"].split(",")] if os.environ.get("FRAMES") else range(f0, f1 + 1)
for f in FR:
    npy = os.path.join(OUT, "render", f"f{f:02d}_ncm.npy")
    if os.path.exists(npy): continue
    mp = os.path.join(OUT, "mesh_ncm", f"f{f:02d}.npz")
    obj = None
    if os.path.exists(mp):
        d = np.load(mp)
        v, fc, ae = d["v"], d["f"], d["aer"].astype(np.float32)
        me = bpy.data.meshes.new("m")
        me.vertices.add(len(v)); me.vertices.foreach_set("co", v.ravel())
        me.loops.add(len(fc) * 3); me.loops.foreach_set("vertex_index", fc.ravel())
        me.polygons.add(len(fc)); me.polygons.foreach_set("loop_start", np.arange(0, len(fc) * 3, 3, dtype=np.int32))
        me.polygons.foreach_set("loop_total", np.full(len(fc), 3, np.int32)); me.polygons.foreach_set("use_smooth", np.ones(len(fc), bool))
        me.update(); me.validate()
        att = me.attributes.new("aer", "FLOAT", "POINT"); att.data.foreach_set("value", ae)
        obj = bpy.data.objects.new("clump", me); sc.collection.objects.link(obj); obj.data.materials.append(mat)
    sc.render.filepath = os.path.join(OUT, "render", f"f{f:02d}_ncm.exr")
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(sc.render.filepath); im.colorspace_settings.name = "Non-Color"
    w, h = im.size
    px = np.array(im.pixels[:], np.float32).reshape(h, w, 4)[::-1]
    np.save(npy, px); bpy.data.images.remove(im)
    if obj is not None:
        bpy.data.objects.remove(obj); bpy.data.meshes.remove(me)
    print("rendered ncm frame", f, flush=True)

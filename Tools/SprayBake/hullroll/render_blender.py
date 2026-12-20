"""Stage 2: render each frame mesh under six sun directions (EXR, linear, transparent bg).
D:\\Blender\\blender.exe --background --python render_blender.py -- first last samples res [light,light]
"""
import bpy, sys, os, numpy as np
from mathutils import Vector

OUT = r"D:\FoilLabHullRollBake"
L = 0.40
a = sys.argv[sys.argv.index("--") + 1:]
f0, f1 = int(a[0]), int(a[1]); SAMPLES = int(a[2]); RES = int(a[3])
only = a[4].split(",") if len(a) > 4 else None
os.makedirs(os.path.join(OUT, "render"), exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = "CYCLES"
cy = sc.cycles
cy.samples = SAMPLES; cy.use_denoising = True; cy.denoiser = "OPENIMAGEDENOISE"
cy.max_bounces = 10; cy.diffuse_bounces = 6; cy.transmission_bounces = 8; cy.volume_bounces = 4
cy.sample_clamp_indirect = 20
prefs = bpy.context.preferences.addons["cycles"].preferences
for t in ("OPTIX", "CUDA"):
    try:
        prefs.compute_device_type = t; prefs.get_devices(); break
    except Exception: pass
for d in prefs.devices: d.use = d.type != "CPU"
cy.device = "GPU"
sc.render.resolution_x = sc.render.resolution_y = RES
sc.render.film_transparent = True
sc.render.image_settings.file_format = "OPEN_EXR"
sc.render.image_settings.color_depth = "16"
sc.render.image_settings.color_mode = "RGBA"
sc.view_settings.view_transform = "Raw"; sc.view_settings.look = "None"
sc.world = bpy.data.worlds.new("w"); sc.world.use_nodes = True
sc.world.node_tree.nodes["Background"].inputs[0].default_value = (0, 0, 0, 1)
sc.world.node_tree.nodes["Background"].inputs[1].default_value = 0

cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam)
cam.data.type = "ORTHO"; cam.data.ortho_scale = L
cam.location = (0, -1, 0); cam.rotation_euler = (1.5707963, 0, 0)
sc.camera = cam

# foam material: white, rough, translucent (SSS) with bubble bump and crevice darkening
mat = bpy.data.materials.new("foam"); mat.use_nodes = True
nt = mat.node_tree; nt.nodes.clear()
out = nt.nodes.new("ShaderNodeOutputMaterial"); bs = nt.nodes.new("ShaderNodeBsdfPrincipled")
bs.inputs["Roughness"].default_value = 0.5
bs.inputs["Subsurface Weight"].default_value = 0.85
bs.inputs["Subsurface Radius"].default_value = (0.012, 0.012, 0.012)
bs.inputs["Subsurface Scale"].default_value = 1.0
bs.inputs["Specular IOR Level"].default_value = 0.35
tc = nt.nodes.new("ShaderNodeTexCoord")
vo = nt.nodes.new("ShaderNodeTexVoronoi"); vo.voronoi_dimensions = "3D"; vo.feature = "F1"; vo.inputs["Scale"].default_value = 520
vo2 = nt.nodes.new("ShaderNodeTexVoronoi"); vo2.voronoi_dimensions = "3D"; vo2.feature = "F1"; vo2.inputs["Scale"].default_value = 1400
add = nt.nodes.new("ShaderNodeMath"); add.operation = "ADD"
nt.links.new(tc.outputs["Object"], vo.inputs["Vector"]); nt.links.new(tc.outputs["Object"], vo2.inputs["Vector"])
m2 = nt.nodes.new("ShaderNodeMath"); m2.operation = "MULTIPLY"; m2.inputs[1].default_value = 0.45
nt.links.new(vo.outputs["Distance"], add.inputs[0]); nt.links.new(vo2.outputs["Distance"], m2.inputs[0]); nt.links.new(m2.outputs[0], add.inputs[1])
bump = nt.nodes.new("ShaderNodeBump"); bump.inputs["Strength"].default_value = 0.55; bump.inputs["Distance"].default_value = 0.002
nt.links.new(add.outputs[0], bump.inputs["Height"]); nt.links.new(bump.outputs["Normal"], bs.inputs["Normal"])
cr = nt.nodes.new("ShaderNodeMapRange"); cr.inputs[1].default_value = 0.1; cr.inputs[2].default_value = 0.6; cr.inputs[3].default_value = 0.78; cr.inputs[4].default_value = 1.0
nt.links.new(vo.outputs["Distance"], cr.inputs[0])
mix = nt.nodes.new("ShaderNodeMix"); mix.data_type = "RGBA"; mix.blend_type = "MULTIPLY"; mix.inputs[0].default_value = 1
nt.links.new(cr.outputs[0], mix.inputs[6]); mix.inputs[7].default_value = (0.93, 0.95, 0.96, 1)
nt.links.new(mix.outputs[2], bs.inputs["Base Color"])
nt.links.new(bs.outputs[0], out.inputs["Surface"])

DIRS = {  # direction the light TRAVELS
    "right": (-1, 0, 0), "left": (1, 0, 0), "top": (0, 0, -1), "bottom": (0, 0, 1),
    "back": (0, -1, 0),  # light behind the clump (+Y) shining toward the camera (transmission)
    "front": (0, 1, 0),  # light at the camera
}
sun = bpy.data.lights.new("sun", "SUN"); sun.energy = 3.0; sun.angle = 0.06
so = bpy.data.objects.new("sun", sun); sc.collection.objects.link(so)

FR = [int(x) for x in os.environ['FRAMES'].split(',')] if os.environ.get('FRAMES') else range(f0, f1 + 1)
for f in FR:
    mp = os.path.join(OUT, "mesh", f"f{f:02d}.npz")
    obj = None
    if os.path.exists(mp):
        d = np.load(mp)
        me = bpy.data.meshes.new("m")
        v, fc = d["v"], d["f"]
        me.vertices.add(len(v)); me.vertices.foreach_set("co", v.ravel())
        me.loops.add(len(fc) * 3); me.loops.foreach_set("vertex_index", fc.ravel())
        me.polygons.add(len(fc)); me.polygons.foreach_set("loop_start", np.arange(0, len(fc) * 3, 3, dtype=np.int32))
        me.polygons.foreach_set("loop_total", np.full(len(fc), 3, np.int32)); me.polygons.foreach_set("use_smooth", np.ones(len(fc), bool))
        me.update(); me.validate()
        obj = bpy.data.objects.new("clump", me); sc.collection.objects.link(obj); obj.data.materials.append(mat)
    for name, dv in DIRS.items():
        if only and name not in only: continue
        so.rotation_euler = Vector(dv).to_track_quat("-Z", "Y" if abs(dv[1]) < .5 else "X").to_euler()
        sc.render.filepath = os.path.join(OUT, "render", f"f{f:02d}_{name}.exr")
        if os.path.exists(sc.render.filepath) and os.path.getsize(sc.render.filepath) > 1000: continue   # resume after a crash
        bpy.ops.render.render(write_still=True)
    if obj is not None:
        bpy.data.objects.remove(obj); bpy.data.meshes.remove(me)
    print("rendered frame", f, flush=True)

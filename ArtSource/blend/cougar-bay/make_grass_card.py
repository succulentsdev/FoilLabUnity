"""Blender (background): renders Grant's Grass+Set.blend clump into a seamless cut-out strip, cda-nic-west/textures/grass_wall.png
(6 m wide x 2.6 m tall, RGBA), the texture of the Cougar Bay reed-bed walls behind the real grass clumps.
  D:/Blender/blender.exe -b --python make_grass_card.py"""
import bpy, math, os, random
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
SRC = os.path.abspath(os.path.join(ROOT, "..", "ArtSource", "VenueProps", "Grass+Set.blend"))
TEX = os.path.join(HERE, "..", "cda-nic-west", "textures")
W, HT = 6.0, 2.6
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
with bpy.data.libraries.load(SRC, link=False) as (s, d): d.objects = ["Grass_Pampas"]
g = d.objects[0]; bpy.context.scene.collection.objects.link(g)
me = g.data.copy(); me.transform(g.matrix_world); bpy.data.objects.remove(g)
zs = [v.co.z for v in me.vertices]; z0 = min(zs); H = max(zs) - z0
cx = sum(v.co.x for v in me.vertices) / len(zs); cy = sum(v.co.y for v in me.vertices) / len(zs)
for v in me.vertices: v.co = ((v.co.x - cx) / H, (v.co.y - cy) / H, (v.co.z - z0) / H)
uvl = me.uv_layers[0]
for p in me.polygons:
    for li in p.loop_indices: uvl.data[li].uv = (0.5, me.vertices[me.loops[li].vertex_index].co.z)
m = bpy.data.materials.new("g"); m.use_nodes = True; nt = m.node_tree; bs = nt.nodes["Principled BSDF"]
im = nt.nodes.new("ShaderNodeTexImage"); im.image = bpy.data.images.load(os.path.join(TEX, "grass_blade.png")); nt.links.new(im.outputs[0], bs.inputs["Base Color"])
bs.inputs["Roughness"].default_value = 0.8
me.materials.clear(); me.materials.append(m)
rng = random.Random(7); sc = bpy.context.scene
for k in range(16):
    x = (k + rng.uniform(-0.3, 0.3)) * W / 16; h = rng.uniform(1.8, 2.5); yaw = rng.random() * 6.283; y = rng.uniform(-1, 1)
    for dx in (-W, 0, W):   # wrap copies: the strip tiles seamlessly
        o = bpy.data.objects.new("c", me); sc.collection.objects.link(o)
        o.location = (x + dx, y, 0); o.rotation_euler = (0, 0, yaw); s_ = rng.uniform(0.9, 1.1); o.scale = (h * s_, h * s_, h)
    rng.seed(7 + k)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = W; cam.location = (W / 2, -20, HT / 2); cam.rotation_euler = (math.pi / 2, 0, 0)
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN')); sc.collection.objects.link(sun); sun.rotation_euler = (1.0, 0.2, 0.5); sun.data.energy = 3.5
sc.world = sc.world or bpy.data.worlds.new("w"); sc.world.use_nodes = True; sc.world.node_tree.nodes["Background"].inputs[1].default_value = 1.8
sc.render.engine = 'CYCLES'; sc.cycles.samples = 48; sc.render.film_transparent = True
sc.render.resolution_x = 1024; sc.render.resolution_y = int(1024 * HT / W); sc.render.image_settings.color_mode = 'RGBA'
sc.render.filepath = os.path.join(TEX, "grass_wall.png"); bpy.ops.render.render(write_still=True); print("CARD", sc.render.filepath)

import bpy, math, sys, os
from mathutils import Vector
S = os.environ.get("SAILOR_WORK", r"C:/FoilLabWork/sailor")
TAG = os.environ.get("TAG", "v1")
bpy.ops.wm.open_mainfile(filepath=S + "/sailor_build.blend")
sc = bpy.context.scene
for o in sc.objects:
    if o.name == "SailorHi": o.hide_render = True

def tex_mat(m, base, rough=None, nrm=None):
    m.use_nodes = True; nt = m.node_tree; bsdf = nt.nodes.get("Principled BSDF")
    if base is not None:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(base); nt.links.new(t.outputs[0], bsdf.inputs["Base Color"])
    if rough is not None: bsdf.inputs["Roughness"].default_value = rough
    return bsdf
g = bpy.data.materials["Sailor_Gear"]; tex_mat(g, S + "/atlas/T_Sailor_Gear_BaseColor.png", 0.6)
b = tex_mat(bpy.data.materials["Sailor_Body"], S + "/atlas/T_Sailor_Body_BaseColor.png", 0.65)
nt = bpy.data.materials["Sailor_Body"].node_tree
nm = nt.nodes.new("ShaderNodeNormalMap"); ti = nt.nodes.new("ShaderNodeTexImage"); ti.image = bpy.data.images.load(S + "/atlas/T_Sailor_Body_Normal.png"); ti.image.colorspace_settings.name = 'Non-Color'
nt.links.new(ti.outputs[0], nm.inputs["Color"]); nt.links.new(nm.outputs[0], b.inputs["Normal"])

try: sc.render.engine = 'BLENDER_EEVEE'
except TypeError: sc.render.engine = 'BLENDER_EEVEE_NEXT'
sc.render.resolution_x, sc.render.resolution_y = 600, 800
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.6, 0.68, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.9
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN')); sun.data.energy = 3.5
sun.rotation_euler = (math.radians(50), 0, math.radians(-35)); sc.collection.objects.link(sun)
cd = bpy.data.cameras.new("c"); cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam
cd.lens = 85
def shot(name, ang, center, dist, elev=5):
    a = math.radians(ang); e = math.radians(elev)
    cam.location = Vector(center) + Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e))) * dist
    d = Vector(center) - cam.location; cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = f"{S}/renders/{TAG}_{name}.png"; bpy.ops.render.render(write_still=True)
shot("front", 0, (0, 0, 0.95), 6.2); shot("q34", 35, (0, 0, 0.95), 6.2); shot("side", 90, (0, 0, 0.95), 6.2); shot("back", 180, (0, 0, 0.95), 6.2)
sc.render.resolution_x, sc.render.resolution_y = 600, 600
shot("head", 25, (0, -0.06, 1.63), 1.3, 8); shot("headside", 90, (0, -0.06, 1.63), 1.3, 4); shot("feet", 30, (0, -0.05, 0.1), 1.8, 15)

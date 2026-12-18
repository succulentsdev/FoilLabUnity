import bpy, math, sys
from mathutils import Vector
def B(ux,uz,y=0): return Vector((-ux,-uz,y))     # Unity world -> blender coords of the imported glbs
def setup_world(sun_az=200, sun_el=35):
    sc=bpy.context.scene
    w=bpy.data.worlds.new('w'); sc.world=w; w.use_nodes=True
    bg=w.node_tree.nodes['Background']; bg.inputs[0].default_value=(0.55,0.72,0.95,1); bg.inputs[1].default_value=1.0
    sd=bpy.data.lights.new('sun','SUN'); sd.energy=4; sd.angle=math.radians(1.5)
    so=bpy.data.objects.new('sun',sd); sc.collection.objects.link(so)
    so.rotation_euler=(math.radians(90-sun_el),0,math.radians(sun_az))
def water(cx,cz,size=6000):
    bpy.ops.mesh.primitive_plane_add(size=size,location=(-cx,-cz,0)); o=bpy.context.object
    m=bpy.data.materials.new('water'); m.use_nodes=True; m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value=(0.05,0.18,0.28,1)
    m.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value=0.15
    o.data.materials.append(m)
def cam(frm,to,lens=35,res=(1600,700),eye=1.5):
    sc=bpy.context.scene
    cd=bpy.data.cameras.new('c'); cd.lens=lens; cd.clip_end=8000
    co=bpy.data.objects.new('c',cd); sc.collection.objects.link(co); sc.camera=co
    co.location=B(frm[0],frm[1],eye)
    t=B(to[0],to[1],to[2] if len(to)>2 else 10)
    d=t-co.location; co.rotation_euler=d.to_track_quat('-Z','Y').to_euler()
    sc.render.resolution_x,sc.render.resolution_y=res
    return co
def render(path,engine='BLENDER_EEVEE'):
    sc=bpy.context.scene
    try: sc.render.engine=engine
    except Exception: sc.render.engine='BLENDER_WORKBENCH'
    sc.render.filepath=path; sc.render.image_settings.file_format='PNG'
    bpy.ops.render.render(write_still=True)

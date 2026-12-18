"""top-down ortho render. blender -b blend --python render_top.py -- out.png cx cz widthWebMetres [append.blend]"""
import bpy, sys, os, math
from mathutils import Vector
HERE=os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0,HERE)
from common import local_from_web
a=sys.argv[sys.argv.index("--")+1:]
out=a[0]; cx,cz,wid=float(a[1]),float(a[2]),float(a[3]); app=a[4] if len(a)>4 else None
if app:
    with bpy.data.libraries.load(app,link=False) as (src,dst): dst.collections=[c for c in src.collections if c.startswith("WEST")]
    for c in dst.collections: bpy.context.scene.collection.children.link(c)
sc=bpy.context.scene
sc.render.engine='CYCLES'; sc.cycles.device='CPU'; sc.cycles.samples=8; sc.cycles.use_denoising=True
sc.render.resolution_x=1400; sc.render.resolution_y=1000
for o in list(bpy.data.objects):
    if o.type=='LIGHT': o.hide_render=True
w=bpy.data.worlds.new("w"); sc.world=w; w.use_nodes=True; w.node_tree.nodes["Background"].inputs[0].default_value=(1,1,1,1); w.node_tree.nodes["Background"].inputs[1].default_value=1.2
cam=bpy.data.cameras.new("c"); cam.type='ORTHO'; cam.ortho_scale=wid/0.7*1.0; co=bpy.data.objects.new("c",cam); sc.collection.objects.link(co); sc.camera=co
E,N=local_from_web(cx,cz); u0=local_from_web(cx,cz-1); ux,uy=u0[0]-E,u0[1]-N
th=math.atan2(-ux,uy)
co.location=(E,N,300); co.rotation_euler=(0,0,th)
cam.clip_end=1000
sc.render.filepath=out; bpy.ops.render.render(write_still=True); print("RENDERED")

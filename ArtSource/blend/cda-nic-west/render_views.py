"""Render water-level views of the CDA waterfront. Run inside a copy of Astra's blend (read-only open):
  blender -b Sailborne-CDA.blend --python render_views.py -- outdir [append.blend] [viewnames...]
Camera positions are in the WEB frame (x, z) with a yaw looking toward a web-frame target; eye height 1.5 m (x0.7 world -> 2.1 m real, ok)."""
import bpy, sys, os, math
from mathutils import Vector
HERE=os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0,HERE)
from common import local_from_web
a=sys.argv[sys.argv.index("--")+1:]
outdir=a[0]; app=a[1] if len(a)>1 and a[1].endswith(".blend") else None
names=[x for x in a[1:] if not x.endswith(".blend")]
VIEWS={ # name: (cam web x, z, target web x, z, lens mm)
 "nic_beach_150":(236,-60,236,-250,28),
 "nic_beach_wide":(260,60,250,-250,24),
 "nic_west_300":(160,40,110,-300,24),
 "nic_east_400":(420,100,420,-280,24),
 "fort_grounds_300":(560,20,560,-260,28),
 "fort_grounds_wide":(500,150,560,-260,24),
 "river_mouth":(-40,-100,-120,-300,28),
 "river_mouth_from_lake":(0,60,-120,-300,24),
 "blackwell":(-150,-300,-190,-450,28),
 "nic_close":(300,-150,300,-290,35),
 "fort_close":(540,-130,540,-250,35),
 "sanders":(1950,250,2000,100,28),
 "riverfront_wall":(105,-640,200,-690,24),
 "harbor_center":(150,-830,232,-884,30),   # U of I CdA / Harbor Center from the river   # from the Spokane River, 120 m off the Education Corridor seawall
 "riverfront_plant":(110,-770,230,-800,28),
 "riverfront_drone":(60,-560,210,-740,24,70),
 "cedars":(-5,-195,-73,-252,30,10),   # The Cedars floating restaurant from the lake
 "nic_drone":(330,170,170,-330,24,110),   # ~ the user's drone photo of the point, from over the lake
}
if app:
    with bpy.data.libraries.load(app,link=False) as (src,dst): dst.collections=[c for c in src.collections if c.startswith("WEST")]
    for c in dst.collections: bpy.context.scene.collection.children.link(c)
sc=bpy.context.scene
if app:
    bpy.data.objects['Buildings'].hide_render=True
    for n in ('CDA_Link_nic-seiter64-upper-roofs','CDA_Link_nic-siebert74-roof-mass'): bpy.data.objects[n].hide_render=True
sc.render.engine='CYCLES'; sc.cycles.device='CPU'; sc.cycles.samples=int(os.environ.get('SAMPLES','24')); sc.cycles.use_denoising=True; sc.cycles.max_bounces=3
sc.render.resolution_x=1500; sc.render.resolution_y=540; sc.render.image_settings.file_format='PNG'
# sun
for o in list(bpy.data.objects):
    if o.type=='LIGHT': o.hide_render=True
sun=bpy.data.lights.new("wsun",'SUN'); sun.energy=4.0; sun.angle=0.02
so=bpy.data.objects.new("wsun",sun); sc.collection.objects.link(so); so.rotation_euler=(math.radians(50),0,math.radians(-60))
w=sc.world or bpy.data.worlds.new("w"); sc.world=w; w.use_nodes=True
bg=w.node_tree.nodes.get("Background")
sky=w.node_tree.nodes.new("ShaderNodeTexSky")
try:
    sky.sky_type='NISHITA'; sky.sun_elevation=math.radians(38); sky.sun_rotation=math.radians(120)
    w.node_tree.links.new(sky.outputs[0],bg.inputs[0]); bg.inputs[1].default_value=1.0
except Exception as e:
    bg.inputs[0].default_value=(0.55,0.7,0.95,1)
cam=bpy.data.cameras.new("c"); co=bpy.data.objects.new("c",cam); sc.collection.objects.link(co); sc.camera=co
cam.clip_end=6000; cam.clip_start=0.5
os.makedirs(outdir,exist_ok=True)
for n,v in VIEWS.items():
    x,z,tx,tz,lens=v[:5]; hgt=v[5] if len(v)>5 else 2.1
    if names and n not in names: continue
    E,N=local_from_web(x,z); TE,TN=local_from_web(tx,tz)
    co.location=Vector((E,N,hgt)); cam.lens=lens
    d=Vector((TE-E,TN-N,0.5-(hgt-2.1))); co.rotation_euler=d.to_track_quat('-Z','Y').to_euler()
    sc.render.filepath=os.path.join(outdir,n+".png"); bpy.ops.render.render(write_still=True); print("RENDERED",n)

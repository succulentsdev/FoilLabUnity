# Lift Foredeck_Skin verts that sit below the hull surface (shards at rim x3-4, sawtooth x1.7-2.3).
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
BL="C:/Users/Grant/Desktop/FoilLabUnity/FoilLab-hdrp/ArtSource/blend/corsair-f27/F27_master.blend"
bpy.ops.wm.open_mainfile(filepath=BL)
OB=bpy.data.objects; sk=OB["Foredeck_Skin"]; h=OB["Hull"]
dg=bpy.context.evaluated_depsgraph_get(); bvh=BVHTree.FromObject(h,dg)
mw=sk.matrix_world; inv=mw.inverted(); n=0
off=[(0,0),(.04,0),(-.04,0),(0,.04),(0,-.04),(.03,.03),(-.03,.03),(.03,-.03),(-.03,-.03)]
for v in sk.data.vertices:
    p=mw@v.co; top=None
    for dx,dy in off:
        r=bvh.ray_cast(Vector((p.x+dx,p.y+dy,3.0)),Vector((0,0,-1)))
        if r[0] is not None and (top is None or r[0].z>top): top=r[0].z
    if top is None: continue
    d=top+0.008-p.z
    if 0<d<0.1:
        p.z+=d; v.co=inv@p; n+=1
print("lifted",n)
sk.data.update()
bpy.ops.wm.save_mainfile()

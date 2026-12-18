"""Run inside Astra's Sailborne-CDA.blend: blender -b <blend> --python sample_terrain.py -- out.npz
Samples Terrain_Core height (BVH raycast down) on a 4 m grid over the west waterfront (pipeline-local E,N) + water datum."""
import bpy, sys, numpy as np, bmesh
from mathutils.bvhtree import BVHTree
out=sys.argv[sys.argv.index("--")+1]
import os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import local_from_web
corn=[local_from_web(x,z) for x in(-330,2480) for z in(-720,440)]
E0=min(c[0] for c in corn); E1=max(c[0] for c in corn); N0=min(c[1] for c in corn); N1=max(c[1] for c in corn)
print("BBOX",E0,E1,N0,N1)
T=bpy.data.objects["Terrain_Core"]
dg=bpy.context.evaluated_depsgraph_get()
me=T.to_mesh() if False else T.data
verts=np.empty(len(me.vertices)*3,np.float32); me.vertices.foreach_get("co",verts); verts=verts.reshape(-1,3)
print("terrain z range",verts[:,2].min(),verts[:,2].max(), "xy", verts[:,0].min(),verts[:,0].max(),verts[:,1].min(),verts[:,1].max())
# restrict to bbox for speed
m=(verts[:,0]>E0-30)&(verts[:,0]<E1+30)&(verts[:,1]>N0-30)&(verts[:,1]<N1+30)
print("verts in box",m.sum())
tris=np.empty(len(me.loop_triangles)*3,np.int32) if False else None
me.calc_loop_triangles()
lt=np.empty(len(me.loop_triangles)*3,np.int32); me.loop_triangles.foreach_get("vertices",lt); lt=lt.reshape(-1,3)
keep=m[lt].any(1); lt=lt[keep]
print("tris kept",len(lt))
bvh=BVHTree.FromPolygons([tuple(v) for v in verts.tolist()], [tuple(t) for t in lt.tolist()])
from mathutils import Vector
step=4.0
Es=np.arange(E0,E1,step); Ns=np.arange(N0,N1,step)
H=np.full((len(Ns),len(Es)),np.nan,np.float32)
for j,n in enumerate(Ns):
    for i,e in enumerate(Es):
        r=bvh.ray_cast(Vector((e,n,500)),Vector((0,0,-1)))
        if r[0] is not None: H[j,i]=r[0].z
np.savez_compressed(out,E0=E0,N0=N0,step=step,H=H)
W=bpy.data.objects["Water_Core"]; wv=np.empty(len(W.data.vertices)*3,np.float32); W.data.vertices.foreach_get("co",wv)
print("WATER z", wv.reshape(-1,3)[:,2].min(), wv.reshape(-1,3)[:,2].max())
print("H range",np.nanmin(H),np.nanmax(H),"nan",np.isnan(H).sum())

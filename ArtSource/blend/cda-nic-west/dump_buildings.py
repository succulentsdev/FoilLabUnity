import bpy, numpy as np, sys
out=sys.argv[sys.argv.index("--")+1]
B=bpy.data.objects["Buildings"]; me=B.data
v=np.empty(len(me.vertices)*3,np.float32); me.vertices.foreach_get("co",v)
print("attrs",[ (a.name,a.domain) for a in me.attributes], [m.name for m in me.materials], B.matrix_world.translation)
np.save(out,v.reshape(-1,3))

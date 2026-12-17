# Writes the Hull's side silhouette (top and bottom z every few cm along x) for profile_gate.py.
#   blender -b <master.blend> -P profile_dump.py -- <out.json> [--hull Hull]
import bpy, json, os, sys
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
out = argv[0]
os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
hull = argv[argv.index("--hull") + 1] if "--hull" in argv else "Hull"

ob = bpy.data.objects[hull]
me = ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
M = np.array(ob.matrix_world)
co = np.array([v.co for v in me.vertices])
co = (np.c_[co, np.ones(len(co))] @ M.T)[:, :3]
E = np.array([e.vertices[:] for e in me.edges])
a, b = co[E[:, 0]], co[E[:, 1]]
x0, x1 = co[:, 0].min(), co[:, 0].max()
xs = np.linspace(x0 + 0.005, x1 - 0.005, 221)
top, bot = [], []
for x in xs:
    m = (a[:, 0] - x) * (b[:, 0] - x) <= 0
    aa, bb = a[m], b[m]
    d = bb[:, 0] - aa[:, 0]
    t = np.where(np.abs(d) > 1e-12, (x - aa[:, 0]) / np.where(np.abs(d) > 1e-12, d, 1), 0.0)
    z = aa[:, 2] + t * (bb[:, 2] - aa[:, 2])
    top.append(float(z.max())); bot.append(float(z.min()))
json.dump({"hull": hull, "x0": float(x0), "x1": float(x1), "x": xs.round(4).tolist(),
           "top": np.round(top, 4).tolist(), "bottom": np.round(bot, 4).tolist()}, open(out, "w"))
print("@@PROFILE", out)

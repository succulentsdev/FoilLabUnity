"""Write one mesh object's world-space triangles to .npz (for bp_side_scan's pose fit).

    blender -b <master.blend> -P hull_mesh_dump.py -- --out <hull.npz> [--object Hull]
"""
from __future__ import annotations

import argparse
import json
import os
import sys

import bpy
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--out", required=True)
ap.add_argument("--object", default="Hull")
a = ap.parse_args(argv)

ob = bpy.data.objects.get(a.object)
if ob is None or ob.type != "MESH":
    raise SystemExit(f"no mesh object named {a.object!r}")
me = ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
me.calc_loop_triangles()
M = np.array(ob.matrix_world)
co = np.array([v.co for v in me.vertices]); co = (np.c_[co, np.ones(len(co))] @ M.T)[:, :3]
tri = np.array([t.vertices[:] for t in me.loop_triangles])
os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
np.savez(a.out, v=co.astype(np.float32), f=tri.astype(np.int32))
print("@@JSON " + json.dumps({"out": a.out, "object": a.object, "verts": len(co), "tris": len(tri)}))

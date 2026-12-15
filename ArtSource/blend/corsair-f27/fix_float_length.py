# Restore the F27 floats to the plan-view length (7.6 m: x -3.55..4.05). The earlier pass had shortened them to 6.4 m
# (x -3.25..3.15) with ama_x(); this applies its exact inverse to the floats, their lettering and the bridle-wire tips.
import bpy, sys
from mathutils import Vector
A0, A1, L0, L1 = -3.25, 3.15, -3.55, 4.05
k = (L1 - L0) / (A1 - A0)
def inv(x): return L0 + (x - A0) * k
def move(o, fn):
    mw = o.matrix_world; mwi = mw.inverted()
    for v in o.data.vertices:
        p = mw @ v.co; v.co = mwi @ fn(p)
    o.data.update()
OB = bpy.data.objects
for s in ("Port", "Stbd"):
    move(OB[f"Ama_{s}"], lambda p: Vector((inv(p.x), p.y, p.z)))
    move(OB[f"Decal_{s}"], lambda p: Vector((inv(p.x), p.y, p.z)))
move(OB["Bowsprit"], lambda p: Vector((inv(p.x) if (p.x > 2.6 and abs(p.y) > 2.0) else p.x, p.y, p.z)))
out = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.save_as_mainfile(filepath=out)

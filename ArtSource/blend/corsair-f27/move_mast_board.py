# Move the F27 mast + boom aft (1.62 -> 1.07, mast section centre 1.445 -> 0.895) and the daggerboard (1.12 -> 0.47) to the plan/profile drawing.
import bpy, sys, bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree
DX = -0.55   # mast, boom, rigging
DXB = -0.65  # daggerboard
OB = bpy.data.objects
rep = []
for n in ("Pivot_Mast", "Pivot_Centerboard"):   # Pivot_Boom is a child of Pivot_Mast and rides along
    e = OB[n]; rep.append((n, e.parent.name if e.parent else None, [c.name for c in e.children], tuple(round(x, 3) for x in e.matrix_world.translation)))
    e.location.x += DXB if n == "Pivot_Centerboard" else DX
bpy.context.view_layer.update()
for n in ("Pivot_Mast", "Pivot_Boom", "Pivot_Centerboard"):
    print("PIV", n, tuple(round(x, 3) for x in OB[n].matrix_world.translation))
print("KIDS", rep)

def move(o, fn):
    mw = o.matrix_world; mwi = mw.inverted()
    for v in o.data.vertices:
        p = mw @ v.co; v.co = mwi @ fn(p)
    o.data.update()
move(OB["Mast_Step"], lambda p: p + Vector((DX, 0, 0)))
# boom sheet: block on the boom end moves with it, the lower end stays near the traveler
move(OB["Boom_Mainsheet"], lambda p: p + Vector((DX * min(max((p.z - 0.9) / 0.85, 0.0), 1.0), 0, 0)))
# control lines run clutch (x -0.3) -> mast foot
for n in ("Rigging_lineBlue", "Rigging_lineRed", "Rigging_lineWhite", "Rigging_lineYellow"):
    move(OB[n], lambda p: p + Vector((DX * min(max((p.x + 0.3) / 1.8, 0.0), 1.0), 0, 0)))
# standing rigging: every wire is a mesh island; masthead end follows the mast, deck end stays on its fitting
o = OB["Rigging_Standing"]; bm = bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table()
seen = set(); isl = []
for v in bm.verts:
    if v.index in seen: continue
    st = [v]; comp = []; seen.add(v.index)
    while st:
        a = st.pop(); comp.append(a.index)
        for e in a.link_edges:
            b = e.other_vert(a)
            if b.index not in seen: seen.add(b.index); st.append(b)
    isl.append(comp)
bm.free()
mw = o.matrix_world; mwi = mw.inverted(); vs = o.data.vertices
print("ISLANDS", len(isl), [(len(c), round(min((mw @ vs[i].co).z for i in c), 2), round(max((mw @ vs[i].co).z for i in c), 2)) for c in isl])
for c in isl:
    zs = [(mw @ vs[i].co).z for i in c]; lo, hi = min(zs), max(zs)
    if hi - lo < 0.5: continue
    for i in c:
        p = mw @ vs[i].co
        t = (p.z - lo) / (hi - lo)
        vs[i].co = mwi @ (p + Vector((DX * t, 0, 0)))
o.data.update()
# report the trunk height under the new mast foot
bpy.context.view_layer.update()
deps = bpy.context.evaluated_depsgraph_get()
h = OB["Hull"]; bvh = BVHTree.FromObject(h, deps)
for x in (0.7, 0.97, 1.2, 1.62):
    r = bvh.ray_cast(Vector((x, 0, 3.0)), Vector((0, 0, -1)))
    print("TRUNK", x, None if r[0] is None else round(r[0].z, 3))
M = OB["Mast"]; print("MASTBB", [round(min((M.matrix_world @ Vector(c))[i] for c in M.bound_box), 3) for i in range(3)], [round(max((M.matrix_world @ Vector(c))[i] for c in M.bound_box), 3) for i in range(3)])
bpy.ops.wm.save_as_mainfile(filepath=sys.argv[sys.argv.index("--") + 1])

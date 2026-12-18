"""List tube ends that touch nothing. blender --background <blend> --python check_free_tubes.py -- <out.json> [--tol 0.004]
For every loose part of the checked meshes: elongated parts (length > 5x width) get two end points (farthest-point pair); an end is
'attached' when its end cap lies within tol of any OTHER loose part or any other mesh (hull, tramps, fittings...)."""
import bpy, bmesh, sys, json
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
a = sys.argv[sys.argv.index("--") + 1:]; out = a[0]; TOL = float(a[a.index("--tol") + 1]) if "--tol" in a else 0.004
CHECK = ("Gantry_", "Rack_", "UPG_Rack", "Deck_Wand_Linkage", "Tiller", "Wand", "Bowsprit", "UPG_Gantry", "UPG_Wand", "UPG_Tramp_Binding", "UPG_Chainplate", "UPG_Strap_Eyes", "Mast_Reference", "Boom_Reference")
meshes = [o for o in bpy.data.objects if o.type == "MESH" and not o.hide_get() and o.name not in ("_StudioFloor",)]
def comps(o):
    bm = bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table(); seen = set(); res = []
    for v in bm.verts:
        if v.index in seen: continue
        st = [v]; seen.add(v.index); idx = []
        while st:
            x = st.pop(); idx.append(x.index)
            for e in x.link_edges:
                y = e.other_vert(x)
                if y.index not in seen: seen.add(y.index); st.append(y)
        res.append([o.matrix_world @ bm.verts[i].co for i in idx])
    bm.free(); return res
allc = []   # (obj, comp_id, pts)
for o in meshes:
    for k, pts in enumerate(comps(o)): allc.append((o, k, pts))
def bvh_of(pts_sets):
    return None
def inside(t, p):
    n = 0
    for d in (V((1, 0.0137, 0.0071)), V((0.0113, 1, 0.0091)), V((0.0053, 0.0167, 1))):
        c = 0; o_ = p.copy()
        for _ in range(40):
            loc, nrm, idx, dist = t.ray_cast(o_, d)
            if loc is None: break
            c += 1; o_ = loc + d.normalized() * 1e-5
        n += (c % 2)
    return n >= 2
# one BVH per object (world space)
bv = {}
for o in meshes:
    dg = bpy.context.evaluated_depsgraph_get(); ev = o.evaluated_get(dg); me = ev.to_mesh()
    vs = [o.matrix_world @ v.co for v in me.vertices]; ps = [tuple(p.vertices) for p in me.polygons]
    bv[o.name] = (BVHTree.FromPolygons(vs, ps), vs, ps); ev.to_mesh_clear()
# component membership of every vertex of every object to exclude own part: use per-component point clouds for the 'own' test
free = []; ok = 0
for o, k, pts in allc:
    if not o.name.startswith(CHECK): continue
    p0 = max(pts, key=lambda p: (p - pts[0]).length); p1 = max(pts, key=lambda p: (p - p0).length)
    L = (p1 - p0).length
    if L < 0.03: continue
    ax = (p1 - p0).normalized()
    # width: max perpendicular distance from the axis
    w = max(((p - p0) - ax * (p - p0).dot(ax)).length for p in pts)
    if L < 5 * w: continue
    for end, name in ((p0, "A"), (p1, "B")):
        # cap tip = mean of the points within 2 mm (axially) of the extreme point
        d = 1 if name == "B" else -1
        ext = [p for p in pts if abs((p - end).dot(ax)) < 0.002 * 1.5]
        tip = sum(ext, V()) / len(ext)
        best = 9.0; who = None
        for o2 in meshes:
            if o2.name == "_StudioFloor": continue
            t, vs, ps = bv[o2.name]
            loc, nrm, idx, dist = t.find_nearest(tip + (ax * (-0.004 * d)))   # step 4 mm into the tube so its own wall does not count... own wall is still near
            if o2 is o: continue
            if inside(t, tip):
                best = 0.0; who = o2.name + "(inside)"; break
            if dist is not None and dist < best: best = dist; who = o2.name
        # other components of the same object
        for o2, k2, pts2 in allc:
            if o2 is o and k2 != k:
                dd = min((p - tip).length for p in pts2)
                if dd < best: best = dd; who = o.name + "#" + str(k2)
        # tube radius allowance: the tip is on the cap surface, so contact means distance ~0..tol; fittings clamp the tube from outside
        att = best <= TOL + 0.0
        (free.append if not att else (lambda x: None))({"object": o.name, "comp": k, "end": name, "tip": [round(c, 4) for c in tip], "nearest": who, "gap_mm": round(best * 1000, 1), "len": round(L, 3), "r": round(w, 4)})
        ok += att
print("FREE_TUBE_ENDS", len(free), "attached", ok)
for f in free: print("  ", f)
json.dump({"free": free, "attached": ok, "tol_m": TOL}, open(out, "w"), indent=1)

"""Lint the 18ft skiff master against the master contract and the class rules.

blender -b 18ft-skiff_master.blend -P lint_master.py [-- --json out.json]
Exits non-zero (prints @@LINT FAIL lines) on any failure.
"""
import json
import math
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

fails, notes = [], {}
scn = bpy.context.scene


def fail(msg):
    fails.append(msg)
    print("@@LINT FAIL", msg)


def coll_objects(name):
    c = bpy.data.collections.get(name)
    return list(c.all_objects) if c else []


for n in ("EXPORT_HULL", "RIG_REFERENCE", "PIVOTS", "REFS", "SCRATCH"):
    if n not in bpy.data.collections:
        fail(f"missing collection {n}")

export = [o for o in coll_objects("EXPORT_HULL") if o.type == "MESH"]
RIG_WORDS = ("mast", "sail", "boom", "spreader", "shroud", "stay", "jib", "genoa", "spinnaker", "halyard", "vang", "wingsail")
tris = 0
for o in export:
    if "." in o.name or o.name.lower().startswith(("cube", "cylinder", "plane")):
        fail(f"bad export name {o.name}")
    if any(w in o.name.lower() for w in RIG_WORDS):
        fail(f"rig word in export part name {o.name}")
    if any(abs(s - 1) > 1e-4 for s in o.scale):
        fail(f"unapplied scale on {o.name}")
    if "UVMap" not in [u.name for u in o.data.uv_layers]:
        fail(f"no UVMap on {o.name}")
    for slot in o.material_slots:
        if slot.material and not slot.material.name.startswith("Mat_"):
            fail(f"material {slot.material.name} on {o.name} not Mat_*")
    tris += sum(len(p.vertices) - 2 for p in o.data.polygons)
notes["export_tris"] = tris
# EXPORT_RIG: the shipped Glb* rig (GlbMast, GlbBoom, GlbMainsail, GlbJib ...); rig words are expected there, so only the budget counts
rig_tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in coll_objects("EXPORT_RIG") if o.type == "MESH") if "EXPORT_RIG" in bpy.data.collections else 0
notes["export_rig_tris"] = rig_tris
# whole shipped boat <= 150k (Grant's HDRP budget, 2026-12-18; was 50k hull-only)
if tris + rig_tris > 150000:
    fail(f"EXPORT_HULL+EXPORT_RIG {tris + rig_tris} tris > 150k budget")

# hull: closed, outward
hull = bpy.data.objects.get("Hull")
if not hull:
    fail("no Hull")
else:
    bm = bmesh.new()
    bm.from_mesh(hull.data)
    bm.transform(hull.matrix_world)
    nm = [e for e in bm.edges if not e.is_manifold]
    if nm:
        fail(f"Hull has {len(nm)} non-manifold edges")
    vol = bm.calc_volume(signed=True)
    notes["hull_volume_m3"] = round(vol, 3)
    if vol <= 0:
        fail(f"Hull signed volume {vol:.3f} <= 0 (inward normals)")
    zs = [v.co.z for v in bm.verts]
    xs = [v.co.x for v in bm.verts]
    ys = [v.co.y for v in bm.verts]
    notes["hull_bbox"] = [round(min(xs), 3), round(max(xs), 3), round(max(ys) - min(ys), 3), round(min(zs), 3), round(max(zs), 3)]
    if abs((max(xs) - min(xs)) - 5.486) > 0.02:
        fail(f"hull length {max(xs)-min(xs):.3f} != 5.486")
    asym = max(abs(max(ys) + min(ys)), 0)
    if asym > 0.005:
        fail(f"hull asymmetric by {asym:.3f} m")
    zero = sum(1 for f in bm.faces if f.calc_area() < 1e-9)
    if zero:
        fail(f"Hull {zero} zero-area faces")
    bm.free()

    # wedge side view (Grant 2026-12-18): forward of the mast step the centreline keel and the deck are each ONE straight line,
    # no divot / hollow in the forefoot. Sampled every 0.1 m from x=0.3 to just short of the stem (the 4-5 cm forefoot round and the
    # deck-edge round are excluded); max deviation from the straight line through the end samples must be < 1 cm.
    from mathutils.bvhtree import BVHTree
    _dg = bpy.context.evaluated_depsgraph_get()
    _bvh = BVHTree.FromObject(hull, _dg)
    _xtip = max(xs)
    for _label, _o, _d, _x1 in (("keel", Vector((0, 0, -5.0)), Vector((0, 0, 1)), _xtip - 0.10),
                                ("deck", Vector((0, 0, 5.0)), Vector((0, 0, -1)), _xtip - 0.06)):
        _pts = []
        _x = 0.3
        while _x <= _x1 + 1e-9:
            _h = _bvh.ray_cast(Vector((_x, 0, _o.z)), _d, 20.0)
            if _h[0] is not None:
                _pts.append((_x, _h[0].z))
            _x += 0.1
        if len(_pts) >= 5:
            (_xa, _za), (_xb, _zb) = _pts[0], _pts[-1]
            _dev = max(abs(z - (_za + (_zb - _za) * (x - _xa) / (_xb - _xa))) for x, z in _pts)
            notes[f"hull_{_label}_line_max_dev_m"] = round(_dev, 4)
            if _dev > 0.01:
                fail(f"Hull {_label} line forward of the mast is not straight: {_dev*1000:.1f} mm off a straight line (limit 10 mm)")
        else:
            fail(f"Hull {_label} wedge check: too few centreline hits")

# class rules
xs_all = []
for o in export:
    for v in o.data.vertices:
        w = o.matrix_world @ v.co
        xs_all.append((w.x, w.y, o.name))
max_y = max(abs(p[1]) for p in xs_all if not p[2].startswith("Tiller"))
notes["max_half_width"] = round(max_y, 4)
if max_y > 2.135:
    fail(f"wings/extensions reach {max_y:.3f} m > 2.135 from centreline")


def max_x(name):
    o = bpy.data.objects.get(name)
    return max((o.matrix_world @ v.co).x for v in o.data.vertices) if o else None


stem = 2.743
for name, lo, hi in (("Bowsprit", 0.55, 0.65), ("Prod", 3.75, 3.80)):
    mx = max_x(name)
    if mx is None:
        fail(f"missing {name}")
        continue
    notes[f"{name}_fwd_of_stem"] = round(mx - stem, 3)
    if not (lo - 0.03 <= mx - stem <= hi + 0.01):
        fail(f"{name} tip {mx - stem:.3f} m forward of stem, rule {lo}-{hi}")

# pivots
PIV = ("Pivot_Mast", "Pivot_Boom", "Pivot_Rudder", "Pivot_Centerboard")
for p in PIV:
    o = bpy.data.objects.get(p)
    if o is None:
        fail(f"missing {p}")
    elif o.type != "EMPTY":
        fail(f"{p} is {o.type}, must be EMPTY")
    else:
        notes[p] = [round(c, 4) for c in o.matrix_world.translation]
t = bpy.data.objects.get("Tiller")
if t is None or t.parent is None or t.parent.name != "Pivot_Rudder":
    fail("Tiller must exist as child of Pivot_Rudder")

# rudder swing about stock: blade moves ~nothing at the stock line
pr = bpy.data.objects.get("Pivot_Rudder")
rb = bpy.data.objects.get("Rudder_Blade")
if pr and rb:
    def stock_pts():
        bpy.context.view_layer.update()
        return [rb.matrix_world @ v.co for v in rb.data.vertices]
    a0 = stock_pts()
    piv = pr.matrix_world.translation.copy()
    r0 = pr.rotation_euler.copy()
    pr.rotation_euler.z += math.radians(10)
    a1 = stock_pts()
    pr.rotation_euler = r0
    bpy.context.view_layer.update()
    # points on the stock axis (horizontal distance to pivot ~0) must not move
    drift = max(((p1 - p0).length for p0, p1 in zip(a0, a1)
                 if (Vector((p0.x, p0.y)) - Vector((piv.x, piv.y))).length < 0.01), default=0.0)
    notes["rudder_axis_drift_m"] = round(drift, 4)
    if drift > 0.01:
        fail(f"rudder swings off its stock axis by {drift:.3f} m")

for o in coll_objects("RIG_REFERENCE"):
    if o.name in [e.name for e in export]:
        fail(f"{o.name} in both export and rig")

print("@@LINT NOTES", json.dumps(notes))
if "--" in sys.argv:
    a = sys.argv[sys.argv.index("--") + 1:]
    if "--json" in a:
        json.dump({"fails": fails, "notes": notes}, open(a[a.index("--json") + 1], "w"), indent=1)
print("@@LINT", "FAIL" if fails else "PASS", len(fails))
if fails:
    sys.exit(1)

"""Lint the Nacra 17 master. blender -b Nacra17_master.blend --python lint_master.py [-- --json out.json]
Prints PASS/FAIL per check; exits non-zero on any FAIL."""
import json
import sys

import bmesh
import bpy
from mathutils import Vector

res = []   # (name, ok, detail)


def check(name, ok, detail=""):
    res.append((name, bool(ok), detail))
    print(("PASS " if ok else "FAIL ") + name + (" - " + detail if detail else ""))


def coll(name):
    c = bpy.data.collections.get(name)
    return list(c.all_objects) if c else []


for n in ("EXPORT_HULL", "RIG_REFERENCE", "PIVOTS"):
    check(f"collection {n}", n in bpy.data.collections)
export = [o for o in coll("EXPORT_HULL") if o.type == "MESH"]
rig = [o for o in coll("RIG_REFERENCE") if o.type == "MESH"]

# normals outward (signed volume) + manifold + loose + zero-area, per closed mesh
OPEN_SHEETS = ("Trampoline",)   # open single-sheet mesh by design (non-manifold edges expected)
# v6 baseline island counts (hull 2 sides + 6 mounds; frame beams/striker/sprit/bridles; mast+spreaders+wires...). FAIL only if exceeded:
# new loose chunks are the usual sign of a botched edit; lower these as parts get merged.
ALLOWED_ISLANDS = {"Hull": 8, "Frame": 9, "Daggerboard_Port": 2, "Daggerboard_Stbd": 2, "Rudder_Port": 9, "Rudder_Stbd": 9,
                   "Mast": 7, "Rig_Wires": 3, "Boom": 1, "TillerBar": 1, "Trampoline": 1}
bad_vol, nonman, loose, zero = [], {}, {}, {}
for o in export + rig:
    bm = bmesh.new(); bm.from_mesh(o.data); bm.transform(o.matrix_world)
    nm = sum(1 for e in bm.edges if not e.is_manifold)
    if nm and o.name not in OPEN_SHEETS: nonman[o.name] = nm
    z = sum(1 for f in bm.faces if f.calc_area() < 1e-10)
    if z: zero[o.name] = z
    # loose parts: connected face islands
    seen, islands = set(), 0
    for f in bm.faces:
        if f.index in seen: continue
        islands += 1; stack = [f]; seen.add(f.index)
        while stack:
            c = stack.pop()
            for e in c.edges:
                for g in e.link_faces:
                    if g.index not in seen: seen.add(g.index); stack.append(g)
    print(f"NOTE  islands {o.name}: {islands}")
    # only these must be single-piece; separate-by-design hardware (straps, lacing, hatches, ...) just must be closed manifold
    strict = o.name in ("Hull", "Trampoline") or o.name.startswith("Daggerboard_")
    if strict and islands > ALLOWED_ISLANDS.get(o.name, 1): loose[o.name] = islands
    if nm == 0 and bm.calc_volume(signed=True) < 0: bad_vol.append(o.name)
    bm.free()
check("normals outward (signed volume, closed meshes)", not bad_vol, ",".join(bad_vol))
check("non-manifold edges", not nonman, json.dumps(nonman))
check("loose parts (Hull/Trampoline/Daggerboards single-piece; hardware multi-piece ok)", not loose, json.dumps(loose))
check("zero-area faces", not zero, json.dumps(zero))

# transforms: EXPORT_HULL meshes must have unit scale and no rotation (location = pivot origin is allowed)
badt = [o.name for o in export if any(abs(s - 1) > 1e-4 for s in o.matrix_world.to_scale())
        or any(abs(a) > 1e-4 for a in o.matrix_world.to_euler())]
check("unapplied scale/rotation on EXPORT_HULL meshes", not badt, ",".join(badt))
locs = [o.name for o in export if o.matrix_world.translation.length > 1e-4]
print("NOTE  EXPORT_HULL meshes with non-zero origin (pivot-origin parts, by design):", locs)

# pivots
want = ("Pivot_Mast", "Pivot_Boom", "Pivot_Rudder_Port", "Pivot_Rudder_Stbd")
for p in want:
    o = bpy.data.objects.get(p)
    check(f"pivot {p} is EMPTY", o is not None and o.type == "EMPTY")
for p in ("Daggerboard_Port", "Daggerboard_Stbd"):
    check(f"{p} present", p in bpy.data.objects)
for s in ("Port", "Stbd"):
    r = bpy.data.objects.get("Pivot_Rudder_" + s); b = bpy.data.objects.get("Rudder_" + s)
    check(f"Rudder_{s} child of Pivot_Rudder_{s}", r and b and b.parent == r)

# foil leading edges +X. The builders record every foil loft as ob["foil_lofts"] = [(first_vertex, n_rings, verts_per_ring), ...].
# Per ring (independent of ring layout): nose = max-X vertex, tail = min-X vertex; require nose ahead of tail by >=0.5 chord-ish
# and the section thicker over the forward half than the aft half (NACA max thickness at 30% chord from the nose).
import math
for name in ("Daggerboard_Port", "Daggerboard_Stbd", "Rudder_Port", "Rudder_Stbd"):
    o = bpy.data.objects.get(name)
    if not o: check(f"foil LE faces +X {name}", False, "missing"); continue
    lofts = o.get("foil_lofts")
    if not lofts: check(f"foil LE faces +X {name}", False, "no foil_lofts property"); continue
    vs = [(o.matrix_world @ v.co) for v in o.data.vertices]
    wrong = []
    for li, (off, nr, nv) in enumerate(lofts):
        for k in range(nr):
            ring = vs[off + nv * k: off + nv * (k + 1)]
            nose = max(ring, key=lambda p: p.x); tail = min(ring, key=lambda p: p.x)
            ch = (nose - tail)
            c = ch.length
            if c < 0.03: continue                          # tip-closing rings
            u = ch / c
            fr = [((p - tail).dot(u) / c, (p - tail - u * (p - tail).dot(u)).length) for p in ring]
            tf = max([d for t, d in fr if t >= 0.5], default=0); tb = max([d for t, d in fr if t < 0.5], default=0)
            if not (nose.x > tail.x + 0.5 * c * abs(u.x) and u.x > 0.5 and tf > tb): wrong.append((li, k))
    check(f"foil LE faces +X {name}", not wrong, f"bad rings (loft,ring): {wrong[:8]}")

tris = sum(len(p.vertices) - 2 for o in export for p in o.data.polygons)
rtris = sum(len(p.vertices) - 2 for o in rig for p in o.data.polygons)
print(f"NOTE  tris EXPORT_HULL {tris}, RIG_REFERENCE {rtris}, total {tris + rtris}")
check("EXPORT_HULL tris <= 150k", tris <= 150000, str(tris))
fails = [r for r in res if not r[1]]
if "--" in sys.argv:
    a = sys.argv[sys.argv.index("--") + 1:]
    if "--json" in a:
        json.dump({"results": res, "tris": tris}, open(a[a.index("--json") + 1], "w"), indent=1)
print("@@LINT", "FAIL" if fails else "PASS", len(fails))
sys.exit(1 if fails else 0)

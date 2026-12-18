"""Seed 18ft-skiff_master.blend from the procedural blockout (run once).

blender -b Tools/BoatPipeline/workspace/18ft-skiff/master.blend -P ArtSource/blend/18ft-skiff/seed_master.py -- <out.blend>

Reorganises the builder output into the master contract (ArtSource/blend/README.md):
collections EXPORT_HULL / RIG_REFERENCE / PIVOTS / REFS / SCRATCH, pivots as empties
(the builder named spar meshes Pivot_*, the double-rig bug), Mat_* material names.
"""
import os
import sys

import bpy

out = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
scn = bpy.context.scene

COLS = ["EXPORT_HULL", "RIG_REFERENCE", "PIVOTS", "REFS", "SCRATCH"]
cols = {}
for n in COLS:
    c = bpy.data.collections.get(n) or bpy.data.collections.new(n)
    if c.name not in scn.collection.children:
        scn.collection.children.link(c)
    cols[n] = c
for sub in ("Hull", "Deck", "Wings", "Appendages", "Hardware"):
    c = bpy.data.collections.get(sub) or bpy.data.collections.new(sub)
    if c.name not in cols["EXPORT_HULL"].children:
        cols["EXPORT_HULL"].children.link(c)
    cols[sub] = c


def move(ob, col):
    for c in list(ob.users_collection):
        c.objects.unlink(ob)
    cols[col].objects.link(ob)


# unparent everything from the Skiff18 root, keep world transforms
for ob in bpy.data.objects:
    if ob.parent is not None:
        mw = ob.matrix_world.copy()
        ob.parent = None
        ob.matrix_world = mw
root = bpy.data.objects.get("Skiff18")
if root:
    bpy.data.objects.remove(root)

# pivot meshes -> empty + named mesh child
PIVOT_MESH = {
    "Pivot_Mast": ("Mast", "RIG_REFERENCE"),
    "Pivot_Boom": ("Boom", "RIG_REFERENCE"),
    "Pivot_Rudder": ("Rudder_Blade", "Appendages"),
    "Pivot_Centerboard": ("Centreboard_Blade", "Appendages"),
}
empties = {}
for pname, (mname, col) in PIVOT_MESH.items():
    ob = bpy.data.objects[pname]
    mw = ob.matrix_world.copy()
    ob.name = mname
    ob.data.name = mname
    emp = bpy.data.objects.new(pname, None)
    emp.empty_display_type = "ARROWS"
    emp.empty_display_size = 0.25
    cols["PIVOTS"].objects.link(emp)
    emp.matrix_world = mw
    empties[pname] = emp
    move(ob, col)
bpy.context.view_layer.update()
# The signed-off pivot positions live in the spec (glTF frame: x, y up, z starboard -> Blender x, -z, y). The part scripts
# keep pivots where they find them (asserted < 1 mm), so a rebuild from the builder blockout must start from these.
import json
_spec = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "Tools", "BoatPipeline", "specs", "18ft-skiff.json")
with open(_spec, encoding="utf-8") as f:
    for pname, (x, y, z) in json.load(f)["pivots"].items():
        if pname in empties:
            empties[pname].location = (x, -z, y)   # no parents yet: location is world
bpy.context.view_layer.update()
empties["Pivot_Boom"].parent = empties["Pivot_Mast"]
empties["Pivot_Boom"].matrix_parent_inverse = empties["Pivot_Mast"].matrix_world.inverted()
for pname, (mname, _) in PIVOT_MESH.items():
    ob = bpy.data.objects[mname]
    emp = empties[pname]
    mw = ob.matrix_world.copy()
    ob.parent = emp
    ob.matrix_parent_inverse = emp.matrix_world.inverted()
    ob.matrix_world = mw

PLACE = {
    "Hull": "Hull", "Foredeck": "Deck", "CockpitFittings": "Deck", "CaseTrunk": "Deck",
    "Wings": "Wings", "WingTramps": "Wings", "Chainplates": "Hardware", "Bowsprit": "Hardware",
    "RudderGantry": "Hardware", "Rig_Stays": "RIG_REFERENCE",
}
for n, col in PLACE.items():
    ob = bpy.data.objects.get(n)
    if ob:
        move(ob, col)
bpy.data.objects["Rig_Stays"].name = "Rig_Standing"
bpy.data.objects["Bowsprit"].name = "Bowsprit_Pole"

MATS = {
    "Livery_Hull": "Mat_Hull_Paint", "Deck_NonSkid": "Mat_Deck_NonSkid", "Hardware_Carbon": "Mat_Carbon",
    "Trampoline_Mesh": "Mat_Wing_Mesh", "Foil_Blade": "Mat_Foil", "Footstrap_Padded": "Mat_Footstrap",
    "Grip_Pad": "Mat_Grip", "Chute_Mouth": "Mat_Chute",
}
for old, new in MATS.items():
    m = bpy.data.materials.get(old)
    if m:
        m.name = new

for ob in bpy.data.objects:
    if ob.type == "MESH":
        ob.data.name = ob.name

os.makedirs(os.path.dirname(out), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=out, compress=True)
print("@@SEEDED", out)

"""Seed -> master for the F50. Usage: blender -b f50_seed.blend --python make_master.py -- <out F50_master.blend>
Idempotent restructure per ArtSource/blend/README.md: collections, empties as pivots, legacy mesh-pivots renamed."""
import bpy, sys
from mathutils import Matrix
out = sys.argv[sys.argv.index("--") + 1]
D = bpy.data.objects
sc = bpy.context.scene

def coll(name):
    c = bpy.data.collections.get(name) or bpy.data.collections.new(name)
    if c.name not in sc.collection.children: sc.collection.children.link(c)
    return c
cols = {n: coll(n) for n in ("EXPORT_HULL", "RIG_REFERENCE", "PIVOTS", "REFS", "SCRATCH")}

def move(o, cname):
    for c in list(o.users_collection): c.objects.unlink(o)
    cols[cname].objects.link(o)

# legacy meshes that carried pivot names -> rename, hang under real empties
legacy = {"Pivot_Foil_Port": "Foil_Port", "Pivot_Foil_Stbd": "Foil_Stbd", "Pivot_Rudder_Port": "Rudder_Port",
          "Pivot_Rudder_Stbd": "Rudder_Stbd", "Pivot_Mast": "Wing_Main"}
pivs = {}
for old, new in legacy.items():
    m = D.get(old)
    if m is None or m.type != 'MESH': continue
    loc = m.matrix_world.translation.copy()
    m.name = new
    e = D.new(old, None); e.empty_display_type = 'PLAIN_AXES'; e.empty_display_size = 0.3
    e.location = loc; cols["PIVOTS"].objects.link(e); pivs[new] = e
# detach from root keeping world transform, then parent
root = D.get("F50")
for o in list(D):
    if o.type == 'MESH':
        mw = o.matrix_world.copy(); o.parent = None; o.matrix_world = mw
for new, e in pivs.items():
    m = D[new]; mw = m.matrix_world.copy(); m.parent = e; m.matrix_parent_inverse = e.matrix_world.inverted()
for n in ("Mast_Flap_1", "Mast_Flap_2", "Mast_Flap_3"):
    f = D.get(n)
    if f:
        mw = f.matrix_world.copy(); f.name = n.replace("Mast_Flap", "Wing_Flap")
        fe = D.new(n, None); fe.empty_display_type = 'PLAIN_AXES'; fe.empty_display_size = 0.3
        fe.location = mw.translation; cols["PIVOTS"].objects.link(fe)
        f.parent = pivs["Wing_Main"]; f.matrix_parent_inverse = pivs["Wing_Main"].matrix_world.inverted()
for n in ("Hull", "Deck_Fittings", "Frame", "Pod_Nacelle", "Trampoline", "Foil_Port", "Foil_Stbd", "Rudder_Port", "Rudder_Stbd"):
    if n in D: move(D[n], "EXPORT_HULL")
for n in ("Wing_Main", "Wing_Flap_1", "Wing_Flap_2", "Wing_Flap_3", "Jib", "Rig_Wires"):
    if n in D: move(D[n], "RIG_REFERENCE")
if root: bpy.data.objects.remove(root)
# every mesh must sit in one collection; pull any stray into SCRATCH
for o in D:
    if o.type == 'MESH' and not any(c.name in cols for c in o.users_collection): move(o, "SCRATCH")
for o in D:
    if o.type == 'EMPTY' and o.name.startswith("Pivot_") and o.name != "Pivot_Mast":
        pass
# spar pivot empty at mast step
if "Pivot_Mast" not in D or D["Pivot_Mast"].type != 'EMPTY':
    pass
bpy.ops.wm.save_as_mainfile(filepath=out, compress=True)
print("@@MASTER", out)

"""Nacra 17 master build (modular port of build_nacra-17.py v6).

  D:/Blender/blender.exe -b --python build_master.py -- <out.blend>

Collections: EXPORT_HULL (Hull, Frame, Trampoline, Daggerboard_*, Rudder_*, TillerBar), RIG_REFERENCE (Mast, Boom, Rig_Wires; never ships),
PIVOTS (Pivot_Mast, Pivot_Boom, Pivot_Rudder_Port/Stbd empties), REFS, SCRATCH. No GLB export here:
python Tools/BoatPipeline/boat_pipeline.py export nacra-17 does it (Pivot_* empties survive, rig meshes are stripped).
"""
import os
import sys

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import n17_common as C            # noqa: E402
import n17_materials              # noqa: E402
import n17_hull                   # noqa: E402
import n17_platform               # noqa: E402
import n17_appendages as app      # noqa: E402
import n17_rig                    # noqa: E402

EXPORT_PARTS = ("Hull", "Frame", "Trampoline", "Daggerboard_Port", "Daggerboard_Stbd", "Rudder_Port", "Rudder_Stbd", "TillerBar")
RIG_PARTS = ("Mast", "Boom", "Rig_Wires")
PIVOT_PARTS = ("Pivot_Mast", "Pivot_Boom", "Pivot_Rudder_Port", "Pivot_Rudder_Stbd")


def organize(scn):
    cols = {}
    for n in ("EXPORT_HULL", "RIG_REFERENCE", "PIVOTS", "REFS", "SCRATCH"):
        c = bpy.data.collections.new(n)
        scn.collection.children.link(c)
        cols[n] = c
    for names, cn in ((EXPORT_PARTS, "EXPORT_HULL"), (RIG_PARTS, "RIG_REFERENCE"), (PIVOT_PARTS, "PIVOTS")):
        for n in names:
            ob = bpy.data.objects[n]
            for c in list(ob.users_collection):
                c.objects.unlink(ob)
            cols[cn].objects.link(ob)
    # anything else a module adds (straps, sock, hardware, ...) ships with the hull
    for ob in list(scn.collection.objects):
        scn.collection.objects.unlink(ob)
        cols["EXPORT_HULL"].objects.link(ob)
    stray = [o.name for o in scn.objects if not o.users_collection or scn.collection in o.users_collection]
    assert not stray, f"objects left outside collections: {stray}"


def build(out_path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scn = bpy.context.scene
    scn.unit_settings.system = 'METRIC'
    mats = n17_materials.make_materials()
    C.init_derived()
    n17_hull.build_hull(mats, None)
    n17_platform.build_frame(mats, None)
    n17_platform.build_trampoline(mats, None)
    n17_rig.build_mast(mats, None)
    n17_rig.build_rig_wires(mats, None)
    app.build_daggerboard("Daggerboard_Port", 1, mats, None)
    app.build_daggerboard("Daggerboard_Stbd", -1, mats, None)
    app.build_rudder("Pivot_Rudder_Port", 1, mats, None)
    app.build_rudder("Pivot_Rudder_Stbd", -1, mats, None)
    app.build_tillerbar(mats, None)
    for ob in scn.objects:
        if ob.type == 'MESH':
            bm = bmesh.new(); bm.from_mesh(ob.data)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            bm.to_mesh(ob.data); bm.free()
    organize(scn)
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(out_path))
    report(scn)


def report(scn):
    co = [o.matrix_world @ Vector(b) for o in scn.objects if o.type == 'MESH' and o.name not in RIG_PARTS for b in o.bound_box]
    lo = [min(c[i] for c in co) for i in range(3)]; hi = [max(c[i] for c in co) for i in range(3)]
    print("bbox (no rig) min", [round(a, 3) for a in lo], "max", [round(a, 3) for a in hi])
    for o in scn.objects:
        if o.name.startswith(("Pivot_", "Daggerboard_")):
            w = o.matrix_world.translation
            print("pivot", o.name, "blender", [round(a, 4) for a in w], "gltf", [round(w.x, 4), round(w.z, 4), round(-w.y, 4)])
    tri = lambda names: sum(len(p.vertices) - 2 for n in names for p in bpy.data.objects[n].data.polygons)
    print("tris export", tri(EXPORT_PARTS), "rig", tri(RIG_PARTS), "total", tri(EXPORT_PARTS) + tri(RIG_PARTS))
    print("built nacra-17 master")


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not argv:
        sys.exit("usage: blender -b --python build_master.py -- <out.blend>")
    build(argv[0])

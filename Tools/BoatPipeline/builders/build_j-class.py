"""Topaz (J8, 2015 Hoek Design / Holland Jachtbouw) J-class master builder.

  blender --background --python build_j-class.py -- <out.blend>

Seed generator (see builders/README.md). Hull/keel/rudder/deck slab/toe-rail come from jclass/hull.py;
deckhouse+hardware from jclass/deck.py and rig from jclass/rig.py when present. All geometry is built in the
shared params frame (keel bottom height 0) and shifted down by DRAFT at the end so Z=0 is the static waterline.
"""
import os
import sys
import traceback

_HERE = os.path.dirname(os.path.abspath(__file__))
_PIPE_BLENDER = os.path.abspath(os.path.join(_HERE, "..", "blender"))
for _d in (_PIPE_BLENDER, _HERE):
    if _d not in sys.path:
        sys.path.insert(0, _d)

import bpy  # noqa: E402
from mathutils import Matrix  # noqa: E402
import boat_cad as cad  # noqa: E402
from jclass import params as P  # noqa: E402
from jclass import hull  # noqa: E402

SLUG = "j-class"


def _shift_down(dy):
    """Move the whole scene down by dy (Blender Z) so Z=0 is the waterline. Bakes into unparented, childless meshes."""
    T = Matrix.Translation((0.0, 0.0, -dy))
    for ob in list(bpy.data.objects):
        if ob.parent is not None:
            continue
        if ob.type == "MESH" and not ob.children and ob.data.users == 1 and ob.data.shape_keys is None:
            ob.data.transform(T @ ob.matrix_world)
            ob.matrix_world = Matrix.Identity(4)
            ob.data.update()
        else:
            ob.location.z -= dy


def build(out_blend):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scn = bpy.context.scene
    scn.unit_settings.system = "METRIC"
    # Standard view transform stored in the master so Eevee/Cycles renders show true material colours (Filmic/AgX wash navy out)
    scn.view_settings.view_transform = "Standard"
    scn.view_settings.look = "None"
    for name in ("EXPORT_HULL", "RIG_REFERENCE", "PIVOTS", "REFS", "SCRATCH"):
        cad.ensure_collection(name)

    objs = hull.build(bpy, cad, P)
    sx, ht = objs["rudder_stock"]
    pivs = cad.place_pivots({
        "Pivot_Mast": [P.MAST_X, P.deck_y(P.MAST_X), 0.0],
        "Pivot_Boom": [P.MAST_X, P.BOOM_Y, 0.0],
        "Pivot_Rudder": [sx, ht, 0.0],
    }, loa=P.LOA, collection="PIVOTS")
    bpy.context.view_layer.update()
    prud = bpy.data.objects["Pivot_Rudder"]
    rud = objs["rudder"]
    rud.parent = prud
    rud.matrix_parent_inverse = prud.matrix_world.inverted()

    for modname in ("deck", "rig"):
        try:
            mod = __import__("jclass." + modname, fromlist=["build"])
        except ImportError as e:
            print(f"@@SKIP jclass.{modname}: {e}", flush=True)
            continue
        try:
            mod.build(bpy, cad, P)
            print(f"@@OK jclass.{modname}", flush=True)
        except Exception:
            print(f"@@FAIL jclass.{modname}", flush=True)
            traceback.print_exc()

    bpy.context.view_layer.update()
    _shift_down(P.DRAFT)
    bpy.context.view_layer.update()
    os.makedirs(os.path.dirname(os.path.abspath(out_blend)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out_blend, compress=True)
    tris = sum(len(o.data.polygons) for o in bpy.data.objects if o.type == "MESH")
    print(f"@@BUILT {SLUG} -> {out_blend} polys={tris}", flush=True)


def main():
    argv = sys.argv
    if "--" in argv:
        rest = argv[argv.index("--") + 1:]
        if rest:
            build(os.path.abspath(rest[0]))
            return
    build(os.path.abspath(os.path.join(_HERE, "..", "workspace", SLUG, "scratch.blend")))


if __name__ == "__main__":
    main()

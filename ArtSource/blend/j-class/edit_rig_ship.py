"""Add/refresh the shipped rig (EXPORT_RIG Glb* nodes + Pivot_Jib) on the saved J-class master without rebuilding the hull.

blender -b ArtSource/blend/j-class/JClass_master.blend -P ArtSource/blend/j-class/edit_rig_ship.py -- <out.blend>

Idempotent: Glb* objects and Pivot_Jib are deleted and rebuilt from the Rig_* reference objects every run (Tools/BoatPipeline/
builders/jclass/rig.py ship()). Switch the sail set first with rig.apply_sail_set(bpy, "racing_black") if wanted.
"""
import os
import sys

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
PIPE = os.path.abspath(os.path.join(HERE, "..", "..", "..", "Tools", "BoatPipeline"))
for d in (os.path.join(PIPE, "blender"), os.path.join(PIPE, "builders")):
    if d not in sys.path:
        sys.path.insert(0, d)

import boat_cad as cad  # noqa: E402
from jclass import rig  # noqa: E402

made = rig.ship(bpy, cad)
print("[edit_rig_ship]", {k: len(v.data.polygons) for k, v in made.items()})
out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv and len(sys.argv) > sys.argv.index("--") + 1 else bpy.data.filepath
bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(out), compress=True)
print("[edit_rig_ship] saved", out)

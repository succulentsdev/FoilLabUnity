"""Render a boat from the camera bp_side_scan fitted to a reference photo, at the photo's resolution.

    blender -b <master.blend> -P render_matched.py -- --pose <side_scan_pose.json> --out <render.png>
        [--hide REFS,SCRATCH,PIVOTS]

The pose holds heel/pitch/yaw (deg), px_per_m, tx, ty and the photo width/height. bp_side_scan projects a hull point V
as  P = Rz(yaw) Ry(pitch) Rx(heel) V,  u = px_per_m * P.x + tx,  v = -px_per_m * P.z + ty  (scaled orthographic,
viewed from starboard, bow to the right). Instead of moving the boat, this rotates an orthographic camera by R^-1,
which gives the same picture, so the render lines up pixel-for-pixel with the photo. Transparent background.
"""
from __future__ import annotations

import argparse
import json
import math
import os
import sys

import bpy
from mathutils import Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--pose", required=True)
ap.add_argument("--out", required=True)
ap.add_argument("--hide", default="REFS,SCRATCH,PIVOTS")
a = ap.parse_args(argv)
P = json.load(open(a.pose))
W, H, s, tx, ty = int(P["width"]), int(P["height"]), float(P["px_per_m"]), float(P["tx"]), float(P["ty"])

hide = {c.strip() for c in a.hide.split(",") if c.strip()}
for c in bpy.data.collections:
    if c.name in hide:
        c.hide_render = True

R = (Matrix.Rotation(math.radians(P["yaw_deg"]), 4, "Z") @ Matrix.Rotation(math.radians(P["pitch_deg"]), 4, "Y")
     @ Matrix.Rotation(math.radians(P["heel_deg"]), 4, "X"))
cam_d = bpy.data.cameras.new("SCAN_CAM"); cam_d.type = "ORTHO"; cam_d.ortho_scale = max(W, H) / s
cam_d.clip_start, cam_d.clip_end = 0.1, 500.0
cam = bpy.data.objects.new("SCAN_CAM", cam_d); bpy.context.scene.collection.objects.link(cam)
xc, zc = (W / 2 - tx) / s, (ty - H / 2) / s          # world point at the image centre (before the boat rotation)
C = Matrix.Translation((xc, -100.0, zc)) @ Matrix.Rotation(math.radians(90), 4, "X")   # looks along +Y, z up
cam.matrix_world = R.inverted() @ C
sc = bpy.context.scene; sc.camera = cam
sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = W, H, 100
sc.render.engine = "BLENDER_WORKBENCH"; sc.render.film_transparent = True
sh = sc.display.shading; sh.light = "STUDIO"; sh.color_type = "MATERIAL"; sh.show_cavity = True
sh.show_object_outline = True; sh.object_outline_color = (0.05, 0.05, 0.05)
sc.render.image_settings.file_format = "PNG"; sc.render.image_settings.color_mode = "RGBA"
os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
sc.render.filepath = a.out
bpy.ops.render.render(write_still=True)
print("@@JSON " + json.dumps({"render": a.out, "width": W, "height": H}))

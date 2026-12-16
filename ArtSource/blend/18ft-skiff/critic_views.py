"""High-contrast critique renders + hull lines plot for the 18ft skiff master.

blender -b <file.blend> -P critic_views.py -- <out_dir> [--only Obj1,Obj2] [--hide COLL1,COLL2] [--hull Hull]

Writes to <out_dir>:
  side.png top.png bow.png stern.png bottom.png iso_bow.png iso_stern.png  (Workbench, cavity + outline,
      ortho views at a fixed 160 px/m framed on the visible objects, dark background)
  lines.png  hull body plan (stations, bow half right / stern half left), profile and half-breadth
      sliced from the mesh named by --hull, with a 0.1 m grid and the waterline.
  lines.json the sliced numbers (per station: keel z, max half-breadth and its z, sheer z).
"""
import json
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

argv = sys.argv[sys.argv.index("--") + 1:]
out_dir = os.path.abspath(argv[0])
opts = {}
for i, a in enumerate(argv):
    if a.startswith("--") and i + 1 < len(argv):
        opts[a[2:]] = argv[i + 1]
os.makedirs(out_dir, exist_ok=True)
only = set(filter(None, opts.get("only", "").split(",")))
hide = set(filter(None, opts.get("hide", "REFS,SCRATCH").split(",")))
hull_name = opts.get("hull", "Hull")
PX_PER_M = float(opts.get("pxm", 160))

scn = bpy.context.scene


def coll_hidden(ob):
    def walk(c, path):
        if ob.name in c.objects:
            return path
        for ch in c.children:
            r = walk(ch, path + [ch.name])
            if r is not None:
                return r
        return None
    path = walk(scn.collection, []) or []
    return any(p in hide for p in path)


vis = []
for ob in scn.objects:
    show = (ob.name in only) if only else not coll_hidden(ob)
    if ob.type in {"MESH", "CURVE"}:
        ob.hide_render = not show
        if show:
            vis.append(ob)

# bounds of visible geometry
mn = Vector((1e9, 1e9, 1e9))
mx = -mn
dg = bpy.context.evaluated_depsgraph_get()
for ob in vis:
    for c in ob.bound_box:
        w = ob.matrix_world @ Vector(c)
        mn = Vector(map(min, mn, w))
        mx = Vector(map(max, mx, w))
ctr = (mn + mx) / 2
size = mx - mn

scn.render.engine = "BLENDER_WORKBENCH"
sh = scn.display.shading
sh.light = "STUDIO"
sh.color_type = "MATERIAL"
sh.show_cavity = True
sh.cavity_type = "BOTH"
sh.curvature_ridge_factor = 1.5
sh.curvature_valley_factor = 1.5
sh.show_object_outline = True
sh.object_outline_color = (0, 0, 0)
sh.background_type = "VIEWPORT"
sh.background_color = (0.16, 0.18, 0.21)
sh.show_specular_highlight = True
scn.render.film_transparent = False
scn.view_settings.view_transform = "Standard"
scn.render.image_settings.file_format = "PNG"

cam_data = bpy.data.cameras.new("CriticCam")
cam = bpy.data.objects.new("CriticCam", cam_data)
scn.collection.objects.link(cam)
scn.camera = cam

VIEWS = {
    # name: (direction from centre to camera, up, ortho?, extent axes (w, h))
    "side": (Vector((0, -1, 0)), Vector((0, 0, 1)), True, (0, 2)),
    "top": (Vector((0, 0, 1)), Vector((0, 1, 0)), True, (0, 1)),
    "bottom": (Vector((0, 0, -1)), Vector((0, 1, 0)), True, (0, 1)),
    "bow": (Vector((1, 0, 0)), Vector((0, 0, 1)), True, (1, 2)),
    "stern": (Vector((-1, 0, 0)), Vector((0, 0, 1)), True, (1, 2)),
    "iso_bow": (Vector((1, -0.9, 0.55)).normalized(), Vector((0, 0, 1)), False, None),
    "iso_stern": (Vector((-1, -0.9, 0.6)).normalized(), Vector((0, 0, 1)), False, None),
}
for name, (d, up, ortho, ext) in VIEWS.items():
    dist = max(size) * 2.2 + 2
    cam.location = ctr + d * dist
    look = (ctr - cam.location).normalized()
    right = look.cross(up).normalized()
    up2 = right.cross(look)
    from mathutils import Matrix
    rot = Matrix((right, up2, -look)).transposed()
    cam.rotation_euler = rot.to_euler()
    cam_data.clip_end = dist * 4
    if ortho:
        cam_data.type = "ORTHO"
        w, h = size[ext[0]] + 0.4, size[ext[1]] + 0.4
        cam_data.ortho_scale = max(w, h)
        scn.render.resolution_x = int(min(max(w * PX_PER_M, 200), 2400))
        scn.render.resolution_y = int(min(max(h * PX_PER_M, 200), 2400))
        cam_data.sensor_fit = "HORIZONTAL" if w >= h else "VERTICAL"
    else:
        cam_data.type = "PERSP"
        cam_data.lens = 50
        cam.location = ctr + d * max(size) * 1.25
        scn.render.resolution_x, scn.render.resolution_y = 1600, 1000
    scn.render.filepath = os.path.join(out_dir, name + ".png")
    bpy.ops.render.render(write_still=True)

# ---------------------------------------------------------------- lines plot from the hull mesh
hull = bpy.data.objects.get(hull_name)
if hull is not None and hull.type == "MESH":
    me = hull.evaluated_get(dg).to_mesh()
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.transform(hull.matrix_world)
    xs_min = min(v.co.x for v in bm.verts)
    xs_max = max(v.co.x for v in bm.verts)
    L = xs_max - xs_min
    n = 13
    stations = [xs_min + L * (0.02 + 0.96 * i / (n - 1)) for i in range(n)]
    secs = []
    for x in stations:
        segs = []
        for e in bm.edges:
            a, b = e.verts[0].co, e.verts[1].co
            if (a.x - x) * (b.x - x) < 0:
                t = (x - a.x) / (b.x - a.x)
                p = a.lerp(b, t)
                segs.append((p.y, p.z))
        fsegs = []
        for f in bm.faces:
            cut = []
            for e in f.edges:
                a, b = e.verts[0].co, e.verts[1].co
                if (a.x - x) * (b.x - x) < 0:
                    t = (x - a.x) / (b.x - a.x)
                    p = a.lerp(b, t)
                    cut.append((p.y, p.z))
            if len(cut) == 2:
                fsegs.append(cut)
        secs.append((x, segs, fsegs))
    # profile: max/min z at each x and half-breadth max y per x
    prof = []
    for i in range(121):
        x = xs_min + L * i / 120
        pts = [(v.co.y, v.co.z) for v in bm.verts if abs(v.co.x - x) < L / 240 + 0.005]
        if pts:
            prof.append((x, min(p[1] for p in pts), max(p[1] for p in pts), max(abs(p[0]) for p in pts)))
    data = []
    for x, segs, _f in secs:
        if not segs:
            continue
        ys = [abs(s[0]) for s in segs]
        hb = max(ys)
        zhb = [s[1] for s in segs if abs(abs(s[0]) - hb) < 1e-6][0]
        data.append({"x": round(x, 3), "keel_z": round(min(s[1] for s in segs), 3), "top_z": round(max(s[1] for s in segs), 3),
                     "max_half_breadth": round(hb, 3), "z_at_max_hb": round(zhb, 3),
                     "wl_half_breadth": round(max([abs(s[0]) for s in segs if abs(s[1]) < 0.012] or [0]), 3)})
    json.dump({"length": L, "stations": data}, open(os.path.join(out_dir, "lines.json"), "w"), indent=1)
    bm.free()

    try:
        from PIL import Image, ImageDraw
        S = 400  # px per m
        W, H = 2600, 1500
        img = Image.new("RGB", (W, H), (250, 250, 247))
        d = ImageDraw.Draw(img)
        # body plan, top-left. centre x
        cx, wl = 600, 420
        for gy in range(-10, 11):
            d.line([(cx + gy * 0.1 * S, 80), (cx + gy * 0.1 * S, 640)], fill=(225, 225, 225))
        for gz in range(-3, 10):
            d.line([(cx - 420, wl - gz * 0.1 * S), (cx + 420, wl - gz * 0.1 * S)], fill=(225, 225, 225))
        d.line([(cx - 420, wl), (cx + 420, wl)], fill=(0, 120, 255), width=2)
        d.line([(cx, 80), (cx, 640)], fill=(150, 150, 150))
        mid = (xs_min + xs_max) / 2
        for k, (x, segs, fsegs) in enumerate(secs):
            fwd = x > mid
            col = (200, 40, 40) if fwd else (30, 30, 30)
            sgn = 1 if fwd else -1
            for (p0, p1) in fsegs:
                if p0[0] < -1e-6 and p1[0] < -1e-6:
                    continue
                d.line([(cx + sgn * abs(p0[0]) * S, wl - p0[1] * S), (cx + sgn * abs(p1[0]) * S, wl - p1[1] * S)], fill=col, width=2)
        d.text((cx - 400, 60), "BODY PLAN  (left: stern half, black | right: bow half, red)  grid 0.1 m", fill=(0, 0, 0))
        # profile (bottom), x scaled 200 px/m
        S2 = 200
        ox, oz = 150, 1050
        for gx in range(0, 60):
            d.line([(ox + gx * 0.1 * S2, oz - 0.4 * S2), (ox + gx * 0.1 * S2, oz + 0.9 * S2)], fill=(235, 235, 235))
        d.line([(ox - 20, oz), (ox + L * S2 + 20, oz)], fill=(0, 120, 255), width=2)
        tops = [(ox + (p[0] - xs_min) * S2, oz - p[2] * S2) for p in prof]
        bots = [(ox + (p[0] - xs_min) * S2, oz - p[1] * S2) for p in prof]
        d.line(tops, fill=(0, 0, 0), width=2)
        d.line(bots, fill=(0, 0, 0), width=2)
        d.text((ox, oz - 0.6 * S2 - 20), "PROFILE (bow right) 200 px/m, grid 0.1 m", fill=(0, 0, 0))
        # half breadth (below profile)
        oy = 1430
        hbs = [(ox + (p[0] - xs_min) * S2, oy - p[3] * S2) for p in prof]
        d.line(hbs, fill=(150, 0, 0), width=2)
        d.line([(ox, oy), (ox + L * S2, oy)], fill=(120, 120, 120))
        d.text((ox, oy - 1.0 * S2 - 10), "HALF-BREADTH (max, any height)", fill=(150, 0, 0))
        img.save(os.path.join(out_dir, "lines.png"))
    except ImportError:
        print("@@ PIL not available inside Blender; lines.json only")
print("@@CRITIC", out_dir)

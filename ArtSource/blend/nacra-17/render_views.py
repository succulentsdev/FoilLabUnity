"""Fixed-camera review renders for the Nacra 17 master. READ-ONLY: the .blend is never saved.

  D:/Blender/blender.exe -b Nacra17_master.blend --python render_views.py -- <out_dir> [--views side,top,...] [--rig] [--clay]
                                                                        [--engine eevee|cycles] [--samples N] [--size 1600x1000]
Views (PNG per name): side top bow stern iso_bow iso_stern low_bow tramp_close board_close rudder_close
  side   = ORTHO from STARBOARD (camera -Y looking +Y) so the bow is on the RIGHT (a camera on +Y would put the bow on the left)
  top    = ORTHO from above, bow right, port (+Y) up;  bow = ORTHO from ahead;  stern = ORTHO from astern
  board_close / rudder_close frame the PORT (+Y) daggerboard / rudder.
--rig   show RIG_REFERENCE (mast, boom, wires); hidden by default and ortho views pull back to hold the 9 m mast.
--clay  override every material with light grey clay.
Cameras are fixed in metres (+X bow, +Y port, Z up, Z=0 waterline) and never auto-framed, so before/after renders line up.
Look: mid-grey studio world (so white hulls read), key sun + opposite fill sun, light floor below the boards. Eevee by default (Cycles low-sample via --engine cycles).
"""
import math
import os
import sys

import bpy
from mathutils import Vector

# (kind, loc, target, ortho width | lens). Hull-only framings.
VIEWS = {
    "side":         dict(kind="ORTHO", loc=(0.2, -40.0, -0.15), target=(0.2, 0.0, -0.15), width=7.6),
    "top":          dict(kind="ORTHO", loc=(0.2, 0.0, 40.0), target=(0.2, 0.0, 0.0), width=7.6),
    "bow":          dict(kind="ORTHO", loc=(40.0, 0.0, -0.15), target=(0.0, 0.0, -0.15), width=3.9),
    "stern":        dict(kind="ORTHO", loc=(-40.0, 0.0, -0.15), target=(0.0, 0.0, -0.15), width=3.9),
    "iso_bow":      dict(kind="PERSP", loc=(7.4, 5.4, 3.0), target=(0.2, 0.0, 0.05), lens=52.0),
    "iso_stern":    dict(kind="PERSP", loc=(-7.4, -5.4, 3.0), target=(-0.2, 0.0, 0.05), lens=52.0),
    "low_bow":      dict(kind="PERSP", loc=(6.8, 3.6, 0.5), target=(0.4, 0.2, 0.25), lens=40.0),
    "tramp_close":  dict(kind="PERSP", loc=(-2.4, 0.5, 1.7), target=(0.3, 0.0, 0.4), lens=30.0),
    "board_close":  dict(kind="PERSP", loc=(1.0, 2.8, -0.05), target=(-0.62, 1.0, -0.3), lens=40.0),
    "rudder_close": dict(kind="PERSP", loc=(-4.4, 2.7, 0.8), target=(-2.7, 0.9, 0.0), lens=40.0),
}
RIG_OVERRIDE = {   # with --rig the 9.1 m mast must fit
    "side":  dict(loc=(0.2, -40.0, 3.8), target=(0.2, 0.0, 3.8), width=12.0),
    "bow":   dict(loc=(40.0, 0.0, 3.8), target=(0.0, 0.0, 3.8), width=12.0),
    "stern": dict(loc=(-40.0, 0.0, 3.8), target=(0.0, 0.0, 3.8), width=12.0),
    "iso_bow":   dict(loc=(14.0, 10.0, 6.0), target=(0.0, 0.0, 3.2), lens=34.0),
    "iso_stern": dict(loc=(-14.0, -10.0, 6.0), target=(0.0, 0.0, 3.2), lens=34.0),
}
FLOOR_Z = -1.05
HIDE_ALWAYS = ("REFS", "SCRATCH")


def parse():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    o = {"views": None, "rig": False, "clay": False, "engine": "eevee", "samples": 32, "size": (1600, 1000), "out": None}
    i = 0
    while i < len(a):
        if a[i] == "--views": o["views"] = a[i + 1].split(","); i += 1
        elif a[i] == "--rig": o["rig"] = True
        elif a[i] == "--clay": o["clay"] = True
        elif a[i] == "--engine": o["engine"] = a[i + 1]; i += 1
        elif a[i] == "--samples": o["samples"] = int(a[i + 1]); i += 1
        elif a[i] == "--size": o["size"] = tuple(int(x) for x in a[i + 1].lower().split("x")); i += 1
        elif not a[i].startswith("--"): o["out"] = a[i]
        i += 1
    return o


def set_visibility(show_rig):
    hidden = set(HIDE_ALWAYS) | (set() if show_rig else {"RIG_REFERENCE"})

    def walk(lc):
        for ch in lc.children:
            ch.exclude = ch.name in hidden
            walk(ch)
    walk(bpy.context.view_layer.layer_collection)
    for ob in bpy.data.objects:
        if ob.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(ob, do_unlink=True)


def clay_all():
    m = bpy.data.materials.new("_Clay"); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (0.88, 0.87, 0.84, 1.0); b.inputs["Roughness"].default_value = 0.85
    m.diffuse_color = (0.88, 0.87, 0.84, 1.0)
    for ob in bpy.data.objects:
        if ob.type == "MESH":
            for s in ob.material_slots:
                s.material = m


def studio(sc):
    w = sc.world or bpy.data.worlds.new("Studio"); sc.world = w; w.use_nodes = True
    bg = w.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.42, 0.45, 0.50, 1.0); bg.inputs["Strength"].default_value = 0.9
    bpy.ops.mesh.primitive_plane_add(size=400.0, location=(0, 0, FLOOR_Z))
    fl = bpy.context.active_object; fl.name = "_StudioFloor"
    fm = bpy.data.materials.new("_StudioFloor"); fm.use_nodes = True
    fb = fm.node_tree.nodes["Principled BSDF"]
    fb.inputs["Base Color"].default_value = (0.30, 0.31, 0.32, 1.0); fb.inputs["Roughness"].default_value = 0.95
    fl.data.materials.append(fm)
    fl["_studio"] = True

    def sun(name, az, el, energy, col=(1, 1, 1)):
        d = bpy.data.lights.new(name, "SUN"); d.energy = energy; d.color = col; d.angle = math.radians(2.0)
        o = bpy.data.objects.new(name, d); sc.collection.objects.link(o)
        a, e = math.radians(az), math.radians(el)
        to_sun = Vector((math.cos(e) * math.cos(a), math.cos(e) * math.sin(a), math.sin(e)))
        o.rotation_euler = (-to_sun).to_track_quat("-Z", "Y").to_euler()
    sun("_Key", 40, 48, 2.4, (1.0, 0.97, 0.92))      # from bow-port, high
    sun("_Fill", 215, 28, 0.9, (0.92, 0.95, 1.0))     # from stern-starboard, low


def configure(sc, o):
    sc.render.resolution_x, sc.render.resolution_y = o["size"]; sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = "PNG"
    sc.view_settings.view_transform = "AgX"; sc.view_settings.look = "None"
    engines = {"eevee": ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"), "cycles": ("CYCLES",)}[o["engine"]]
    for e in engines:
        try:
            sc.render.engine = e; break
        except TypeError:
            continue
    if sc.render.engine.startswith("BLENDER_EEVEE"):
        try: sc.eevee.taa_render_samples = o["samples"]
        except Exception: pass
    else:
        sc.cycles.samples = o["samples"]; sc.cycles.use_denoising = True; sc.cycles.device = "CPU"
    print("ENGINE", sc.render.engine)


def camera(name, v):
    c = bpy.data.cameras.new(name); c.clip_start, c.clip_end = 0.05, 500.0
    c.sensor_fit = "HORIZONTAL"; c.sensor_width = 36.0
    if v["kind"] == "ORTHO": c.type = "ORTHO"; c.ortho_scale = v["width"]
    else: c.type = "PERSP"; c.lens = v["lens"]
    o = bpy.data.objects.new(name, c); bpy.context.scene.collection.objects.link(o)
    o.location = Vector(v["loc"])
    o.rotation_euler = (Vector(v["target"]) - Vector(v["loc"])).to_track_quat("-Z", "Y").to_euler()
    return o


def main():
    o = parse()
    if not o["out"]:
        sys.exit("usage: -- <out_dir> [--views a,b] [--rig] [--clay] [--engine eevee|cycles]")
    o["out"] = os.path.abspath(o["out"]); os.makedirs(o["out"], exist_ok=True)
    sc = bpy.context.scene
    set_visibility(o["rig"])
    if o["clay"]: clay_all()
    studio(sc); configure(sc, o)
    for name, v in VIEWS.items():
        if o["views"] and name not in o["views"]: continue
        v = dict(v, **(RIG_OVERRIDE.get(name, {}) if o["rig"] else {}))
        cam = camera(name, v); sc.camera = cam
        sc.render.filepath = os.path.join(o["out"], name + ".png")
        bpy.ops.render.render(write_still=True)
        print("WROTE", sc.render.filepath)
        bpy.data.objects.remove(cam, do_unlink=True)


main()

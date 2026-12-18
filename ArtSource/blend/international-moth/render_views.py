"""Fixed-camera review renders for the International Moth master (or any later revision).

Usage (headless):
  D:/Blender/blender.exe --background <file.blend> --python render_views.py -- <file.blend> <outdir> [--views 01,05] [--samples 64] [--cpu]

Outputs (1920x1080): 01_side 02_top 03_bow 04_stern 05_hero 06_foils_closeup 07_side_hull
Cameras are defined in metres in the boat frame (Blender +X bow, +Y port, +Z up, Z=0 static
waterline, 1 unit = 1 m) and NEVER auto-framed, so before/after renders line up pixel for pixel.
The .blend is never saved. REFS / SCRATCH are hidden; EXPORT_HULL, PIVOTS(empties are invisible)
and RIG_REFERENCE (mast / boom / sail) are shown in every view.
"""
import bpy, os, sys, os, math
from mathutils import Vector

# ---------------------------------------------------------------- fixed camera table (metres)
# kind: ORTHO uses ortho_width (horizontal field in metres); PERSP uses lens_mm (36 mm sensor width)
VIEWS = {
    # name: dict(kind, loc, target, ortho_width | lens)
    "01_side":          dict(kind="ORTHO", loc=(0.0, -40.0, 2.8), target=(0.0, 0.0, 2.8), width=14.4),   # from starboard, bow right
    "02_top":           dict(kind="ORTHO", loc=(0.0, 0.0, 40.0),  target=(0.0, 0.0, 0.0), width=6.8,
                             up=(0.0, 1.0, 0.0)),                                                      # bow right, port up
    "03_bow":           dict(kind="ORTHO", loc=(40.0, 0.0, 2.8),  target=(0.0, 0.0, 2.8), width=14.4),   # from ahead
    "04_stern":         dict(kind="ORTHO", loc=(-40.0, 0.0, 2.8), target=(0.0, 0.0, 2.8), width=14.4),   # from astern
    "05_hero":          dict(kind="PERSP", loc=(13.8, -10.8, 7.0), target=(-0.2, 0.0, 2.6), lens=40.0),  # bow-quarter, stbd, ~12 deg above
    "06_foils_closeup": dict(kind="PERSP", loc=(4.6, -3.9, -0.15), target=(-0.1, 0.0, -0.2), lens=30.0),   # low, main T-foil + wand + gantry/rudder
    "07_side_hull":     dict(kind="ORTHO", loc=(0.0, -40.0, 0.1), target=(0.0, 0.0, 0.1), width=5.2),     # hull / foils / gantry / wand, full-length
}
FLOOR_Z = -1.30            # studio floor, below the deepest appendage (wand paddle ~ -1.14)
BG = (0.60, 0.61, 0.63)


def args():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    pos = [x for x in a if not x.startswith("--")]
    opt = {"views": None, "samples": 64, "cpu": False}
    i = 0
    while i < len(a):
        if a[i] == "--views": opt["views"] = a[i + 1].split(","); i += 1
        elif a[i] == "--samples": opt["samples"] = int(a[i + 1]); i += 1
        elif a[i] == "--cpu": opt["cpu"] = True
        i += 1
    pos = [p for p in pos if p not in (opt["views"] or []) and not p.isdigit()]
    return pos, opt


GLB_SOURCES = ("Mast_Reference", "UPG_Mast_Hounds", "UPG_Mast_Hound_Tangs", "UPG_Masthead", "UPG_Mast_Base_Sleeve", "Boom_Reference", "UPG_Boom_Hardware",
               "UPG_Boom_Control_Lines", "UPG_Vang_Blocks", "Mainsail_Reference", "UPG_Sail_Luff_Sleeve", "UPG_Sail_Headboard", "UPG_Sail_Corner_Rings", "UPG_Batten_Ends")


def set_visibility():
    for c in bpy.data.collections:
        hide = c.name in ("REFS", "SCRATCH")
        c.hide_render = hide
        c.hide_viewport = hide
    for lc in bpy.context.view_layer.layer_collection.children:
        lc.exclude = lc.name in ("REFS", "SCRATCH")
        lc.hide_viewport = False
    for o in bpy.data.objects:
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o, do_unlink=True)
            continue
        if o.type == "EMPTY":
            continue
        in_hidden = any(c.name in ("REFS", "SCRATCH") for c in o.users_collection)
        # Glb* rig nodes (EXPORT_RIG) share mesh data with the *_Reference rig and coincide with it: hide them, unless GLB_RIG=1 (swing test:
        # then the Reference copies are hidden and the Glb* nodes, which hang off the pivots, are drawn)
        if os.environ.get("GLB_RIG") == "1":
            if o.name in GLB_SOURCES: in_hidden = True
        elif o.name.startswith("Glb"): in_hidden = True
        o.hide_render = in_hidden
        o.hide_viewport = in_hidden


HDRI = "C:/Users/Grant/Desktop/FoilLabUnity/FoilLab-hdrp/Assets/FoilLab/Art/Sky/AfternoonSunny.exr"
SUN_AZ_DEG = -68.0       # world azimuth of the sun in the boat frame (+X bow, -Y starboard): starboard bow-beam, ~35 deg from the hero camera
SUN_AZ_IN_EXR = -6.0     # azimuth the sun appears at with zero rotation (probe render: lit side of a diffuse sphere), elev ~41 deg
SKY_ROT_Z = None         # filled by calibration below
EXPOSURE = -0.5
SUN_ELEV_DEG = 41.3
SUN_STRENGTH = 4.0


def build_studio(sc):
    import math
    w = bpy.data.worlds.new("OutdoorWorld") if not sc.world else sc.world
    sc.world = w; w.use_nodes = True; nt = w.node_tree; nt.nodes.clear()
    tc = nt.nodes.new("ShaderNodeTexCoord"); mp = nt.nodes.new("ShaderNodeMapping")
    env = nt.nodes.new("ShaderNodeTexEnvironment"); bg = nt.nodes.new("ShaderNodeBackground"); out = nt.nodes.new("ShaderNodeOutputWorld")
    env.image = bpy.data.images.load(HDRI); env.image.colorspace_settings.name = "Linear Rec.709"
    # verified by probe render: Mapping Z rotation +t moves the visible sun azimuth by -t
    mp.inputs["Rotation"].default_value = (0, 0, math.radians(SUN_AZ_IN_EXR - SUN_AZ_DEG))
    bg.inputs["Strength"].default_value = 1.0
    nt.links.new(tc.outputs["Generated"], mp.inputs["Vector"]); nt.links.new(mp.outputs["Vector"], env.inputs["Vector"])
    nt.links.new(env.outputs["Color"], bg.inputs["Color"]); nt.links.new(bg.outputs[0], out.inputs[0])
    # ground: large neutral plane that receives the sun shadow
    bpy.ops.mesh.primitive_plane_add(size=3000.0, location=(0, 0, FLOOR_Z))
    fl = bpy.context.active_object; fl.name = "_StudioFloor"
    m = bpy.data.materials.new("_StudioFloor"); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (0.36, 0.35, 0.33, 1.0); b.inputs["Roughness"].default_value = 0.95
    fl.data.materials.append(m)
    # the shipped EXR's sun is a tiny low-energy disc (sky dominates), so add a matching sun lamp for crisp shadows / specular
    import mathutils
    sd = bpy.data.lights.new("_Sun", "SUN"); sd.energy = SUN_STRENGTH; sd.angle = math.radians(0.6); sd.color = (1.0, 0.96, 0.90)
    so = bpy.data.objects.new("_Sun", sd); sc.collection.objects.link(so)
    el = math.radians(SUN_ELEV_DEG); az = math.radians(SUN_AZ_DEG)
    to_sun = Vector((math.cos(el) * math.cos(az), math.cos(el) * math.sin(az), math.sin(el)))
    so.rotation_euler = (-to_sun).to_track_quat("-Z", "Y").to_euler()


def configure_render(sc, opt):
    sc.render.engine = "CYCLES"
    sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = 1920, 1080, 100
    sc.render.image_settings.file_format = "PNG"; sc.render.image_settings.color_depth = "8"
    sc.render.film_transparent = False
    sc.view_settings.view_transform = "AgX"; sc.view_settings.look = "None"
    sc.view_settings.exposure = EXPOSURE
    c = sc.cycles
    c.samples = opt["samples"]; c.use_denoising = True
    try: c.denoiser = "OPENIMAGEDENOISE"
    except Exception: pass
    c.max_bounces = 6; c.use_adaptive_sampling = True
    sc.render.use_persistent_data = False
    if not opt["cpu"]:
        try:
            prefs = bpy.context.preferences.addons["cycles"].preferences
            for t in ("OPTIX", "CUDA", "HIP", "ONEAPI", "METAL"):
                try:
                    prefs.compute_device_type = t; prefs.get_devices()
                    devs = [d for d in prefs.devices if d.type != "CPU"]
                    if devs:
                        for d in prefs.devices: d.use = d.type != "CPU"
                        c.device = "GPU"; print("RENDER_DEVICE", t); return
                except Exception: continue
        except Exception: pass
    c.device = "CPU"; print("RENDER_DEVICE CPU")


def make_camera(name, v):
    cam = bpy.data.cameras.new(name)
    cam.clip_start, cam.clip_end = 0.1, 400.0
    cam.sensor_fit = "HORIZONTAL"; cam.sensor_width = 36.0
    if v["kind"] == "ORTHO":
        cam.type = "ORTHO"; cam.ortho_scale = v["width"]
    else:
        cam.type = "PERSP"; cam.lens = v["lens"]
    o = bpy.data.objects.new(name, cam); bpy.context.scene.collection.objects.link(o)
    o.location = Vector(v["loc"])
    d = Vector(v["target"]) - Vector(v["loc"])
    if "up" in v:  # top-down: track -Z, with the requested up vector
        q = d.to_track_quat("-Z", "Y")
        o.rotation_euler = q.to_euler()
        # make image-up = +Y (port): camera looking -Z with default roll already has up = +Y
    else:
        o.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    return o


def main():
    pos, opt = args()
    if len(pos) < 2:
        print("usage: -- <blend> <outdir> [--views 01,05] [--samples N] [--cpu]"); return
    outdir = os.path.abspath(pos[1]); os.makedirs(outdir, exist_ok=True)
    sc = bpy.context.scene
    set_visibility(); build_studio(sc); configure_render(sc, opt)
    for name, v in VIEWS.items():
        if opt["views"] and not any(name.startswith(p) for p in opt["views"]): continue
        cam = make_camera(name, v); sc.camera = cam
        sc.render.filepath = os.path.join(outdir, name + ".png")
        bpy.ops.render.render(write_still=True)
        print("WROTE", sc.render.filepath)
        bpy.data.objects.remove(cam, do_unlink=True)


if __name__ == "__main__":
    main()

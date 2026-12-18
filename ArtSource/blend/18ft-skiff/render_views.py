"""Fixed-camera review renders for the 18ft Skiff master (or any later revision). READ-ONLY: the .blend is never saved.

Usage (headless):
  D:/Blender/blender.exe -b <file.blend> -P render_views.py -- <file.blend> <outdir> [--rig] [--views 01,05] [--samples 48] [--cpu]

  <outdir>  absolute output folder (created)
  --rig     also show the shipped rig, the EXPORT_RIG collection (Glb* mast, boom, rigging, sails; RIG_REFERENCE twins are
            NEVER drawn, so nothing renders twice). Without it the hull,
            wings and hardware are framed tight; with it the cameras pull back to hold the ~11 m rig.

Outputs (1920x1080): 01_side 02_top 03_bow 04_stern 05_hero 06_rig_closeup
Cameras are fixed in metres in the boat frame (+X bow, +Y port, +Z up, Z=0 waterline, 1 unit = 1 m) and are NEVER
auto-framed, so before/after renders line up pixel for pixel. Visibility is by collection, not by object name:
every mesh in any collection except REFS / SCRATCH / RIG_REFERENCE (and EXPORT_RIG unless --rig) is rendered, so renamed or
newly added parts show up without edits here.
--swing b,j,m  yaw Pivot_Boom by b deg and Pivot_Jib by j deg about their OWN local up (rest tilt kept); m=1 also mirrors the
            GlbMainsail/GlbSail*/GlbJib* nodes in local Y (= glTF z), as Unity does for the other tack.
Look: Cycles (OptiX if present), AfternoonSunny.exr HDRI, sun az -68 / elev 41, AgX, exposure -0.5, grey floor.
"""
import bpy, os, sys, math
from mathutils import Vector

# ---------------------------------------------------------------- fixed camera table (metres)
# ORTHO: width = horizontal field in metres (height = width*9/16). PERSP: lens in mm on a 36 mm sensor width.
# Two framings, chosen by --rig. Hull-only frames hold hull+racks+prod+rudder; rig frames also hold z up to ~10.8 m.
VIEWS_HULL = {
    "01_side":        dict(kind="ORTHO", loc=(0.0, -40.0, 0.2), target=(1.55, 0.0, 0.2), width=12.0),
    "02_top":         dict(kind="ORTHO", loc=(1.55, 0.0, 40.0), target=(1.55, 0.0, 0.0), width=11.0, up=True),
    "03_bow":         dict(kind="ORTHO", loc=(40.0, 0.0, 0.2),  target=(0.0, 0.0, 0.2),  width=6.4),
    "04_stern":       dict(kind="ORTHO", loc=(-40.0, 0.0, 0.2), target=(0.0, 0.0, 0.2),  width=6.4),
    "05_hero":        dict(kind="PERSP", loc=(9.0, -6.5, 3.2),  target=(1.4, 0.0, 0.3), lens=26.0),
    "06_rig_closeup": dict(kind="PERSP", loc=(2.4, -4.6, 2.6),  target=(-0.9, 0.0, 0.3), lens=24.0),
}
VIEWS_RIG = {
    "01_side":        dict(kind="ORTHO", loc=(0.0, -40.0, 4.6), target=(1.55, 0.0, 4.6), width=21.5),
    "02_top":         dict(kind="ORTHO", loc=(1.55, 0.0, 40.0), target=(1.55, 0.0, 0.0), width=11.0, up=True),
    "03_bow":         dict(kind="ORTHO", loc=(40.0, 0.0, 4.6),  target=(0.0, 0.0, 4.6),  width=21.5),
    "04_stern":       dict(kind="ORTHO", loc=(-40.0, 0.0, 4.6), target=(0.0, 0.0, 4.6),  width=21.5),
    "05_hero":        dict(kind="PERSP", loc=(16.5, -15.5, 6.5), target=(0.9, 0.0, 4.9), lens=34.0),
    "06_rig_closeup": dict(kind="PERSP", loc=(2.4, -4.6, 2.6),  target=(-0.9, 0.0, 0.3), lens=24.0),
    "07_masthead":    dict(kind="PERSP", loc=(1.6, 2.3, 8.3),   target=(-0.05, 0.0, 7.4), lens=55.0),
}
FLOOR_Z = -1.75            # below the deepest appendage (board tip ~ -1.53)
HIDE_COLLECTIONS = ("REFS", "SCRATCH")
RIG_COLLECTION = "RIG_REFERENCE"      # reference twins: never rendered
SHIPPED_RIG = "EXPORT_RIG"             # Glb* nodes that ship in the GLB: rendered with --rig

HDRI = "C:/Users/Grant/Desktop/FoilLabUnity/FoilLab-hdrp/Assets/FoilLab/Art/Sky/AfternoonSunny.exr"
SUN_AZ_DEG = -68.0
SUN_AZ_IN_EXR = -6.0
EXPOSURE = -0.5
SUN_ELEV_DEG = 41.3
SUN_STRENGTH = 4.0


def args():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opt = {"views": None, "samples": 48, "cpu": False, "rig": False, "swing": None}
    pos, i = [], 0
    while i < len(a):
        if a[i] == "--views": opt["views"] = a[i + 1].split(","); i += 1
        elif a[i] == "--samples": opt["samples"] = int(a[i + 1]); i += 1
        elif a[i] == "--cpu": opt["cpu"] = True
        elif a[i] == "--rig": opt["rig"] = True
        elif a[i] == "--swing": opt["swing"] = [float(x) for x in a[i + 1].split(",")]; i += 1
        elif not a[i].startswith("--"): pos.append(a[i])
        i += 1
    return pos, opt


def walk(lc, hidden_names, out):
    """Exclude layer collections whose name is hidden (recursively)."""
    for ch in lc.children:
        if ch.name in hidden_names:
            ch.exclude = True
        else:
            ch.exclude = False; ch.hide_viewport = False
            walk(ch, hidden_names, out)


def set_visibility(show_rig):
    hidden = set(HIDE_COLLECTIONS) | {RIG_COLLECTION} | (set() if show_rig else {SHIPPED_RIG})
    for c in bpy.data.collections:
        c.hide_render = c.name in hidden
        c.hide_viewport = c.name in hidden
    walk(bpy.context.view_layer.layer_collection, hidden, None)
    for o in list(bpy.data.objects):
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o, do_unlink=True); continue
        if o.type == "EMPTY":
            continue
        cols = [c.name for c in o.users_collection]
        h = (not cols) or all(n in hidden for n in cols)
        o.hide_render = h; o.hide_viewport = h
    n = sum(1 for o in bpy.data.objects if o.type == "MESH" and not o.hide_render)
    print("VISIBLE_MESHES", n, "RIG", show_rig)


def swing(boom_yaw, jib_yaw, mirror):
    """localRotation = rest * yaw about the pivot's own local up (matches Unity's GlbHardwareDriver); mirror flips local Y."""
    from mathutils import Quaternion
    for pn, yaw in (("Pivot_Boom", boom_yaw), ("Pivot_Jib", jib_yaw)):
        pv = bpy.data.objects.get(pn)
        if pv is None: continue
        rest = pv.rotation_euler.to_quaternion()
        pv.rotation_mode = "QUATERNION"
        pv.rotation_quaternion = rest @ Quaternion((0, 0, 1), math.radians(yaw))
    for o in bpy.data.objects:
        if o.name == "GlbMainsail" or o.name.startswith(("GlbSail", "GlbJib")):
            o.scale = (1, -1.0 if mirror else 1.0, 1)
    bpy.context.view_layer.update()


def build_studio(sc):
    w = bpy.data.worlds.new("OutdoorWorld") if not sc.world else sc.world
    sc.world = w; w.use_nodes = True; nt = w.node_tree; nt.nodes.clear()
    tc = nt.nodes.new("ShaderNodeTexCoord"); mp = nt.nodes.new("ShaderNodeMapping")
    env = nt.nodes.new("ShaderNodeTexEnvironment"); bg = nt.nodes.new("ShaderNodeBackground"); out = nt.nodes.new("ShaderNodeOutputWorld")
    env.image = bpy.data.images.load(HDRI); env.image.colorspace_settings.name = "Linear Rec.709"
    mp.inputs["Rotation"].default_value = (0, 0, math.radians(SUN_AZ_IN_EXR - SUN_AZ_DEG))
    bg.inputs["Strength"].default_value = 1.0
    nt.links.new(tc.outputs["Generated"], mp.inputs["Vector"]); nt.links.new(mp.outputs["Vector"], env.inputs["Vector"])
    nt.links.new(env.outputs["Color"], bg.inputs["Color"]); nt.links.new(bg.outputs[0], out.inputs[0])
    bpy.ops.mesh.primitive_plane_add(size=3000.0, location=(0, 0, FLOOR_Z))
    fl = bpy.context.active_object; fl.name = "_StudioFloor"
    m = bpy.data.materials.new("_StudioFloor"); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (0.36, 0.35, 0.33, 1.0); b.inputs["Roughness"].default_value = 0.95
    fl.data.materials.append(m)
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
                    if [d for d in prefs.devices if d.type != "CPU"]:
                        for d in prefs.devices: d.use = d.type != "CPU"
                        c.device = "GPU"; print("RENDER_DEVICE", t); return
                except Exception: continue
        except Exception: pass
    c.device = "CPU"; print("RENDER_DEVICE CPU")


def make_camera(name, v):
    cam = bpy.data.cameras.new(name)
    cam.clip_start, cam.clip_end = 0.1, 400.0
    cam.sensor_fit = "HORIZONTAL"; cam.sensor_width = 36.0
    if v["kind"] == "ORTHO": cam.type = "ORTHO"; cam.ortho_scale = v["width"]
    else: cam.type = "PERSP"; cam.lens = v["lens"]
    o = bpy.data.objects.new(name, cam); bpy.context.scene.collection.objects.link(o)
    o.location = Vector(v["loc"])
    d = Vector(v["target"]) - Vector(v["loc"])
    o.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()   # top view: -Z look, image-up = +Y (port), bow right
    return o


def main():
    pos, opt = args()
    if len(pos) < 2:
        print("usage: -- <blend> <outdir> [--rig] [--views 01,05] [--samples N] [--cpu]"); return
    outdir = os.path.abspath(pos[1]); os.makedirs(outdir, exist_ok=True)
    sc = bpy.context.scene
    set_visibility(opt["rig"]); build_studio(sc); configure_render(sc, opt)
    if opt["swing"]:
        sw = opt["swing"] + [0.0, 0.0]
        swing(sw[0], sw[1], len(opt["swing"]) > 2 and opt["swing"][2] > 0.5)
    views = VIEWS_RIG if opt["rig"] else VIEWS_HULL
    for name, v in views.items():
        if opt["views"] and not any(name.startswith(p) for p in opt["views"]): continue
        cam = make_camera(name, v); sc.camera = cam
        sc.render.filepath = os.path.join(outdir, name + ".png")
        bpy.ops.render.render(write_still=True)
        print("WROTE", sc.render.filepath)
        bpy.data.objects.remove(cam, do_unlink=True)


if __name__ == "__main__":
    main()

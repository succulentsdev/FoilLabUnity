"""Headless multi-view Blender Cycles renderer for blueprints, silhouette comparison, clay inspection, and showcase."""
from __future__ import annotations

import argparse
import json
import math
import os
import sys
from pathlib import Path
from typing import Any

import bpy
from mathutils import Matrix, Vector

SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))
import boat_cad  # noqa: E402
import inspect_model  # noqa: E402


QUALITY_PRESETS = {
    "triage": {"res_x": 640, "res_y": 480, "samples": 10, "bounces": 2},
    "fast": {"res_x": 960, "res_y": 720, "samples": 16, "bounces": 2},
    "medium": {"res_x": 1280, "res_y": 960, "samples": 32, "bounces": 4},
    "high": {"res_x": 1600, "res_y": 1200, "samples": 48, "bounces": 5},
    "showcase": {"res_x": 1600, "res_y": 1066, "samples": 64, "bounces": 6},
}

DEFAULT_VIEWS = ["side", "top", "side_full", "top_full", "bow", "stern", "bottom", "iso_bow", "iso_stern", "full_rig_iso"]
BLUEPRINT_VIEWS = ["side", "top", "bow", "stern", "iso_bow"]
SHOWCASE_VIEWS = ["iso_bow", "iso_stern", "full_rig_iso"]


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser(description="Render diagnostic and showcase views of a boat model.")
    ap.add_argument("--input", required=True, help="Path to .blend or .glb/.gltf")
    ap.add_argument("--out-dir", required=True, help="Directory for output PNGs and render_meta.json")
    ap.add_argument("--views", default="all", help="Comma-separated view names, or all/blueprint/showcase")
    ap.add_argument("--quality", default="fast", choices=sorted(QUALITY_PRESETS.keys()))
    ap.add_argument("--clay", action="store_true", help="Use neutral clay + AO shading to expose curvature")
    ap.add_argument("--transparent", action="store_true", help="Render RGBA with transparent background")
    ap.add_argument("--cameras", default=None, help="Optional JSON list of custom perspective cameras")
    ap.add_argument("--ortho-scale", type=float, default=None,
                    help="Fixed ortho width in metres for every ortho view (before/after comparable)")
    ap.add_argument("--px-per-m", type=float, default=None,
                    help="Fixed ortho resolution in px/m (alternative to --ortho-scale)")
    return ap.parse_args(argv)


def aim_camera_orthonormal(cam_obj: bpy.types.Object, cam_loc: Vector, target: Vector, world_up: Vector) -> tuple[Vector, Vector, Vector]:
    """Point camera -Z at target with +Y aligned to world_up (no Euler gimbal flip)."""
    f = (target - cam_loc).normalized()
    up = world_up.normalized()
    if abs(f.dot(up)) > 0.999:
        up = Vector((0.0, 1.0, 0.0)) if abs(f.z) > 0.9 else Vector((0.0, 0.0, 1.0))
    r = f.cross(up).normalized()
    u = r.cross(f).normalized()
    rot_mat = Matrix((
        (r.x, u.x, -f.x),
        (r.y, u.y, -f.y),
        (r.z, u.z, -f.z),
    ))
    cam_obj.location = cam_loc
    cam_obj.rotation_mode = "QUATERNION"
    cam_obj.rotation_quaternion = rot_mat.to_quaternion()
    return r, u, f


def bbox_of(objs: list[bpy.types.Object]) -> tuple[Vector, Vector]:
    pts = inspect_model.world_verts(objs)
    if len(pts) == 0:
        return Vector((0.0, 0.0, 0.0)), Vector((2.0, 2.0, 2.0))
    mn = Vector(pts.min(axis=0))
    mx = Vector(pts.max(axis=0))
    return 0.5 * (mn + mx), (mx - mn)


def apply_clay_override() -> None:
    mat = bpy.data.materials.new("_ClayAO")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 8
    ao.inputs["Distance"].default_value = 0.45
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.inputs["A"].default_value = (0.48, 0.51, 0.55, 1.0)
    mix.inputs["B"].default_value = (0.82, 0.84, 0.86, 1.0)
    nt.links.new(ao.outputs["AO"], mix.inputs["Factor"])
    nt.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.48
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    for ob in bpy.context.scene.objects:
        if ob.type == "MESH" and inspect_model.classify_object(ob) != "studio":
            ob.data.materials.clear()
            ob.data.materials.append(mat)


def setup_lighting(showcase: bool = False) -> None:
    scene = bpy.context.scene
    # Remove old auto lights if any
    for ob in list(scene.objects):
        if ob.type == "LIGHT" and ob.name.startswith("_BP_"):
            bpy.data.objects.remove(ob, do_unlink=True)

    world = scene.world or bpy.data.worlds.new("BPWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        if showcase:
            bg.inputs[0].default_value = (0.14, 0.19, 0.26, 1.0)
            bg.inputs[1].default_value = 0.9
        else:
            bg.inputs[0].default_value = (0.87, 0.92, 0.96, 1.0)
            bg.inputs[1].default_value = 0.85

    def _add_sun(name: str, energy: float, rot_deg: tuple[float, float, float], color: tuple[float, float, float]) -> None:
        ld = bpy.data.lights.new(name, type="SUN")
        ld.energy = energy
        ld.color = color
        lo = bpy.data.objects.new(name, ld)
        scene.collection.objects.link(lo)
        lo.rotation_euler = tuple(math.radians(a) for a in rot_deg)

    if showcase:
        _add_sun("_BP_KeySun", 3.4, (42.0, 12.0, -35.0), (1.0, 0.97, 0.92))
        _add_sun("_BP_FillSun", 1.1, (55.0, 0.0, 120.0), (0.76, 0.88, 1.0))
        _add_sun("_BP_RimSun", 1.8, (28.0, 0.0, 165.0), (0.95, 0.98, 1.0))
    else:
        _add_sun("_BP_KeySun", 2.4, (45.0, 15.0, -35.0), (1.0, 0.99, 0.97))
        _add_sun("_BP_FillSun", 0.9, (60.0, 0.0, 135.0), (0.85, 0.92, 1.0))


def add_showcase_waterplane(span: float) -> bpy.types.Object:
    bm_col = boat_cad.ensure_collection("Studio")
    me = bpy.data.meshes.new("_BP_WaterPlane")
    s = max(30.0, span * 4.0)
    me.from_pydata([(-s, -s, 0.0), (s, -s, 0.0), (s, s, 0.0), (-s, s, 0.0)], [], [(0, 1, 2, 3)])
    mat = bpy.data.materials.new("_BP_WaterMat")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (0.04, 0.11, 0.17, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.08
    bsdf.inputs["Specular IOR Level" if "Specular IOR Level" in bsdf.inputs else "Specular"].default_value = 0.7
    me.materials.append(mat)
    ob = bpy.data.objects.new("_BP_WaterPlane", me)
    bm_col.objects.link(ob)
    return ob


def render_with_safe_denoise(scene: bpy.types.Scene) -> None:
    try:
        bpy.ops.render.render(write_still=True)
    except RuntimeError as exc:
        if "OpenImageDenoiser" in str(exc) or "denoise" in str(exc).lower():
            scene.cycles.use_denoising = False
            bpy.ops.render.render(write_still=True)
        else:
            raise


def main() -> None:
    args = parse_args()
    inspect_model.load_scene(args.input)
    out_dir = Path(args.out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)

    preset = QUALITY_PRESETS[args.quality]
    res_x, res_y = preset["res_x"], preset["res_y"]
    aspect = res_x / res_y

    views: list[str] = []
    for token in [v.strip() for v in args.views.split(",") if v.strip()]:
        if token == "all":
            expanded = DEFAULT_VIEWS
        elif token == "blueprint":
            expanded = BLUEPRINT_VIEWS
        elif token == "showcase":
            expanded = SHOWCASE_VIEWS
        else:
            expanded = [token]
        for v in expanded:
            if v not in views:
                views.append(v)

    if args.clay:
        apply_clay_override()

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = preset["samples"]
    scene.cycles.max_bounces = preset["bounces"]
    scene.cycles.use_denoising = sys.platform == "win32" or sys.platform == "darwin"
    scene.render.resolution_x = res_x
    scene.render.resolution_y = res_y
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA" if args.transparent else "RGB"
    scene.render.film_transparent = bool(args.transparent)

    is_showcase = args.quality == "showcase" and not args.transparent
    setup_lighting(showcase=is_showcase)

    mesh_objs = [ob for ob in scene.objects if ob.type == "MESH" and inspect_model.classify_object(ob) != "studio"]
    hull_app_objs = [ob for ob in mesh_objs if inspect_model.classify_object(ob) != "rig"]
    if not hull_app_objs:
        hull_app_objs = mesh_objs

    hull_center, hull_size = bbox_of(hull_app_objs)
    full_center, full_size = bbox_of(mesh_objs)

    if is_showcase:
        add_showcase_waterplane(max(hull_size.x, hull_size.y))

    cam_data = bpy.data.cameras.new("_BP_Cam")
    cam_data.sensor_fit = "HORIZONTAL"
    cam_data.clip_start = 0.05
    cam_data.clip_end = 500.0
    cam_obj = bpy.data.objects.new("_BP_Cam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    hull_dist = max(hull_size.x, hull_size.y, hull_size.z, 1.0) * 2.4
    full_dist = max(full_size.x, full_size.y, full_size.z, 1.0) * 2.2

    def _ortho_scale(world_w: float, world_h: float, margin: float = 1.18) -> float:
        return max(world_w * margin, world_h * margin * aspect, 0.5)

    view_defs: dict[str, dict[str, Any]] = {
        "side": {
            "type": "ORTHO",
            "center": hull_center,
            "offset": Vector((0.0, -1.0, 0.0)),
            "up": Vector((0.0, 0.0, 1.0)),
            "dist": hull_dist,
            "ortho_scale": _ortho_scale(hull_size.x, hull_size.z, 1.16),
            "framing": "hull_appendages",
        },
        "top": {
            "type": "ORTHO",
            "center": hull_center,
            "offset": Vector((0.0, 0.0, 1.0)),
            "up": Vector((0.0, 1.0, 0.0)),
            "dist": hull_dist,
            "ortho_scale": _ortho_scale(hull_size.x, hull_size.y, 1.16),
            "framing": "hull_appendages",
        },
        "side_full": {
            "type": "ORTHO",
            "center": full_center,
            "offset": Vector((0.0, -1.0, 0.0)),
            "up": Vector((0.0, 0.0, 1.0)),
            "dist": full_dist,
            "ortho_scale": _ortho_scale(full_size.x, full_size.z, 1.08),
            "framing": "full",
        },
        "top_full": {
            "type": "ORTHO",
            "center": full_center,
            "offset": Vector((0.0, 0.0, 1.0)),
            "up": Vector((0.0, 1.0, 0.0)),
            "dist": full_dist,
            "ortho_scale": _ortho_scale(full_size.x, full_size.y, 1.08),
            "framing": "full",
        },
        "bottom": {
            "type": "ORTHO",
            "center": hull_center,
            "offset": Vector((0.0, 0.0, -1.0)),
            "up": Vector((0.0, -1.0, 0.0)),
            "dist": hull_dist,
            "ortho_scale": _ortho_scale(hull_size.x, hull_size.y, 1.16),
            "framing": "hull_appendages",
        },
        "bow": {
            "type": "ORTHO",
            "center": hull_center,
            "offset": Vector((1.0, 0.0, 0.0)),
            "up": Vector((0.0, 0.0, 1.0)),
            "dist": hull_dist,
            "ortho_scale": _ortho_scale(hull_size.y, hull_size.z, 1.24),
            "framing": "hull_appendages",
        },
        "stern": {
            "type": "ORTHO",
            "center": hull_center,
            "offset": Vector((-1.0, 0.0, 0.0)),
            "up": Vector((0.0, 0.0, 1.0)),
            "dist": hull_dist,
            "ortho_scale": _ortho_scale(hull_size.y, hull_size.z, 1.24),
            "framing": "hull_appendages",
        },
        "iso_bow": {
            "type": "PERSP",
            "center": hull_center,
            "offset": Vector((math.cos(math.radians(-38.0)), math.sin(math.radians(-38.0)), math.tan(math.radians(16.0)))).normalized(),
            "up": Vector((0.0, 0.0, 1.0)),
            "dist": max(hull_size.x, hull_size.y, hull_size.z) * 1.45,
            "lens": 42.0,
            "framing": "hull_appendages",
        },
        "iso_stern": {
            "type": "PERSP",
            "center": hull_center,
            "offset": Vector((math.cos(math.radians(-142.0)), math.sin(math.radians(-142.0)), math.tan(math.radians(18.0)))).normalized(),
            "up": Vector((0.0, 0.0, 1.0)),
            "dist": max(hull_size.x, hull_size.y, hull_size.z) * 1.45,
            "lens": 42.0,
            "framing": "hull_appendages",
        },
        "full_rig_iso": {
            "type": "PERSP",
            "center": full_center,
            "offset": Vector((math.cos(math.radians(-42.0)), math.sin(math.radians(-42.0)), math.tan(math.radians(12.0)))).normalized(),
            "up": Vector((0.0, 0.0, 1.0)),
            "dist": max(full_size.x, full_size.y, full_size.z) * 1.45,
            "lens": 38.0,
            "framing": "full",
        },
    }

    if args.cameras and Path(args.cameras).is_file():
        custom = json.loads(Path(args.cameras).read_text(encoding="utf-8"))
        for cam_spec in custom:
            cname = cam_spec["name"]
            az = math.radians(float(cam_spec.get("azimuth_deg", -40.0)))
            el = math.radians(float(cam_spec.get("elevation_deg", 15.0)))
            is_full = cam_spec.get("framing", "hull") == "full"
            ctr = (full_center if is_full else hull_center) + Vector(cam_spec.get("target_offset", [0.0, 0.0, 0.0]))
            sz = full_size if is_full else hull_size
            dscale = float(cam_spec.get("dist_scale", 1.45))
            vec = Vector((math.cos(el) * math.cos(az), math.cos(el) * math.sin(az), math.sin(el))).normalized()
            view_defs[cname] = {
                "type": "PERSP",
                "center": ctr,
                "offset": vec,
                "up": Vector((0.0, 0.0, 1.0)),
                "dist": max(sz.x, sz.y, sz.z) * dscale,
                "lens": float(cam_spec.get("lens_mm", 45.0)),
                "framing": "full" if is_full else "hull_appendages",
            }
            if cname not in views:
                views.append(cname)

    fixed_ortho_scale = None
    if args.ortho_scale and args.px_per_m:
        if abs(args.ortho_scale - res_x / args.px_per_m) > 1e-3:
            raise SystemExit("--ortho-scale and --px-per-m disagree")
    if args.ortho_scale:
        fixed_ortho_scale = float(args.ortho_scale)
    elif args.px_per_m:
        fixed_ortho_scale = res_x / float(args.px_per_m)
    if fixed_ortho_scale:
        if fixed_ortho_scale <= 0:
            raise SystemExit("--ortho-scale/--px-per-m must be positive")
        for vd in view_defs.values():
            if vd["type"] == "ORTHO":
                vd["ortho_scale"] = fixed_ortho_scale

    meta: dict[str, Any] = {
        "quality": args.quality,
        "res_x": res_x,
        "res_y": res_y,
        "clay": bool(args.clay),
        "fixed_ortho_scale": fixed_ortho_scale,
        "fixed_px_per_m": round(res_x / fixed_ortho_scale, 5) if fixed_ortho_scale else None,
        "transparent": bool(args.transparent),
        "hull_center": [round(float(v), 4) for v in hull_center],
        "hull_size": [round(float(v), 4) for v in hull_size],
        "full_center": [round(float(v), 4) for v in full_center],
        "full_size": [round(float(v), 4) for v in full_size],
        "views": {},
    }

    rendered_files: dict[str, str] = {}
    for vname in views:
        if vname not in view_defs:
            print(f"[render_views] unknown view '{vname}', skipping")
            continue
        vd = view_defs[vname]
        cam_data.type = vd["type"]
        if vd["type"] == "ORTHO":
            cam_data.ortho_scale = vd["ortho_scale"]
        else:
            cam_data.lens = vd["lens"]
        cam_loc = vd["center"] + vd["offset"] * vd["dist"]
        r_vec, u_vec, f_vec = aim_camera_orthonormal(cam_obj, cam_loc, vd["center"], vd["up"])

        out_png = out_dir / f"{vname}.png"
        scene.render.filepath = str(out_png)
        render_with_safe_denoise(scene)
        rendered_files[vname] = str(out_png)

        vmeta: dict[str, Any] = {
            "file": out_png.name,
            "type": vd["type"],
            "framing": vd["framing"],
            "center": [round(float(c), 5) for c in vd["center"]],
            "right": [round(float(c), 6) for c in r_vec],
            "up": [round(float(c), 6) for c in u_vec],
            "forward": [round(float(c), 6) for c in f_vec],
        }
        if vd["type"] == "ORTHO":
            vmeta["ortho_scale"] = round(float(vd["ortho_scale"]), 5)
            vmeta["px_per_m"] = round(res_x / float(vd["ortho_scale"]), 5)
        else:
            vmeta["lens_mm"] = float(vd["lens"])
        meta["views"][vname] = vmeta

    (out_dir / "render_meta.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8")
    print("@@JSON " + json.dumps({"out_dir": str(out_dir), "views": rendered_files}), flush=True)


if __name__ == "__main__":
    main()

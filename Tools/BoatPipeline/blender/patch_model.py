"""Direct Blender geometry, proportion, symmetry, appendage, and material patch engine."""
from __future__ import annotations

import argparse
import fnmatch
import importlib.util
import json
import math
import sys
from collections import deque
from pathlib import Path
from typing import Any

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))
import boat_cad  # noqa: E402
import inspect_model  # noqa: E402


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser(description="Apply patch.json geometry/material fixes to a boat model.")
    ap.add_argument("--input", required=True, help="Input .blend or .glb/.obj/.fbx")
    ap.add_argument("--patch", required=True, help="Path to patch.json")
    ap.add_argument("--output", required=True, help="Output .blend path")
    ap.add_argument("--spec", default=None, help="Optional spec.json path")
    return ap.parse_args(argv)


def _match_objects(selectors: list[str] | None, default_category: str | None = None) -> list[bpy.types.Object]:
    meshes = [ob for ob in bpy.context.scene.objects if ob.type == "MESH" and inspect_model.classify_object(ob) != "studio"]
    if not selectors:
        if default_category:
            matched = [ob for ob in meshes if inspect_model.classify_object(ob) == default_category]
            return matched or meshes
        return meshes
    out: list[bpy.types.Object] = []
    for ob in meshes:
        cat = inspect_model.classify_object(ob)
        for sel in selectors:
            if sel == "*" or sel == f"@{cat}" or fnmatch.fnmatchcase(ob.name, sel) or ob.name == sel:
                out.append(ob)
                break
    return out


def _bake_world_transform(objs: list[bpy.types.Object]) -> None:
    """Apply world transforms into mesh vertex data and reset object transforms to identity."""
    for ob in objs:
        if ob.type != "MESH":
            continue
        if ob.matrix_world != Matrix.Identity(4):
            ob.data.transform(ob.matrix_world)
            ob.matrix_world = Matrix.Identity(4)
            ob.data.update()


def _all_mesh_verts(objs: list[bpy.types.Object]) -> np.ndarray:
    return inspect_model.world_verts(objs)


def _smoothstep(edge0: float, edge1: float, x: float) -> float:
    t = float(np.clip((x - edge0) / max(edge1 - edge0, 1e-6), 0.0, 1.0))
    return t * t * (3.0 - 2.0 * t)


def op_align_frame(op: dict[str, Any], spec: dict[str, Any]) -> str:
    all_meshes = _match_objects(None)
    _bake_world_transform(all_meshes)

    up_mode = str(op.get("up", "auto")).lower()
    if up_mode == "y":
        rot_x = Matrix.Rotation(math.radians(90.0), 4, "X")
        for ob in all_meshes:
            ob.data.transform(rot_x)
            ob.data.update()

    hull_objs = _match_objects(op.get("hull_objects"), default_category="hull")
    hull_pts = _all_mesh_verts(hull_objs)
    bow_mode = str(op.get("bow", "auto")).lower()
    if bow_mode == "auto":
        bow_mode = inspect_model.detect_orientation(hull_pts)["bow_axis"]
    rot_deg = {"+x": 0.0, "-x": 180.0, "+y": -90.0, "-y": 90.0}.get(bow_mode, 0.0)
    if rot_deg != 0.0:
        rot_z = Matrix.Rotation(math.radians(rot_deg), 4, "Z")
        for ob in all_meshes:
            ob.data.transform(rot_z)
            ob.data.update()

    hull_pts = _all_mesh_verts(hull_objs)
    if len(hull_pts) > 0:
        mn, mx = hull_pts.min(axis=0), hull_pts.max(axis=0)
        dx = -0.5 * (mn[0] + mx[0]) if op.get("center_x", True) else 0.0
        dy = -0.5 * (mn[1] + mx[1]) if op.get("center_y", True) else 0.0
        if "z_shift" in op:
            dz = float(op["z_shift"])
        elif op.get("waterline_to_zero", True):
            wl = float(op.get("waterlineOffsetY", spec.get("waterlineOffsetY", 0.0)))
            dz = -float(mn[2]) - wl
        else:
            dz = 0.0
        tmat = Matrix.Translation(Vector((dx, dy, dz)))
        for ob in all_meshes:
            ob.data.transform(tmat)
            ob.data.update()
        return f"bow={bow_mode}, shift=({dx:.3f}, {dy:.3f}, {dz:.3f})"
    return f"bow={bow_mode}, empty hull"


def op_scale_to_spec(op: dict[str, Any], spec: dict[str, Any]) -> str:
    targets = _match_objects(op.get("objects"))
    _bake_world_transform(targets)
    hull_objs = _match_objects(op.get("hull_objects"), default_category="hull")
    hull_pts = _all_mesh_verts(hull_objs)
    if len(hull_pts) == 0:
        return "skipped (no vertices)"
    mn, mx = hull_pts.min(axis=0), hull_pts.max(axis=0)
    cur_loa = max(float(mx[0] - mn[0]), 1e-5)
    cur_beam = max(float(mx[1] - mn[1]), 1e-5)
    cur_depth = max(float(mx[2] - mn[2]), 1e-5)

    if "uniform" in op:
        sx = sy = sz = float(op["uniform"])
    elif any(k in op for k in ("sx", "sy", "sz")):
        sx = float(op.get("sx", 1.0))
        sy = float(op.get("sy", 1.0))
        sz = float(op.get("sz", 1.0))
    else:
        use_spec = bool(op.get("from_spec", True))
        t_loa = op.get("target_loa", spec.get("loa") if use_spec else None)
        t_beam = op.get("target_beam", spec.get("beam") if use_spec else None)
        t_depth = op.get("target_depth", spec.get("hullDepth") if use_spec else None)
        sx = float(t_loa) / cur_loa if t_loa else 1.0
        sy = float(t_beam) / cur_beam if t_beam else sx
        sz = float(t_depth) / cur_depth if t_depth else (0.5 * (sx + sy) if op.get("preserve_aspect_z") else 1.0)

    anchor_z = float(op.get("anchor_z", 0.0))
    mat = (
        Matrix.Translation(Vector((0.0, 0.0, anchor_z)))
        @ Matrix.Diagonal((sx, sy, sz, 1.0))
        @ Matrix.Translation(Vector((0.0, 0.0, -anchor_z)))
    )
    for ob in targets:
        ob.data.transform(mat)
        ob.data.update()
    if op.get("scale_pivots", False):
        for ob in bpy.context.scene.objects:
            if ob.type == "EMPTY":
                ob.location = Vector((ob.location.x * sx, ob.location.y * sy, anchor_z + (ob.location.z - anchor_z) * sz))
    return f"scale=({sx:.4f}, {sy:.4f}, {sz:.4f})"


def op_deform_hull_stations(op: dict[str, Any], spec: dict[str, Any]) -> str:
    targets = _match_objects(op.get("objects"), default_category="hull")
    _bake_world_transform(targets)
    all_pts = _all_mesh_verts(targets)
    if len(all_pts) == 0:
        return "skipped (no vertices)"

    x_min, x_max = float(all_pts[:, 0].min()), float(all_pts[:, 0].max())
    x_mid = 0.5 * (x_min + x_max)
    half_loa = max(0.5 * (x_max - x_min), 1e-5)

    # Precompute local [z_lo, z_hi] envelope across 24 longitudinal bins so sheer/keel blending tracks local section height
    n_bins = 24
    bin_xs = np.linspace(x_min, x_max, n_bins)
    win = 0.7 * (2.0 * half_loa / max(n_bins - 1, 1))
    z_lo_tbl: list[tuple[float, float]] = []
    z_hi_tbl: list[tuple[float, float]] = []
    global_zlo, global_zhi = float(all_pts[:, 2].min()), float(all_pts[:, 2].max())
    for bx in bin_xs:
        u_b = float(np.clip((bx - x_mid) / half_loa, -1.0, 1.0))
        sel = all_pts[np.abs(all_pts[:, 0] - bx) <= win]
        if len(sel) >= 4:
            z_lo_tbl.append((u_b, float(sel[:, 2].min())))
            z_hi_tbl.append((u_b, float(sel[:, 2].max())))
        else:
            z_lo_tbl.append((u_b, global_zlo))
            z_hi_tbl.append((u_b, global_zhi))

    beam_scale_u = op.get("beam_scale_u")
    sheer_dz_u = op.get("sheer_dz_u")
    keel_dz_u = op.get("keel_dz_u")
    bow_rake_dx_z = op.get("bow_rake_dx_z")
    chine_flare_u = op.get("chine_flare_u")

    moved_verts = 0
    for ob in targets:
        me = ob.data
        for v in me.vertices:
            x, y, z = float(v.co.x), float(v.co.y), float(v.co.z)
            u = float(np.clip((x - x_mid) / half_loa, -1.0, 1.0))
            zlo = boat_cad.pchip_interp(z_lo_tbl, u)
            zhi = max(zlo + 0.02, boat_cad.pchip_interp(z_hi_tbl, u))
            vz = float(np.clip((z - zlo) / (zhi - zlo), 0.0, 1.0))

            if beam_scale_u:
                y *= boat_cad.pchip_interp(beam_scale_u, u)
            if chine_flare_u:
                cf = boat_cad.pchip_interp(chine_flare_u, u)
                y *= 1.0 + (cf - 1.0) * _smoothstep(0.25, 0.85, vz)
            if sheer_dz_u:
                z += (vz ** 1.35) * boat_cad.pchip_interp(sheer_dz_u, u)
            if keel_dz_u:
                z += ((1.0 - vz) ** 1.35) * boat_cad.pchip_interp(keel_dz_u, u)
            if bow_rake_dx_z and u > 0.45:
                dx = boat_cad.pchip_interp(bow_rake_dx_z, vz)
                x += _smoothstep(0.45, 0.96, u) * dx

            v.co = Vector((x, y, z))
            moved_verts += 1
        me.update()
        boat_cad.fix_normals_and_volume(ob)
        boat_cad.set_auto_smooth(me, float(op.get("sharp_deg", 38.0)))
    return f"deformed {moved_verts} verts across {len(targets)} object(s)"


def op_symmetrize(op: dict[str, Any], spec: dict[str, Any]) -> str:
    targets = _match_objects(op.get("objects"), default_category="hull")
    _bake_world_transform(targets)
    dir_raw = str(op.get("direction", "+Y_TO_-Y")).upper()
    bmesh_dir = "-Y" if dir_raw in ("-Y_TO_+Y", "-Y", "STBD_TO_PORT") else "Y"
    tol = float(op.get("dist", 1e-4))
    for ob in targets:
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        bmesh.ops.symmetrize(bm, input=bm.verts[:] + bm.edges[:] + bm.faces[:], direction=bmesh_dir, dist=tol)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(ob.data)
        bm.free()
        ob.data.update()
        boat_cad.fix_normals_and_volume(ob)
        boat_cad.set_auto_smooth(ob.data, float(op.get("sharp_deg", 38.0)))
    return f"symmetrized {len(targets)} object(s) ({bmesh_dir})"


def op_transform_objects(op: dict[str, Any], spec: dict[str, Any]) -> str:
    targets = _match_objects(op.get("objects"))
    dx, dy, dz = map(float, op.get("translate", [0.0, 0.0, 0.0]))
    rx, ry, rz = (math.radians(float(a)) for a in op.get("rotate_deg", [0.0, 0.0, 0.0]))
    sx, sy, sz = map(float, op.get("scale", [1.0, 1.0, 1.0]))
    t_mat = (
        Matrix.Translation(Vector((dx, dy, dz)))
        @ Euler((rx, ry, rz), "XYZ").to_matrix().to_4x4()
        @ Matrix.Diagonal((sx, sy, sz, 1.0))
    )
    apply_tf = bool(op.get("apply_transform", True))
    for ob in targets:
        if apply_tf:
            _bake_world_transform([ob])
            ob.data.transform(t_mat)
            ob.data.update()
        else:
            ob.matrix_world = t_mat @ ob.matrix_world
    return f"transformed {len(targets)} object(s)"


def op_delete_objects(op: dict[str, Any], spec: dict[str, Any]) -> str:
    patterns = op.get("objects") or []
    removed = []
    for ob in list(bpy.context.scene.objects):
        for pat in patterns:
            if fnmatch.fnmatchcase(ob.name, pat) or ob.name == pat:
                removed.append(ob.name)
                bpy.data.objects.remove(ob, do_unlink=True)
                break
    return f"deleted {len(removed)} object(s): {removed}"


def _build_material_from_dict(mcfg: dict[str, Any] | None, default_name: str = "PartMat") -> bpy.types.Material | None:
    if not mcfg:
        return None
    kind = mcfg.get("type", "carbon_fiber")
    name = mcfg.get("name", default_name)
    rgb = mcfg.get("rgb", [0.9, 0.9, 0.9])
    if kind == "gelcoat":
        return boat_cad.mat_gelcoat(name, rgb, rough=float(mcfg.get("rough", 0.14)), coat=float(mcfg.get("coat", 0.85)))
    if kind == "metallic_paint":
        return boat_cad.mat_metallic_paint(name, rgb, metallic=float(mcfg.get("metallic", 0.65)), rough=float(mcfg.get("rough", 0.22)))
    if kind == "carbon_fiber":
        return boat_cad.mat_carbon_fiber(name, base_rgb=mcfg.get("rgb", [0.028, 0.03, 0.035]), rough=float(mcfg.get("rough", 0.24)))
    if kind == "nonskid_deck":
        return boat_cad.mat_nonskid_deck(name, rgb=mcfg.get("rgb", [0.12, 0.13, 0.15]), rough=float(mcfg.get("rough", 0.82)))
    if kind == "metal":
        return boat_cad.mat_metal(name, rgb=mcfg.get("rgb", [0.78, 0.80, 0.82]), rough=float(mcfg.get("rough", 0.25)), metallic=float(mcfg.get("metallic", 0.95)))
    if kind == "sailcloth":
        return boat_cad.mat_sailcloth(name, rgb=mcfg.get("rgb", [0.07, 0.075, 0.085]), rough=float(mcfg.get("rough", 0.42)))
    if kind == "image_pbr":
        return boat_cad.mat_image_pbr(
            name,
            basecolor_path=mcfg.get("basecolor_path", ""),
            roughness_path=mcfg.get("roughness_path"),
            metallic=float(mcfg.get("metallic", 0.0)),
            rough=float(mcfg.get("rough", 0.22)),
            coat=float(mcfg.get("coat", 0.7)),
        )
    return boat_cad.mat_gelcoat(name, rgb)


def op_replace_part(op: dict[str, Any], spec: dict[str, Any]) -> str:
    if op.get("delete_existing"):
        op_delete_objects({"objects": op["delete_existing"]}, spec)

    kind = op["kind"]
    name = op.get("name", kind)
    params = dict(op.get("params") or {})
    mat = _build_material_from_dict(op.get("material"), default_name=f"{name}_Mat")
    created: list[str] = []

    def _mirror_pts(pts: list[list[float]], sign_y: float) -> list[list[float]]:
        return [[float(p[0]), sign_y * float(p[1]), float(p[2])] for p in pts]

    if kind == "swept_foil":
        mirror = bool(op.get("mirror_y", False))
        sides = [("Port", 1.0), ("Stbd", -1.0)] if mirror else [("", 1.0)]
        for sfx, sy in sides:
            oname = f"{name}_{sfx}" if sfx else name
            pts = _mirror_pts(params["path"], sy)
            ob = boat_cad.build_swept_foil(
                oname,
                pts,
                params["chords"],
                params.get("thickness", 0.12),
                le_fraction=float(params.get("le_fraction", 0.35)),
                camber=float(params.get("camber", 0.0)),
                rake_deg=float(params.get("rake_deg", 0.0)),
                mat=mat,
                collection=op.get("collection", "Appendages"),
            )
            created.append(ob.name)
    elif kind == "torpedo_bulb":
        mirror = bool(op.get("mirror_y", False))
        sides = [("Port", 1.0), ("Stbd", -1.0)] if mirror else [("", 1.0)]
        cx, cy, cz = params["center"]
        for sfx, sy in sides:
            oname = f"{name}_{sfx}" if sfx else name
            ob = boat_cad.build_torpedo_bulb(
                oname,
                (cx, sy * cy, cz),
                length=float(params.get("length", 1.4)),
                radius=float(params.get("radius", 0.08)),
                mat=mat,
                collection=op.get("collection", "Appendages"),
            )
            created.append(ob.name)
    elif kind == "rudder_tfoil":
        x = float(params.get("x", -0.5 * float(spec.get("loa", 10.0))))
        y = float(params.get("y", 0.0))
        z_top = float(params.get("z_top", 0.6))
        z_tip = float(params.get("z_tip", -float(spec.get("draft", 2.0))))
        c_top = float(params.get("chord_top", 0.35))
        c_tip = float(params.get("chord_tip", 0.25))
        ob_blade = boat_cad.build_swept_foil(
            f"{name}_Blade",
            [(x, y, z_top), (x - 0.08, y, z_tip)],
            [c_top, c_tip],
            float(params.get("tc", 0.11)),
            mat=mat,
            collection="Appendages",
        )
        created.append(ob_blade.name)
        elev_span = float(params.get("elevator_span", 1.2))
        if elev_span > 0:
            ec = float(params.get("elevator_chord", 0.20))
            ob_elev = boat_cad.build_swept_foil(
                f"{name}_Elevator",
                [(x - 0.14, y - 0.5 * elev_span, z_tip + 0.02), (x - 0.08, y, z_tip), (x - 0.14, y + 0.5 * elev_span, z_tip + 0.02)],
                [ec * 0.6, ec, ec * 0.6],
                0.10,
                mat=mat,
                collection="Appendages",
            )
            created.append(ob_elev.name)
    elif kind == "mast":
        ob = boat_cad.build_mast(
            name,
            params.get("base_xyz", [0.4, 0.0, 1.0]),
            float(params.get("height", spec.get("mastHeight", 16.0))),
            chord_base=float(params.get("chord_base", 0.28)),
            chord_top=float(params.get("chord_top", 0.14)),
            rake_deg=float(params.get("rake_deg", 2.0)),
            mat=mat,
        )
        created.append(ob.name)
    elif kind == "bowsprit":
        ob = boat_cad.build_bowsprit(
            name,
            float(params["x0"]),
            float(params["z0"]),
            float(params.get("r0", 0.08)),
            float(params["x1"]),
            float(params["z1"]),
            float(params.get("r1", 0.04)),
            y=float(params.get("y", 0.0)),
            mat=mat,
        )
        created.append(ob.name)
    elif kind == "sail":
        ob = boat_cad.build_sail(
            name,
            params["luff_bottom"],
            params["luff_top"],
            params["clew"],
            head_aft=params.get("head_aft"),
            camber=float(params.get("camber", 0.07)),
            twin_skin=bool(params.get("twin_skin", False)),
            mat=mat,
        )
        created.append(ob.name)
    elif kind == "lofted_hull":
        ob = boat_cad.build_lofted_hull(
            name,
            float(params.get("loa", spec.get("loa", 10.0))),
            params["stations"],
            mat=mat,
            collection=op.get("collection", "Hull"),
        )
        created.append(ob.name)
    elif kind == "catamaran_beam_tramp":
        obs = boat_cad.build_catamaran_beam_and_tramp(
            float(params["x_fore"]),
            float(params["x_aft"]),
            float(params["hull_y_offset"]),
            float(params["z_beam"]),
            beam_chord=float(params.get("beam_chord", 0.45)),
            beam_thick=float(params.get("beam_thick", 0.14)),
        )
        created.extend(o.name for o in obs)
    else:
        raise ValueError(f"Unknown replace_part kind: {kind}")

    return f"built {kind} -> {created}"


def op_clean_mesh(op: dict[str, Any], spec: dict[str, Any]) -> str:
    targets = _match_objects(op.get("objects"))
    weld_dist = float(op.get("weld_dist", 1e-4))
    min_island_frac = float(op.get("min_island_frac", 0.01))
    sharp_deg = float(op.get("sharp_deg", 38.0))
    smart_uv = bool(op.get("smart_uv", False))

    dropped_islands = 0
    for ob in targets:
        me = ob.data
        bm = bmesh.new()
        bm.from_mesh(me)
        if weld_dist > 0:
            bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=weld_dist)
        if min_island_frac > 0 and len(bm.verts) > 0 and len(bm.verts) <= 120000:
            bm.verts.ensure_lookup_table()
            visited = bytearray(len(bm.verts))
            islands: list[list[bmesh.types.BMVert]] = []
            for v in bm.verts:
                if visited[v.index]:
                    continue
                comp: list[bmesh.types.BMVert] = []
                q = deque([v])
                visited[v.index] = 1
                while q:
                    cur = q.popleft()
                    comp.append(cur)
                    for e in cur.link_edges:
                        ov = e.other_vert(cur)
                        if not visited[ov.index]:
                            visited[ov.index] = 1
                            q.append(ov)
                islands.append(comp)
            if len(islands) > 1:
                biggest = max(len(c) for c in islands)
                drop_verts = [v for c in islands if len(c) < biggest * min_island_frac for v in c]
                if drop_verts:
                    bmesh.ops.delete(bm, geom=drop_verts, context="VERTS")
                    dropped_islands += 1

        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(me)
        bm.free()
        boat_cad.fix_normals_and_volume(ob)
        boat_cad.set_auto_smooth(me, sharp_deg)
        if op.get("weighted_normal", True):
            boat_cad.add_weighted_normal(ob, apply_mod=True)
        if smart_uv and len(me.uv_layers) == 0 and len(me.polygons) > 0:
            try:
                bpy.ops.object.select_all(action="DESELECT")
                ob.select_set(True)
                bpy.context.view_layer.objects.active = ob
                bpy.ops.object.mode_set(mode="EDIT")
                bpy.ops.mesh.select_all(action="SELECT")
                bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.02)
                bpy.ops.object.mode_set(mode="OBJECT")
            except Exception:
                try:
                    bpy.ops.object.mode_set(mode="OBJECT")
                except Exception:
                    pass
    return f"cleaned {len(targets)} object(s), pruned_island_meshes={dropped_islands}"


def op_upgrade_materials(op: dict[str, Any], spec: dict[str, Any]) -> str:
    assignments = op.get("assignments") or []
    applied = 0
    for item in assignments:
        targets = _match_objects(item.get("objects"))
        mat = _build_material_from_dict(item.get("material"), default_name="UpgradedMat")
        if not mat:
            continue
        slot_idx = item.get("slot")
        for ob in targets:
            if slot_idx is None or len(ob.data.materials) == 0:
                ob.data.materials.clear()
                ob.data.materials.append(mat)
            elif 0 <= int(slot_idx) < len(ob.data.materials):
                ob.data.materials[int(slot_idx)] = mat
            applied += 1
    return f"updated materials on {applied} target(s)"


def op_sync_pivots(op: dict[str, Any], spec: dict[str, Any]) -> str:
    pivots = op.get("pivots") or spec.get("pivots") or {}
    loa = float(spec.get("loa", 10.0))
    hull_objs = _match_objects(None, default_category="hull")
    parent = hull_objs[0] if len(hull_objs) == 1 else None
    placed = boat_cad.place_pivots(pivots, parent=parent, loa=loa)
    return f"synced {len(placed)} pivot(s)"


def op_python_hook(op: dict[str, Any], spec: dict[str, Any]) -> str:
    script_path = Path(op["script"])
    if not script_path.is_file():
        raise FileNotFoundError(f"python_hook script not found: {script_path}")
    mod_spec = importlib.util.spec_from_file_location("_bp_hook", script_path)
    mod = importlib.util.module_from_spec(mod_spec)
    mod_spec.loader.exec_module(mod)  # type: ignore[union-attr]
    res = mod.apply(bpy, bmesh, boat_cad, spec, op.get("params") or {})
    return f"python_hook({script_path.name}): {res}"


DISPATCH = {
    "align_frame": op_align_frame,
    "scale_to_spec": op_scale_to_spec,
    "deform_hull_stations": op_deform_hull_stations,
    "symmetrize": op_symmetrize,
    "transform_objects": op_transform_objects,
    "delete_objects": op_delete_objects,
    "replace_part": op_replace_part,
    "clean_mesh": op_clean_mesh,
    "upgrade_materials": op_upgrade_materials,
    "sync_pivots": op_sync_pivots,
    "python_hook": op_python_hook,
}


def main() -> None:
    args = parse_args()
    inspect_model.load_scene(args.input)
    spec = json.loads(Path(args.spec).read_text(encoding="utf-8")) if args.spec and Path(args.spec).is_file() else {}
    patch_doc = json.loads(Path(args.patch).read_text(encoding="utf-8"))
    ops_list = patch_doc.get("operations") if isinstance(patch_doc, dict) else patch_doc

    applied_log: list[dict[str, str]] = []
    for idx, op in enumerate(ops_list):
        kind = op.get("op")
        if kind not in DISPATCH:
            raise ValueError(f"Unsupported patch op #{idx}: {kind}")
        msg = DISPATCH[kind](op, spec)
        print(f"[patch_model] #{idx} {kind}: {msg}", flush=True)
        applied_log.append({"op": str(kind), "result": msg})

    out_p = Path(args.output)
    out_p.parent.mkdir(parents=True, exist_ok=True)
    try:
        bpy.ops.file.pack_all()
    except Exception:
        pass
    bpy.ops.wm.save_as_mainfile(filepath=str(out_p), compress=True)

    mesh_objs = [ob for ob in bpy.context.scene.objects if ob.type == "MESH" and inspect_model.classify_object(ob) != "studio"]
    pts = inspect_model.world_verts(mesh_objs)
    bb = inspect_model.bbox_summary(pts)
    tris = sum(max(1, len(p.vertices) - 2) for ob in mesh_objs for p in ob.data.polygons)
    print("@@JSON " + json.dumps({
        "output": str(out_p),
        "operations_applied": applied_log,
        "total_tris": tris,
        "bounds": bb,
    }), flush=True)


if __name__ == "__main__":
    main()

"""Headless Blender geometry, dimension, topology, symmetry, and cross-section inspector."""
from __future__ import annotations

import argparse
import json
import math
import os
import re
import sys
from collections import deque
from pathlib import Path
from typing import Any

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.kdtree import KDTree

SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))
import boat_cad  # noqa: E402


RIG_SUBSTRINGS = (
    "mast", "sail", "boom", "spreader", "shroud", "stay",
    "jib", "genoa", "spinnaker", "halyard", "vang", "wingsail",
)
APPENDAGE_SUBSTRINGS = (
    "foil", "wing", "bulb", "rudder", "elev", "dagger", "centerboard",
    "centreboard", "keel", "strut", "arm", "cant", "skeg", "wand",
)
DECK_SUBSTRINGS = (
    "deck", "cockpit", "pod", "tramp", "beam", "rack", "rail", "hatch",
    "arch", "pad", "spine", "net", "sprit", "bowsprit", "prod", "frame",
    "coachroof", "cabin", "cuddy", "doghouse", "casetrunk", "chainplate", "tiller",
    "pulpit", "stanchion", "lifeline", "decal", "windscreen",
)
SKIFF_DECK_TOKENS = {"wings", "wingtramp", "wingtramps", "rack", "racks"}
SPRIT_SUBSTRINGS = ("sprit", "bowsprit", "prod")


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser(description="Inspect boat geometry in Blender.")
    ap.add_argument("--input", required=True, help="Path to .blend, .glb, .gltf, .obj, or .fbx")
    ap.add_argument("--spec", default=None, help="Path to spec.json")
    ap.add_argument("--output", required=True, help="Output inspection.json path")
    return ap.parse_args(argv)


def load_scene(input_path: str) -> None:
    p = Path(input_path)
    ext = p.suffix.lower()
    if ext == ".blend":
        bpy.ops.wm.open_mainfile(filepath=str(p))
        return
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if ext in (".glb", ".gltf"):
        bpy.ops.import_scene.gltf(filepath=str(p))
    elif ext == ".obj":
        if hasattr(bpy.ops.wm, "obj_import"):
            bpy.ops.wm.obj_import(filepath=str(p))
        else:
            bpy.ops.import_scene.obj(filepath=str(p))
    elif ext == ".fbx":
        bpy.ops.import_scene.fbx(filepath=str(p))
    elif ext == ".stl":
        if hasattr(bpy.ops.wm, "stl_import"):
            bpy.ops.wm.stl_import(filepath=str(p))
        else:
            bpy.ops.import_mesh.stl(filepath=str(p))
    else:
        raise ValueError(f"Unsupported model extension: {ext}")


def classify_object(obj: bpy.types.Object) -> str:
    low = obj.name.lower()
    tokens = [t for t in re.split(r"[^a-z0-9]+", low) if t]
    col_names = " ".join(c.name.lower() for c in obj.users_collection)
    if "studio" in col_names:
        return "studio"
    if any(t in ("rig", "rigging") for t in tokens) or any(sub in t for t in tokens for sub in RIG_SUBSTRINGS):
        return "rig"
    if "rig" in col_names.split() or "rig_reference" in col_names:
        return "rig"  # master contract collection is authoritative
    if (
        "wingtramp" in low
        or "tramp" in low
        or any(t in SKIFF_DECK_TOKENS for t in tokens)
    ) and not any(k in low for k in ("foil", "rudder", "elev", "keel", "dagger", "mast", "sail")):
        return "deck"
    if any(sub in t for t in tokens for sub in APPENDAGE_SUBSTRINGS) or "appendage" in col_names:
        return "appendage"
    if any(sub in t for t in tokens for sub in DECK_SUBSTRINGS) or "deck" in col_names:
        return "deck"
    if "hull" in low or "bustle" in low or "hull" in col_names:
        return "hull"
    return "hull"


def is_sprit(obj: bpy.types.Object) -> bool:
    low = obj.name.lower()
    return any(s in low for s in SPRIT_SUBSTRINGS)


def world_verts(objs: list[bpy.types.Object], max_per_obj: int | None = None) -> np.ndarray:
    chunks: list[np.ndarray] = []
    deps = bpy.context.evaluated_depsgraph_get()
    for ob in objs:
        ev = ob.evaluated_get(deps)
        me = ev.to_mesh()
        if me is None or len(me.vertices) == 0:
            if me is not None:
                ev.to_mesh_clear()
            continue
        arr = np.empty(len(me.vertices) * 3, dtype=float)
        me.vertices.foreach_get("co", arr)
        pts = arr.reshape(-1, 3)
        if max_per_obj and len(pts) > max_per_obj:
            step = max(1, len(pts) // max_per_obj)
            pts = pts[::step]
        mat = np.asarray(ob.matrix_world, dtype=float)
        pts_h = np.hstack([pts, np.ones((len(pts), 1), dtype=float)])
        world_p = (pts_h @ mat.T)[:, :3]
        chunks.append(world_p)
        ev.to_mesh_clear()
    if not chunks:
        return np.zeros((0, 3), dtype=float)
    return np.vstack(chunks)


def bbox_summary(pts: np.ndarray) -> dict[str, Any] | None:
    if len(pts) == 0:
        return None
    mn = pts.min(axis=0)
    mx = pts.max(axis=0)
    sz = mx - mn
    ctr = 0.5 * (mn + mx)
    return {
        "min": [round(float(v), 4) for v in mn],
        "max": [round(float(v), 4) for v in mx],
        "size": [round(float(v), 4) for v in sz],
        "center": [round(float(v), 4) for v in ctr],
    }


def analyze_object_topology(obj: bpy.types.Object) -> dict[str, Any]:
    deps = bpy.context.evaluated_depsgraph_get()
    ev = obj.evaluated_get(deps)
    me = ev.to_mesh()
    if me is None:
        return {"name": obj.name, "verts": 0, "tris": 0}
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    n_verts = len(bm.verts)
    n_tris = sum(max(1, len(f.verts) - 2) for f in bm.faces)
    non_manifold = sum(1 for e in bm.edges if not e.is_manifold)
    zero_area = sum(1 for f in bm.faces if f.calc_area() < 1e-9)

    # Signed volume in world-scaled coordinates (for closed or nearly closed meshes)
    vol = 0.0
    for f in bm.faces:
        if len(f.verts) >= 3:
            v0 = f.verts[0].co
            for i in range(1, len(f.verts) - 1):
                vol += v0.dot(f.verts[i].co.cross(f.verts[i + 1].co))
    vol /= 6.0

    # Count loose vertex islands
    islands = 0
    if n_verts > 0 and n_verts <= 120000:
        visited = bytearray(n_verts)
        for v in bm.verts:
            if visited[v.index]:
                continue
            islands += 1
            q = deque([v])
            visited[v.index] = 1
            while q:
                cur = q.popleft()
                for e in cur.link_edges:
                    ov = e.other_vert(cur)
                    if not visited[ov.index]:
                        visited[ov.index] = 1
                        q.append(ov)
    else:
        islands = 1 if n_verts > 0 else 0

    has_uv = len(me.uv_layers) > 0
    mats = [m.name for m in obj.data.materials if m is not None]
    bm.free()
    ev.to_mesh_clear()

    is_closed = non_manifold == 0 and n_tris > 0
    normals_inverted = bool(is_closed and vol < -1e-4)
    return {
        "name": obj.name,
        "category": classify_object(obj),
        "verts": int(n_verts),
        "tris": int(n_tris),
        "loose_islands": int(islands),
        "non_manifold_edges": int(non_manifold),
        "zero_area_faces": int(zero_area),
        "signed_volume": round(float(vol), 5),
        "is_closed": is_closed,
        "normals_inverted": normals_inverted,
        "has_uv": has_uv,
        "materials": mats,
    }


def compute_symmetry(pts: np.ndarray, tol_m: float = 0.03) -> dict[str, Any]:
    if len(pts) < 10:
        return {"status": "WARN", "rms_m": 0.0, "max_m": 0.0, "sampled": 0}
    port = pts[pts[:, 1] > 0.02]
    stbd = pts[pts[:, 1] <= 0.02]
    if len(port) < 5 or len(stbd) < 5:
        return {"status": "WARN", "rms_m": 0.0, "max_m": 0.0, "sampled": 0}
    kd = KDTree(len(stbd))
    for i, p in enumerate(stbd):
        kd.insert(Vector((float(p[0]), float(p[1]), float(p[2]))), i)
    kd.balance()
    dists = []
    for p in port:
        _, _, dist = kd.find(Vector((float(p[0]), -float(p[1]), float(p[2]))))
        dists.append(dist)
    d_arr = np.asarray(dists, dtype=float)
    rms = float(np.sqrt(np.mean(d_arr**2)))
    mx = float(np.max(d_arr))
    p95 = float(np.percentile(d_arr, 95))
    status = "PASS" if rms <= tol_m else ("WARN" if rms <= tol_m * 2.5 else "FAIL")
    return {
        "status": status,
        "rms_m": round(rms, 4),
        "p95_m": round(p95, 4),
        "max_m": round(mx, 4),
        "sampled_port": int(len(port)),
        "tolerance_m": tol_m,
    }


def detect_orientation(hull_pts: np.ndarray) -> dict[str, Any]:
    if len(hull_pts) < 10:
        return {"bow_axis": "+x", "center_x_m": 0.0, "center_y_m": 0.0}
    mn = hull_pts.min(axis=0)
    mx = hull_pts.max(axis=0)
    span_x = mx[0] - mn[0]
    span_y = mx[1] - mn[1]
    ax = 0 if span_x >= span_y else 1
    lat = 1 - ax
    span = mx[ax] - mn[ax]

    def end_width(pos_end: bool) -> float:
        if pos_end:
            sel = hull_pts[hull_pts[:, ax] >= mx[ax] - 0.12 * span]
        else:
            sel = hull_pts[hull_pts[:, ax] <= mn[ax] + 0.12 * span]
        if len(sel) == 0:
            return 0.0
        return float(sel[:, lat].max() - sel[:, lat].min())

    w_pos = end_width(True)
    w_neg = end_width(False)
    sign = "+" if w_pos <= w_neg else "-"
    bow_axis = sign + ("x" if ax == 0 else "y")
    return {
        "bow_axis": bow_axis,
        "width_pos_end_m": round(w_pos, 4),
        "width_neg_end_m": round(w_neg, 4),
        "center_x_m": round(float(0.5 * (mn[0] + mx[0])), 4),
        "center_y_m": round(float(0.5 * (mn[1] + mx[1])), 4),
    }


def extract_longitudinal_curves(hull_pts: np.ndarray, n_stations: int = 25) -> dict[str, Any]:
    if len(hull_pts) < 20:
        return {"stations": []}
    x_min = float(hull_pts[:, 0].min())
    x_max = float(hull_pts[:, 0].max())
    loa = max(x_max - x_min, 1e-4)
    xs = np.linspace(x_min, x_max, n_stations)
    half_win = 0.65 * (loa / max(n_stations - 1, 1))
    stations: list[dict[str, float]] = []
    for x in xs:
        sel = hull_pts[np.abs(hull_pts[:, 0] - x) <= half_win]
        if len(sel) < 3:
            # Nearest fallback
            idx = np.argsort(np.abs(hull_pts[:, 0] - x))[:min(12, len(hull_pts))]
            sel = hull_pts[idx]
        stations.append({
            "x": round(float(x), 4),
            "u": round(float(2.0 * (x - x_min) / loa - 1.0), 4),
            "sheer_z": round(float(sel[:, 2].max()), 4),
            "keel_z": round(float(sel[:, 2].min()), 4),
            "half_beam_port": round(float(sel[:, 1].max()), 4),
            "half_beam_stbd": round(float(-sel[:, 1].min()), 4),
        })
    sheers = [s["sheer_z"] for s in stations]
    keels = [s["keel_z"] for s in stations]
    sheer_drop = max(sheers) - min(sheers)
    keel_min = min(keels)
    return {
        "stations": stations,
        "sheer_drop_m": round(float(sheer_drop), 4),
        "rocker_stern_m": round(float(keels[0] - keel_min), 4),
        "rocker_bow_m": round(float(keels[-1] - keel_min), 4),
        "is_flat_sheer": bool(sheer_drop < 0.015 * loa),
        "is_flat_keel": bool(max(keels[0] - keel_min, keels[-1] - keel_min) < 0.01 * loa),
    }


def _chain_segments(segments: list[tuple[tuple[float, float], tuple[float, float]]]) -> list[list[list[float]]]:
    """Order unoriented 2D cut segments into contiguous polylines."""
    if not segments:
        return []
    key_pt = lambda pt: (round(pt[0], 4), round(pt[1], 4))
    adj: dict[tuple[float, float], list[int]] = {}
    pts_norm: list[tuple[tuple[float, float], tuple[float, float]]] = []
    for idx, (a, b) in enumerate(segments):
        ka, kb = key_pt(a), key_pt(b)
        if ka == kb:
            continue
        pts_norm.append((ka, kb))
        s_idx = len(pts_norm) - 1
        adj.setdefault(ka, []).append(s_idx)
        adj.setdefault(kb, []).append(s_idx)

    used = [False] * len(pts_norm)
    polylines: list[list[list[float]]] = []
    for i, (a, b) in enumerate(pts_norm):
        if used[i]:
            continue
        used[i] = True
        chain = [list(a), list(b)]
        # Extend forward
        while True:
            cur = (chain[-1][0], chain[-1][1])
            nxt_idx = next((si for si in adj.get(cur, []) if not used[si]), None)
            if nxt_idx is None:
                break
            used[nxt_idx] = True
            sa, sb = pts_norm[nxt_idx]
            nxt = sb if sa == cur else sa
            chain.append(list(nxt))
        # Extend backward
        while True:
            cur = (chain[0][0], chain[0][1])
            nxt_idx = next((si for si in adj.get(cur, []) if not used[si]), None)
            if nxt_idx is None:
                break
            used[nxt_idx] = True
            sa, sb = pts_norm[nxt_idx]
            nxt = sb if sa == cur else sa
            chain.insert(0, list(nxt))
        polylines.append(chain)
    return polylines


def extract_cross_sections(hull_objs: list[bpy.types.Object], x_min: float, x_max: float) -> list[dict[str, Any]]:
    """Slice hull meshes at 9 longitudinal stations using bmesh.ops.bisect_plane."""
    if not hull_objs or x_max - x_min < 1e-4:
        return []
    deps = bpy.context.evaluated_depsgraph_get()
    bm_master = bmesh.new()
    for ob in hull_objs:
        ev = ob.evaluated_get(deps)
        me = ev.to_mesh()
        if me is None or len(me.polygons) == 0:
            if me is not None:
                ev.to_mesh_clear()
            continue
        tmp_bm = bmesh.new()
        tmp_bm.from_mesh(me)
        tmp_bm.transform(ob.matrix_world)
        tmp_me = bpy.data.meshes.new("_tmp_slice")
        tmp_bm.to_mesh(tmp_me)
        tmp_bm.free()
        bm_master.from_mesh(tmp_me)
        bpy.data.meshes.remove(tmp_me)
        ev.to_mesh_clear()

    if len(bm_master.faces) == 0:
        bm_master.free()
        return []

    fracs = [-0.85, -0.65, -0.45, -0.22, 0.0, 0.22, 0.45, 0.65, 0.85]
    mid_x = 0.5 * (x_min + x_max)
    half_loa = 0.5 * (x_max - x_min)
    slices: list[dict[str, Any]] = []

    for u in fracs:
        x_plane = mid_x + u * half_loa
        bm = bm_master.copy()
        geom = list(bm.verts) + list(bm.edges) + list(bm.faces)
        res = bmesh.ops.bisect_plane(
            bm,
            geom=geom,
            dist=1e-4,
            plane_co=Vector((x_plane, 0.0, 0.0)),
            plane_no=Vector((1.0, 0.0, 0.0)),
            clear_inner=False,
            clear_outer=False,
        )
        cut_edges = [g for g in res.get("geom_cut", []) if isinstance(g, bmesh.types.BMEdge)]
        segs: list[tuple[tuple[float, float], tuple[float, float]]] = []
        for e in cut_edges:
            v0, v1 = e.verts[0].co, e.verts[1].co
            segs.append(((float(v0.y), float(v0.z)), (float(v1.y), float(v1.z))))
        polylines = _chain_segments(segs)
        slices.append({
            "u": u,
            "x": round(float(x_plane), 4),
            "side": "fwd" if u >= 0 else "aft",
            "polylines": polylines,
        })
        bm.free()

    bm_master.free()
    return slices


def _is_platform_anchor(ob: bpy.types.Object) -> bool:
    low = ob.name.lower()
    return low in ("frame", "beams", "floats", "ruddergantry") or low.startswith(("ama_", "aka_"))


def check_clearances(
    hull_pts: np.ndarray,
    other_objs: list[bpy.types.Object],
    platform_objs: list[bpy.types.Object] | None = None,
) -> list[dict[str, Any]]:
    if len(hull_pts) == 0:
        return []

    def _make_kd(pts_arr: np.ndarray) -> KDTree:
        tree = KDTree(len(pts_arr))
        for i, p in enumerate(pts_arr):
            tree.insert(Vector((float(p[0]), float(p[1]), float(p[2]))), i)
        tree.balance()
        return tree

    anchors = list(platform_objs or [])
    anchor_pts_map = {id(ob): world_verts([ob], max_per_obj=4000) for ob in anchors}
    full_kd = _make_kd(
        np.vstack([hull_pts] + [a for a in anchor_pts_map.values() if len(a) > 0])
        if any(len(a) > 0 for a in anchor_pts_map.values())
        else hull_pts
    )
    anchor_id_set = {id(ob) for ob in anchors}

    results: list[dict[str, Any]] = []
    for ob in other_objs:
        pts = world_verts([ob], max_per_obj=3000)
        if len(pts) == 0:
            continue
        if id(ob) in anchor_id_set:
            other_anchors = [anchor_pts_map[id(p)] for p in anchors if p is not ob and len(anchor_pts_map[id(p)]) > 0]
            kd = _make_kd(np.vstack([hull_pts] + other_anchors) if other_anchors else hull_pts)
        else:
            kd = full_kd
        min_d = float("inf")
        for p in pts:
            _, _, d = kd.find(Vector((float(p[0]), float(p[1]), float(p[2]))))
            if d < min_d:
                min_d = d
        results.append({
            "name": ob.name,
            "category": classify_object(ob),
            "min_gap_to_hull_m": round(float(min_d), 4),
            "detached_warning": bool(min_d > 0.08),
        })
    return results


def audit_dimensions(measured: dict[str, Any], spec: dict[str, Any] | None) -> dict[str, Any]:
    if not spec:
        return {"checks": {}, "passed": True, "fail_count": 0, "warn_count": 0}
    tols = spec.get("tolerances") or {}
    checks: dict[str, Any] = {}

    def _check(key: str, actual: float | None, target: float | None, pct_tol: float) -> None:
        if target is None or target <= 0 or actual is None:
            return
        delta = actual - target
        delta_pct = 100.0 * abs(delta) / target
        status = "PASS" if delta_pct <= pct_tol else ("WARN" if delta_pct <= pct_tol * 2.0 else "FAIL")
        checks[key] = {
            "target": round(float(target), 4),
            "actual": round(float(actual), 4),
            "delta_m": round(float(delta), 4),
            "delta_pct": round(float(delta_pct), 2),
            "tolerance_pct": float(pct_tol),
            "status": status,
        }

    _check("loa", measured.get("loa"), spec.get("loa"), float(tols.get("loa_pct", 3.0)))
    if spec.get("hullLength"):
        _check("hullLength", measured.get("hull_only_loa"), spec.get("hullLength"), float(tols.get("loa_pct", 3.0)))
    _check("beam", measured.get("beam"), spec.get("beam"), float(tols.get("beam_pct", 4.0)))
    _check("hullDepth", measured.get("hull_depth"), spec.get("hullDepth"), float(tols.get("depth_pct", 8.0)))
    _check("draft", measured.get("draft"), spec.get("draft"), float(tols.get("draft_pct", 6.0)))
    if measured.get("mast_height") and measured["mast_height"] > 1.0:
        # Explicit basis, never closest-to-spec: spec.mastHeightBasis is
        # "spar" (spar length) or "air_draft"/"tip" (tip above waterline).
        # Undeclared specs keep the legacy heuristic but record it.
        m_top = float(measured["mast_height"])
        m_len = float(measured.get("mast_length_z") or m_top)
        basis = str(spec.get("mastHeightBasis") or "").lower()
        if basis == "spar":
            m_use = m_len
        elif basis in ("air_draft", "tip", "height"):
            m_use = m_top
        else:
            t_mast = float(spec.get("mastHeight") or 0.0)
            m_use = m_len if (t_mast > 0 and measured.get("mast_min_z", measured.get("rig_min_z", 0.0)) > 0.4 and abs(m_len - t_mast) < abs(m_top - t_mast)) else m_top
            basis = "legacy_closest"
        _check("mastHeight", m_use, spec.get("mastHeight"), float(tols.get("mast_pct", 5.0)))
        if "mastHeight" in checks:
            checks["mastHeight"]["basis"] = basis
    if spec.get("foilSpan"):
        _check("foilSpan", measured.get("single_foil_span") or measured.get("foil_span"), spec.get("foilSpan"), 6.0)

    fails = sum(1 for c in checks.values() if c["status"] == "FAIL")
    warns = sum(1 for c in checks.values() if c["status"] == "WARN")
    return {"checks": checks, "passed": fails == 0, "fail_count": fails, "warn_count": warns}


def audit_pivots(spec: dict[str, Any] | None) -> dict[str, Any]:
    found: dict[str, Any] = {}
    for ob in bpy.context.scene.objects:
        if ob.type in ("EMPTY", "MESH") and (
            ob.name.startswith("Pivot_") or ob.name.startswith("Daggerboard_") or ob.name.startswith("Mast_Flap_")
        ):
            w = ob.matrix_world.translation
            found[ob.name] = {
                "blender": [round(float(w.x), 4), round(float(w.y), 4), round(float(w.z), 4)],
                "gltf": boat_cad.blender_to_gltf([w.x, w.y, w.z]),
            }
    missing: list[str] = []
    diffs: dict[str, float] = {}
    if spec and spec.get("pivots"):
        for pname, target_gltf in spec["pivots"].items():
            if pname not in found:
                missing.append(pname)
            else:
                g = found[pname]["gltf"]
                dist = math.sqrt(sum((g[i] - float(target_gltf[i])) ** 2 for i in range(3)))
                diffs[pname] = round(dist, 4)
    tol = float(((spec or {}).get("tolerances") or {}).get("pivot_m", 0.02))
    failed = sorted(k for k, v in diffs.items() if v > tol)
    return {
        "found": found,
        "missing": missing,
        "diffs_m": diffs,
        "tolerance_m": tol,
        "max_diff_m": round(max(diffs.values()), 4) if diffs else 0.0,
        "failed": failed,
        "passed": len(missing) == 0 and not failed,
    }


def audit_waterline(measured: dict[str, Any], spec: dict[str, Any] | None) -> dict[str, Any]:
    """Hull bottom must sit at z=-waterlineOffsetY (static waterline z=0)."""
    if not spec or spec.get("waterlineOffsetY") is None:
        return {"passed": True, "status": "SKIP", "note": "no spec waterlineOffsetY"}
    tol = float((spec.get("tolerances") or {}).get("waterline_m", 0.02))
    target = float(spec["waterlineOffsetY"])
    actual = float(measured.get("waterline_offset_est") or 0.0)
    delta = actual - target
    return {
        "target_offset_m": round(target, 4),
        "actual_offset_m": round(actual, 4),
        "delta_m": round(delta, 4),
        "tolerance_m": tol,
        "status": "PASS" if abs(delta) <= tol else "FAIL",
        "passed": abs(delta) <= tol,
    }


def audit_orientation(orient: dict[str, Any]) -> dict[str, Any]:
    passed = orient.get("bow_axis") == "+x"
    return {"bow_axis": orient.get("bow_axis"), "expected": "+x",
            "status": "PASS" if passed else "FAIL", "passed": passed}


def main() -> None:
    args = parse_args()
    load_scene(args.input)
    spec = json.loads(Path(args.spec).read_text(encoding="utf-8")) if args.spec and Path(args.spec).is_file() else None

    mesh_objs = [ob for ob in bpy.context.scene.objects if ob.type == "MESH" and classify_object(ob) != "studio"]
    hull_objs = [ob for ob in mesh_objs if classify_object(ob) == "hull"]
    deck_objs = [ob for ob in mesh_objs if classify_object(ob) == "deck"]
    app_objs = [ob for ob in mesh_objs if classify_object(ob) == "appendage"]
    rig_objs = [ob for ob in mesh_objs if classify_object(ob) == "rig"]

    if not hull_objs:
        hull_objs = [ob for ob in mesh_objs if classify_object(ob) != "rig"]

    hull_pts = world_verts(hull_objs)
    deck_no_sprit_objs = [ob for ob in deck_objs if not is_sprit(ob)]
    hull_deck_pts = world_verts(hull_objs + deck_no_sprit_objs)
    hull_sprit_pts = world_verts(hull_objs + [ob for ob in deck_objs if is_sprit(ob)])  # hull+sprit only, excl. gantry/appendages
    non_rig_pts = world_verts(hull_objs + deck_objs + app_objs)
    all_pts = world_verts(mesh_objs)
    app_pts = world_verts(app_objs)
    rig_pts = world_verts(rig_objs)

    hull_bb = bbox_summary(hull_pts)
    hull_deck_bb = bbox_summary(hull_deck_pts)
    non_rig_bb = bbox_summary(non_rig_pts)
    full_bb = bbox_summary(all_pts)
    app_bb = bbox_summary(app_pts)
    rig_bb = bbox_summary(rig_pts)

    hull_loa = hull_bb["size"][0] if hull_bb else 0.0
    hull_beam = hull_bb["size"][1] if hull_bb else 0.0
    hd_loa = hull_deck_bb["size"][0] if hull_deck_bb else hull_loa
    hull_sprit_bb = bbox_summary(hull_sprit_pts)
    hull_sprit_loa = hull_sprit_bb["size"][0] if hull_sprit_bb else hd_loa
    hd_beam = hull_deck_bb["size"][1] if hull_deck_bb else hull_beam

    # Explicit LOA/beam bases (spec.loaIncludes / spec.beamIncludes).
    # Never pick the candidate closest to spec: that hides sprit/rack errors.
    non_rig_loa = non_rig_bb["size"][0] if non_rig_bb else hd_loa
    non_rig_beam = non_rig_bb["size"][1] if non_rig_bb else hd_beam
    full_loa = full_bb["size"][0] if full_bb else hull_loa
    full_beam = full_bb["size"][1] if full_bb else hull_beam
    loa_candidates = {
        "hull": hull_loa,
        "hull_deck": hd_loa,
        "hull_sprit": hull_sprit_loa,
        "non_rig": non_rig_loa,
        "full": full_loa,
    }
    beam_candidates = {
        "hull": hull_beam,
        "hull_deck": hd_beam,
        "non_rig": non_rig_beam,
        "full": full_beam,
    }
    _LOA_ALIASES = {"deck": "hull_deck", "platform": "hull_deck", "sprit": "hull_sprit",  # hull+prod, gantry rudder excluded (18ft review P0-2)
                    "appendages": "non_rig", "overall": "non_rig", "rig": "full"}
    _BEAM_ALIASES = {"deck": "hull_deck", "racks": "hull_deck", "platform": "hull_deck",
                     "appendages": "non_rig", "foils": "non_rig", "overall": "non_rig", "rig": "full"}
    loa_basis_raw = str((spec or {}).get("loaIncludes") or "").lower()
    if not loa_basis_raw:
        hull_len = float((spec or {}).get("hullLength") or 0.0)
        spec_loa_v = float((spec or {}).get("loa") or 0.0)
        loa_basis_raw = "sprit" if hull_len and spec_loa_v > hull_len * 1.05 else "hull"
    beam_basis_raw = str((spec or {}).get("beamIncludes") or "hull_deck").lower()
    loa_basis = _LOA_ALIASES.get(loa_basis_raw, loa_basis_raw)
    beam_basis = _BEAM_ALIASES.get(beam_basis_raw, beam_basis_raw)
    if loa_basis not in loa_candidates:
        loa_basis = "hull"
    if beam_basis not in beam_candidates:
        beam_basis = "hull_deck"
    measured_loa = loa_candidates[loa_basis]
    measured_beam = beam_candidates[beam_basis]

    hull_depth = hull_bb["size"][2] if hull_bb else 0.0
    draft = max(0.0, -non_rig_bb["min"][2]) if non_rig_bb else 0.0
    waterline_offset_est = max(0.0, -hull_bb["min"][2]) if hull_bb else 0.0
    mast_spar_objs = [
        ob for ob in rig_objs
        if any(k in ob.name.lower() for k in ("mast", "wing"))
        and not any(k in ob.name.lower() for k in ("step", "spreader", "diamond", "wire", "shroud", "stay", "rigging", "boom", "jib"))
    ]
    mast_spar_bb = bbox_summary(world_verts(mast_spar_objs)) if mast_spar_objs else None

    mast_height = rig_bb["max"][2] if rig_bb else (full_bb["max"][2] if full_bb and rig_objs else 0.0)
    if mast_spar_bb and mast_spar_bb["size"][2] > 1.0:
        mast_length_z = mast_spar_bb["size"][2]
        mast_min_z = mast_spar_bb["min"][2]
    else:
        mast_length_z = rig_bb["size"][2] if rig_bb else 0.0
        mast_min_z = rig_bb["min"][2] if rig_bb else 0.0
    rig_min_z = rig_bb["min"][2] if rig_bb else 0.0
    foil_span = app_bb["size"][1] if app_bb else 0.0

    # Single-side main hydrofoil span (excluding rudders, elevators, pockets)
    wing_objs = [ob for ob in app_objs if not any(k in ob.name.lower() for k in ("rudder", "elev", "pocket"))]
    single_foil_span = 0.0
    if wing_objs:
        wpts = world_verts(wing_objs)
        if len(wpts) > 0:
            pos_y = wpts[wpts[:, 1] > 0.25]
            neg_y = wpts[wpts[:, 1] < -0.25]
            if len(pos_y) > 4 and len(neg_y) > 4:
                single_foil_span = max(float(pos_y[:, 1].max() - pos_y[:, 1].min()), float(neg_y[:, 1].max() - neg_y[:, 1].min()))
            else:
                single_foil_span = float(wpts[:, 1].max() - wpts[:, 1].min())

    measured = {
        "loa": round(float(measured_loa), 4),
        "hull_only_loa": round(float(hull_loa), 4),
        "beam": round(float(measured_beam), 4),
        "hull_only_beam": round(float(hull_beam), 4),
        "hull_depth": round(float(hull_depth), 4),
        "draft": round(float(draft), 4),
        "waterline_offset_est": round(float(waterline_offset_est), 4),
        "mast_height": round(float(mast_height), 4),
        "mast_length_z": round(float(mast_length_z), 4),
        "mast_min_z": round(float(mast_min_z), 4),
        "rig_min_z": round(float(rig_min_z), 4),
        "foil_span": round(float(foil_span), 4),
        "single_foil_span": round(float(single_foil_span), 4),
        "loa_basis": loa_basis,
        "beam_basis": beam_basis,
        "loa_candidates_m": {k: round(float(v), 4) for k, v in loa_candidates.items()},
        "beam_candidates_m": {k: round(float(v), 4) for k, v in beam_candidates.items()},
    }

    topo_objects = [analyze_object_topology(ob) for ob in mesh_objs]
    total_tris = sum(o["tris"] for o in topo_objects)
    total_verts = sum(o["verts"] for o in topo_objects)
    total_non_manifold = sum(o["non_manifold_edges"] for o in topo_objects)
    total_zero_area = sum(o["zero_area_faces"] for o in topo_objects)
    inverted_objs = [o["name"] for o in topo_objects if o.get("normals_inverted")]
    no_uv_objs = [o["name"] for o in topo_objects if not o.get("has_uv")]

    sym_pts = world_verts(hull_objs + deck_no_sprit_objs + app_objs, max_per_obj=50000)
    sym_tol = float((spec or {}).get("tolerances", {}).get("symmetry_rms_m", 0.03))
    symmetry = compute_symmetry(sym_pts, tol_m=sym_tol)

    orient = detect_orientation(hull_pts)
    curves = extract_longitudinal_curves(hull_pts, n_stations=25)
    slices = extract_cross_sections(hull_objs, hull_bb["min"][0], hull_bb["max"][0]) if hull_bb else []
    platform_anchors = [ob for ob in (deck_objs + app_objs) if _is_platform_anchor(ob)]
    clearances = check_clearances(
        world_verts(hull_objs, max_per_obj=12000),
        deck_objs + app_objs,
        platform_objs=platform_anchors,
    )
    dim_audit = audit_dimensions(measured, spec)
    pivot_audit = audit_pivots(spec)
    waterline_audit = audit_waterline(measured, spec)
    orientation_audit = audit_orientation(orient)

    report = {
        "input": str(args.input),
        "blender_version": list(bpy.app.version),
        "object_counts": {
            "total_meshes": len(mesh_objs),
            "hull": len(hull_objs),
            "deck": len(deck_objs),
            "appendage": len(app_objs),
            "rig": len(rig_objs),
        },
        "bounds": {
            "hull": hull_bb,
            "hull_deck": hull_deck_bb,
            "non_rig": non_rig_bb,
            "full": full_bb,
        },
        "measured": measured,
        "dimension_audit": dim_audit,
        "orientation": orient,
        "symmetry": symmetry,
        "topology": {
            "total_verts": total_verts,
            "total_tris": total_tris,
            "non_manifold_edges": total_non_manifold,
            "zero_area_faces": total_zero_area,
            "inverted_objects": inverted_objs,
            "missing_uv_objects": no_uv_objs,
            "objects": topo_objects,
        },
        "longitudinal_curves": curves,
        "cross_sections": slices,
        "clearances": clearances,
        "pivots": pivot_audit,
        "nodes": [{"name": ob.name, "type": ob.type,
                   "category": classify_object(ob) if ob.type == "MESH" else None}
                  for ob in bpy.context.scene.objects],
        "waterline_audit": waterline_audit,
        "orientation_audit": orientation_audit,
    }

    out_p = Path(args.output)
    out_p.parent.mkdir(parents=True, exist_ok=True)
    out_p.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")

    summary = {
        "output": str(out_p),
        "total_tris": total_tris,
        "measured": measured,
        "dim_passed": dim_audit["passed"],
        "dim_fails": dim_audit["fail_count"],
        "symmetry_status": symmetry["status"],
        "symmetry_rms_m": symmetry["rms_m"],
        "inverted_objects": inverted_objs,
        "missing_pivots": pivot_audit["missing"],
        "pivot_passed": pivot_audit["passed"],
        "pivot_max_diff_m": pivot_audit["max_diff_m"],
        "pivot_failed": pivot_audit["failed"],
        "waterline_passed": waterline_audit["passed"],
        "waterline_delta_m": waterline_audit.get("delta_m"),
        "orientation_passed": orientation_audit["passed"],
        "bow_axis": orientation_audit["bow_axis"],
        "non_manifold_edges": total_non_manifold,
        "zero_area_faces": total_zero_area,
        "missing_uv_objects": no_uv_objs,
        "detached_warnings": sum(1 for c in clearances if c.get("detached_warning")),
    }
    print("@@JSON " + json.dumps(summary), flush=True)


if __name__ == "__main__":
    main()

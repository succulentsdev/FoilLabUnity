"""Register exported boat GLB into FoilLabUnity (StreamingAssets + glb-boats.json) and optional foil-lab checkout."""
from __future__ import annotations

import shutil
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from bp_common import UNITY_MANIFEST, UNITY_STREAMING_BOATS, log, read_json, write_json


def register_unity(
    spec: dict[str, Any],
    glb_path: Path,
    pivots_gltf: dict[str, list[float]] | None = None,
    streaming_dir: Path | None = None,
    manifest_path: Path | None = None,
    waterline_y: float | None = None,
) -> dict[str, Any]:
    slug = spec["slug"]
    s_dir = streaming_dir or UNITY_STREAMING_BOATS
    m_path = manifest_path or UNITY_MANIFEST

    dest_glb = s_dir / slug / "model.glb"
    dest_glb.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(glb_path, dest_glb)

    if m_path.is_file():
        manifest = read_json(m_path)
    else:
        manifest = {"boats": []}

    boats_list = list(manifest.get("boats") or [])
    prev_entry = next((b for b in boats_list if b.get("slug") == slug), None) or {}
    piv_map = pivots_gltf or spec.get("pivots") or {}
    pivots_arr = [
        {"name": k, "p": [round(float(v[0]), 4), round(float(v[1]), 4), round(float(v[2]), 4)]}
        for k, v in piv_map.items()
    ]
    replace_list = list(spec.get("replace") or [])
    if not replace_list and isinstance(prev_entry.get("replace"), list) and prev_entry["replace"]:
        replace_list = list(prev_entry["replace"])
    if waterline_y is not None:
        wy = round(float(waterline_y), 4)
    else:
        spec_wy = round(float(spec.get("waterlineOffsetY", 0.0)), 4)
        prev_wy = prev_entry.get("waterlineY")
        if isinstance(prev_wy, (int, float)) and prev_wy > 0 and (spec_wy <= 0 or abs(float(prev_wy) - spec_wy) > 1e-4):
            wy = round(float(prev_wy), 4)
        else:
            wy = spec_wy
    entry = {
        "slug": slug,
        "name": spec.get("name", slug),
        "classId": spec.get("classId", slug.replace("-", "")),
        "model": f"models/boats/{slug}/model.glb",
        "replace": replace_list,
        "waterlineY": wy,
        "pivots": pivots_arr,
    }

    replaced = False
    for idx, b in enumerate(boats_list):
        if b.get("slug") == slug:
            boats_list[idx] = entry
            replaced = True
            break
    if not replaced:
        boats_list.append(entry)

    manifest["boats"] = boats_list
    write_json(m_path, manifest)
    log(f"registered '{slug}' -> {dest_glb} & {m_path}")
    return {"dest_glb": str(dest_glb), "manifest": str(m_path), "entry": entry}


def register_foillab(
    spec: dict[str, Any],
    glb_path: Path,
    master_blend: Path | None,
    export_info: dict[str, Any],
    foil_lab_dir: Path,
) -> dict[str, Any]:
    slug = spec["slug"]
    boat_dir = foil_lab_dir / "assets" / "models" / "boats" / slug
    boat_dir.mkdir(parents=True, exist_ok=True)
    dest_glb = boat_dir / "model.glb"
    shutil.copy2(glb_path, dest_glb)
    legacy_glb = foil_lab_dir / "assets" / f"{slug}.glb"
    if legacy_glb.is_file():
        shutil.copy2(glb_path, legacy_glb)
    if master_blend and master_blend.is_file():
        shutil.copy2(master_blend, boat_dir / "master.blend")

    man_path = foil_lab_dir / "assets" / "models" / "boats" / "manifest.json"
    man = read_json(man_path) if man_path.is_file() else {"boats": {}}
    boats = man.setdefault("boats", {})
    prev = boats.get(slug) if isinstance(boats.get(slug), dict) else {}
    replace_list = list(spec.get("replace") or [])
    if not replace_list and isinstance(prev.get("replace"), list) and prev["replace"]:
        replace_list = list(prev["replace"])
    entry = {
        "slug": slug,
        "name": spec.get("name", slug),
        "classId": spec.get("classId", slug.replace("-", "")),
        "modelPath": f"models/boats/{slug}/model.glb",
        "blendPath": f"models/boats/{slug}/master.blend",
        "meshSource": "parametric",
        "spec": {k: v for k, v in spec.items() if k not in ("tolerances", "designNotes", "_lookup", "pivots", "replace")},
        "replace": replace_list,
        "pivots": export_info.get("pivots_gltf") or spec.get("pivots") or {},
        "bytes": int(dest_glb.stat().st_size),
        "tris": int(export_info.get("tris_out", 0)),
        "updated": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    }
    if "lookup" in prev:
        entry["lookup"] = prev["lookup"]
    if "materials" in prev:
        entry["materials"] = prev["materials"]
    if "livery" in prev:
        entry["livery"] = prev["livery"]
    if "livery" not in entry["spec"] and isinstance(prev.get("spec"), dict) and "livery" in prev["spec"]:
        entry["spec"]["livery"] = prev["spec"]["livery"]
    build_rel = f"scripts/boat-pipeline/build_{slug}.py"
    if (foil_lab_dir / build_rel).is_file():
        entry["buildScript"] = build_rel
    boats[slug] = entry
    write_json(man_path, man)
    log(f"registered '{slug}' in foil-lab -> {dest_glb}")
    return {"dest_glb": str(dest_glb), "manifest": str(man_path)}

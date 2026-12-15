"""Register exported boat GLB into FoilLabUnity (StreamingAssets + glb-boats.json) and optional foil-lab checkout."""
from __future__ import annotations

import shutil
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from bp_common import UNITY_MANIFEST, UNITY_STREAMING_BOATS, log, read_json, write_json


class RegisterDriftError(ValueError):
    """Raised when registration would silently change manifest contract fields."""

    def __init__(self, slug: str, drift: list[dict[str, Any]]):
        self.slug = slug
        self.drift = drift
        lines = "; ".join(f"{d['field']}: {d['previous']!r} -> {d['new']!r}" for d in drift)
        super().__init__(
            f"register drift for '{slug}' ({lines}). "
            "Re-run with accept_drift=True / --accept-drift if intentional."
        )


def _pivot_map(entry_or_map: Any) -> dict[str, list[float]]:
    if isinstance(entry_or_map, dict):
        return {k: [float(x) for x in v] for k, v in entry_or_map.items()}
    out: dict[str, list[float]] = {}
    for item in entry_or_map or []:
        if isinstance(item, dict) and item.get("name") and item.get("p"):
            out[str(item["name"])] = [float(x) for x in item["p"]]
    return out


def register_drift(
    prev_entry: dict[str, Any],
    *,
    waterline_y: float,
    replace_list: list[str],
    pivots: dict[str, list[float]],
    pivot_tol_m: float = 0.02,
) -> list[dict[str, Any]]:
    """Contract drift between the existing manifest entry and the new one."""
    drift: list[dict[str, Any]] = []
    if not prev_entry:
        return drift
    prev_wy = prev_entry.get("waterlineY")
    if isinstance(prev_wy, (int, float)) and abs(float(prev_wy) - float(waterline_y)) > 1e-4:
        drift.append({"field": "waterlineY", "previous": float(prev_wy), "new": float(waterline_y)})
    prev_replace = list(prev_entry.get("replace") or [])
    if prev_replace != list(replace_list):
        drift.append({"field": "replace", "previous": prev_replace, "new": list(replace_list)})
    prev_piv = _pivot_map(prev_entry.get("pivots"))
    new_piv = _pivot_map(pivots)
    for name in sorted(set(prev_piv) | set(new_piv)):
        if name not in prev_piv:
            drift.append({"field": f"pivots.{name}", "previous": None, "new": new_piv[name]})
        elif name not in new_piv:
            drift.append({"field": f"pivots.{name}", "previous": prev_piv[name], "new": None})
        else:
            dist = sum((a - b) ** 2 for a, b in zip(prev_piv[name], new_piv[name])) ** 0.5
            if dist > pivot_tol_m:
                drift.append({"field": f"pivots.{name}", "previous": prev_piv[name],
                              "new": new_piv[name], "diff_m": round(dist, 4)})
    return drift


def register_unity(
    spec: dict[str, Any],
    glb_path: Path,
    pivots_gltf: dict[str, list[float]] | None = None,
    streaming_dir: Path | None = None,
    manifest_path: Path | None = None,
    waterline_y: float | None = None,
    accept_drift: bool = False,
) -> dict[str, Any]:
    slug = spec["slug"]
    s_dir = streaming_dir or UNITY_STREAMING_BOATS
    m_path = manifest_path or UNITY_MANIFEST
    dest_glb = s_dir / slug / "model.glb"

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
    # Spec is the contract: an empty spec replace list no longer silently
    # inherits the manifest's, and spec waterline wins over the manifest.
    # Any change vs the previous entry is drift and must be accepted.
    replace_list = list(spec.get("replace") or [])
    if waterline_y is not None:
        wy = round(float(waterline_y), 4)
    else:
        wy = round(float(spec.get("waterlineOffsetY", 0.0)), 4)
    drift = register_drift(prev_entry, waterline_y=wy, replace_list=replace_list, pivots=piv_map)
    warnings = [f"drift {d['field']}: {d['previous']!r} -> {d['new']!r}" for d in drift]
    for w in warnings:
        log(f"WARNING register {slug}: {w}")
    if drift and not accept_drift:
        raise RegisterDriftError(slug, drift)

    entry = {
        "slug": slug,
        "name": spec.get("name", slug),
        "classId": spec.get("classId", slug.replace("-", "")),
        "model": f"models/boats/{slug}/model.glb",
        "replace": replace_list,
        "waterlineY": wy,
        "pivots": pivots_arr,
    }

    dest_glb.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(glb_path, dest_glb)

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
    return {"dest_glb": str(dest_glb), "manifest": str(m_path), "entry": entry,
            "drift": drift, "warnings": warnings, "drift_accepted": bool(drift and accept_drift)}


def register_foillab(
    spec: dict[str, Any],
    glb_path: Path,
    master_blend: Path | None,
    export_info: dict[str, Any],
    foil_lab_dir: Path,
    accept_drift: bool = False,
) -> dict[str, Any]:
    slug = spec["slug"]
    boat_dir = foil_lab_dir / "assets" / "models" / "boats" / slug
    dest_glb = boat_dir / "model.glb"
    man_path = foil_lab_dir / "assets" / "models" / "boats" / "manifest.json"
    man = read_json(man_path) if man_path.is_file() else {"boats": {}}
    boats = man.setdefault("boats", {})
    prev = boats.get(slug) if isinstance(boats.get(slug), dict) else {}
    replace_list = list(spec.get("replace") or [])
    pivots_new = export_info.get("pivots_gltf") or spec.get("pivots") or {}
    drift = register_drift(
        {"replace": prev.get("replace"), "pivots": prev.get("pivots")},
        waterline_y=float(prev.get("waterlineY", spec.get("waterlineOffsetY", 0.0))),
        replace_list=replace_list, pivots=pivots_new,
    ) if prev else []
    warnings = [f"drift {d['field']}: {d['previous']!r} -> {d['new']!r}" for d in drift]
    for w in warnings:
        log(f"WARNING register {slug} (foil-lab): {w}")
    if drift and not accept_drift:
        raise RegisterDriftError(slug, drift)

    boat_dir.mkdir(parents=True, exist_ok=True)
    shutil.copy2(glb_path, dest_glb)
    legacy_glb = foil_lab_dir / "assets" / f"{slug}.glb"
    if legacy_glb.is_file():
        shutil.copy2(glb_path, legacy_glb)
    if master_blend and master_blend.is_file():
        shutil.copy2(master_blend, boat_dir / "master.blend")
    entry = {
        "slug": slug,
        "name": spec.get("name", slug),
        "classId": spec.get("classId", slug.replace("-", "")),
        "modelPath": f"models/boats/{slug}/model.glb",
        "blendPath": f"models/boats/{slug}/master.blend",
        "meshSource": "parametric",
        "spec": {k: v for k, v in spec.items() if k not in ("tolerances", "designNotes", "_lookup", "pivots", "replace")},
        "replace": replace_list,
        "pivots": pivots_new,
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
    return {"dest_glb": str(dest_glb), "manifest": str(man_path),
            "drift": drift, "warnings": warnings,
            "drift_accepted": bool(drift and accept_drift)}

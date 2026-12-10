"""Fleet-wide batch audit across all existing boat models in succulentsdev/foil-lab."""
from __future__ import annotations

import shutil
from pathlib import Path
from typing import Any

from bp_blueprint import generate_model_blueprint
from bp_common import BUILDERS_DIR, WORKSPACE_DIR, ensure_workspace, log, read_json, run_blender, write_json
from bp_compare import run_comparison
from bp_spec import fetch_references
from bp_sync import list_foillab_boats, sync_boat


def compute_inaccuracy_score(
    slug: str,
    spec: dict[str, Any],
    inspection: dict[str, Any],
    comparison: dict[str, Any],
    has_builder: bool,
) -> tuple[float, list[str]]:
    """Compute an inaccuracy/defect risk score (higher = worse / higher fix priority)."""
    score = 0.0
    flags: list[str] = []

    dim_audit = inspection.get("dimension_audit") or {}
    checks = dim_audit.get("checks") or {}
    fails = int(dim_audit.get("fail_count", 0))
    warns = int(dim_audit.get("warn_count", 0))
    if fails:
        score += 25.0 * fails
        fail_names = [f"{k}({v['delta_pct']:.0f}%)" for k, v in checks.items() if v["status"] == "FAIL"]
        flags.append("DIM_FAIL:" + ",".join(fail_names))
    if warns:
        score += 10.0 * warns
        warn_names = [f"{k}({v['delta_pct']:.0f}%)" for k, v in checks.items() if v["status"] == "WARN"]
        flags.append("DIM_WARN:" + ",".join(warn_names))
    max_dim_err = max((float(v.get("delta_pct", 0.0)) for v in checks.values()), default=0.0)
    score += min(25.0, max_dim_err)

    counts = inspection.get("object_counts") or {}
    has_foils = bool(spec.get("hasFoils")) or (spec.get("foilType") not in (None, "none", ""))
    if has_foils and int(counts.get("appendage", 0)) == 0:
        score += 25.0
        flags.append("NO_APPENDAGES")
    if int(counts.get("rig", 0)) == 0:
        score += 10.0
        flags.append("NO_RIG")

    topo = inspection.get("topology") or {}
    tris = int(topo.get("total_tris", 0))
    total_meshes = int(counts.get("total_meshes", 0))
    if tris < 12000 or total_meshes <= 1:
        score += 20.0
        flags.append(f"LOW_DETAIL({tris}t/{total_meshes}m)")
    elif tris < 25000:
        score += 10.0
        flags.append(f"MODEST_TRIS({tris}t)")

    if not has_builder:
        score += 10.0
        flags.append("NO_BUILD_SCRIPT")

    inv = topo.get("inverted_objects") or []
    if inv:
        score += 20.0 * len(inv)
        flags.append(f"INVERTED_NORMALS({len(inv)})")

    sym = inspection.get("symmetry") or {}
    if sym.get("status") == "FAIL":
        score += 15.0
        flags.append(f"SYM_FAIL({sym.get('rms_m', 0):.3f}m)")
    elif sym.get("status") == "WARN":
        score += 5.0
        flags.append(f"SYM_WARN({sym.get('rms_m', 0):.3f}m)")

    miss_piv = (inspection.get("pivots") or {}).get("missing") or []
    if miss_piv:
        score += 8.0 * len(miss_piv)
        flags.append(f"MISSING_PIVOTS({len(miss_piv)})")

    curves = inspection.get("longitudinal_curves") or {}
    if curves.get("is_flat_sheer"):
        score += 8.0
        flags.append("FLAT_SHEER")

    detached = [c for c in (inspection.get("clearances") or []) if c.get("detached_warning")]
    if detached:
        score += min(16.0, 4.0 * len(detached))
        flags.append(f"DETACHED_PARTS({len(detached)})")

    return round(score, 1), flags


def run_fleet_audit(
    boats: list[str] | None = None,
    quality: str = "triage",
    force_sync: bool = False,
    fetch_web_refs: bool = True,
    foil_lab_dir: Path | None = None,
    skip_rendered: bool = False,
) -> dict[str, Any]:
    target_boats = boats or list_foillab_boats(foil_lab_dir)
    results: list[dict[str, Any]] = []

    for idx, slug in enumerate(target_boats, start=1):
        log(f"[{idx}/{len(target_boats)}] Auditing '{slug}' (quality={quality})...")
        ws = ensure_workspace(slug)
        entry: dict[str, Any] = {"slug": slug}
        try:
            need_sync = force_sync or not ws["master_blend"].is_file() or not ws["spec_path"].is_file()
            if need_sync:
                sync_res = sync_boat(slug, foil_lab_dir=foil_lab_dir)
                entry["master_source"] = sync_res.get("master_source", "unknown")
            else:
                entry["master_source"] = "cached"

            spec = read_json(ws["spec_path"])
            existing_refs = [
                p for p in ws["refs"].iterdir()
                if p.is_file() and p.suffix.lower() in (".png", ".jpg", ".jpeg", ".webp")
            ]
            if fetch_web_refs and len(existing_refs) < 2:
                fetch_references(spec, ws["refs"], web=True)

            # Inspect
            run_blender(
                "inspect_model.py",
                ["--input", str(ws["master_blend"]), "--spec", str(ws["spec_path"]), "--output", str(ws["inspection_path"])],
                log_path=ws["logs"] / "audit_inspect.log",
            )
            inspection = read_json(ws["inspection_path"])

            # Render ortho + iso views unless already rendered and skip_rendered=True
            already_rendered = (
                skip_rendered
                and (ws["renders"] / "side.png").is_file()
                and (ws["renders"] / "iso_bow.png").is_file()
                and (ws["renders"] / "render_meta.json").is_file()
            )
            if not already_rendered:
                run_blender(
                    "render_views.py",
                    [
                        "--input", str(ws["master_blend"]),
                        "--out-dir", str(ws["renders"]),
                        "--views", "blueprint,iso_stern",
                        "--quality", quality,
                        "--transparent",
                    ],
                    log_path=ws["logs"] / "audit_render.log",
                )

            # Blueprint
            bp_path = generate_model_blueprint(
                spec, inspection, ws["renders"], ws["blueprints"] / "model_blueprint.png", iteration=0
            )

            # Reference Comparison
            comp = run_comparison(ws["refs"], ws["renders"], ws["comparisons"])

            has_builder = (BUILDERS_DIR / f"build_{slug}.py").is_file() or ws["builder_path"].is_file()
            score, flags = compute_inaccuracy_score(slug, spec, inspection, comp, has_builder)
            dim_checks = (inspection.get("dimension_audit") or {}).get("checks") or {}
            max_err = max((float(c.get("delta_pct", 0.0)) for c in dim_checks.values()), default=0.0)
            counts = inspection.get("object_counts") or {}
            topo = inspection.get("topology") or {}
            sym = inspection.get("symmetry") or {}

            entry.update({
                "status": "ok",
                "name": spec.get("name", slug),
                "type": spec.get("type", ""),
                "has_builder": has_builder,
                "tris": int(topo.get("total_tris", 0)),
                "meshes": int(counts.get("total_meshes", 0)),
                "appendages": int(counts.get("appendage", 0)),
                "rig": int(counts.get("rig", 0)),
                "dim_fails": int((inspection.get("dimension_audit") or {}).get("fail_count", 0)),
                "dim_warns": int((inspection.get("dimension_audit") or {}).get("warn_count", 0)),
                "max_dim_err_pct": round(max_err, 1),
                "symmetry_status": sym.get("status", "?"),
                "symmetry_rms_m": sym.get("rms_m", 0.0),
                "missing_pivots": len((inspection.get("pivots") or {}).get("missing") or []),
                "refs_count": len(comp.get("pairs") or []),
                "mean_iou": comp.get("mean_iou", 0.0),
                "inaccuracy_score": score,
                "flags": flags,
                "blueprint_path": str(bp_path),
                "comparison_board_path": str(comp.get("board", "")),
            })
        except Exception as exc:
            log(f"ERROR auditing '{slug}': {exc}")
            entry.update({
                "status": "error",
                "error": str(exc),
                "inaccuracy_score": 999.0,
                "flags": ["AUDIT_ERROR"],
            })
        results.append(entry)

    results.sort(key=lambda r: float(r.get("inaccuracy_score", 0.0)), reverse=True)
    for rank, r in enumerate(results, start=1):
        r["rank"] = rank

    WORKSPACE_DIR.mkdir(parents=True, exist_ok=True)
    audit_json = WORKSPACE_DIR / "fleet_audit.json"
    write_json(audit_json, {"quality": quality, "count": len(results), "boats": results})

    lines = [
        "# FoilLab Fleet Inaccuracy Audit",
        "",
        "| Rank | Slug | Type | Builder? | Tris | Meshes (App/Rig) | Dim F/W | Max Err% | Sym | Refs | Score | Key Flags |",
        "|---:|---|---|---|---:|---|---:|---:|---|---:|---:|---|",
    ]
    for r in results:
        if r.get("status") != "ok":
            lines.append(f"| {r['rank']} | `{r['slug']}` | - | - | - | - | - | - | - | - | 999.0 | ERROR: {r.get('error', '')[:80]} |")
            continue
        b_flag = "yes" if r["has_builder"] else "NO"
        m_str = f"{r['meshes']} ({r['appendages']}/{r['rig']})"
        dw_str = f"{r['dim_fails']}/{r['dim_warns']}"
        sym_str = f"{r['symmetry_status']} ({r['symmetry_rms_m']:.3f}m)"
        flags_str = ", ".join(r["flags"]) if r["flags"] else "CLEAN"
        lines.append(
            f"| {r['rank']} | `{r['slug']}` | {r['type']} | {b_flag} | {r['tris']:,} | {m_str} | {dw_str} | {r['max_dim_err_pct']:.1f}% | {sym_str} | {r['refs_count']} | **{r['inaccuracy_score']}** | {flags_str} |"
        )
    lines.append("")
    audit_md = WORKSPACE_DIR / "fleet_audit.md"
    audit_md.write_text("\n".join(lines), encoding="utf-8")

    return {"json": str(audit_json), "markdown": str(audit_md), "boats": results}

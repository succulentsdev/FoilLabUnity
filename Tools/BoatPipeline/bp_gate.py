"""Reviewer gate + post-export GLB round-trip validation.

The gate aggregates inspection.json, comparison.json (drawing overlays),
export round-trip validation, and an independent reviewer sign-off
(workspace/<slug>/review.md) into one pass/fail checklist, writes
workspace/<slug>/gate.json, and updates the boat's managed section in
BOAT_AUDIT_STATUS.md between <!-- boat-gate:<slug>:start/end --> markers.
"""
from __future__ import annotations

import math
import re
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from bp_common import REPO_ROOT, find_master_blend, read_json, write_json


def validate_export_roundtrip(
    export_info: dict[str, Any],
    inspection: dict[str, Any],
    tri_budget: int = 0,
    allow_draco_fallback: bool = False,
) -> dict[str, Any]:
    """Compare an exported GLB (re-imported + inspected) against export claims."""
    checks: list[dict[str, Any]] = []

    def _add(name: str, passed: bool, detail: str) -> None:
        checks.append({"name": name, "passed": bool(passed), "detail": detail})

    tris = int((inspection.get("topology") or {}).get("total_tris") or 0)
    if tri_budget and tri_budget > 0:
        _add("tri_budget", tris <= tri_budget, f"round-trip tris {tris} vs budget {tri_budget}")
    else:
        _add("tri_budget", tris > 0, f"round-trip tris {tris} (no budget)")

    size_gltf = export_info.get("size_gltf") or []
    full = (inspection.get("bounds") or {}).get("full") or {}
    size_bl = full.get("size") or []
    if len(size_gltf) == 3 and len(size_bl) == 3:
        # Blender bounds size [x,y,z] -> glTF [x,z,y]
        rt_gltf = [float(size_bl[0]), float(size_bl[2]), float(size_bl[1])]
        worst = 0.0
        ok = True
        for claimed, actual in zip(size_gltf, rt_gltf):
            tol = max(0.01, 0.01 * max(abs(float(claimed)), abs(actual)))
            worst = max(worst, abs(float(claimed) - actual))
            ok = ok and abs(float(claimed) - actual) <= tol
        _add("bounds_roundtrip", ok,
             f"claimed size_gltf {size_gltf} vs re-imported {[round(v, 4) for v in rt_gltf]} (worst delta {worst:.4f} m)")
    else:
        _add("bounds_roundtrip", False, "missing size_gltf or re-imported bounds")

    claimed_piv = export_info.get("pivots_gltf") or {}
    found = ((inspection.get("pivots") or {}).get("found") or {})
    missing = [k for k in claimed_piv if k not in found]
    worst_piv = 0.0
    for k, v in claimed_piv.items():
        if k in found:
            g = found[k].get("gltf") or [0, 0, 0]
            worst_piv = max(worst_piv, math.sqrt(sum((float(g[i]) - float(v[i])) ** 2 for i in range(3))))
    _add("pivots_roundtrip", not missing and worst_piv <= 0.02,
         f"missing {missing}, worst pivot delta {worst_piv:.4f} m (tol 0.02)")

    if export_info.get("draco_requested"):
        used = bool(export_info.get("draco_used"))
        _add("draco", used or allow_draco_fallback,
             f"draco requested, used={used}" + (" (fallback accepted)" if allow_draco_fallback and not used else ""))
    inverted = (inspection.get("topology") or {}).get("inverted_objects") or []
    _add("normals", not inverted, f"inverted objects {inverted}")

    if export_info.get("hull_only"):
        rig_meshes = [o["name"] for o in (inspection.get("topology") or {}).get("objects") or []
                      if o.get("category") == "rig"]
        _add("hull_only_no_rig_meshes", not rig_meshes,
             f"rig meshes in baked GLB {rig_meshes} (bake owns spars/sails)")
    claimed_driven = export_info.get("driven_nodes") or []
    if claimed_driven:
        node_names = {n.get("name") for n in inspection.get("nodes") or []}
        missing_driven = [n for n in claimed_driven if n not in node_names]
        _add("driven_nodes", not missing_driven,
             f"Tiller/Furler_Drum claimed {claimed_driven}, missing after round-trip {missing_driven}")

    return {"passed": all(c["passed"] for c in checks), "checks": checks,
            "roundtrip_tris": tris}


def _review_verdict(review_path: Path) -> dict[str, Any]:
    if not review_path.is_file():
        return {"present": False, "passed": False, "detail": f"missing {review_path.name}"}
    text = review_path.read_text(encoding="utf-8", errors="replace")
    m = re.search(r"verdict\s*[:\-]\s*(pass|fail|approved|rejected)", text, re.I)
    verdict = m.group(1).lower() if m else None
    passed = verdict in ("pass", "approved")
    return {"present": True, "passed": passed,
            "detail": f"verdict={verdict or 'not stated (add a line: Verdict: PASS)'}"}


def run_gate(
    slug: str,
    ws: dict[str, Path],
    spec: dict[str, Any] | None = None,
    status_path: Path | None = None,
    write_status: bool = True,
    require_review: bool = True,
    require_drawings: str = "any",  # any | both | none
    min_drawing_iou: float | None = None,
    require_export: bool = False,
    require_master: bool = False,
) -> dict[str, Any]:
    spec = spec or {}
    tols = spec.get("tolerances") or {}
    if min_drawing_iou is None:
        min_drawing_iou = float(tols.get("drawing_iou_min", 0.70))
    checks: list[dict[str, Any]] = []

    def _add(name: str, passed: bool, detail: str, warn_only: bool = False) -> None:
        checks.append({"name": name, "passed": bool(passed), "detail": detail,
                       "warn_only": warn_only})

    master = find_master_blend(slug, ws)
    _add("master_blend_present", master is not None,
         f"master={master} (source of truth; GLB is baked from it)",
         warn_only=not require_master)
    insp_path = ws["inspection_path"]
    insp = read_json(insp_path) if insp_path.is_file() else None
    _add("inspection_present", insp is not None, str(insp_path))
    if insp:
        dim = insp.get("dimension_audit") or {}
        _add("dimensions", bool(dim.get("passed")),
             f"fails={dim.get('fail_count')} warns={dim.get('warn_count')} "
             f"loa_basis={(insp.get('measured') or {}).get('loa_basis')} "
             f"beam_basis={(insp.get('measured') or {}).get('beam_basis')}")
        sym = insp.get("symmetry") or {}
        _add("symmetry", sym.get("status") == "PASS",
             f"rms={sym.get('rms_m')} m tol={sym.get('tolerance_m')} status={sym.get('status')}")
        topo = insp.get("topology") or {}
        _add("normals", not topo.get("inverted_objects"),
             f"inverted={topo.get('inverted_objects')}")
        detached = [c["name"] for c in insp.get("clearances") or [] if c.get("detached_warning")]
        _add("detached_parts", not detached, f"detached={detached}")
        piv = insp.get("pivots") or {}
        _add("pivots", bool(piv.get("passed")),
             f"missing={piv.get('missing')} failed={piv.get('failed')} "
             f"max_diff={piv.get('max_diff_m')} m tol={piv.get('tolerance_m')}")
        wl = insp.get("waterline_audit") or {}
        _add("waterline", bool(wl.get("passed")) and wl.get("status") != "SKIP",
             f"delta={wl.get('delta_m')} m tol={wl.get('tolerance_m')} status={wl.get('status')}"
             + ("" if wl else " (stale inspection: re-run inspect from master)"))
        ori = insp.get("orientation_audit") or {}
        _add("orientation", bool(ori.get("passed")),
             f"bow_axis={ori.get('bow_axis')} expected +x"
             + ("" if ori else " (stale inspection: re-run inspect from master)"))

    comp_path = ws["comparison_path"]
    comp = read_json(comp_path) if comp_path.is_file() else None
    _add("comparison_present", comp is not None, str(comp_path))
    drawing_pairs = (comp or {}).get("drawing_pairs") or [
        p for p in (comp or {}).get("pairs") or [] if p.get("kind") == "drawing"
    ]
    ok_drawings = [p for p in drawing_pairs if p.get("status") == "ok"
                   and isinstance(p.get("silhouette_iou"), (int, float))]
    roles_ok = {p.get("role") for p in ok_drawings}
    if require_drawings == "both":
        _add("drawing_overlay_side_plan", {"drawing_side", "drawing_plan"} <= roles_ok,
             f"calibrated roles={sorted(roles_ok)}")
    elif require_drawings == "any":
        _add("drawing_overlay", bool(ok_drawings),
             f"calibrated drawing pairs={len(ok_drawings)} roles={sorted(roles_ok)}")
        missing_roles = {"drawing_side", "drawing_plan"} - roles_ok
        if missing_roles:
            _add("drawing_overlay_coverage", False,
                 f"missing calibrated {sorted(missing_roles)} (use --require-drawings both to gate)",
                 warn_only=True)
    for p in ok_drawings:
        _add(f"drawing_iou:{p.get('role')}", p["silhouette_iou"] >= min_drawing_iou,
             f"{p.get('ref_file')} IoU={p['silhouette_iou']} min={min_drawing_iou} "
             f"length_err={p.get('length_err_pct')}%")

    export_val_path = ws["exports"] / "export_validation.json"
    if export_val_path.is_file():
        ev = read_json(export_val_path)
        _add("export_roundtrip", bool(ev.get("passed")),
             "; ".join(f"{c['name']}={'ok' if c['passed'] else 'FAIL'}"
                       for c in ev.get("checks") or []))
    elif require_export:
        _add("export_roundtrip", False, f"missing {export_val_path}")
    else:
        _add("export_roundtrip", False, "no export validation yet", warn_only=True)

    review = _review_verdict(ws["root"] / "review.md")
    _add("reviewer_signoff", review["passed"], review["detail"],
         warn_only=not require_review)

    passed = all(c["passed"] for c in checks if not c["warn_only"])
    result: dict[str, Any] = {
        "slug": slug,
        "passed": passed,
        "provisional": bool(not require_review or any(
            c["warn_only"] and not c["passed"] for c in checks)),
        "checked_at": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "min_drawing_iou": min_drawing_iou,
        "checks": checks,
        "drawing_pairs": drawing_pairs,
        "master_blend": str(master) if master else None,
    }
    ws["root"].mkdir(parents=True, exist_ok=True)
    write_json(ws["root"] / "gate.json", result)
    if write_status:
        sp = status_path or (REPO_ROOT / "BOAT_AUDIT_STATUS.md")
        result["status_file"] = str(sp)
        _update_status_file(sp, slug, spec.get("name") or slug, result)
    return result


def _update_status_file(status_path: Path, slug: str, name: str, result: dict[str, Any]) -> None:
    start = f"<!-- boat-gate:{slug}:start -->"
    end = f"<!-- boat-gate:{slug}:end -->"
    verdict = "PASS" if result["passed"] else "FAIL"
    if result.get("provisional"):
        verdict += " (provisional)"
    lines = [
        start,
        f"### Gate: {name} (`{slug}`) — {verdict} — {result['checked_at']}",
        "",
    ]
    for c in result["checks"]:
        mark = "x" if c["passed"] else " "
        suffix = " _(warning only)_" if c.get("warn_only") and not c["passed"] else ""
        lines.append(f"- [{mark}] {c['name']}: {c['detail']}{suffix}")
    lines.append(end)
    block = "\n".join(lines) + "\n"

    text = status_path.read_text(encoding="utf-8") if status_path.is_file() else "# Boat Audit Status\n"
    pattern = re.compile(re.escape(start) + r".*?" + re.escape(end) + r"\n?", re.S)
    if pattern.search(text):
        text = pattern.sub(block, text, count=1)
    else:
        if not text.endswith("\n"):
            text += "\n"
        text += "\n" + block
    status_path.parent.mkdir(parents=True, exist_ok=True)
    status_path.write_text(text, encoding="utf-8")

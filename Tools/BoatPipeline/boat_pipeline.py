"""Unified CLI for the Boat Modeling, Blueprint, Reference Comparison & Geometry Correction Pipeline."""
from __future__ import annotations

import argparse
import json
import shutil
import sys
from pathlib import Path
from typing import Any

PIPE_DIR = Path(__file__).resolve().parent
if str(PIPE_DIR) not in sys.path:
    sys.path.insert(0, str(PIPE_DIR))

from bp_audit import run_fleet_audit  # noqa: E402
from bp_blueprint import generate_model_blueprint, generate_spec_envelope_blueprint  # noqa: E402
from bp_common import (  # noqa: E402
    BUILDERS_DIR,
    boat_workspace,
    decompress_glb_if_draco,
    ensure_workspace,
    log,
    read_json,
    run_blender,
    run_python_script,
    slugify,
    write_json,
)
from bp_compare import run_comparison  # noqa: E402
from bp_register import register_foillab, register_unity  # noqa: E402
from bp_spec import build_refs_manifest, fetch_references, resolve_spec  # noqa: E402
from bp_sync import list_foillab_boats, sync_boat  # noqa: E402
from bp_vision import run_auto_create, run_auto_fix  # noqa: E402


def _resolve_model_input(slug_or_path: str) -> tuple[dict[str, Path], Path]:
    p = Path(slug_or_path)
    if p.is_file():
        ws = ensure_workspace(p.stem)
        return ws, p
    ws = boat_workspace(slug_or_path)
    if ws["master_blend"].is_file():
        return ws, ws["master_blend"]
    src_glb = ws["source"] / "model.glb"
    if src_glb.is_file():
        return ws, src_glb
    raise FileNotFoundError(
        f"No model found for '{slug_or_path}'. Run 'init' or 'sync-foillab --boat {slug_or_path}' first."
    )


def cmd_sync_foillab(args: argparse.Namespace) -> None:
    fdir = Path(args.foil_lab_dir) if args.foil_lab_dir else None
    if args.all:
        boats = list_foillab_boats(fdir)
        results = [sync_boat(b, fdir) for b in boats]
        print(json.dumps({"synced_count": len(results), "boats": results}, indent=2))
    elif args.boat:
        res = sync_boat(args.boat, fdir)
        print(json.dumps(res, indent=2))
    else:
        raise SystemExit("Pass --boat <slug> or --all")


def cmd_init(args: argparse.Namespace) -> None:
    overrides = {
        "type": args.type,
        "loa": args.loa,
        "beam": args.beam,
        "hullDepth": args.hull_depth,
        "draft": args.draft,
        "mastHeight": args.mast_height,
        "waterlineOffsetY": args.waterline,
    }
    spec = resolve_spec(args.name, overrides=overrides, web=not args.no_web)
    ws = ensure_workspace(spec["slug"])
    write_json(ws["spec_path"], spec)

    if args.blend:
        src = Path(args.blend)
        if not src.is_file():
            raise FileNotFoundError(f"Model file not found: {src}")
        shutil.copy2(src, ws["source"] / src.name)
        if src.suffix.lower() == ".blend":
            shutil.copy2(src, ws["master_blend"])
            shutil.copy2(src, ws["checkpoints"] / "iter_00.blend")
        else:
            import_src = decompress_glb_if_draco(src, ws["source"])
            # Convert .glb/.obj/.fbx into master.blend cleanly via clean no-op patch
            noop_patch = ws["root"] / "init_convert_patch.json"
            write_json(noop_patch, {"operations": []})
            run_blender(
                "patch_model.py",
                ["--input", str(import_src), "--patch", str(noop_patch), "--output", str(ws["master_blend"]), "--spec", str(ws["spec_path"])],
                log_path=ws["logs"] / "init_convert.log",
            )
            shutil.copy2(ws["master_blend"], ws["checkpoints"] / "iter_00.blend")

    refs_manifest = fetch_references(spec, ws["refs"], local_refs=args.refs, web=not args.no_web)
    bp_env = generate_spec_envelope_blueprint(spec, ws["blueprints"] / "spec_envelope_blueprint.png")
    print(json.dumps({
        "slug": spec["slug"],
        "workspace": str(ws["root"]),
        "spec": str(ws["spec_path"]),
        "master_blend": str(ws["master_blend"]) if ws["master_blend"].is_file() else None,
        "refs_count": len(refs_manifest.get("references", [])),
        "spec_envelope_blueprint": str(bp_env),
    }, indent=2))


def cmd_inspect(args: argparse.Namespace) -> None:
    ws, model_path = _resolve_model_input(args.target)
    ws["root"].mkdir(parents=True, exist_ok=True)
    spec_path = Path(args.spec) if args.spec else ws["spec_path"]
    out_path = Path(args.out) if args.out else ws["inspection_path"]
    cmd_args = ["--input", str(model_path), "--output", str(out_path)]
    if spec_path.is_file():
        cmd_args += ["--spec", str(spec_path)]
    res = run_blender("inspect_model.py", cmd_args, log_path=ws["logs"] / "inspect.log")
    print(json.dumps(res, indent=2))


def cmd_render(args: argparse.Namespace) -> None:
    ws, model_path = _resolve_model_input(args.target)
    out_dir = Path(args.out_dir) if args.out_dir else ws["renders"]
    cmd_args = [
        "--input", str(model_path),
        "--out-dir", str(out_dir),
        "--views", args.views,
        "--quality", args.quality,
    ]
    if args.clay:
        cmd_args.append("--clay")
    if args.transparent:
        cmd_args.append("--transparent")
    if args.cameras:
        cmd_args += ["--cameras", str(args.cameras)]
    res = run_blender("render_views.py", cmd_args, log_path=ws["logs"] / "render.log")
    print(json.dumps(res, indent=2))


def cmd_blueprint(args: argparse.Namespace) -> None:
    ws = boat_workspace(args.slug)
    spec = read_json(ws["spec_path"])
    if args.target_only:
        out_p = Path(args.out) if args.out else ws["blueprints"] / "spec_envelope_blueprint.png"
        p = generate_spec_envelope_blueprint(spec, out_p)
        print(json.dumps({"blueprint": str(p)}, indent=2))
        return
    inspection = read_json(ws["inspection_path"])
    out_p = Path(args.out) if args.out else ws["blueprints"] / "model_blueprint.png"
    p = generate_model_blueprint(spec, inspection, ws["renders"], out_p, iteration=args.iteration)
    print(json.dumps({"blueprint": str(p)}, indent=2))


def cmd_compare(args: argparse.Namespace) -> None:
    ws = boat_workspace(args.slug)
    rdir = Path(args.renders_dir) if args.renders_dir else ws["renders"]
    odir = Path(args.out_dir) if args.out_dir else ws["comparisons"]
    res = run_comparison(ws["refs"], rdir, odir)
    print(json.dumps(res, indent=2))


def cmd_patch(args: argparse.Namespace) -> None:
    ws = ensure_workspace(args.slug)
    in_path = Path(args.input) if args.input else ws["master_blend"]
    if not in_path.is_file():
        raise FileNotFoundError(f"Input model not found: {in_path}")
    if args.save_checkpoint and in_path == ws["master_blend"]:
        existing = sorted(ws["checkpoints"].glob("iter_*.blend"))
        idx = len(existing)
        shutil.copy2(ws["master_blend"], ws["checkpoints"] / f"iter_{idx:02d}.blend")
    res = run_blender(
        "patch_model.py",
        [
            "--input", str(in_path),
            "--patch", str(args.patch),
            "--output", str(ws["master_blend"]),
            "--spec", str(ws["spec_path"]),
        ],
        log_path=ws["logs"] / "patch.log",
    )
    print(json.dumps(res, indent=2))


def cmd_build(args: argparse.Namespace) -> None:
    ws = ensure_workspace(args.slug)
    tracked_builder = BUILDERS_DIR / f"build_{ws['slug']}.py"
    script = (
        Path(args.script)
        if args.script
        else (tracked_builder if tracked_builder.is_file() else ws["builder_path"])
    )
    if not script.is_file():
        raise FileNotFoundError(f"Builder script not found: {script}")
    if ws["master_blend"].is_file():
        existing = sorted(ws["checkpoints"].glob("iter_*.blend"))
        shutil.copy2(ws["master_blend"], ws["checkpoints"] / f"iter_{len(existing):02d}.blend")
    prev_mtime = ws["master_blend"].stat().st_mtime if ws["master_blend"].is_file() else 0.0
    run_python_script(script, [str(ws["master_blend"])], log_path=ws["logs"] / "build.log")
    updated = ws["master_blend"].is_file() and ws["master_blend"].stat().st_mtime > prev_mtime
    if not updated:
        alt_blend = script.parent.parent / "build" / f"{ws['slug']}.blend"
        if alt_blend.is_file():
            shutil.copy2(alt_blend, ws["master_blend"])
    print(json.dumps({"slug": ws["slug"], "master_blend": str(ws["master_blend"]), "script": str(script)}, indent=2))


def cmd_export(args: argparse.Namespace) -> None:
    ws = ensure_workspace(args.slug)
    spec = read_json(ws["spec_path"])
    out_glb = Path(args.out_glb) if args.out_glb else ws["export_glb"]
    cmd_args = [
        "--input", str(ws["master_blend"]),
        "--output-glb", str(out_glb),
        "--spec", str(ws["spec_path"]),
        "--tri-budget", str(args.tri_budget),
    ]
    if args.output_master:
        cmd_args += ["--output-master", str(args.output_master)]
    if args.hull_only:
        cmd_args.append("--hull-only")
    if args.bake_textures > 0:
        cmd_args += ["--bake-textures", str(args.bake_textures)]
    if args.no_draco:
        cmd_args.append("--no-draco")

    res = run_blender("export_boat.py", cmd_args, log_path=ws["logs"] / "export.log")
    if args.register_unity:
        s_dir = Path(args.streaming_dir) if args.streaming_dir else None
        m_path = Path(args.manifest) if args.manifest else None
        reg = register_unity(spec, out_glb, pivots_gltf=res.get("pivots_gltf"), streaming_dir=s_dir, manifest_path=m_path)
        res["unity_registration"] = reg
    if args.foil_lab_dir:
        reg_fl = register_foillab(spec, out_glb, ws["master_blend"], res, Path(args.foil_lab_dir))
        res["foillab_registration"] = reg_fl
    print(json.dumps(res, indent=2))


def cmd_auto_fix(args: argparse.Namespace) -> None:
    p = Path(args.target)
    if p.is_file():
        slug = slugify(p.stem)
        ws = ensure_workspace(slug)
        spec = resolve_spec(slug, web=True)
        write_json(ws["spec_path"], spec)
        shutil.copy2(p, ws["master_blend"])
    else:
        slug = slugify(args.target)
    res = run_auto_fix(slug, provider=args.provider, model=args.model, max_iters=args.max_iters, target_score=args.target_score)
    print(json.dumps(res, indent=2))


def cmd_auto_create(args: argparse.Namespace) -> None:
    res = run_auto_create(
        args.name,
        provider=args.provider,
        model=args.model,
        max_iters=args.max_iters,
        target_score=args.target_score,
        local_refs=args.refs,
    )
    print(json.dumps(res, indent=2))


def cmd_status(args: argparse.Namespace) -> None:
    ws = boat_workspace(args.slug)
    if not ws["root"].is_dir():
        print(json.dumps({"slug": ws["slug"], "exists": False}, indent=2))
        return
    info: dict[str, Any] = {
        "slug": ws["slug"],
        "exists": True,
        "has_spec": ws["spec_path"].is_file(),
        "has_master_blend": ws["master_blend"].is_file(),
        "has_builder_script": ws["builder_path"].is_file(),
        "has_export_glb": ws["export_glb"].is_file(),
        "refs_count": len(build_refs_manifest(ws["refs"]).get("references", [])) if ws["refs"].is_dir() else 0,
        "checkpoints": [p.name for p in sorted(ws["checkpoints"].glob("*"))] if ws["checkpoints"].is_dir() else [],
        "blueprints": [p.name for p in sorted(ws["blueprints"].glob("*.png"))] if ws["blueprints"].is_dir() else [],
    }
    if ws["inspection_path"].is_file():
        insp = read_json(ws["inspection_path"])
        info["inspection_summary"] = {
            "measured": insp.get("measured"),
            "dim_passed": (insp.get("dimension_audit") or {}).get("passed"),
            "symmetry": insp.get("symmetry"),
            "total_tris": (insp.get("topology") or {}).get("total_tris"),
        }
    if ws["comparison_path"].is_file():
        info["comparison_summary"] = read_json(ws["comparison_path"])
    print(json.dumps(info, indent=2))


def cmd_batch_audit(args: argparse.Namespace) -> None:
    boats = [b.strip() for b in args.boats.split(",") if b.strip()] if args.boats else None
    fdir = Path(args.foil_lab_dir) if args.foil_lab_dir else None
    res = run_fleet_audit(
        boats=boats,
        quality=args.quality,
        force_sync=args.force_sync,
        fetch_web_refs=not args.no_web_refs,
        foil_lab_dir=fdir,
        skip_rendered=args.skip_rendered,
    )
    print(json.dumps({
        "json": res["json"],
        "markdown": res["markdown"],
        "count": len(res["boats"]),
        "top_issues": [
            {"rank": b.get("rank"), "slug": b["slug"], "score": b.get("inaccuracy_score"), "flags": b.get("flags")}
            for b in res["boats"]
        ],
    }, indent=2))


def build_parser() -> argparse.ArgumentParser:
    ap = argparse.ArgumentParser(prog="boat_pipeline", description=__doc__)
    sub = ap.add_subparsers(dest="cmd", required=True)

    p = sub.add_parser("sync-foillab", help="Sync boat master.blend, build script, specs & refs from foil-lab")
    p.add_argument("--boat", help="Boat slug (e.g. ac40)")
    p.add_argument("--all", action="store_true", help="Sync every boat in foil-lab")
    p.add_argument("--foil-lab-dir", help="Optional local foil-lab checkout path (otherwise uses gh api)")
    p.set_defaults(func=cmd_sync_foillab)

    p = sub.add_parser("init", help="Initialize a boat workspace and resolve spec + references + envelope blueprint")
    p.add_argument("name")
    p.add_argument("--blend", help="Existing .blend/.glb/.obj/.fbx model to inspect & fix")
    p.add_argument("--refs", action="append", help="Local reference image file or folder (repeatable)")
    p.add_argument("--type", choices=["monohull", "catamaran", "trimaran", "foiling_monohull", "foiling_catamaran", "foiling_trimaran"])
    p.add_argument("--loa", type=float)
    p.add_argument("--beam", type=float)
    p.add_argument("--hull-depth", type=float)
    p.add_argument("--draft", type=float)
    p.add_argument("--mast-height", type=float)
    p.add_argument("--waterline", type=float)
    p.add_argument("--no-web", action="store_true")
    p.set_defaults(func=cmd_init)

    p = sub.add_parser("inspect", help="Run Blender geometry, dimension, symmetry & 9-slice cross-section audit")
    p.add_argument("target", help="Boat slug or file path")
    p.add_argument("--spec")
    p.add_argument("--out")
    p.set_defaults(func=cmd_inspect)

    p = sub.add_parser("render", help="Render ortho, iso, clay, transparent, or showcase views")
    p.add_argument("target", help="Boat slug or file path")
    p.add_argument("--views", default="all")
    p.add_argument("--quality", default="fast", choices=["triage", "fast", "medium", "high", "showcase"])
    p.add_argument("--clay", action="store_true")
    p.add_argument("--transparent", action="store_true")
    p.add_argument("--cameras")
    p.add_argument("--out-dir")
    p.set_defaults(func=cmd_render)

    p = sub.add_parser("blueprint", help="Generate spec envelope or Blender-measured 3D naval blueprint")
    p.add_argument("slug")
    p.add_argument("--target-only", action="store_true")
    p.add_argument("--iteration", type=int, default=0)
    p.add_argument("--out")
    p.set_defaults(func=cmd_blueprint)

    p = sub.add_parser("compare", help="Compare renders against real reference photos + build silhouette diff board")
    p.add_argument("slug")
    p.add_argument("--renders-dir")
    p.add_argument("--out-dir")
    p.set_defaults(func=cmd_compare)

    p = sub.add_parser("patch", help="Apply patch.json geometry/material operations directly to master.blend")
    p.add_argument("slug")
    p.add_argument("--patch", required=True)
    p.add_argument("--input")
    p.add_argument("--save-checkpoint", action="store_true", default=True)
    p.set_defaults(func=cmd_patch)

    p = sub.add_parser("build", help="Run procedural bpy builder script (build_<slug>.py) to generate master.blend")
    p.add_argument("slug")
    p.add_argument("--script")
    p.set_defaults(func=cmd_build)

    p = sub.add_parser("export", help="Export game-ready GLB (+ optional Unity/foil-lab registration)")
    p.add_argument("slug")
    p.add_argument("--tri-budget", type=int, default=50000)
    p.add_argument("--hull-only", action="store_true")
    p.add_argument("--bake-textures", type=int, default=0)
    p.add_argument("--no-draco", action="store_true")
    p.add_argument("--out-glb")
    p.add_argument("--output-master")
    p.add_argument("--register-unity", action="store_true")
    p.add_argument("--streaming-dir")
    p.add_argument("--manifest")
    p.add_argument("--foil-lab-dir")
    p.set_defaults(func=cmd_export)

    p = sub.add_parser("auto-fix", help="Autonomous Vision-LLM critique & geometry patch loop")
    p.add_argument("target")
    p.add_argument("--provider", choices=["gemini", "anthropic", "openai"])
    p.add_argument("--model")
    p.add_argument("--max-iters", type=int, default=4)
    p.add_argument("--target-score", type=int, default=88)
    p.set_defaults(func=cmd_auto_fix)

    p = sub.add_parser("auto-create", help="Autonomous Vision-LLM from-scratch boat modeling loop")
    p.add_argument("name")
    p.add_argument("--provider", choices=["gemini", "anthropic", "openai"])
    p.add_argument("--model")
    p.add_argument("--max-iters", type=int, default=5)
    p.add_argument("--target-score", type=int, default=88)
    p.add_argument("--refs", action="append")
    p.set_defaults(func=cmd_auto_create)

    p = sub.add_parser("batch-audit", help="Run sync, inspect, render, blueprint, and compare across all foil-lab boats")
    p.add_argument("--boats", help="Optional comma-separated subset of boat slugs")
    p.add_argument("--quality", default="triage", choices=["triage", "fast", "medium"])
    p.add_argument("--force-sync", action="store_true")
    p.add_argument("--no-web-refs", action="store_true")
    p.add_argument("--skip-rendered", action="store_true", help="Reuse existing renders if present")
    p.add_argument("--foil-lab-dir")
    p.set_defaults(func=cmd_batch_audit)

    p = sub.add_parser("status", help="Inspect workspace state and QA status")
    p.add_argument("slug")
    p.set_defaults(func=cmd_status)

    return ap


def main() -> None:
    ap = build_parser()
    args = ap.parse_args()
    args.func(args)


if __name__ == "__main__":
    main()

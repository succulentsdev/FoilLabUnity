"""Sync boat models, builder scripts, specs, and references from succulentsdev/foil-lab."""
from __future__ import annotations

import json
import re
import shutil
import subprocess
from pathlib import Path
from typing import Any

from bp_common import decompress_glb_if_draco, ensure_workspace, log, read_json, run_blender, write_json
from bp_spec import build_refs_manifest, resolve_spec

FOIL_LAB_REPO = "succulentsdev/foil-lab"


def _gh_json(api_path: str) -> Any:
    proc = subprocess.run(
        ["gh", "api", api_path],
        capture_output=True,
        text=True,
        check=True,
    )
    return json.loads(proc.stdout)


def _gh_download_raw(repo_rel_path: str, dest: Path) -> None:
    """Download file of any size (>1MB safe) via GitHub raw Accept header."""
    dest.parent.mkdir(parents=True, exist_ok=True)
    proc = subprocess.run(
        [
            "gh",
            "api",
            "-H",
            "Accept: application/vnd.github.raw",
            f"repos/{FOIL_LAB_REPO}/contents/{repo_rel_path}",
        ],
        capture_output=True,
        check=True,
    )
    dest.write_bytes(proc.stdout)


def list_foillab_boats(foil_lab_dir: Path | None = None) -> list[str]:
    if foil_lab_dir is not None:
        manifest = read_json(foil_lab_dir / "assets" / "models" / "boats" / "manifest.json")
        return sorted(manifest.get("boats", {}).keys())
    items = _gh_json(f"repos/{FOIL_LAB_REPO}/contents/assets/models/boats")
    return sorted(
        it["name"] for it in items if it.get("type") == "dir" and it["name"] != "work"
    )


def _patch_builder_compat(code: str, slug: str) -> str:
    """Adapt foil-lab build_<slug>.py so it works cleanly inside FoilLabUnity workspace and Blender 4.0+."""
    compat_preamble = (
        "# --- BoatPipeline Blender 4.0+/Workspace compat shim ---\n"
        "import os as _bp_os, bpy as _bp_bpy\n"
        "_bp_orig_set_sharp = getattr(_bp_bpy.types.Mesh, 'set_sharp_from_angle', None)\n"
        "if _bp_orig_set_sharp is None:\n"
        "    def _bp_set_sharp(self, angle=0.6632):\n"
        "        for p in self.polygons:\n"
        "            p.use_smooth = True\n"
        "        if hasattr(self, 'use_auto_smooth'):\n"
        "            self.use_auto_smooth = True\n"
        "            self.auto_smooth_angle = angle\n"
        "    _bp_bpy.types.Mesh.set_sharp_from_angle = _bp_set_sharp\n"
        "_bp_orig_gltf = _bp_bpy.ops.export_scene.gltf\n"
        "# -------------------------------------------------------\n\n"
    )
    return compat_preamble + code


def sync_boat(slug: str, foil_lab_dir: Path | None = None) -> dict[str, Any]:
    ws = ensure_workspace(slug)
    summary: dict[str, Any] = {"slug": slug, "synced": []}

    # 1. Fetch manifest entry from foil-lab
    manifest_entry: dict[str, Any] = {}
    try:
        if foil_lab_dir is not None:
            man = read_json(foil_lab_dir / "assets" / "models" / "boats" / "manifest.json")
        else:
            proc = subprocess.run(
                [
                    "gh",
                    "api",
                    "-H",
                    "Accept: application/vnd.github.raw",
                    f"repos/{FOIL_LAB_REPO}/contents/assets/models/boats/manifest.json",
                ],
                capture_output=True,
                text=True,
                check=True,
            )
            man = json.loads(proc.stdout)
        manifest_entry = (man.get("boats") or {}).get(slug, {})
    except Exception as exc:
        log(f"could not read foil-lab manifest for {slug}: {exc}")

    # 2. Fetch boat assets (master.blend, model.glb, livery pngs)
    if foil_lab_dir is not None:
        asset_dir = foil_lab_dir / "assets" / "models" / "boats" / slug
        if asset_dir.is_dir():
            for f in asset_dir.iterdir():
                if f.is_file():
                    shutil.copy2(f, ws["source"] / f.name)
                    summary["synced"].append(f"source/{f.name}")
    else:
        try:
            items = _gh_json(f"repos/{FOIL_LAB_REPO}/contents/assets/models/boats/{slug}")
            for it in items:
                if it.get("type") == "file":
                    name = it["name"]
                    _gh_download_raw(f"assets/models/boats/{slug}/{name}", ws["source"] / name)
                    summary["synced"].append(f"source/{name}")
        except Exception as exc:
            log(f"warning: failed fetching assets for {slug}: {exc}")

    # Seed master.blend + iter_00 checkpoint (verify local Blender can read source master.blend, else convert model.glb)
    src_blend = ws["source"] / "master.blend"
    src_glb = ws["source"] / "model.glb"
    used_source = None
    if src_blend.is_file():
        try:
            probe = run_blender("inspect_model.py", ["--input", str(src_blend), "--output", str(ws["root"] / "_probe_inspect.json")])
            _ = probe
            shutil.copy2(src_blend, ws["master_blend"])
            shutil.copy2(src_blend, ws["checkpoints"] / "iter_00.blend")
            used_source = "master.blend"
        except Exception as exc:
            log(f"source master.blend unreadable in local Blender ({exc}); converting model.glb instead")
    if used_source is None and src_glb.is_file():
        import_glb = decompress_glb_if_draco(src_glb, ws["source"])
        noop = ws["root"] / "_init_noop_patch.json"
        write_json(noop, {"operations": []})
        run_blender("patch_model.py", ["--input", str(import_glb), "--patch", str(noop), "--output", str(ws["master_blend"])])
        shutil.copy2(ws["master_blend"], ws["checkpoints"] / "iter_00.blend")
        used_source = "model.glb"
    if used_source:
        summary["master_source"] = used_source

    # 3. Fetch build_<slug>.py if present
    builder_name = f"build_{slug}.py"
    if foil_lab_dir is not None:
        src_builder = foil_lab_dir / "scripts" / "boat-pipeline" / builder_name
        if src_builder.is_file():
            raw_code = src_builder.read_text(encoding="utf-8")
            (ws["source"] / builder_name).write_text(raw_code, encoding="utf-8")
            ws["builder_path"].write_text(_patch_builder_compat(raw_code, slug), encoding="utf-8")
            summary["synced"].append(builder_name)
    else:
        try:
            dest_src = ws["source"] / builder_name
            _gh_download_raw(f"scripts/boat-pipeline/{builder_name}", dest_src)
            raw_code = dest_src.read_text(encoding="utf-8")
            ws["builder_path"].write_text(_patch_builder_compat(raw_code, slug), encoding="utf-8")
            summary["synced"].append(builder_name)
        except Exception:
            pass

    # 4. Fetch refs/<slug>/* if present
    if foil_lab_dir is not None:
        ref_dir = foil_lab_dir / "refs" / slug
        if ref_dir.is_dir():
            for f in ref_dir.iterdir():
                if f.is_file():
                    shutil.copy2(f, ws["refs"] / f.name)
                    summary["synced"].append(f"refs/{f.name}")
    else:
        try:
            ref_items = _gh_json(f"repos/{FOIL_LAB_REPO}/contents/refs/{slug}")
            for it in ref_items:
                if it.get("type") == "file":
                    name = it["name"]
                    _gh_download_raw(f"refs/{slug}/{name}", ws["refs"] / name)
                    summary["synced"].append(f"refs/{name}")
        except Exception:
            pass

    build_refs_manifest(ws["refs"])

    # 5. Merge manifest spec + preset into workspace spec.json
    overrides: dict[str, Any] = {}
    if manifest_entry.get("spec"):
        for k, v in manifest_entry["spec"].items():
            if v is not None:
                overrides[k] = v
    if manifest_entry.get("pivots"):
        overrides["pivots"] = manifest_entry["pivots"]
    if manifest_entry.get("replace"):
        overrides["replace"] = manifest_entry["replace"]

    # Also check foil-lab scripts/boat-pipeline/specs/<slug>.json
    try:
        if foil_lab_dir is not None:
            sp = foil_lab_dir / "scripts" / "boat-pipeline" / "specs" / f"{slug}.json"
            if sp.is_file():
                sp_data = read_json(sp)
                for k, v in sp_data.items():
                    if k != "pivots":
                        overrides.setdefault(k, v)
        else:
            sp_dest = ws["source"] / f"{slug}_foillab_spec.json"
            _gh_download_raw(f"scripts/boat-pipeline/specs/{slug}.json", sp_dest)
            sp_data = read_json(sp_dest)
            for k, v in sp_data.items():
                if k != "pivots":
                    overrides.setdefault(k, v)
    except Exception:
        pass

    spec = resolve_spec(overrides.get("name") or slug, overrides=overrides, web=False, workspace_spec_path=ws["spec_path"])
    write_json(ws["spec_path"], spec)
    summary["spec_path"] = str(ws["spec_path"])
    summary["refs_count"] = len(read_json(ws["refs"] / "refs_manifest.json").get("references", []))
    log(f"synced {slug}: {len(summary['synced'])} files, {summary['refs_count']} refs")
    return summary

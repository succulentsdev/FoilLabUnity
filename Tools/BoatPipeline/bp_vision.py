"""Standalone Vision-LLM critique & iterative fix loop (Gemini, Anthropic, OpenAI via pure stdlib)."""
from __future__ import annotations

import base64
import io
import json
import os
import re
import shutil
import urllib.error
import urllib.request
from pathlib import Path
from typing import Any

from PIL import Image

from bp_blueprint import generate_model_blueprint, generate_spec_envelope_blueprint
from bp_common import (
    boat_workspace,
    ensure_workspace,
    load_env,
    log,
    read_json,
    run_blender,
    run_python_script,
    write_json,
)
from bp_compare import run_comparison
from bp_spec import fetch_references, resolve_spec

DEFAULT_MODELS = {
    "gemini": "gemini-2.5-pro",
    "anthropic": "claude-sonnet-4-5",
    "openai": "gpt-4o",
}

RUBRIC_PROMPT = """You are a senior naval architect and 3D Blender boat modeler inspecting an engineered 3D boat model against its target specification, measured 3D blueprint, and real reference photographs.

Coordinate convention inside Blender (.blend):
  1 unit = 1 m, +X = Bow, -X = Stern, +Y = Port, -Y = Starboard, +Z = Up, Z = 0 = Static Waterline.

Evaluate the model strictly on this 10-Point Naval Architecture Rubric:
1. Overall Silhouette & Proportions (LOA, Beam, Hull Depth, Draft, Mast Height)
2. Bow Profile & Rake (plumb / reverse wave-piercing / spoon / raked forefoot & stem thickness)
3. Sheerline & Keel Rocker (no flat tabletop deck if reference has sheer drop; accurate bow/stern rocker & transom overhang)
4. Cross-Sections, Chines & Bustle (Body Plan curvature, hard vs soft chine, undercut flanks, centreline bustle vs flat bottom)
5. Appendages & Clearances (foil arm arch, knee bend, bulb & T/J/L wing span/sweep, rudder rake/elevator, bridgedeck clearance)
6. Port/Starboard Symmetry (unintentional twist or drift across Y=0)
7. Deck Features, Cockpit Pods, Crossbeams & Trampolines (recessed crew pods, spine, arched beams, no floating detached parts)
8. Rig, Mast, Bowsprit & Sails (D-wing mast chord/taper/rake, bowsprit alignment, sail camber/roach)
9. PBR Materials & Livery (clear-coat gelcoat/metallic paint, twill carbon weave, matte non-skid, crisp team stripes)
10. FoilLab Technical Contract (outward normals, clean topology, Pivot_* empties aligned with appendages/mast/rudder).
"""


def _encode_image_b64(path: Path, max_dim: int = 1500) -> tuple[str, str]:
    im = Image.open(path).convert("RGB")
    if max(im.size) > max_dim:
        im.thumbnail((max_dim, max_dim), Image.Resampling.LANCZOS)
    buf = io.BytesIO()
    im.save(buf, format="JPEG", quality=88)
    return "image/jpeg", base64.b64encode(buf.getvalue()).decode("ascii")


def detect_provider(preferred: str | None = None) -> tuple[str, str]:
    load_env()
    if preferred:
        p = preferred.lower()
        key_name = {"gemini": "GEMINI_API_KEY", "anthropic": "ANTHROPIC_API_KEY", "openai": "OPENAI_API_KEY"}[p]
        key = os.environ.get(key_name)
        if not key:
            raise RuntimeError(f"Missing {key_name} for provider '{p}'. Set it in environment or .env.")
        return p, key
    for p, key_name in (("gemini", "GEMINI_API_KEY"), ("anthropic", "ANTHROPIC_API_KEY"), ("openai", "OPENAI_API_KEY")):
        if os.environ.get(key_name):
            return p, os.environ[key_name]
    raise RuntimeError(
        "No Vision-LLM API key found (GEMINI_API_KEY, ANTHROPIC_API_KEY, or OPENAI_API_KEY). "
        "Use the Antigravity agent skill interactively, or set an API key for standalone auto-fix/auto-create."
    )


def _extract_json(text: str) -> dict[str, Any]:
    text = text.strip()
    m = re.search(r"```(?:json)?\s*(\{.*\})\s*```", text, re.S)
    if m:
        text = m.group(1)
    else:
        s = text.find("{")
        e = text.rfind("}")
        if s >= 0 and e > s:
            text = text[s : e + 1]
    return json.loads(text)


def call_vision_llm(
    provider: str,
    api_key: str,
    model: str | None,
    prompt: str,
    image_paths: list[Path],
) -> dict[str, Any]:
    mdl = model or DEFAULT_MODELS[provider]
    encoded = [_encode_image_b64(p) for p in image_paths if p.is_file()]

    if provider == "gemini":
        parts: list[dict[str, Any]] = [{"text": prompt}]
        for mime, b64 in encoded:
            parts.append({"inline_data": {"mime_type": mime, "data": b64}})
        url = f"https://generativelanguage.googleapis.com/v1beta/models/{mdl}:generateContent?key={api_key}"
        body = {
            "contents": [{"parts": parts}],
            "generationConfig": {"responseMimeType": "application/json", "temperature": 0.2},
        }
        req = urllib.request.Request(url, data=json.dumps(body).encode("utf-8"), headers={"Content-Type": "application/json"})
        with urllib.request.urlopen(req, timeout=180) as r:
            resp = json.loads(r.read().decode("utf-8"))
        txt = resp["candidates"][0]["content"]["parts"][0]["text"]
        return _extract_json(txt)

    if provider == "anthropic":
        content: list[dict[str, Any]] = []
        for mime, b64 in encoded:
            content.append({"type": "image", "source": {"type": "base64", "media_type": mime, "data": b64}})
        content.append({"type": "text", "text": prompt})
        body = {
            "model": mdl,
            "max_tokens": 8192,
            "temperature": 0.2,
            "messages": [{"role": "user", "content": content}],
        }
        req = urllib.request.Request(
            "https://api.anthropic.com/v1/messages",
            data=json.dumps(body).encode("utf-8"),
            headers={
                "Content-Type": "application/json",
                "x-api-key": api_key,
                "anthropic-version": "2023-06-01",
            },
        )
        with urllib.request.urlopen(req, timeout=180) as r:
            resp = json.loads(r.read().decode("utf-8"))
        txt = "".join(b.get("text", "") for b in resp.get("content", []) if b.get("type") == "text")
        return _extract_json(txt)

    if provider == "openai":
        content = [{"type": "text", "text": prompt}]
        for mime, b64 in encoded:
            content.append({"type": "image_url", "image_url": {"url": f"data:{mime};base64,{b64}", "detail": "high"}})
        body = {
            "model": mdl,
            "temperature": 0.2,
            "response_format": {"type": "json_object"},
            "messages": [{"role": "user", "content": content}],
        }
        req = urllib.request.Request(
            "https://api.openai.com/v1/chat/completions",
            data=json.dumps(body).encode("utf-8"),
            headers={"Content-Type": "application/json", "Authorization": f"Bearer {api_key}"},
        )
        with urllib.request.urlopen(req, timeout=180) as r:
            resp = json.loads(r.read().decode("utf-8"))
        txt = resp["choices"][0]["message"]["content"]
        return _extract_json(txt)

    raise ValueError(f"Unsupported provider: {provider}")


def _evaluate_model_state(ws: dict[str, Path], spec: dict[str, Any], iteration: int) -> tuple[dict[str, Any], dict[str, Any]]:
    insp_res = run_blender(
        "inspect_model.py",
        ["--input", str(ws["master_blend"]), "--spec", str(ws["spec_path"]), "--output", str(ws["inspection_path"])],
        log_path=ws["logs"] / f"inspect_iter_{iteration:02d}.log",
    )
    _ = insp_res
    inspection = read_json(ws["inspection_path"])
    run_blender(
        "render_views.py",
        ["--input", str(ws["master_blend"]), "--out-dir", str(ws["renders"]), "--views", "all", "--quality", "fast", "--transparent"],
        log_path=ws["logs"] / f"render_iter_{iteration:02d}.log",
    )
    generate_model_blueprint(
        spec,
        inspection,
        ws["renders"],
        ws["blueprints"] / f"model_blueprint_iter_{iteration:02d}.png",
        iteration=iteration,
    )
    shutil.copy2(ws["blueprints"] / f"model_blueprint_iter_{iteration:02d}.png", ws["blueprints"] / "model_blueprint.png")
    comp = run_comparison(ws["refs"], ws["renders"], ws["comparisons"])
    return inspection, comp


def _composite_health_bonus(inspection: dict[str, Any]) -> float:
    dim = inspection.get("dimension_audit") or {}
    checks = dim.get("checks") or {}
    if not checks:
        return 0.0
    pass_rate = sum(1 for c in checks.values() if c["status"] == "PASS") / len(checks)
    sym_ok = 1.0 if (inspection.get("symmetry") or {}).get("status") != "FAIL" else 0.0
    inv_ok = 1.0 if not (inspection.get("topology") or {}).get("inverted_objects") else 0.0
    return 15.0 * pass_rate + 5.0 * sym_ok + 5.0 * inv_ok


def run_auto_fix(
    slug: str,
    provider: str | None = None,
    model: str | None = None,
    max_iters: int = 4,
    target_score: int = 88,
) -> dict[str, Any]:
    prov, key = detect_provider(provider)
    ws = ensure_workspace(slug)
    spec = read_json(ws["spec_path"])
    if not ws["master_blend"].is_file():
        raise FileNotFoundError(f"No master.blend found in {ws['root']}. Run init or sync-foillab first.")

    history: list[dict[str, Any]] = []
    for it in range(max_iters):
        log(f"auto-fix iteration {it}/{max_iters - 1} for {slug} via {prov}")
        ckpt = ws["checkpoints"] / f"auto_iter_{it:02d}.blend"
        shutil.copy2(ws["master_blend"], ckpt)
        inspection, comp = _evaluate_model_state(ws, spec, it)

        # Trim bulky cross-sections before putting inspection JSON in prompt
        insp_brief = {k: v for k, v in inspection.items() if k != "cross_sections"}
        prompt = (
            RUBRIC_PROMPT
            + "\nTarget spec.json:\n" + json.dumps(spec, indent=2)
            + "\nInspection summary:\n" + json.dumps(insp_brief, indent=2)
            + "\nComparison summary:\n" + json.dumps(comp, indent=2)
            + """
Return strict JSON with this schema:
{
  "score": <0-100 integer>,
  "passed": <boolean>,
  "blocking_issues": ["..."],
  "major_issues": ["..."],
  "minor_issues": ["..."],
  "patch": {
    "operations": [
      // Valid ops for patch_model.py:
      // align_frame, scale_to_spec, deform_hull_stations (beam_scale_u, sheer_dz_u, keel_dz_u, bow_rake_dx_z, chine_flare_u),
      // symmetrize, transform_objects, delete_objects, replace_part, clean_mesh, upgrade_materials, sync_pivots
    ]
  }
}
"""
        )
        imgs = [
            ws["blueprints"] / "model_blueprint.png",
            ws["comparisons"] / "comparison_board.png",
        ] + sorted(ws["refs"].glob("*.png"))[:3]

        critique = call_vision_llm(prov, key, model, prompt, imgs)
        score = int(critique.get("score", 0))
        passed = bool(critique.get("passed", False))
        dim_ok = bool((inspection.get("dimension_audit") or {}).get("passed", False))
        inv_ok = not (inspection.get("topology") or {}).get("inverted_objects")
        history.append({"iteration": it, "score": score, "passed": passed, "dim_ok": dim_ok, "critique": critique})
        write_json(ws["root"] / f"critique_iter_{it:02d}.json", critique)

        if passed and dim_ok and inv_ok and score >= target_score:
            log(f"auto-fix PASSED on iteration {it} (score={score})")
            return {"status": "passed", "iteration": it, "score": score, "history": history}

        ops = ((critique.get("patch") or {}).get("operations")) or []
        if not ops:
            log(f"auto-fix: no patch operations returned on iteration {it}; stopping.")
            break

        patch_path = ws["root"] / f"patch_iter_{it:02d}.json"
        write_json(patch_path, {"operations": ops})
        try:
            run_blender(
                "patch_model.py",
                [
                    "--input", str(ckpt),
                    "--patch", str(patch_path),
                    "--output", str(ws["master_blend"]),
                    "--spec", str(ws["spec_path"]),
                ],
                log_path=ws["logs"] / f"patch_iter_{it:02d}.log",
            )
            # Sanity check: ensure mesh didn't collapse or lose everything
            new_insp = run_blender(
                "inspect_model.py",
                ["--input", str(ws["master_blend"]), "--spec", str(ws["spec_path"]), "--output", str(ws["inspection_path"])],
            )
            if new_insp.get("total_tris", 0) < 100:
                raise RuntimeError("patched model collapsed below 100 tris")
        except Exception as exc:
            log(f"auto-fix rollback on iteration {it}: {exc}")
            shutil.copy2(ckpt, ws["master_blend"])
            break

    return {"status": "completed", "history": history}


def run_auto_create(
    name: str,
    provider: str | None = None,
    model: str | None = None,
    max_iters: int = 5,
    target_score: int = 88,
    local_refs: list[str] | None = None,
) -> dict[str, Any]:
    prov, key = detect_provider(provider)
    spec = resolve_spec(name, web=True)
    ws = ensure_workspace(spec["slug"])
    write_json(ws["spec_path"], spec)
    fetch_references(spec, ws["refs"], local_refs=local_refs, web=True)
    generate_spec_envelope_blueprint(spec, ws["blueprints"] / "spec_envelope_blueprint.png")

    cad_doc = Path(__file__).resolve().parent / "blender" / "boat_cad.py"
    cad_api_snippet = "\n".join(cad_doc.read_text(encoding="utf-8").splitlines()[:360])

    prev_code = ws["builder_path"].read_text(encoding="utf-8") if ws["builder_path"].is_file() else ""
    history: list[dict[str, Any]] = []

    for it in range(max_iters):
        log(f"auto-create iteration {it}/{max_iters - 1} for {spec['slug']} via {prov}")
        if it == 0 and not prev_code:
            prompt = (
                RUBRIC_PROMPT
                + f"\nWrite a complete standalone Blender Python builder script using Tools/BoatPipeline/blender/boat_cad.py to model '{spec['name']}' accurately.\n"
                + f"Script contract: import sys, os; sys.path.insert(0, os.environ['BOAT_BLENDER_DIR']); import boat_cad\n"
                + f"Must build all parts in Blender frame (+X bow, +Y port, +Z up, Z=0 waterline), place Pivot_* empties via boat_cad.place_pivots(spec['pivots']), and save compressed .blend to sys.argv[sys.argv.index('--')+1] (or '{ws['master_blend']}').\n"
                + "Target spec.json:\n" + json.dumps(spec, indent=2)
                + "\nAvailable boat_cad.py helpers:\n" + cad_api_snippet
                + '\nReturn strict JSON: {"build_script": "<complete python script>"}'
            )
            imgs = [ws["blueprints"] / "spec_envelope_blueprint.png"] + sorted(ws["refs"].glob("*.*"))[:4]
            imgs = [p for p in imgs if p.suffix.lower() in (".png", ".jpg", ".jpeg", ".webp")]
            res = call_vision_llm(prov, key, model, prompt, imgs)
            prev_code = res["build_script"]
            ws["builder_path"].write_text(prev_code, encoding="utf-8")

        ckpt_py = ws["checkpoints"] / f"build_iter_{it:02d}.py"
        ckpt_py.write_text(ws["builder_path"].read_text(encoding="utf-8"), encoding="utf-8")

        run_python_script(
            ws["builder_path"],
            [str(ws["master_blend"])],
            log_path=ws["logs"] / f"build_iter_{it:02d}.log",
        )
        inspection, comp = _evaluate_model_state(ws, spec, it)
        insp_brief = {k: v for k, v in inspection.items() if k != "cross_sections"}

        prompt = (
            RUBRIC_PROMPT
            + "\nTarget spec.json:\n" + json.dumps(spec, indent=2)
            + "\nInspection summary:\n" + json.dumps(insp_brief, indent=2)
            + "\nComparison summary:\n" + json.dumps(comp, indent=2)
            + "\nCurrent builder script:\n```python\n" + ws["builder_path"].read_text(encoding="utf-8") + "\n```\n"
            + """Return strict JSON:
{
  "score": <0-100 integer>,
  "passed": <boolean>,
  "blocking_issues": ["..."],
  "major_issues": ["..."],
  "minor_issues": ["..."],
  "build_script": "<complete improved python script fixing the highest-impact issues>"
}"""
        )
        imgs = [
            ws["blueprints"] / "model_blueprint.png",
            ws["comparisons"] / "comparison_board.png",
        ] + [p for p in sorted(ws["refs"].glob("*.*")) if p.suffix.lower() in (".png", ".jpg", ".jpeg", ".webp")][:3]
        critique = call_vision_llm(prov, key, model, prompt, imgs)
        score = int(critique.get("score", 0))
        passed = bool(critique.get("passed", False))
        dim_ok = bool((inspection.get("dimension_audit") or {}).get("passed", False))
        history.append({"iteration": it, "score": score, "passed": passed, "dim_ok": dim_ok})
        write_json(ws["root"] / f"critique_iter_{it:02d}.json", critique)

        if passed and dim_ok and score >= target_score:
            log(f"auto-create PASSED on iteration {it} (score={score})")
            return {"status": "passed", "iteration": it, "score": score, "history": history}

        new_code = critique.get("build_script")
        if new_code:
            ws["builder_path"].write_text(new_code, encoding="utf-8")

    return {"status": "completed", "history": history}

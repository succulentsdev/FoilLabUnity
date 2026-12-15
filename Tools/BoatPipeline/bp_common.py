"""Shared constants, path helpers, coordinate conversions, and Blender runner."""
from __future__ import annotations

import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path
from typing import Any

PIPE_DIR = Path(__file__).resolve().parent
REPO_ROOT = PIPE_DIR.parent.parent
WORKSPACE_DIR = PIPE_DIR / "workspace"
BUILDERS_DIR = PIPE_DIR / "builders"
SPECS_DIR = PIPE_DIR / "specs"
BLENDER_SCRIPTS_DIR = PIPE_DIR / "blender"
TESTS_DIR = PIPE_DIR / "tests"

UNITY_STREAMING_BOATS = REPO_ROOT / "Assets" / "StreamingAssets" / "boats"
UNITY_MANIFEST = REPO_ROOT / "Assets" / "FoilLab" / "Data" / "Baked" / "boat" / "glb-boats.json"
ART_SOURCE_BLEND = REPO_ROOT / "ArtSource" / "blend"

DEFAULT_BLENDER_CANDIDATES = [
    r"D:\Blender\blender.exe",
    r"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe",
    r"C:\Program Files\Blender Foundation\Blender 4.3\blender.exe",
    r"C:\Program Files\Blender Foundation\Blender 4.2\blender.exe",
    r"C:\Program Files\Blender Foundation\Blender\blender.exe",
    "/Applications/Blender.app/Contents/MacOS/Blender",
    "/usr/bin/blender",
    "/usr/local/bin/blender",
]


def slugify(name: str) -> str:
    return re.sub(r"[^a-z0-9]+", "-", name.strip().lower()).strip("-")


def log(msg: str) -> None:
    print(f"[boat-pipeline] {msg}", flush=True)


def load_env() -> None:
    """Load KEY=VALUE pairs from repo .env or pipeline .env without overriding existing env vars."""
    for env_path in (PIPE_DIR / ".env", REPO_ROOT / ".env"):
        if not env_path.is_file():
            continue
        for raw_line in env_path.read_text(encoding="utf-8").splitlines():
            line = raw_line.strip()
            if not line or line.startswith("#") or "=" not in line:
                continue
            k, v = line.split("=", 1)
            os.environ.setdefault(k.strip(), v.strip().strip('"').strip("'"))


def read_json(path: Path | str) -> Any:
    return json.loads(Path(path).read_text(encoding="utf-8"))


def write_json(path: Path | str, data: Any) -> None:
    p = Path(path)
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")


def blender_to_gltf(xyz: list[float] | tuple[float, float, float]) -> list[float]:
    """Convert Blender (+X bow, +Y port, +Z up) -> glTF/FoilLab (+X bow, +Y up, +Z starboard)."""
    x, y, z = float(xyz[0]), float(xyz[1]), float(xyz[2])
    return [round(x, 4), round(z, 4), round(-y, 4)]


def gltf_to_blender(xyz: list[float] | tuple[float, float, float]) -> list[float]:
    """Convert glTF/FoilLab (+X bow, +Y up, +Z starboard) -> Blender (+X bow, +Y port, +Z up)."""
    x, y, z = float(xyz[0]), float(y := xyz[1]), float(xyz[2])
    return [round(x, 4), round(-z, 4), round(y, 4)]


def find_blender() -> str:
    load_env()
    env_b = os.environ.get("BLENDER_PATH")
    if env_b and Path(env_b).is_file():
        return env_b
    which_b = shutil.which("blender")
    if which_b:
        return which_b
    for cand in DEFAULT_BLENDER_CANDIDATES:
        if Path(cand).is_file():
            return cand
    bpy_sh = PIPE_DIR / "bpy_blender.sh"
    if bpy_sh.is_file():
        return str(bpy_sh)
    raise FileNotFoundError(
        "Blender executable not found. Install Blender or set BLENDER_PATH in .env."
    )


def boat_workspace(slug_or_name: str) -> dict[str, Path]:
    slug = slugify(slug_or_name)
    root = WORKSPACE_DIR / slug
    paths = {
        "slug": slug,  # type: ignore[dict-item]
        "root": root,
        "source": root / "source",
        "refs": root / "refs",
        "renders": root / "renders",
        "blueprints": root / "blueprints",
        "comparisons": root / "comparisons",
        "checkpoints": root / "checkpoints",
        "logs": root / "logs",
        "exports": root / "exports",
        "spec_path": root / "spec.json",
        "builder_path": root / f"build_{slug}.py",
        "master_blend": root / "master.blend",
        "export_glb": root / "exports" / "model.glb",
        "inspection_path": root / "inspection.json",
        "comparison_path": root / "comparison.json",
    }
    return paths  # type: ignore[return-value]


def find_master_blend(slug_or_name: str, ws: dict[str, Path] | None = None,
                      repo_root: Path | None = None) -> Path | None:
    """Master-first source discovery: workspace master, then tracked ArtSource.

    Every boat's source of truth is a .blend master; the GLB is baked from it.
    Tracked masters live at ArtSource/blend/<slug>/*master*.blend (F27);
    builder-generated masters live at workspace/<slug>/master.blend.
    """
    ws = ws or boat_workspace(slug_or_name)
    if ws["master_blend"].is_file():
        return ws["master_blend"]
    slug = ws["slug"]
    art = (repo_root / "ArtSource" / "blend" / slug) if repo_root else (ART_SOURCE_BLEND / slug)
    if art.is_dir():
        masters = sorted(art.glob("*master*.blend")) or sorted(art.glob("*.blend"))
        # Ignore Blender backup files (*.blend1 etc. never match *.blend).
        if masters:
            return masters[0]
    src = ws["source"]
    if src.is_dir():
        blends = sorted(src.glob("*.blend"))
        if blends:
            return blends[0]
    return None


def ensure_workspace(slug_or_name: str) -> dict[str, Path]:
    ws = boat_workspace(slug_or_name)
    for k in ("root", "source", "refs", "renders", "blueprints", "comparisons", "checkpoints", "logs", "exports"):
        ws[k].mkdir(parents=True, exist_ok=True)
    return ws


def _blender_env(blender_exe: str) -> dict[str, str]:
    env = os.environ.copy()
    if not str(blender_exe).endswith("bpy_blender.sh"):
        for k in [k for k in env if "PYENV" in k.upper()]:
            env.pop(k, None)
        if "PATH" in env:
            env["PATH"] = os.pathsep.join(
                seg for seg in env["PATH"].split(os.pathsep) if "pyenv" not in seg.lower()
            )
    env["BOAT_PIPELINE_DIR"] = str(PIPE_DIR)
    env["BOAT_BLENDER_DIR"] = str(BLENDER_SCRIPTS_DIR)
    return env


def run_blender(
    script_name: str,
    script_args: list[str],
    blend_file: Path | str | None = None,
    log_path: Path | str | None = None,
    timeout: int = 600,
) -> dict[str, Any]:
    """Run a Blender Python script headlessly and parse the trailing @@JSON line."""
    blender = find_blender()
    script_path = Path(script_name)
    if not script_path.is_file():
        script_path = BLENDER_SCRIPTS_DIR / script_name
    if not script_path.is_file():
        raise FileNotFoundError(f"Blender script not found: {script_path}")

    cmd = [blender, "--background", "--factory-startup", "--python-exit-code", "1"]
    if blend_file is not None:
        cmd.append(str(blend_file))
    cmd += ["--python", str(script_path), "--", *script_args]

    env = _blender_env(blender)

    proc = subprocess.run(cmd, capture_output=True, text=True, timeout=timeout, env=env)
    combined = proc.stdout + ("\n--- STDERR ---\n" + proc.stderr if proc.stderr else "")
    if log_path is not None:
        lp = Path(log_path)
        lp.parent.mkdir(parents=True, exist_ok=True)
        lp.write_text(combined, encoding="utf-8")

    if proc.returncode != 0:
        tail = "\n".join(combined.splitlines()[-50:])
        raise RuntimeError(
            f"Blender failed (exit {proc.returncode}) running {script_path.name}:\n{tail}"
        )

    payload: dict[str, Any] = {}
    for line in reversed(proc.stdout.splitlines()):
        if line.startswith("@@JSON "):
            payload = json.loads(line[len("@@JSON "):])
            break
    payload.setdefault("_stdout", proc.stdout)
    return payload


def run_python_script(
    script_path: Path | str,
    script_args: list[str] | None = None,
    log_path: Path | str | None = None,
    timeout: int = 600,
) -> subprocess.CompletedProcess[str]:
    """Run a standalone bpy/build script inside Blender."""
    blender = find_blender()
    cmd = [blender, "--background", "--factory-startup", "--python-exit-code", "1", "--python", str(script_path)]
    if script_args:
        cmd += ["--", *script_args]
    env = _blender_env(blender)
    proc = subprocess.run(cmd, capture_output=True, text=True, timeout=timeout, env=env)
    combined = proc.stdout + ("\n--- STDERR ---\n" + proc.stderr if proc.stderr else "")
    if log_path is not None:
        lp = Path(log_path)
        lp.parent.mkdir(parents=True, exist_ok=True)
        lp.write_text(combined, encoding="utf-8")
    if proc.returncode != 0:
        tail = "\n".join(combined.splitlines()[-50:])
        raise RuntimeError(
            f"Blender build script failed (exit {proc.returncode}) running {Path(script_path).name}:\n{tail}"
        )
    return proc


def decompress_glb_if_draco(glb_path: Path | str, out_dir: Path | str | None = None) -> Path:
    """Decompress a Draco-compressed .glb via draco_decompress.js + gltf-pipeline if Blender lacks libextern_draco."""
    p = Path(glb_path)
    if p.suffix.lower() not in (".glb", ".gltf") or not p.is_file():
        return p
    try:
        head = p.read_bytes()[:262144]
    except Exception:
        return p
    if b"KHR_draco_mesh_compression" not in head:
        return p
    node = shutil.which("node")
    gp = shutil.which("gltf-pipeline")
    dec_js = PIPE_DIR / "draco_decompress.js"
    if not node or not gp or not dec_js.is_file():
        log(f"warning: {p.name} uses Draco compression and node/gltf-pipeline/draco_decompress.js is unavailable")
        return p
    gp_dir = Path(gp).resolve().parent.parent
    dest_dir = Path(out_dir) if out_dir else p.parent
    dest_dir.mkdir(parents=True, exist_ok=True)
    out_p = dest_dir / f"{p.stem}_uncompressed.glb"
    proc = subprocess.run(
        [node, str(dec_js), str(p), str(out_p), str(gp_dir)],
        capture_output=True,
        text=True,
        timeout=120,
    )
    if proc.returncode == 0 and out_p.is_file() and b"KHR_draco_mesh_compression" not in out_p.read_bytes()[:262144]:
        log(f"decompressed Draco GLB: {p.name} -> {out_p.name}")
        return out_p
    log(f"warning: draco_decompress failed on {p.name}: {proc.stderr or proc.stdout}")
    return p

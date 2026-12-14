#!/usr/bin/env python3
"""Reproducible COLMAP sparse solve for ordered video frames (plan 6.1), plus diagnostics and a camera-path plot.

Runs OUTSIDE the Unity project. Default install: D:\\Tools\\sailborne-recon (COLMAP 4.2.1 CUDA release zip).
Needs numpy (and matplotlib for plots): use the venv in the recon folder.

  D:\\Tools\\sailborne-recon\\venv\\Scripts\\python.exe Tools\\VenueCapture\\run_colmap.py ^
      --images Shots\\VideoFrames\\midway_to_hyatt --list-json Shots\\VideoFrames\\midway_to_hyatt_rejections.json ^
      --run-dir D:\\Tools\\sailborne-recon\\runs\\A_curated34_SR --camera-model SIMPLE_RADIAL

Steps: stage images (copies; sources are read-only) -> feature_extractor (one shared camera) -> sequential_matcher
-> mapper -> model_converter (TXT) per model -> colmap_io.solve_diagnostics -> plot -> summary.json.
Never uploads anything.
"""
from __future__ import annotations

import argparse
import json
import shutil
import subprocess
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import numpy as np  # noqa: E402
import colmap_io  # noqa: E402

COLMAP = Path(r"D:\Tools\sailborne-recon\colmap-4.2.1\bin\colmap.exe")


def run(cmd, log):
    t = time.time()
    print(">", " ".join(str(c) for c in cmd), flush=True)
    with open(log, "w", encoding="utf-8") as f:
        f.write(" ".join(str(c) for c in cmd) + "\n")
        f.flush()
        r = subprocess.run([str(c) for c in cmd], stdout=f, stderr=subprocess.STDOUT)
    dt = time.time() - t
    print(f"  exit={r.returncode} {dt:.1f}s", flush=True)
    return r.returncode, dt


def plot(model, out_png, title):
    try:
        import matplotlib
        matplotlib.use("Agg")
        import matplotlib.pyplot as plt
    except ImportError:
        return False
    ims = sorted(model["images"].values(), key=lambda i: i["name"])
    C = np.array([colmap_io.camera_center(i) for i in ims])
    fwd = np.array([colmap_io.quat_to_rotmat(i["qvec"]).T @ np.array([0, 0, 1.0]) for i in ims])
    P = np.array([p["xyz"] for p in model["points3d"].values()]) if model["points3d"] else np.zeros((0, 3))
    if len(P) > 20000:
        P = P[np.random.default_rng(0).choice(len(P), 20000, replace=False)]
    lo, hi = tuple(np.percentile(P, [2, 98], axis=0)) if len(P) else (C.min(0), C.max(0))
    lo, hi = np.minimum(lo, C.min(0)), np.maximum(hi, C.max(0))
    fig, ax = plt.subplots(1, 2, figsize=(13, 6))
    for a, (i, j, n) in zip(ax, [(0, 2, "X-Z top-down"), (0, 1, "X-Y (COLMAP Y is down)")]):
        if len(P):
            a.scatter(P[:, i], P[:, j], s=0.3, c="0.75")
        a.plot(C[:, i], C[:, j], "-", c="tab:blue", lw=0.8)
        sc = a.scatter(C[:, i], C[:, j], c=np.arange(len(C)), cmap="viridis", s=14)
        a.quiver(C[:, i], C[:, j], fwd[:, i], fwd[:, j], angles="xy", scale_units="xy",
                 scale=1.0 / max((hi - lo)[[i, j]].max() / 25, 1e-9),
                 width=0.002, color="tab:red")
        a.set_xlim(lo[i] - 0.1 * (hi - lo)[i], hi[i] + 0.1 * (hi - lo)[i])
        a.set_ylim(lo[j] - 0.1 * (hi - lo)[j], hi[j] + 0.1 * (hi - lo)[j])
        a.set_aspect("equal"); a.set_title(n)
    fig.suptitle(f"{title}: {len(C)} cameras (colour = frame order, red = view dir)")
    fig.colorbar(sc, ax=ax, shrink=0.6)
    fig.savefig(out_png, dpi=110)
    plt.close(fig)
    return True


def baseline_stats(model):
    ims = sorted(model["images"].values(), key=lambda i: i["name"])
    C = np.array([colmap_io.camera_center(i) for i in ims])
    if len(C) < 2:
        return {}
    step = np.linalg.norm(np.diff(C, axis=0), axis=1)
    extent = float(np.linalg.norm(C.max(0) - C.min(0)))
    return {"cams": len(C), "path_extent": extent, "median_step": float(np.median(step)),
            "max_step": float(step.max()), "max_step_over_median": float(step.max() / max(np.median(step), 1e-12))}


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--images", required=True, help="folder of source frames (read-only)")
    ap.add_argument("--list-json", help="curate.py rejections json; use its 'kept' list")
    ap.add_argument("--list", help="text file of image names to use (overrides --list-json)")
    ap.add_argument("--run-dir", required=True)
    ap.add_argument("--camera-model", default="SIMPLE_RADIAL", choices=["SIMPLE_RADIAL", "OPENCV", "SIMPLE_PINHOLE", "RADIAL"])
    ap.add_argument("--max-image-size", type=int, default=2560)
    ap.add_argument("--max-features", type=int, default=8192)
    ap.add_argument("--overlap", type=int, default=10, help="sequential matcher window")
    ap.add_argument("--loop-detection", action="store_true", help="needs a vocab tree; off by default")
    ap.add_argument("--train-list", help="names (one per line) to score registration against; default = all staged")
    ap.add_argument("--camera-mask", help="Shared grayscale feature mask, black excludes pixels")
    ap.add_argument("--masks", help="Per-view masks named like image.png.png")
    a = ap.parse_args(argv)

    run_dir = Path(a.run_dir)
    img_dir, db, sparse, txt = run_dir / "images", run_dir / "database.db", run_dir / "sparse", run_dir / "text"
    for d in (img_dir, sparse):
        d.mkdir(parents=True, exist_ok=True)
    src = Path(a.images)
    if a.list:
        names = [l.strip() for l in Path(a.list).read_text().splitlines() if l.strip()]
    elif a.list_json:
        names = json.loads(Path(a.list_json).read_text(encoding="utf-8"))["kept"]
    else:
        names = sorted(p.name for p in src.iterdir() if p.suffix.lower() in (".jpg", ".jpeg", ".png"))
    for n in names:
        shutil.copy2(src / n, img_dir / n)
    print(f"staged {len(names)} images in {img_dir}")

    timing, steps = {}, {}
    if db.exists():
        db.unlink()
    cmds = {
        "feature_extractor": [COLMAP, "feature_extractor", "--database_path", db, "--image_path", img_dir,
                              "--ImageReader.single_camera", 1, "--ImageReader.camera_model", a.camera_model,
                              "--FeatureExtraction.max_image_size", a.max_image_size,
                              "--SiftExtraction.max_num_features", a.max_features],
        "sequential_matcher": [COLMAP, "sequential_matcher", "--database_path", db,
                               "--SequentialMatching.overlap", a.overlap,
                               "--SequentialMatching.loop_detection", int(a.loop_detection)],
        "mapper": [COLMAP, "mapper", "--database_path", db, "--image_path", img_dir, "--output_path", sparse],
    }
    if a.camera_mask:
        cmds["feature_extractor"].extend(["--ImageReader.camera_mask_path", Path(a.camera_mask).resolve()])
    if a.masks:
        if any(not (Path(a.masks) / (name + ".png")).is_file() for name in names):
            raise ValueError("Missing per-image mask")
        cmds["feature_extractor"].extend(["--ImageReader.mask_path", Path(a.masks).resolve()])
    for k, c in cmds.items():
        rc, dt = run(c, run_dir / f"{k}.log")
        timing[k], steps[k] = round(dt, 1), rc
        if rc != 0:
            print(f"{k} failed, see {run_dir / (k + '.log')}")
            break

    train = [l.strip() for l in Path(a.train_list).read_text().splitlines() if l.strip()] if a.train_list else names
    summary = {"colmap": "4.2.1", "camera_model": a.camera_model, "images": len(names), "timing_s": timing,
               "exit_codes": steps, "models": {}}
    for m in sorted(p for p in sparse.iterdir() if p.is_dir()):
        out = txt / m.name
        out.mkdir(parents=True, exist_ok=True)
        run([COLMAP, "model_converter", "--input_path", m, "--output_path", out, "--output_type", "TXT"],
            run_dir / f"convert_{m.name}.log")
        model = colmap_io.read_text_model(out)
        d = colmap_io.solve_diagnostics(model, train)
        cam = next(iter(model["cameras"].values()))
        d["camera"] = {"model": cam["model"], "w": cam["width"], "h": cam["height"], "params": cam["params"]}
        d["points3d"] = len(model["points3d"])
        d["registered_images_in_model"] = len(model["images"])
        d["path"] = baseline_stats(model)
        d["plot"] = plot(model, run_dir / f"camera_path_{m.name}.png", f"{run_dir.name} model {m.name}")
        d.pop("missing", None)
        summary["models"][m.name] = d
    (run_dir / "summary.json").write_text(json.dumps(summary, indent=2, default=float), encoding="utf-8")
    print(json.dumps({k: {kk: vv for kk, vv in v.items() if kk in ("registered", "registered_pct", "median_px", "p95_px", "points3d", "camera", "pass")}
                      for k, v in summary["models"].items()}, indent=1, default=float))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

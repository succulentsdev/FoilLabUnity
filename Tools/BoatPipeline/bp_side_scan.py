"""Camera-matched side scan: fit a boat's 3D hull to a reference photo, render it from that camera, report shape error.

A scan spec (ArtSource/blend/<slug>/refs/side_scan_<name>.json) holds the photo path and a hand-traced hull outline
in photo pixels, in groups (deck, stem, bottom, transom, waterline...); `fit_groups` names the groups that count.
The photo is treated as a scaled orthographic view (telephoto): the fit solves the boat's heel, pitch and yaw plus
the image scale and offset by minimising the distance from the traced points to the projected hull silhouette's
outline. Solving heel/pitch/yaw is what makes a sailing photo usable: a plain side overlay can't tell a pitched or
heeled hull from a deeper one. Points still off by more than tolerance_m after the fit are shape errors.

Outputs per spec in <out_dir>: <name>_pose.json (the fitted camera), <name>_render.png (Blender render from that
camera, via blender/render_matched.py), <name>_scan.png (photo + render at 55% + fitted outline + traced points)
and side_scan.json. CLI: boat_pipeline.py side-scan <slug> [--scan <spec.json>] [--input <master.blend>].
"""
from __future__ import annotations

import json
import math
from pathlib import Path
from typing import Any

import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import binary_erosion, distance_transform_edt
from scipy.optimize import minimize

from bp_common import REPO_ROOT, log, run_blender

LIMITS = {"heel": 35.0, "pitch": 12.0, "yaw": 35.0}


def _rot(heel: float, pitch: float, yaw: float) -> np.ndarray:
    h, p, y = map(math.radians, (heel, pitch, yaw))
    Rx = np.array([[1, 0, 0], [0, math.cos(h), -math.sin(h)], [0, math.sin(h), math.cos(h)]])
    Ry = np.array([[math.cos(p), 0, math.sin(p)], [0, 1, 0], [-math.sin(p), 0, math.cos(p)]])
    Rz = np.array([[math.cos(y), -math.sin(y), 0], [math.sin(y), math.cos(y), 0], [0, 0, 1]])
    return Rz @ Ry @ Rx


def _project(V: np.ndarray, q: np.ndarray) -> np.ndarray:
    heel, pitch, yaw, s, tx, ty = q
    P = V @ _rot(heel, pitch, yaw).T
    return np.c_[P[:, 0] * s + tx, -P[:, 2] * s + ty]


def _silhouette(uv: np.ndarray, F: np.ndarray, W: int, H: int) -> tuple[np.ndarray, np.ndarray]:
    im = Image.new("1", (W, H), 0); d = ImageDraw.Draw(im)
    for t in uv[F]:
        d.polygon([tuple(p) for p in t], fill=1)
    m = np.array(im, bool)
    return m, m & ~binary_erosion(m)


def fit_pose(V: np.ndarray, F: np.ndarray, spec: dict[str, Any], W: int, H: int, loa: float) -> tuple[np.ndarray, float]:
    pts = {g: np.array(p, float) for g, p in spec["points"].items()}
    fitp = np.vstack([pts[g] for g in spec["fit_groups"]])
    deck = pts["deck"]                                  # start: bow tip on the traced bow tip, scale from deck length
    s0 = float(np.linalg.norm(deck[-1] - deck[0])) / loa
    x1 = V[:, 0].max(); ztop = V[V[:, 0] > x1 - 0.02, 2].max()
    q0 = np.array([0.0, 0.0, 0.0, s0, deck[-1][0] - s0 * x1, deck[-1][1] + s0 * ztop])
    STEP = np.array([8.0, 3.0, 8.0, 0.05 * s0, 12.0, 12.0])   # deg, deg, deg, px/m, px, px

    def simplex(q: np.ndarray, k: float) -> np.ndarray:
        # Nelder-Mead's default simplex is ~0 wide for parameters that start at 0, and a pixel raster can't see that.
        return np.vstack([q] + [q + k * STEP * np.eye(6)[i] for i in range(6)])

    def loss(q: np.ndarray) -> float:
        if abs(q[0]) > LIMITS["heel"] or abs(q[1]) > LIMITS["pitch"] or abs(q[2]) > LIMITS["yaw"]:
            return 1e9
        _, edge = _silhouette(_project(V, q), F, W, H)
        if not edge.any():
            return 1e9
        dt = distance_transform_edt(~edge)
        d = dt[np.clip(fitp[:, 1].astype(int), 0, H - 1), np.clip(fitp[:, 0].astype(int), 0, W - 1)]
        return float(np.sum(np.minimum(d, 40.0) ** 2))

    best = None
    for heel0 in (-20.0, 0.0, 20.0):                    # ~0.1 s per evaluation: three starts, then polish the best
        q = q0.copy(); q[0] = heel0
        r = minimize(loss, q, method="Nelder-Mead",
                     options={"maxiter": 350, "xatol": 1e-2, "fatol": 1e-2, "initial_simplex": simplex(q, 1.0)})
        if best is None or r.fun < best.fun:
            best = r
    best = minimize(loss, best.x, method="Nelder-Mead",
                    options={"maxiter": 500, "xatol": 1e-3, "fatol": 1e-3, "initial_simplex": simplex(best.x, 0.3)})
    return best.x, math.sqrt(best.fun / len(fitp))


def run_side_scan(master: Path, specs: list[Path], out_dir: Path, hull: str = "Hull", loa: float | None = None,
                  hide: str = "REFS,SCRATCH,PIVOTS", log_dir: Path | None = None) -> dict[str, Any]:
    out_dir.mkdir(parents=True, exist_ok=True)
    npz = out_dir / "hull.npz"
    run_blender("hull_mesh_dump.py", ["--out", str(npz), "--object", hull], blend_file=master,
                log_path=(log_dir or out_dir) / "side_scan_mesh.log")
    Z = np.load(npz); V, F = Z["v"].astype(float), Z["f"]
    loa = loa or float(V[:, 0].max() - V[:, 0].min())
    results: dict[str, Any] = {"master": str(master), "hull": hull, "scans": {}}
    fails: list[str] = []
    for sp in specs:
        S = json.loads(Path(sp).read_text(encoding="utf-8"))
        name = Path(sp).stem.replace("side_scan_", "")
        photo_path = Path(S["photo"]) if Path(S["photo"]).is_absolute() else REPO_ROOT / S["photo"]
        photo = Image.open(photo_path).convert("RGB"); W, H = photo.size
        log(f"side-scan {name}: fitting pose ({W}x{H})")
        q, rms = fit_pose(V, F, S, W, H, loa)
        m, edge = _silhouette(_project(V, q), F, W, H)
        dt = distance_transform_edt(~edge); s = float(q[3]); tol = float(S.get("tolerance_m", 0.05))
        rows = []
        for g, pts in S["points"].items():
            for p in pts:
                xi, yi = int(np.clip(p[0], 0, W - 1)), int(np.clip(p[1], 0, H - 1))
                err = float(dt[yi, xi]) / s
                fitted = g in S["fit_groups"]
                where = "model too big here" if m[yi, xi] else "model too small here"
                ok = err <= tol or not fitted
                rows.append({"group": g, "px": p, "err_m": round(err, 3), "where": where, "fitted": fitted, "ok": ok})
                if not ok:
                    fails.append(f"{name}: {g} at px {p}: off by {err:.3f} m ({where})")
        pose = {"heel_deg": round(float(q[0]), 2), "pitch_deg": round(float(q[1]), 2), "yaw_deg": round(float(q[2]), 2),
                "px_per_m": round(s, 3), "tx": round(float(q[4]), 2), "ty": round(float(q[5]), 2),
                "width": W, "height": H, "rms_px": round(rms, 2)}
        pose_path = out_dir / f"{name}_pose.json"; pose_path.write_text(json.dumps(pose, indent=1), encoding="utf-8")
        render_path = out_dir / f"{name}_render.png"
        run_blender("render_matched.py", ["--pose", str(pose_path), "--out", str(render_path), "--hide", hide],
                    blend_file=master, log_path=(log_dir or out_dir) / f"side_scan_render_{name}.log")
        # composite: photo, the matched render at 55%, the fitted hull outline, the traced points
        comp = photo.convert("RGBA")
        if render_path.is_file():
            r = Image.open(render_path).convert("RGBA")
            r.putalpha(Image.eval(r.getchannel("A"), lambda v: int(v * 0.55)))
            comp = Image.alpha_composite(comp, r)
        d = ImageDraw.Draw(comp)
        ys, xs = np.nonzero(edge)
        for x, y in zip(xs, ys):
            d.point((int(x), int(y)), fill=(255, 0, 255, 255))
        for row in rows:
            c = (120, 120, 255) if not row["fitted"] else ((0, 255, 0) if row["ok"] else (255, 40, 40)); p = row["px"]
            d.ellipse([p[0] - 3, p[1] - 3, p[0] + 3, p[1] + 3], outline=c, width=2)
        bb = np.clip(np.array([xs.min() - 60, ys.min() - 60, xs.max() + 60, ys.max() + 60]), 0, [W, H, W, H]).astype(int)
        crop = comp.crop(tuple(bb)).convert("RGB")
        crop = crop.resize((1400, int(crop.height * 1400 / crop.width)), Image.LANCZOS)
        dd = ImageDraw.Draw(crop)
        dd.text((8, 6), f"{name}: Blender render from the fitted camera (55%), magenta = hull outline; "
                        f"green ok, red > {tol:.2f} m, blue = not fitted", fill=(255, 255, 0))
        dd.text((8, 20), f"fit: heel {pose['heel_deg']} deg, pitch {pose['pitch_deg']} deg, yaw {pose['yaw_deg']} deg, "
                         f"{pose['px_per_m']:.1f} px/m, rms {pose['rms_px']} px", fill=(255, 255, 0))
        scan_png = out_dir / f"{name}_scan.png"; crop.save(scan_png)
        results["scans"][name] = {"pose": pose, "tolerance_m": tol, "scan_png": str(scan_png),
                                  "render_png": str(render_path), "points": rows}
        log(f"side-scan {name}: heel {pose['heel_deg']} pitch {pose['pitch_deg']} yaw {pose['yaw_deg']} "
            f"rms {pose['rms_px']} px, {sum(not r['ok'] for r in rows)} points out of tolerance")
    results["fails"] = fails
    results["passed"] = not fails
    (out_dir / "side_scan.json").write_text(json.dumps(results, indent=1), encoding="utf-8")
    return results

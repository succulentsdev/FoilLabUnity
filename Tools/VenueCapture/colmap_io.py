#!/usr/bin/env python3
"""COLMAP text-model export/import for the synthetic venue fixture, plus solve acceptance diagnostics.

Format: https://colmap.github.io/format.html
  cameras.txt : CAMERA_ID MODEL WIDTH HEIGHT PARAMS[]          (PINHOLE: fx fy cx cy; SIMPLE_RADIAL: f cx cy k)
  images.txt  : IMAGE_ID QW QX QY QZ TX TY TZ CAMERA_ID NAME   + a second line of POINTS2D (X Y POINT3D_ID)
  points3D.txt: POINT3D_ID X Y Z R G B ERROR TRACK[] as (IMAGE_ID POINT2D_IDX)

Conventions (pinned by tests):
  * World-to-camera: x_cam = R X + t, camera centre C = -R^T t, quaternion order qw qx qy qz.
  * Camera axes: +x right, +y DOWN, +z forward (the fixture's right / -up / forward).
  * Image origin is the top-left CORNER of the top-left pixel. Pixel (ix, iy) has its centre at
    (ix + 0.5, iy + 0.5). The fixture's projection (cx = width/2) is a continuous corner-origin coordinate and
    venue_capture.py rasterises with PIL, which TRUNCATES polygon vertices (vertex 10.99 fills pixel 10), so the
    rendered pixel index is floor(u): the same convention as COLMAP, and the exporter applies no offset
    (FIXTURE_PIXEL_OFFSET = 0.0). Caveat pinned by a test: PIL polygon fills are inclusive, so filled regions
    extend up to 1 px past their right/bottom vertex (edge bias of about +0.5 px); do not use rendered edges
    as sub-pixel truth. Tools using integer-centre pixels (centre of first pixel = 0.0) must shift by 0.5; see
    pixel_index_to_colmap / colmap_to_pixel_index.
"""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path

import numpy as np

FIXTURE_PIXEL_OFFSET = 0.0  # PIL truncates vertices == COLMAP corner-origin, so no shift; see module docstring
SUPPORTED_MODELS = {"PINHOLE": 4, "SIMPLE_RADIAL": 4, "OPENCV": 8}  # model -> param count (OPENCV is read/project only: fx fy cx cy k1 k2 p1 p2)
EXPORT_MODELS = ("PINHOLE", "SIMPLE_RADIAL")


# ---------------------------------------------------------------- rotations
def quat_to_rotmat(q):
    w, x, y, z = (float(v) for v in q)
    n = math.sqrt(w * w + x * x + y * y + z * z)
    w, x, y, z = w / n, x / n, y / n, z / n
    return np.array([
        [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
        [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
        [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def rotmat_to_quat(R):
    R = np.asarray(R, dtype=float)
    tr = R[0, 0] + R[1, 1] + R[2, 2]
    if tr > 0:
        s = math.sqrt(tr + 1.0) * 2
        q = [0.25 * s, (R[2, 1] - R[1, 2]) / s, (R[0, 2] - R[2, 0]) / s, (R[1, 0] - R[0, 1]) / s]
    elif R[0, 0] > R[1, 1] and R[0, 0] > R[2, 2]:
        s = math.sqrt(1.0 + R[0, 0] - R[1, 1] - R[2, 2]) * 2
        q = [(R[2, 1] - R[1, 2]) / s, 0.25 * s, (R[0, 1] + R[1, 0]) / s, (R[0, 2] + R[2, 0]) / s]
    elif R[1, 1] > R[2, 2]:
        s = math.sqrt(1.0 + R[1, 1] - R[0, 0] - R[2, 2]) * 2
        q = [(R[0, 2] - R[2, 0]) / s, (R[0, 1] + R[1, 0]) / s, 0.25 * s, (R[1, 2] + R[2, 1]) / s]
    else:
        s = math.sqrt(1.0 + R[2, 2] - R[0, 0] - R[1, 1]) * 2
        q = [(R[1, 0] - R[0, 1]) / s, (R[0, 2] + R[2, 0]) / s, (R[1, 2] + R[2, 1]) / s, 0.25 * s]
    q = np.array(q)
    q /= np.linalg.norm(q)
    if q[0] < 0:  # canonical sign
        q = -q
    return q


# ---------------------------------------------------------------- pixel convention
def pixel_index_to_colmap(ix, iy):
    """Centre of integer pixel (ix, iy) in COLMAP continuous coordinates."""
    return ix + 0.5, iy + 0.5


def colmap_to_pixel_index(u, v):
    """Integer pixel containing continuous COLMAP coordinate (u, v)."""
    return int(math.floor(u)), int(math.floor(v))


# ---------------------------------------------------------------- fixture -> COLMAP
def fixture_pose(cam):
    """World-to-camera (R, t) from a venue_capture camera dict (right/up/forward, position)."""
    R = np.array([cam["right"], [-c for c in cam["up"]], cam["forward"]], dtype=float)
    C = np.array(cam["position_enu_m"], dtype=float)
    return R, -R @ C


def _intrinsics_key(k, model):
    return (model, k["width"], k["height"], round(k["fx"], 9), round(k["fy"], 9), round(k["cx"], 9), round(k["cy"], 9))


def model_from_fixture(scene_doc, model="PINHOLE", points=True, pixel_offset=FIXTURE_PIXEL_OFFSET):
    """Build an in-memory COLMAP model dict from a fixture_scene.json document.

    Cameras with identical intrinsics share a CAMERA_ID. SIMPLE_RADIAL requires fx == fy and writes k = 0.
    """
    cams, groups, images = {}, {}, {}
    for i, c in enumerate(scene_doc["cameras"], start=1):
        k = dict(c["intrinsics_px"])
        k["cx"] += pixel_offset
        k["cy"] += pixel_offset
        key = _intrinsics_key(k, model)
        if key not in groups:
            cid = len(groups) + 1
            groups[key] = cid
            if model == "PINHOLE":
                params = [k["fx"], k["fy"], k["cx"], k["cy"]]
            elif model == "SIMPLE_RADIAL":
                if abs(k["fx"] - k["fy"]) > 1e-9:
                    raise ValueError("SIMPLE_RADIAL needs fx == fy")
                params = [k["fx"], k["cx"], k["cy"], 0.0]
            else:
                raise ValueError(f"unsupported model {model}")
            cams[cid] = {"model": model, "width": k["width"], "height": k["height"], "params": params}
        R, t = fixture_pose(c)
        name = Path(c["image"]).name
        images[i] = {"qvec": rotmat_to_quat(R), "tvec": t, "camera_id": groups[key], "name": name,
                     "xys": [], "point3d_ids": []}
    pts = {}
    if points:
        pid = 1
        for obj in scene_doc["objects"]:
            if obj["kind"] == "water":
                continue
            cx, cy, cz = obj["center"]
            sx, sy, sz = (v / 2 for v in obj["size"])
            for dx in (-1, 1):
                for dy in (-1, 1):
                    for dz in (-1, 1):
                        pts[pid] = {"xyz": np.array([cx + dx * sx, cy + dy * sy, cz + dz * sz]),
                                    "rgb": tuple(obj["color"]), "error": 0.0, "track": []}
                        pid += 1
        m = {"cameras": cams, "images": images, "points3d": pts}
        for iid, im in images.items():
            cam = cams[im["camera_id"]]
            for pid, p in pts.items():
                uv = project(m, iid, p["xyz"])
                if uv is None:
                    continue
                u, v = uv
                if 0 <= u < cam["width"] and 0 <= v < cam["height"]:
                    p["track"].append((iid, len(im["xys"])))
                    im["xys"].append((u, v))
                    im["point3d_ids"].append(pid)
        # keep only points seen by >= 2 images (registrable tracks); renumber is unnecessary, unseen ids are dropped
        for pid in [p for p, v in pts.items() if len(v["track"]) < 2]:
            for iid, idx in pts[pid]["track"]:
                images[iid]["point3d_ids"][idx] = -1
            del pts[pid]
    return {"cameras": cams, "images": images, "points3d": pts}


def project(model, image_id, xyz):
    """Project a world point with the COLMAP model; None if behind the camera. Distortion k via SIMPLE_RADIAL."""
    im = model["images"][image_id]
    cam = model["cameras"][im["camera_id"]]
    R = quat_to_rotmat(im["qvec"])
    x, y, z = R @ np.asarray(xyz, dtype=float) + np.asarray(im["tvec"], dtype=float)
    if z <= 1e-9:
        return None
    a, b = x / z, y / z
    p = cam["params"]
    if cam["model"] == "PINHOLE":
        return p[0] * a + p[2], p[1] * b + p[3]
    if cam["model"] == "OPENCV":
        fx, fy, cx, cy, k1, k2, p1, p2 = p
        r2 = a * a + b * b
        rad = 1 + k1 * r2 + k2 * r2 * r2
        u = a * rad + 2 * p1 * a * b + p2 * (r2 + 2 * a * a)
        v = b * rad + p1 * (r2 + 2 * b * b) + 2 * p2 * a * b
        return fx * u + cx, fy * v + cy
    f, cx, cy, k = p
    r2 = a * a + b * b
    d = 1 + k * r2
    return f * a * d + cx, f * b * d + cy


def camera_center(im):
    return -quat_to_rotmat(im["qvec"]).T @ np.asarray(im["tvec"], dtype=float)


# ---------------------------------------------------------------- text I/O
def _fmt(v):
    return repr(float(v))


def write_text_model(model, out_dir):
    out = Path(out_dir)
    out.mkdir(parents=True, exist_ok=True)
    lines = ["# Camera list with one line of data per camera:",
             "#   CAMERA_ID, MODEL, WIDTH, HEIGHT, PARAMS[]",
             f"# Number of cameras: {len(model['cameras'])}"]
    for cid, c in sorted(model["cameras"].items()):
        lines.append(" ".join([str(cid), c["model"], str(c["width"]), str(c["height"])] + [_fmt(p) for p in c["params"]]))
    (out / "cameras.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")

    lines = ["# Image list with two lines of data per image:",
             "#   IMAGE_ID, QW, QX, QY, QZ, TX, TY, TZ, CAMERA_ID, NAME",
             "#   POINTS2D[] as (X, Y, POINT3D_ID)",
             f"# Number of images: {len(model['images'])}"]
    for iid, im in sorted(model["images"].items()):
        lines.append(" ".join([str(iid)] + [_fmt(v) for v in im["qvec"]] + [_fmt(v) for v in im["tvec"]]
                              + [str(im["camera_id"]), im["name"]]))
        lines.append(" ".join(f"{_fmt(u)} {_fmt(v)} {pid}" for (u, v), pid in zip(im["xys"], im["point3d_ids"])))
    (out / "images.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")

    lines = ["# 3D point list with one line of data per point:",
             "#   POINT3D_ID, X, Y, Z, R, G, B, ERROR, TRACK[] as (IMAGE_ID, POINT2D_IDX)",
             f"# Number of points: {len(model['points3d'])}"]
    for pid, p in sorted(model["points3d"].items()):
        row = [str(pid)] + [_fmt(v) for v in p["xyz"]] + [str(int(c)) for c in p["rgb"]] + [_fmt(p["error"])]
        for iid, idx in p["track"]:
            row += [str(iid), str(idx)]
        lines.append(" ".join(row))
    (out / "points3D.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")


def read_text_model(in_dir):
    d = Path(in_dir)
    cams, images, pts = {}, {}, {}
    for line in (d / "cameras.txt").read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        t = line.split()
        if t[1] not in SUPPORTED_MODELS:
            raise ValueError(f"unsupported camera model {t[1]}")
        cams[int(t[0])] = {"model": t[1], "width": int(t[2]), "height": int(t[3]), "params": [float(v) for v in t[4:]]}
        if len(cams[int(t[0])]["params"]) != SUPPORTED_MODELS[t[1]]:
            raise ValueError(f"bad param count for camera {t[0]}")
    # images.txt: every record is two lines; the second may be EMPTY, so only skip comments, not blanks.
    raw = [l.rstrip("\n") for l in (d / "images.txt").read_text(encoding="utf-8").splitlines() if not l.lstrip().startswith("#")]
    if len(raw) % 2:
        raw.append("")
    for head, pts_line in zip(raw[0::2], raw[1::2]):
        t = head.split()
        if not t:
            continue
        iid = int(t[0])
        v = pts_line.split()
        xys = [(float(v[i]), float(v[i + 1])) for i in range(0, len(v), 3)]
        ids = [int(v[i + 2]) for i in range(0, len(v), 3)]
        images[iid] = {"qvec": np.array([float(x) for x in t[1:5]]), "tvec": np.array([float(x) for x in t[5:8]]),
                       "camera_id": int(t[8]), "name": " ".join(t[9:]), "xys": xys, "point3d_ids": ids}
    p3 = d / "points3D.txt"
    if p3.exists():
        for line in p3.read_text(encoding="utf-8").splitlines():
            line = line.strip()
            if not line or line.startswith("#"):
                continue
            t = line.split()
            track = [(int(t[i]), int(t[i + 1])) for i in range(8, len(t) - 1, 2)]
            pts[int(t[0])] = {"xyz": np.array([float(x) for x in t[1:4]]), "rgb": tuple(int(x) for x in t[4:7]),
                              "error": float(t[7]), "track": track}
    return {"cameras": cams, "images": images, "points3d": pts}


# ---------------------------------------------------------------- split file
def make_split(scene_doc):
    """Train / held-out split from the fixture's per-camera 'split' field."""
    split = {"train": [], "holdout": []}
    for c in scene_doc["cameras"]:
        if c["split"] not in split:
            raise ValueError(f"unknown split {c['split']!r} for {c['camera_id']}")
        split[c["split"]].append(Path(c["image"]).name)
    check_split(split)
    return split


def check_split(split):
    tr, ho = set(split["train"]), set(split["holdout"])
    if tr & ho:
        raise ValueError(f"images in both train and holdout: {sorted(tr & ho)}")
    if not tr or not ho:
        raise ValueError("train and holdout must both be non-empty")


def write_split(split, path):
    """Writes JSON {train, holdout}; also sibling train_list.txt / holdout_list.txt (one name per line)."""
    check_split(split)
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(split, indent=2) + "\n", encoding="utf-8")
    for k in ("train", "holdout"):
        (path.parent / f"{k}_list.txt").write_text("\n".join(split[k]) + "\n", encoding="utf-8")


def read_split(path):
    s = json.loads(Path(path).read_text(encoding="utf-8"))
    check_split(s)
    return s


def training_model(model, split):
    """Copy of the model with held-out images removed (and removed from tracks). Held-out never reach training."""
    hold = set(split["holdout"])
    drop = {i for i, im in model["images"].items() if im["name"] in hold}
    images = {i: im for i, im in model["images"].items() if i not in drop}
    pts = {}
    for pid, p in model["points3d"].items():
        track = [(i, k) for i, k in p["track"] if i not in drop]
        if len(track) >= 2:
            pts[pid] = dict(p, track=track)
    return {"cameras": model["cameras"], "images": images, "points3d": pts}


# ---------------------------------------------------------------- acceptance diagnostics (plan 6.1 step 4)
GATES = {"min_registered_pct": 90.0, "max_median_px": 1.0, "max_p95_px": 3.0}


def reprojection_errors(model):
    """Per-observation pixel errors from tracks. Observations behind the camera are returned as inf."""
    errs = []
    for p in model["points3d"].values():
        for iid, idx in p["track"]:
            im = model["images"].get(iid)
            if im is None or idx >= len(im["xys"]):
                continue
            uv = project(model, iid, p["xyz"])
            if uv is None:
                errs.append(math.inf)
                continue
            ou, ov = im["xys"][idx]
            errs.append(math.hypot(uv[0] - ou, uv[1] - ov))
    return errs


def solve_diagnostics(model, curated_train_names, gates=None, errors=None):
    """Compare a solve to the curated training list. Reports actuals, and pass/fail per gate.

    Low residuals do not prove a correct reconstruction; a visual / flipped-solution inspection is still required.
    """
    g = dict(GATES, **(gates or {}))
    wanted = set(curated_train_names)
    registered = {im["name"] for im in model["images"].values()} & wanted
    pct = 100.0 * len(registered) / len(wanted) if wanted else 0.0
    errs = reprojection_errors(model) if errors is None else list(errors)
    finite = np.array([e for e in errs if math.isfinite(e)])
    behind = len(errs) - len(finite)
    med = float(np.median(finite)) if finite.size else None
    p95 = float(np.percentile(finite, 95)) if finite.size else None
    checks = {"registered": pct >= g["min_registered_pct"],
              "median_reproj": med is not None and med <= g["max_median_px"] and behind == 0,
              "p95_reproj": p95 is not None and p95 <= g["max_p95_px"] and behind == 0}
    return {"curated_train": len(wanted), "registered": len(registered),
            "registered_pct": pct, "missing": sorted(wanted - registered),
            "observations": len(errs), "behind_camera": behind,
            "median_px": med, "p95_px": p95, "gates": g, "checks": checks,
            "pass": all(checks.values()),
            "note": "Gates are necessary, not sufficient: inspect camera paths, flips and weak baselines."}


# ---------------------------------------------------------------- CLI
def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = ap.add_subparsers(dest="cmd", required=True)
    e = sub.add_parser("export", help="fixture_scene.json -> COLMAP text model + split files")
    e.add_argument("scene_json"); e.add_argument("out_dir")
    e.add_argument("--model", default="PINHOLE", choices=sorted(EXPORT_MODELS))
    d = sub.add_parser("diagnose", help="plan 6.1 acceptance diagnostics for a COLMAP text model")
    d.add_argument("model_dir"); d.add_argument("train_list", help="text file, one curated training image name per line")
    a = ap.parse_args(argv)
    if a.cmd == "export":
        doc = json.loads(Path(a.scene_json).read_text(encoding="utf-8"))
        write_text_model(model_from_fixture(doc, a.model), a.out_dir)
        write_split(make_split(doc), Path(a.out_dir) / "split.json")
        print(f"Wrote COLMAP text model + split to {a.out_dir}")
        return 0
    names = [l.strip() for l in Path(a.train_list).read_text(encoding="utf-8").splitlines() if l.strip()]
    r = solve_diagnostics(read_text_model(a.model_dir), names)
    print(json.dumps(r, indent=2))
    return 0 if r["pass"] else 1


if __name__ == "__main__":
    raise SystemExit(main())

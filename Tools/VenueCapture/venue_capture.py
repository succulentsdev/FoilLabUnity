#!/usr/bin/env python3
"""Deterministic synthetic venue fixture and fail-closed sector manifest checks."""
from __future__ import annotations

import argparse
import csv
import hashlib
import json
import math
import sys
from pathlib import Path

from PIL import Image, ImageDraw


VERSION = "0.1.0"
WIDTH, HEIGHT = 960, 540


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda: f.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def unit(v):
    n = math.sqrt(sum(x * x for x in v))
    if n < 1e-12:
        raise ValueError("degenerate camera basis")
    return tuple(x / n for x in v)


def sub(a, b):
    return tuple(x - y for x, y in zip(a, b))


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def camera(position, target, width=WIDTH, height=HEIGHT, fov_y_deg=52.0):
    forward = unit(sub(target, position))
    right = unit(cross(forward, (0.0, 1.0, 0.0)))
    up = unit(cross(right, forward))
    fy = height / (2.0 * math.tan(math.radians(fov_y_deg) / 2.0))
    fx = fy
    return {"position_enu_m": list(position), "target_enu_m": list(target),
            "right": list(right), "up": list(up), "forward": list(forward),
            "intrinsics_px": {"fx": fx, "fy": fy, "cx": width / 2, "cy": height / 2,
                              "width": width, "height": height, "pixel_origin": "top_left"}}


def project(point, cam):
    rel = sub(point, cam["position_enu_m"])
    z = dot(rel, cam["forward"])
    if z <= 0.01:
        return None
    k = cam["intrinsics_px"]
    return (k["cx"] + k["fx"] * dot(rel, cam["right"]) / z,
            k["cy"] - k["fy"] * dot(rel, cam["up"]) / z, z)


def make_scene():
    # A deliberately asymmetric, stylized waterfront. Coordinates are local ENU metres.
    return [
        {"id": "hyatt_harbor_tower_south", "kind": "building", "center": [-22, 36, 12], "size": [12, 82, 12], "color": [205, 172, 122], "pattern": "windows"},
        {"id": "hyatt_seaport_tower_north", "kind": "building", "center": [-7, 67, 17], "size": [11, 72, 14], "color": [192, 160, 116], "pattern": "windows"},
        {"id": "hyatt_podium", "kind": "building", "center": [-17, 10, 7], "size": [28, 17, 30], "color": [163, 139, 111], "pattern": "stone"},
        {"id": "marriott_glass_tower", "kind": "building", "center": [10, 54, 28], "size": [15, 61, 13], "color": [75, 124, 143], "pattern": "glass"},
        {"id": "occluding_foreground_block", "kind": "building", "center": [4, 18, 6], "size": [16, 27, 12], "color": [166, 133, 96], "pattern": "windows"},
        {"id": "recessed_test_wall", "kind": "building", "center": [13, 20, 22], "size": [18, 24, 2], "color": [230, 54, 169], "pattern": "unique"},
        {"id": "midrise_far_east", "kind": "building", "center": [33, 30, 61], "size": [20, 38, 18], "color": [117, 133, 145], "pattern": "windows"},
        {"id": "boardwalk_tree", "kind": "tree", "center": [-39, 8, 5], "size": [5, 16, 5], "color": [45, 112, 62], "pattern": "canopy"},
        {"id": "water_excluded", "kind": "water", "center": [0, -2, -10], "size": [180, 1, 70], "color": [30, 95, 132], "pattern": "dynamic"},
    ]


def box_faces(o):
    x, y, z = o["center"]
    sx, sy, sz = (v / 2 for v in o["size"])
    a = [(x + dx * sx, y + dy * sy, z + dz * sz) for dx, dy, dz in
         [(-1,-1,-1), (1,-1,-1), (1,1,-1), (-1,1,-1), (-1,-1,1), (1,-1,1), (1,1,1), (-1,1,1)]]
    # Each quad has a stable semantic surface ID. The water quad is only a mask target.
    ids = [(0,1,2,3,"south"), (4,7,6,5,"north"), (0,4,5,1,"bottom"), (3,2,6,7,"roof"),
           (0,3,7,4,"west"), (1,5,6,2,"east")]
    return [(tuple(a[i] for i in inds[:4]), f"{o['id']}:{inds[4]}") for inds in ids]


def shade_face(draw, pts, obj, sid):
    base = tuple(obj["color"])
    face = sid.rsplit(":", 1)[-1]
    factor = {"south": 0.92, "north": 0.70, "west": 0.80, "east": 1.0, "roof": 1.12, "bottom": 0.45}.get(face, 1)
    color = tuple(max(0, min(255, int(c * factor))) for c in base)
    xy = [(p[0], p[1]) for p in pts]
    draw.polygon(xy, fill=color, outline=(35, 39, 45))
    if face not in ("roof", "bottom") and obj["pattern"] in ("windows", "glass"):
        # Window grid is intentionally irregular by object and face to expose mirrored/UV mistakes.
        for row, t in enumerate((0.16, 0.31, 0.46, 0.61, 0.76, 0.89)):
            for col, u in enumerate((0.11, 0.27, 0.43, 0.59, 0.75, 0.9)):
                if (row * 7 + col * 3 + len(obj["id"]) + len(face)) % 5 == 0:
                    continue
                def bilerp(a, b, c, d, uu, vv):
                    return ((1-vv)*((1-uu)*a[0]+uu*b[0])+vv*((1-uu)*d[0]+uu*c[0]),
                            (1-vv)*((1-uu)*a[1]+uu*b[1])+vv*((1-uu)*d[1]+uu*c[1]))
                p0 = bilerp(xy[0],xy[1],xy[2],xy[3],u,t)
                p1 = bilerp(xy[0],xy[1],xy[2],xy[3],min(0.98,u+0.045),min(0.96,t+0.055))
                if obj["pattern"] == "glass":
                    wc = (146 + (col % 2) * 30, 202, 211)
                else:
                    wc = (49, 65, 76) if (row + col) % 3 else (205, 188, 151)
                draw.rectangle((min(p0[0], p1[0]), min(p0[1], p1[1]), max(p0[0], p1[0]), max(p0[1], p1[1])), fill=wc)
    if face not in ("roof", "bottom") and obj["pattern"] == "unique":
        draw.line((xy[0], xy[2]), fill=(255, 245, 40), width=4)
        draw.text(xy[0], "OCCLUDED WALL", fill=(255,255,255), stroke_width=2, stroke_fill=(25,25,25))


def render_view(scene, cam, output, mask_output):
    im = Image.new("RGB", (WIDTH, HEIGHT), (177, 208, 222))
    mask = Image.new("L", (WIDTH, HEIGHT), 0)
    draw = ImageDraw.Draw(im)
    md = ImageDraw.Draw(mask)
    # Background band and skyline reference.
    draw.rectangle((0, 0, WIDTH, int(HEIGHT * .42)), fill=(164, 199, 216))
    draw.rectangle((0, int(HEIGHT * .42), WIDTH, HEIGHT), fill=(184, 208, 207))
    # A compact foreground strip makes the water exclusion visually inspectable in every view.
    waterline = int(HEIGHT * .78)
    draw.polygon([(0, waterline + 18), (WIDTH, waterline - 12), (WIDTH, HEIGHT), (0, HEIGHT)], fill=(30, 95, 132))
    for y in range(waterline + 25, HEIGHT, 31):
        draw.line((0, y, WIDTH, y - 26), fill=(63, 131, 161), width=1)
    md.polygon([(0, waterline + 18), (WIDTH, waterline - 12), (WIDTH, HEIGHT), (0, HEIGHT)], fill=255)
    projected_faces = []
    for obj in scene:
        for corners, sid in box_faces(obj):
            pp = [project(p, cam) for p in corners]
            if any(p is None for p in pp):
                continue
            depth = sum(p[2] for p in pp) / len(pp)
            projected_faces.append((depth, pp, obj, sid))
    # Painter order is adequate for this small opaque diagnostic fixture; objects are depth-separated.
    for _, pp, obj, sid in sorted(projected_faces, key=lambda x: x[0], reverse=True):
        shade_face(draw, pp, obj, sid)
        if obj["kind"] == "water":
            md.polygon([(p[0], p[1]) for p in pp], fill=255)
        else:
            md.polygon([(p[0], p[1]) for p in pp], fill=0)
    # Ground-truth sightline: an intentionally hidden region must be rejected by the nearer block.
    im.save(output)
    mask.save(mask_output)


def fixture(output: Path):
    output.mkdir(parents=True, exist_ok=True)
    for d in ("curated/train", "curated/holdout", "curated/masks", "control", "proxy", "raw"):
        (output / d).mkdir(parents=True, exist_ok=True)
    scene = make_scene()
    # Along-water lateral path; final poses are held out and never used as training inputs.
    poses = [
        ("train_000", (-58, 5, -48), (-5, 35, 18), "train"),
        ("train_001", (-28, 5, -48), (-2, 39, 19), "train"),
        ("train_002", (8, 5, -48), (2, 38, 19), "train"),
        ("train_003", (38, 5, -48), (8, 36, 21), "train"),
        ("holdout_000", (-43, 6, -55), (0, 38, 22), "holdout"),
        ("holdout_001", (24, 4, -42), (0, 35, 18), "holdout"),
    ]
    cameras = []
    for cid, position, target, split in poses:
        cam = camera(position, target)
        cam.update({"camera_id": cid, "split": split, "pose_source": "synthetic_ground_truth"})
        folder = output / "curated" / split
        view_path = folder / f"{cid}.png"
        mask_path = output / "curated" / "masks" / f"{cid}_excluded.png"
        render_view(scene, cam, view_path, mask_path)
        cam["image"] = view_path.relative_to(output).as_posix()
        cam["excluded_mask"] = mask_path.relative_to(output).as_posix()
        cameras.append(cam)
    scene_doc = {"fixture": True, "coordinate_frame": "ENU_m", "units": "metres", "objects": scene,
                 "cameras": cameras, "renderer": "venue_capture.py deterministic painter diagnostic v0.1.0"}
    (output / "control/fixture_scene.json").write_text(json.dumps(scene_doc, indent=2) + "\n", encoding="utf-8")
    surfaces = [f"{o['id']}:{face}" for o in scene for face in ("south", "north", "bottom", "roof", "west", "east")]
    (output / "proxy/surface_ids.json").write_text(json.dumps({"synthetic": True, "surface_ids": surfaces}, indent=2) + "\n", encoding="utf-8")
    with (output / "raw/sources.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=["source_id", "creator", "provider", "source_file", "sha256", "captured_at", "location", "rights_for_training", "rights_for_game", "attribution", "review_status"])
        w.writeheader()
        for c in cameras:
            w.writerow({"source_id":c["camera_id"], "creator":"Sailborne tooling fixture", "provider":"generated locally", "source_file":c["image"], "sha256":sha256(output / c["image"]), "captured_at":"not applicable", "location":"synthetic ENU scene", "rights_for_training":"owned synthetic; unrestricted internal tooling test", "rights_for_game":"not a shipping asset", "attribution":"label all outputs synthetic", "review_status":"synthetic fixture"})
    manifest = {"schema":1, "venue":"synthetic", "sector":"asymmetric_waterfront_fixture", "state":"synthetic_fixture",
                "distance_basis":"geographic_horizontal_m", "range_m":[0,200],
                "frame":{"local":"ENU_m", "origin_wgs84":None, "vertical_datum":None, "reconstruction_to_enu":[[1,0,0,0],[0,1,0,0],[0,0,1,0],[0,0,0,1]], "venue_scale_applied":False},
                "source_ledger":"raw/sources.csv", "camera_split":"control/fixture_scene.json", "surface_ids":surfaces,
                "training_revision":None, "proxy_hash":sha256(output/"proxy/surface_ids.json"),
                "outputs":{"direct":None,"hybrid":None,"live":None,"mirror":None}, "fallback":"existing", "rights_status":"owned_synthetic", "validation_run":None}
    (output / "sector.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"Wrote deterministic synthetic fixture: {output}")
    print(f"Images: {len(poses)} ({sum(p[3]=='train' for p in poses)} train, {sum(p[3]=='holdout' for p in poses)} held out); surfaces: {len(surfaces)}")
    validate(output / "sector.json")
    check_fixture(output)


def validate(manifest_path: Path):
    manifest_path = manifest_path.resolve()
    doc = json.loads(manifest_path.read_text(encoding="utf-8"))
    required = ["schema", "venue", "sector", "state", "distance_basis", "range_m", "frame", "source_ledger", "camera_split", "surface_ids", "outputs", "fallback", "rights_status"]
    missing = [k for k in required if k not in doc]
    if missing:
        raise ValueError(f"missing required manifest fields: {', '.join(missing)}")
    if doc["schema"] != 1:
        raise ValueError("unsupported schema version")
    if doc["distance_basis"] != "geographic_horizontal_m":
        raise ValueError("distance_basis must be geographic_horizontal_m")
    if doc["frame"].get("local") != "ENU_m":
        raise ValueError("frame.local must be ENU_m; unknown units fail closed")
    if doc["frame"].get("venue_scale_applied") is not False:
        raise ValueError("source geometry must be in ENU metres with venue scale unapplied")
    ids = doc["surface_ids"]
    if len(ids) != len(set(ids)):
        raise ValueError("duplicate stable surface_ids")
    if not ids:
        raise ValueError("surface_ids cannot be empty")
    if doc["rights_status"] not in ("pending", "cleared", "owned_synthetic", "restricted"):
        raise ValueError("unknown rights_status")
    for key in ("source_ledger", "camera_split"):
        rel = Path(doc[key])
        if rel.is_absolute() or ".." in rel.parts:
            raise ValueError(f"{key} must stay inside the sector directory")
        if not (manifest_path.parent / rel).is_file():
            raise ValueError(f"missing {key} file: {rel.as_posix()}")
    if doc["source_ledger"].lower().endswith(".csv"):
        with (manifest_path.parent / doc["source_ledger"]).open(newline="", encoding="utf-8") as f:
            rows = list(csv.DictReader(f))
        if not rows or not {"source_id", "rights_for_training", "rights_for_game", "review_status"}.issubset(rows[0]):
            raise ValueError("source ledger lacks required provenance/rights columns or entries")
        if doc["rights_status"] == "cleared" and any(not r["review_status"] or "pending" in r["review_status"].lower() for r in rows):
            raise ValueError("cannot mark rights cleared while a ledger entry is pending")
        source_ids = [r["source_id"] for r in rows]
        if len(source_ids) != len(set(source_ids)):
            raise ValueError("duplicate source IDs in ledger")
        for row in rows:
            if not row.get("source_file"):
                continue
            rel = Path(row["source_file"])
            if rel.is_absolute() or ".." in rel.parts:
                raise ValueError(f"source path escapes sector directory: {rel}")
            source_path = manifest_path.parent / rel
            if not source_path.is_file():
                raise ValueError(f"missing source file: {rel.as_posix()}")
            expected_hash = row.get("sha256", "").strip().lower()
            if expected_hash:
                if len(expected_hash) != 64 or any(ch not in "0123456789abcdef" for ch in expected_hash):
                    raise ValueError(f"invalid sha256 for source {row['source_id']}")
                if sha256(source_path) != expected_hash:
                    raise ValueError(f"source checksum mismatch: {rel.as_posix()}")
    split = json.loads((manifest_path.parent / doc["camera_split"]).read_text(encoding="utf-8"))
    if "cameras" in split:
        seen, train, holdout = set(), set(), set()
        for c in split["cameras"]:
            cid = c.get("camera_id")
            if not cid or cid in seen:
                raise ValueError("camera IDs must be present and unique")
            seen.add(cid)
            target = train if c.get("split") == "train" else holdout if c.get("split") == "holdout" else None
            if target is None:
                raise ValueError(f"unknown camera split for {cid}")
            target.add(cid)
        if train & holdout:
            raise ValueError("training and holdout camera IDs overlap")
        for c in split["cameras"]:
            for key in ("image", "excluded_mask"):
                if key in c and not (manifest_path.parent / c[key]).is_file():
                    raise ValueError(f"missing camera {key}: {c[key]}")
    print(f"Manifest valid: {manifest_path}")
    print(f"Sector {doc['venue']}/{doc['sector']}; state={doc['state']}; rights={doc['rights_status']}; surfaces={len(ids)}")


def ray_box_hit(origin, direction, obj):
    lo = [obj["center"][i] - obj["size"][i] / 2 for i in range(3)]
    hi = [obj["center"][i] + obj["size"][i] / 2 for i in range(3)]
    tmin, tmax = -float("inf"), float("inf")
    for i in range(3):
        if abs(direction[i]) < 1e-10:
            if origin[i] < lo[i] or origin[i] > hi[i]:
                return None
        else:
            a, b = (lo[i] - origin[i]) / direction[i], (hi[i] - origin[i]) / direction[i]
            tmin, tmax = max(tmin, min(a, b)), min(tmax, max(a, b))
    return tmin if tmax >= max(tmin, 0) and tmin > 0 else None


def check_fixture(output: Path):
    doc = json.loads((output / "control/fixture_scene.json").read_text(encoding="utf-8"))
    cam = doc["cameras"][1]
    # Ground truth point is behind the foreground block. Verify projection round trip and an occlusion hit.
    target = (13.0, 20.0, 22.0)
    uvz = project(target, cam)
    if uvz is None:
        raise ValueError("fixture control point is behind camera")
    k = cam["intrinsics_px"]
    ray = unit(tuple(cam["forward"][i] + (uvz[0] - k["cx"]) / k["fx"] * cam["right"][i] - (uvz[1] - k["cy"]) / k["fy"] * cam["up"][i] for i in range(3)))
    # Camera depth is measured along forward, while ray is normalized Euclidean distance.
    ray_distance = uvz[2] / dot(ray, cam["forward"])
    recovered = tuple(cam["position_enu_m"][i] + ray_distance * ray[i] for i in range(3))
    if math.dist(recovered, target) > 1e-5:
        raise ValueError(f"camera projection round-trip failed ({math.dist(recovered, target):.6f} m)")
    blocker = next(o for o in doc["objects"] if o["id"] == "occluding_foreground_block")
    wall = next(o for o in doc["objects"] if o["id"] == "recessed_test_wall")
    d_wall = math.dist(cam["position_enu_m"], wall["center"])
    d_block = ray_box_hit(cam["position_enu_m"], ray, blocker)
    if d_block is None or d_block >= d_wall:
        raise ValueError("designed foreground occluder does not precede the recessed test wall")
    # The water semantic label is explicit and every view has a corresponding exclusion mask.
    if not any(o["kind"] == "water" and o["id"] == "water_excluded" for o in doc["objects"]):
        raise ValueError("fixture water exclusion geometry is missing")
    print(f"Fixture checks passed: camera round-trip < 0.00001 m; foreground occluder {d_block:.2f} m before wall; water mask generated")


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    sub = ap.add_subparsers(dest="command", required=True)
    f = sub.add_parser("fixture", help="generate deterministic synthetic test data")
    f.add_argument("--output", type=Path, required=True)
    v = sub.add_parser("validate", help="validate a sector manifest")
    v.add_argument("--manifest", type=Path, required=True)
    args = ap.parse_args()
    try:
        if args.command == "fixture":
            fixture(args.output)
        else:
            validate(args.manifest)
    except (OSError, ValueError, KeyError, json.JSONDecodeError) as e:
        print(f"ERROR: {e}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

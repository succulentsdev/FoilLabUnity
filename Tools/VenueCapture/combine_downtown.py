"""Multi-camera downtown experiment. Run with the reconstruction venv and a fresh output directory."""

import json
import shutil
import sqlite3
import sys
from pathlib import Path

import cv2 as cv
import numpy as np
from run_colmap import COLMAP, colmap_io, plot, run

root, out = map(Path, sys.argv[1:3])
third = len(sys.argv) > 3
out.mkdir(parents=True, exist_ok=False)
images = out / "images"
masks = out / "masks"
db = out / "database.db"
sparse = out / "sparse"
sparse.mkdir()
hold = []
groups = [
    ("sun", root / "runs/A_curated34_SR/images"),
    ("move", root / "moving01/frames"),
]
if third:
    groups.append(("close", Path(sys.argv[3])))
if len(sys.argv) > 4:
    groups.append(("air", Path(sys.argv[4])))
for group, folder in groups:
    (images / group).mkdir(parents=True)
    (masks / group).mkdir(parents=True)
    for i, f in enumerate(sorted(folder.iterdir())):
        if third and ((group == "move" and i >= 12) or (group == "sun" and i % 2 == 0)):
            continue
        if group == "air":
            mask = np.zeros((1440, 2560), np.uint8)
            mask[195:582, 30:-30] = 255
            idx = int(f.stem[2:])
            # Conservative strip inside the main pier on the reviewed pass.
            center = np.interp(
                idx,
                np.arange(106, 1061, 106),
                [326, 314, 294, 263, 231, 202, 170, 140, 110, 81],
            )
            base = np.interp(
                idx,
                np.arange(106, 1061, 106),
                [221, 216, 205, 195, 183, 177, 172, 168, 162, 157],
            )
            quad = np.array(
                [
                    [base - 18, 103],
                    [base + 17, 103],
                    [center + 22, 126],
                    [center - 22, 126],
                ]
            )
            cv.fillConvexPoly(mask, np.round(quad * 2560 / 384).astype(np.int32), 255)
        elif group == "close":
            mask = np.zeros((1440, 2560), np.uint8)
            mask[55:551, 24:-24] = 255
            mask[:155, :1620] = 0
        elif group == "sun":
            if 14 <= i <= 17:
                hold.append(f.name)
                continue
            mask = np.zeros((1440, 2560), np.uint8)
            mask[220:652, 30:-30] = 255
        else:
            mask = cv.imread(str(root / "moving01/masks" / (f.name + ".png")), 0)
        if not cv.imwrite(str(masks / group / (f.name + ".png")), mask):
            raise IOError(f)
        shutil.copyfile(f, images / group / f.name)
(out / "excluded.json").write_text(
    json.dumps(dict(sun=hold, move_source_indices=[120, 149]))
)


def call(name, *args):
    rc, _ = run([COLMAP, name, "--database_path", db, *args], out / (name + ".log"))
    if rc:
        raise RuntimeError(name)


call(
    "feature_extractor",
    "--image_path",
    images,
    "--ImageReader.single_camera_per_folder",
    1,
    "--ImageReader.mask_path",
    masks,
    "--ImageReader.camera_model",
    "SIMPLE_RADIAL",
    "--SiftExtraction.max_num_features",
    6144,
)
call("exhaustive_matcher", "--FeatureMatching.guided_matching", 1)
with sqlite3.connect(db) as conn:
    names = {i: n for i, n in conn.execute("select image_id,name from images")}
    pairs = sorted(
        [
            (n, names[p // 2147483647], names[p % 2147483647], c)
            for p, n, c in conn.execute(
                "select pair_id,rows,config from two_view_geometries"
            )
            if n
            and names[p // 2147483647].split("/")[0]
            != names[p % 2147483647].split("/")[0]
        ],
        reverse=True,
    )
    print("Cross pairs", len(pairs), pairs[:6], flush=True)
    (out / "pairs.json").write_text(json.dumps(pairs, indent=2))
call("mapper", "--image_path", images, "--output_path", sparse)
for model in sparse.iterdir():
    dest = out / "text" / model.name
    dest.mkdir(parents=True)
    rc, _ = run(
        [
            COLMAP,
            "model_converter",
            "--input_path",
            model,
            "--output_path",
            dest,
            "--output_type",
            "TXT",
        ],
        out / ("convert" + model.name + ".log"),
    )
    if rc:
        raise RuntimeError("model export")
    m = colmap_io.read_text_model(dest)
    plot(m, out / ("path" + model.name + ".png"), model.name)
    im = m["images"]
    both = sum(
        len({im[i]["name"].split("/")[0] for i, _ in pt["track"]}) > 1
        for pt in m["points3d"].values()
    )
    d = colmap_io.solve_diagnostics(m, list(names.values()))
    d.update(
        shared_tracks=both,
        groups={
            g: sum(x["name"].startswith(g + "/") for x in im.values())
            for g, _ in groups
        },
    )
    (dest / "summary.json").write_text(json.dumps(d, indent=2, default=float))
    print(model.name, d["groups"], both, d["median_px"], d["p95_px"])

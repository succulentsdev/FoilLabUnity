"""Map learned correspondences and audit every shared multiview track."""

import json
import sqlite3
import sys
import time
from collections import Counter
from pathlib import Path

import numpy as np
from run_colmap import COLMAP, plot, run
from run_colmap import colmap_io as io

out, joint = map(Path, sys.argv[1:])
db = out / "db.db"
images = joint / "images"
sparse = out / "sparse"
sparse.mkdir(exist_ok=False)
conn = sqlite3.connect(db.as_uri() + "?mode=ro", uri=True)
names = [n for (n,) in conn.execute("select name from images")]
expected = len(names) * (len(names) - 1) // 2
if len(names) not in (16, 18, 24):
    raise ValueError("Expected 16, 18 or 24 frames")
for _ in range(240):
    n = conn.execute("select count(*) from two_view_geometries").fetchone()[0]
    if n == expected:
        break
    time.sleep(5)
else:
    raise RuntimeError("Matching incomplete")
conn.close()
rc, _ = run(
    [
        COLMAP,
        "mapper",
        "--database_path",
        db,
        "--image_path",
        images,
        "--output_path",
        sparse,
    ],
    out / "mapper.log",
)
if rc:
    raise RuntimeError("mapper failed")
for folder in sparse.iterdir():
    dest = out / "text" / folder.name
    dest.mkdir(parents=True)
    rc, _ = run(
        [
            COLMAP,
            "model_converter",
            "--input_path",
            folder,
            "--output_path",
            dest,
            "--output_type",
            "TXT",
        ],
        out / ("convert" + folder.name + ".log"),
    )
    if rc:
        raise RuntimeError("model export")
    m = io.read_text_model(dest)
    plot(m, out / ("path" + folder.name + ".png"), folder.name)
    ims = m["images"]
    d = io.solve_diagnostics(m, names)
    d["groups"] = dict(Counter(i["name"].split("/")[0] for i in ims.values()))
    d["cameras"] = {str(i): c["params"] for i, c in m["cameras"].items()}
    tracks = []
    for pid, pt in m["points3d"].items():
        obs = {ims[i]["name"]: ims[i]["xys"][k] for i, k in pt["track"]}
        by = Counter(n.split("/")[0] for n in obs)
        if len(by) < 2:
            continue
        tracks.append(dict(id=pid, xyz=pt["xyz"], support=dict(by), observations=obs))
    d["cross_tracks"] = len(tracks)
    d["two_each"] = sum(min(t["support"].values()) >= 2 for t in tracks)
    d["all_three_groups"] = sum(len(t["support"]) == 3 for t in tracks)
    d["pair_support"] = dict(Counter("/".join(sorted(t["support"])) for t in tracks))
    d["three_each"] = sum(min(t["support"].values()) >= 3 for t in tracks)
    (dest / "tracks.json").write_text(
        json.dumps(tracks, indent=2, default=lambda a: np.asarray(a).tolist())
    )
    (dest / "summary.json").write_text(json.dumps(d, indent=2, default=float))
    print(
        folder.name,
        d["groups"],
        d["cross_tracks"],
        d["two_each"],
        d["three_each"],
        d["median_px"],
        d["p95_px"],
    )

"""Audit COLMAP matches by camera ID, image spread and geometric verification."""

import json
import sqlite3
import sys
from pathlib import Path

import numpy as np

db = Path(sys.argv[1])
conn = sqlite3.connect(db.as_uri() + "?mode=ro", uri=True)
images = {
    i: (n, c) for i, n, c in conn.execute("select image_id,name,camera_id from images")
}


def pts(i):
    cols, blob = conn.execute(
        "select cols,data from keypoints where image_id=?", (i,)
    ).fetchone()
    return np.frombuffer(blob, np.float32).reshape(-1, cols)[:, :2]


report = []
for p, count, config, blob in conn.execute(
    "select pair_id,rows,config,data from two_view_geometries order by rows desc"
):
    a, b = divmod(p, 2147483647)
    if images[a][1] == images[b][1]:
        continue
    entry = dict(left=images[a][0], right=images[b][0], verified=count, config=config)
    report.append(entry)
    if not count:
        continue
    matches = np.frombuffer(blob, np.uint32).reshape(-1, 2)
    coords = [pts(id_)[ix] for id_, ix in zip((a, b), matches.T)]
    entry["spans"] = [np.ptp(x, axis=0).round().astype(int).tolist() for x in coords]
    entry["centers"] = [
        np.median(x, axis=0).round().astype(int).tolist() for x in coords
    ]
    entry["matches"] = np.hstack(coords).round(1).tolist()
    if len(report) <= 8:
        print(
            entry["left"],
            entry["right"],
            count,
            config,
            entry["spans"],
            entry["centers"],
        )
print(
    "pairs checked, accepted, observations",
    len(report),
    sum(r["verified"] > 0 for r in report),
    sum(r["verified"] for r in report),
)
(db.parent / "cross_audit.json").write_text(json.dumps(report, indent=2))

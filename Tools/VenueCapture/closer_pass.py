"""Decode the closer clip without seeking. Retain one sharp native frame per 40-frame bin."""

import hashlib
import json
import sys
from pathlib import Path

import cv2 as cv
import numpy as np

src, out = map(Path, sys.argv[1:])
v = cv.VideoCapture(str(src))
assert (v.get(3), v.get(4), v.get(5)) == (2560, 1440, 60)
folder = out / "frames"
folder.mkdir(parents=True)
rows = []
best = None
seen = set()


def save(best):
    if best is None:
        return
    row, im = best
    name = "f_%04d.png" % row["id"]
    if not cv.imwrite(str(folder / name), im):
        raise IOError(name)
    row["selected"] = name


while True:
    ok, im = v.read()
    if not ok:
        break
    i = len(rows)
    if i % 40 == 0:
        save(best)
        best = None
    roi = cv.cvtColor(im[160:550:2, 24:-24:2], cv.COLOR_BGR2GRAY)
    digest = hashlib.sha256(roi).hexdigest()
    score = float(cv.Laplacian(roi, cv.CV_32F).var())
    row = dict(
        id=i,
        seconds=i / 60,
        roi_hash=digest,
        duplicate=digest in seen,
        sharpness=score,
        clipped=float(np.mean((roi < 3) | (roi > 252))),
    )
    if (
        not 360 <= i < 440
        and digest not in seen
        and (best is None or best[0]["sharpness"] < score)
    ):
        best = (row, im)
    rows.append(row)
    seen.add(digest)
save(best)
print(
    "decoded, unique regions, selected",
    len(rows),
    len(seen),
    len(list(folder.glob("*.png"))),
)
(out / "manifest.json").write_text(
    json.dumps(
        dict(
            source=str(src.resolve()),
            sha256=hashlib.sha256(src.read_bytes()).hexdigest(),
            holdout=[360, 439],
            fps=60,
            frames=rows,
        ),
        indent=2,
    )
)

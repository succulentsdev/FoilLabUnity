"""Local diagnostic for the 681-frame moving downtown clip. Supply source and fresh output folder."""

import hashlib, json, subprocess, sys
from pathlib import Path
import cv2 as cv
import numpy as np


def main(src, out):
    video = cv.VideoCapture(str(src))
    assert tuple(video.get(k) for k in (3, 4, 5, 7)) == (2560, 1440, 30, 681)
    out.mkdir(parents=True, exist_ok=False)
    frames = out / "frames"
    frames.mkdir()
    mask = np.zeros((1440, 2560), np.uint8)
    mask[245:545, 40:-40] = 255
    if not cv.imwrite(str(out / "mask.png"), mask):
        raise IOError("mask")
    seen, rows = set(), []
    for i in range(681):
        ok, im = video.read()
        if not ok:
            raise IOError(i)
        roi = cv.cvtColor(im[245:545, 40:-40], cv.COLOR_BGR2GRAY)
        key = hashlib.sha256(im).hexdigest()
        rows.append(
            dict(
                index=i,
                seconds=i / 30,
                sha256=key,
                duplicate=key in seen,
                sharpness=cv.Laplacian(roi, cv.CV_32F).var().item(),
                clipped=np.mean((roi <= 2) | (roi >= 253)),
            )
        )
        seen.add(key)
        if i % 10 == 0:
            buffer = []
        buffer.append(im)
        if i % 10 == 9 and i < 300:
            group = rows[i - i % 10 :]
            best = max(
                (r for r in group if not r["duplicate"]),
                key=lambda r: r["sharpness"],
                default=None,
            )
            if best and i // 10 not in (12, 13, 14):
                name = "f_%04d.png" % best["index"]
                if not cv.imwrite(str(frames / name), buffer[best["index"] % 10]):
                    raise IOError(name)
                best["selected"] = name
    video.release()
    (out / "manifest.json").write_text(
        json.dumps(
            dict(
                source=str(src.resolve()),
                sha256=hashlib.sha256(src.read_bytes()).hexdigest(),
                fps=30,
                holdout=[120, 149],
                frames=rows,
            ),
            indent=2,
        )
    )
    subprocess.run(
        [
            sys.executable,
            str(Path(__file__).with_name("run_colmap.py")),
            "--images",
            frames,
            "--camera-mask",
            out / "mask.png",
            "--run-dir",
            out / "solve",
            "--max-features",
            "4096",
            "--overlap",
            "7",
        ],
        check=True,
    )


if __name__ == "__main__":
    main(*map(Path, sys.argv[1:]))

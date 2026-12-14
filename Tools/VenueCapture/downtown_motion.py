"""Compare foreground and skyline motion in the moving downtown clip independently of COLMAP."""

from pathlib import Path
import sys, json
import cv2 as cv

p = Path(sys.argv[1])
a = cv.imread(str(p / "frames/f_0000.png"), 0)
b = cv.imread(str(p / "frames/f_0112.png"), 0)


def match(x, y, dx=760, dy=-25):
    patch = a[y - 18 : y + 18, x - 18 : x + 18]
    ox = x + dx - 80
    oy = y + dy - 55
    region = b[oy : oy + 110, ox : ox + 160]
    _, score, _, (u, v) = cv.minMaxLoc(
        cv.matchTemplate(region, patch, cv.TM_CCOEFF_NORMED)
    )
    return [u + ox + 18 - x, v + oy + 18 - y, round(score, 3)]


targets = {
    "Plaza apex": (404, 404),
    "Grande South": (104, 417),
    "Pacific Gate": (555, 384),
    "Pavilion facade": (373, 668),
    "Pavilion left corner": (322, 650),
}
report = {"112": {name: match(*pt) for name, pt in targets.items()}}
for idx, dx in [(152, 1060), (224, 1640)]:
    b = cv.imread(str(p / f"frames/f_{idx:04d}.png"), 0)
    report[str(idx)] = {name: match(*pt, dx=dx) for name, pt in targets.items()}
print(report)
(p / "motion.json").write_text(json.dumps(report, indent=2))

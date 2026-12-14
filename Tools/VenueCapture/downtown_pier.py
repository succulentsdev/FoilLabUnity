"""Per-frame feature regions for the manually reviewed downtown pass only."""

from pathlib import Path
import sys, subprocess, cv2, numpy as np

root = Path(sys.argv[1])
masks = root / "masks"
masks.mkdir(exist_ok=True)
# Pavilion facade centers on contact strips (768 px wide, y origin 560 source pixels).
facade = [
    111,
    146,
    165,
    181,
    201,
    224,
    248,
    267,
    280,
    311,
    318,
    342,
    431,
    452,
    493,
    501,
    534,
    553,
    596,
    617,
    651,
    673,
    692,
    727,
    752,
    790,
    830,
]
height = [
    40,
    38,
    38,
    36,
    35,
    34,
    34,
    34,
    34,
    33,
    34,
    33,
    33,
    32,
    32,
    33,
    34,
    36,
    37,
    39,
    40,
    40,
    40,
    42,
    43,
    45,
    48,
]
ids = [
    0,
    18,
    28,
    36,
    46,
    58,
    69,
    78,
    84,
    99,
    102,
    112,
    152,
    160,
    176,
    180,
    192,
    200,
    216,
    224,
    236,
    244,
    250,
    262,
    270,
    282,
    298,
]
for i, (idx, x, y) in enumerate(zip(ids, facade, height)):
    name = f"f_{idx:04d}.png"
    assert (root / "frames" / name).is_file()
    mask = np.zeros((1440, 2560), np.uint8)
    mask[290:589, 25:2535] = 255
    # Remove the moving vessel area and mast region from the features.
    mask[
        452:, min(2560, round((x + 110) / 0.3)) : min(2560, round((x + 310) / 0.3))
    ] = 0

    def rect(l, r, t, b):
        mask[
            round(560 + t / 0.3) : round(560 + b / 0.3),
            max(0, round(l / 0.3)) : max(0, round(r / 0.3)),
        ] = 255

    rect(x - 13, x + 13, y - 12, y + 4)
    if i >= 10:
        rect(x - 245, x - 196, y - 8, y)
    if not cv2.imwrite(str(masks / (name + ".png")), mask):
        raise IOError(name)
subprocess.run(
    [
        sys.executable,
        Path(__file__).with_name("run_colmap.py"),
        "--images",
        root / "frames",
        "--masks",
        masks,
        "--run-dir",
        root / sys.argv[2],
        "--overlap",
        "10",
        "--max-features",
        "6144",
    ],
    check=True,
)

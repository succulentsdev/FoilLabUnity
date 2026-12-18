"""Tile every PNG in a folder into one labelled contact sheet.
python contact_sheet.py <png_dir> [out.png] [--cols 3] [--cell 800]
Default out = <png_dir>/_contact_sheet.png (ignored on re-run). Needs Pillow."""
import glob
import os
import sys

from PIL import Image, ImageDraw, ImageFont


def main():
    a = sys.argv[1:]
    cols, cell = 3, 800
    pos = []
    i = 0
    while i < len(a):
        if a[i] == "--cols": cols = int(a[i + 1]); i += 1
        elif a[i] == "--cell": cell = int(a[i + 1]); i += 1
        else: pos.append(a[i])
        i += 1
    if not pos:
        sys.exit(__doc__)
    d = pos[0]
    out = pos[1] if len(pos) > 1 else os.path.join(d, "_contact_sheet.png")
    files = sorted(f for f in glob.glob(os.path.join(d, "*.png")) if not os.path.basename(f).startswith("_"))
    if not files:
        sys.exit("no PNGs in " + d)
    im0 = Image.open(files[0]); ch = int(cell * im0.height / im0.width)
    rows = (len(files) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * cell, rows * ch), (30, 30, 30))
    dr = ImageDraw.Draw(sheet)
    try: font = ImageFont.truetype("arial.ttf", 22)
    except Exception: font = ImageFont.load_default()
    for k, f in enumerate(files):
        im = Image.open(f).convert("RGB").resize((cell, ch), Image.LANCZOS)
        x, y = (k % cols) * cell, (k // cols) * ch
        sheet.paste(im, (x, y))
        label = os.path.splitext(os.path.basename(f))[0]
        dr.rectangle([x, y, x + 12 + 13 * len(label), y + 32], fill=(0, 0, 0))
        dr.text((x + 8, y + 4), label, fill=(255, 255, 255), font=font)
    sheet.save(out)
    print("WROTE", out, len(files), "views")


main()

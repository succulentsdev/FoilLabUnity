"""Assemble matched native-resolution crops of pilot output."""
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

root = Path(sys.argv[1])
font = ImageFont.truetype("segoeui.ttf", 21)
for venue, name, view, x, y in [
    ("sandiego", "San Diego   /   Manchester Grand Hyatt", 0, 735, 508),
    ("cda", "Coeur d'Alene   /   Lakefront resort", 1, 1090, 505),
]:
    sheet = Image.new("RGB", (1304, 1232), "#101722")
    draw = ImageDraw.Draw(sheet)
    draw.text((12,8), name, font=font)
    for row, (angle, label) in enumerate([("38","Daylight (exposure varies)"),("4","Golden hour"),("3","Sunset")]):
        for col, (prefix, title) in enumerate([("look","Original"),("photo","Photo material")]):
            src = root / venue / angle / f"{prefix}{view}.png"
            with Image.open(src) as im:
                bx, by = 8+648*col, 44+row*380
                draw.text((bx,by), label+"   /   "+title, font=font, fill="#bbd4e8")
                sheet.paste(im.crop((x-320,y-170,x+320,y+170)), (bx,by+34))
    credit = "Bernard Gagnon, CC BY-SA 3.0" if venue=="sandiego" else "Ken Lund, CC BY-SA 2.0"
    draw.text((10,1190), "Facade texture adapted from photography by "+credit, font=font, fill="#bbd4e8")
    sheet.save(root/(venue+".png"))



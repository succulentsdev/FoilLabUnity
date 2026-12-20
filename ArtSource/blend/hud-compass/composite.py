# composite.py - stack the compass layers exactly as WindCompass.cs does in Unity (base, zones -AWA, needle -AWA, marker -TWA, overlay),
# for review sheets. Usage: python composite.py <layers_root> <out.png> [--bg image] [--styles a,b,..] [--angles awa:twa,awa:twa,..] [--size px]
import sys, os
from PIL import Image, ImageDraw, ImageFont

def stack(d, awa, twa, size):
    L = lambda n: Image.open(os.path.join(d, n + ".png")).convert("RGBA").resize((size, size), Image.LANCZOS)
    out = Image.new("RGBA", (size, size))
    # Unity rotates a RectTransform by -angle (clockwise for + starboard); PIL rotates counter-clockwise for +angle
    for name, ang in (("base", 0), ("zones", awa), ("needle", awa), ("marker", twa), ("overlay", 0)):
        if not os.path.exists(os.path.join(d, name + ".png")): continue   # some forms have no overlay
        im = L(name)
        if ang: im = im.rotate(-ang, resample=Image.BICUBIC)
        out = Image.alpha_composite(out, im)
    return out

def main():
    a = sys.argv[1:]
    root, dst = a[0], a[1]
    opt = lambda k, d: a[a.index(k) + 1] if k in a else d
    styles = opt("--styles", "broadcast,brass,titanium,night,ceramic").split(",")
    angles = [tuple(float(x) for x in p.split(":")) for p in opt("--angles", "-18:-40,32:48,95:120,165:172").split(",")]
    size = int(opt("--size", "320")); pad = 28; head = 40
    bg = opt("--bg", None)
    W = pad + len(angles) * (size + pad); H = head + len(styles) * (size + pad + 22) + pad
    sheet = Image.new("RGBA", (W, H), (18, 22, 28, 255))
    if bg:
        b = Image.open(bg).convert("RGBA"); s = max(W / b.width, H / b.height)
        b = b.resize((int(b.width * s) + 1, int(b.height * s) + 1), Image.LANCZOS).crop((0, 0, W, H)); sheet = b
    dr = ImageDraw.Draw(sheet)
    try: f = ImageFont.truetype("C:/Windows/Fonts/bahnschrift.ttf", 18)
    except Exception: f = ImageFont.load_default()
    for j, (awa, twa) in enumerate(angles):
        dr.text((pad + j * (size + pad) + 6, 12), "AWA %+d°   TWA %+d°" % (awa, twa), fill=(255, 255, 255, 230), font=f)
    for i, st in enumerate(styles):
        y = head + i * (size + pad + 22)
        dr.text((pad, y), st.upper(), fill=(255, 210, 26, 255), font=f)
        for j, (awa, twa) in enumerate(angles):
            im = stack(os.path.join(root, st), awa, twa, size)
            sheet.alpha_composite(im, (pad + j * (size + pad), y + 22))
    sheet.convert("RGB").save(dst)
    print("wrote", dst)

if __name__ == "__main__":
    main()

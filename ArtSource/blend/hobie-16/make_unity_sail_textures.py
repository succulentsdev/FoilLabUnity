"""Hobie 16 sail livery for Unity's own sail cloth (ClassSailCloth / ClassJib).

Unity draws the sails itself; their UVs are parametric (u = chord fraction from the luff, v = height up the luff). This draws
the director-pass design (white Dacron, H insignia, sail number, seams, tapes, corner patches) in metres on the real sail
outline and resamples it into that layout (battens and seams come from the cloth shader), one texture per side (side B is the mirror, numbers staggered).

Run:  python ArtSource/blend/hobie-16/make_unity_sail_textures.py
Out:  Assets/FoilLab/Resources/SailLivery/hobie16-{main,jib}-{a,b}.png
      Assets/FoilLab/Resources/SailLivery/hobie16-{main,jib}-rainbow-{a,b}.png  (the AI fleet's classic rainbow, after a photo of #13517;
      the jib carries the same bands at the same heights)
"""
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageOps

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "..", "..", "Assets", "FoilLab", "Resources", "SailLivery"))
W, H = 1024, 2048          # output texture
PPM = 360                  # metric canvas, pixels per metre
SAIL_NUMBER = "108116"

# the classic rainbow main (photo of #13517): six bands across the bottom of the sail, parallel to the foot, deep blue at the foot up to
# yellow, each ~5% of the luff; white above; black sail number. Colours read off the photo.
RAINBOW = dict(number="13517", bands=[(43, 62, 158), (107, 63, 160), (194, 60, 140), (226, 64, 58), (240, 138, 42), (243, 198, 44)], band_m=0.05 * 7.45, num_y=(0.375, 0.345))   # number just above the yellow band, as in the photo

CLOTH = (241, 239, 231)
SEAM = (222, 220, 211)
TAPE = (250, 249, 244)
PATCH = (228, 226, 217)
INK = (20, 20, 24)
PANELS_MAIN, PANELS_JIB = 9, 5        # ClassBoatView: seams = battens on the main, five panels on a jib
WINDOW_MAIN = (0.31, 0.69, 0.025, 0.07)   # u0, u1, v0, v1 (the windows ClassSailCloth / ClassJib used to cut)
WINDOW_JIB = (0.28, 0.88, 0.045, 0.105)

# chord (m) against height fraction, measured from Unity's baked Hobie 16 sail meshes
MAIN_LUFF = 7.45
MAIN_V = [0.0, 0.11, 0.21, 0.29, 0.39, 0.50, 0.61, 0.71, 0.79, 0.89, 1.0]
MAIN_C = [2.559, 2.440, 2.349, 2.265, 2.094, 1.868, 1.589, 1.267, 1.034, 0.669, 0.300]
JIB_LUFF = 5.95
JIB_V = [0.0, 1.0]
JIB_C = [1.756, 0.02]


def font(size):
    for f in ("C:/Windows/Fonts/arialbd.ttf", "C:/Windows/Fonts/arial.ttf"):
        if os.path.exists(f):
            return ImageFont.truetype(f, size)
    return ImageFont.load_default()


def text_layer(size, text, cx, cy, height_m, mirror, shear=0.0):
    """Text centred at (cx, cy) metres (x from the luff, y up from the foot), cap height height_m."""
    f = font(int(height_m * PPM / 0.716))   # Arial cap height is 0.716 em
    box = f.getbbox(text)
    tw, th = box[2] - box[0], box[3] - box[1]
    tile = Image.new("L", (tw + 8, th + 8), 0)
    ImageDraw.Draw(tile).text((4 - box[0], 4 - box[1]), text, font=f, fill=255)
    if mirror:
        tile = ImageOps.mirror(tile)
    layer = Image.new("L", size, 0)
    layer.paste(tile, (int(cx * PPM - tile.width / 2), int(size[1] - cy * PPM - tile.height / 2)))
    return layer


def patch(draw, size, x, y, r):
    """Radial corner reinforcement: four stacked layers, each a shade heavier, with a stitch line at its edge."""
    px, py = x * PPM, size[1] - y * PPM
    for k, shade in ((1.0, (231, 229, 220)), (0.78, (223, 221, 212)), (0.56, (215, 213, 204)), (0.34, (206, 204, 195))):
        rr = r * k * PPM
        draw.ellipse((px - rr, py - rr, px + rr, py + rr), fill=shade, outline=(198, 196, 187), width=2)


def build(luff, vs, cs, side_b, main, livery=None):
    cmax = max(cs)
    size = (int(cmax * PPM) + 2, int(luff * PPM))
    img = Image.new("RGB", size, CLOTH)
    d = ImageDraw.Draw(img)
    chord = lambda y: float(np.interp(y / luff, vs, cs))

    if livery:
        # coloured cloth panels: the bands, then the corner patches as a darkening over them (they are the same cloth, doubled)
        for k, col in enumerate(livery["bands"]):
            y0, y1 = k * livery["band_m"], (k + 1) * livery["band_m"]   # metres: the jib's bands are as tall as the main's
            d.rectangle((0, size[1] - y1 * PPM, size[0], size[1] - y0 * PPM), fill=col)
        shade = Image.new("RGB", size, CLOTH)
        patch(ImageDraw.Draw(shade), size, 0.0, 0.0, 0.50 if main else 0.36)
        patch(ImageDraw.Draw(shade), size, chord(0.0), 0.0, 0.58 if main else 0.42)
        patch(ImageDraw.Draw(shade), size, chord(luff) * 0.5, luff, 0.40 if main else 0.26)
        mul = np.asarray(shade).astype(np.float32) / np.array(CLOTH, np.float32)
        img = Image.fromarray(np.clip(np.asarray(img).astype(np.float32) * mul, 0, 255).astype(np.uint8))
        d = ImageDraw.Draw(img)
    else:
        patch(d, size, 0.0, 0.0, 0.50 if main else 0.36)                 # tack
        patch(d, size, chord(0.0), 0.0, 0.58 if main else 0.42)          # clew
        patch(d, size, chord(luff) * 0.5, luff, 0.40 if main else 0.26)  # head

    # batten pockets and panel seams are drawn by the BoatLit cloth shader (_ClothB), so none are painted here

    if main:
        ink = Image.new("L", size, 0)
        y_h, y_n = (0.665, 0.455) if not side_b else (0.665, 0.395)   # numbers staggered between the sides
        if livery: y_n = livery["num_y"][1 if side_b else 0]
        cy = luff * y_h
        ink = Image.composite(Image.new("L", size, 255), ink, text_layer(size, "H", chord(cy) * 0.50, cy, 0.52, side_b))
        cy = luff * y_n
        ink = Image.composite(Image.new("L", size, 255), ink, text_layer(size, livery["number"] if livery else SAIL_NUMBER, chord(cy) * 0.52, cy, 0.30, side_b))
        img = Image.composite(Image.new("RGB", size, INK), img, ink.filter(ImageFilter.GaussianBlur(0.8)))

    # resample the metric canvas to the parametric layout: row v, column u -> (u * chord(v), v * luff)
    src = np.asarray(img)
    v = 1.0 - (np.arange(H) + 0.5) / H
    u = (np.arange(W) + 0.5) / W
    cv = np.interp(v, vs, cs)
    sx = np.clip((u[None, :] * cv[:, None] * PPM).astype(int), 0, size[0] - 1)
    sy = np.clip((size[1] - v * luff * PPM).astype(int), 0, size[1] - 1)
    arr = src[sy[:, None], sx].astype(np.float32)

    # panel-to-panel tone: each panel between the shader's seams (v * N + 0.12 u, the same slant) is cut from a slightly different
    # part of the bolt, and the cloth darkens a touch toward the seam below it where the panels overlap
    n = PANELS_MAIN if main else PANELS_JIB
    sp = v[:, None] * n + 0.12 * u[None, :]
    idx = np.floor(sp).astype(int)
    tone = np.array([1.0 + 0.026 * np.sin(12.9898 * (k + (7 if main else 3)) + 0.5) for k in range(idx.min(), idx.max() + 1)])[idx - idx.min()]
    tone *= 1.0 - 0.018 * np.exp(-((sp - idx) / 0.10) ** 2)
    arr *= tone[:, :, None]
    out = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8))

    # edge tapes follow the cloth's own edges, so they are drawn straight in the parametric layout
    d = ImageDraw.Draw(out)
    luff_w = int(W * (0.030 if main else 0.035))
    d.rectangle((0, 0, luff_w, H), fill=TAPE)                      # luff tape / bolt rope sleeve
    d.line((luff_w, 0, luff_w, H), fill=SEAM, width=2)
    leech_w = int(W * 0.018)
    d.rectangle((W - leech_w, 0, W, H), fill=TAPE)                 # leech tape
    d.line((W - leech_w, 0, W - leech_w, H), fill=SEAM, width=2)
    foot_h = int(H * 0.008)
    d.rectangle((0, H - foot_h, W, H), fill=TAPE)                  # foot tape
    d.line((0, H - foot_h, W, H - foot_h), fill=SEAM, width=2)
    # the telltale window: clear vinyl sewn in behind a doubled cloth frame, painted (no transparency in game)
    u0, u1, v0, v1 = WINDOW_MAIN if main else WINDOW_JIB
    x0, x1, y0, y1 = int(u0 * W), int(u1 * W), int((1 - v1) * H), int((1 - v0) * H)
    fx, fy = int(W * 0.016), int(H * 0.0040)
    d.rectangle((x0 - fx, y0 - fy, x1 + fx, y1 + fy), fill=TAPE, outline=SEAM, width=2)
    for yy in range(y0, y1):   # sky-tinted vinyl, a little lighter toward the top
        k = (yy - y0) / max(1, y1 - y0)
        d.line((x0, yy, x1, yy), fill=(int(168 - 14 * k), int(190 - 12 * k), int(206 - 10 * k)))
    d.rectangle((x0, y0, x1, y1), outline=(150, 160, 168), width=2)
    return out


def main():
    os.makedirs(OUT, exist_ok=True)
    for name, luff, vs, cs, is_main in (("main", MAIN_LUFF, MAIN_V, MAIN_C, True), ("jib", JIB_LUFF, JIB_V, JIB_C, False)):
        for side in ("a", "b"):
            p = os.path.join(OUT, f"hobie16-{name}-{side}.png")
            build(luff, vs, cs, side == "b", is_main).save(p)
            print("wrote", p)
    for name, luff, vs, cs, is_main in (("main", MAIN_LUFF, MAIN_V, MAIN_C, True), ("jib", JIB_LUFF, JIB_V, JIB_C, False)):
        for side in ("a", "b"):
            p = os.path.join(OUT, f"hobie16-{name}-rainbow-{side}.png")
            build(luff, vs, cs, side == "b", is_main, RAINBOW).save(p)
            print("wrote", p)


if __name__ == "__main__":
    main()

# Composes the 2048 gear atlas (BaseColor, Normal, HDRP Mask = R metal, G AO, B detail mask, A smoothness).
# Layout matches build.py: TL PFD orange, TR PFD black, BL cap, BR shoe (rows 1024-1920), BR bottom strip = solid swatches.
import io, struct, json, sys, os
from PIL import Image, ImageOps
S = os.environ.get("SAILOR_WORK", r"C:/FoilLabWork/sailor")
OUT = sys.argv[1] if len(sys.argv) > 1 else S + "/atlas"
os.makedirs(OUT, exist_ok=True)
JT = S + "/gear/jacket/textures/"; CT = S + "/gear/cap/inner/Textures1/"
N = 2048; Q = 1024

def L(p): return Image.open(p)
def rgb(im, size): return im.convert("RGB").resize(size, Image.LANCZOS)
def chan(im, c, size):
    im = im.convert("RGBA") if im.mode not in ("L",) else im
    band = im if im.mode == "L" else im.getchannel(c)
    return band.resize(size, Image.LANCZOS)

g = open(r"C:/Users/Grant/Desktop/FoilLabUnity/ArtSource/VenueProps/newbalanceshoe.glb", "rb").read()
jl = struct.unpack("<I", g[12:16])[0]; j = json.loads(g[20:20 + jl]); bin0 = 20 + jl + 8
def glb_img(i):
    bv = j["bufferViews"][j["images"][i]["bufferView"]]
    return Image.open(io.BytesIO(g[bin0 + bv.get("byteOffset", 0): bin0 + bv.get("byteOffset", 0) + bv["byteLength"]]))
shoe_col, shoe_orm, shoe_nrm = glb_img(0), glb_img(1), glb_img(2)

# region = (x, y, w, h) in image pixels (top-left origin)
R_OR, R_BL, R_CAP, R_SHOE = (0, 0, Q, Q), (Q, 0, Q, Q), (0, Q, Q, Q), (Q, Q, Q, 896)
sets = [
    (R_OR, L(JT + "KAJUTA_ORANGE_BaseColor.png"), L(JT + "KAJUTA_ORANGE_Normal.png"), None,
     L(JT + "KAJUTA_ORANGE_Metallic-KAJUTA_ORANGE_Roughness@channels=G.png"), "G"),
    (R_BL, L(JT + "KAJUTA_BLACK_BaseColor.png"), L(JT + "KAJUTA_BLACK_Normal.png"), None,
     L(JT + "KAJUTA_BLACK_Metallic-KAJUTA_BLACK_Roughness@channels=G.png"), "G"),
    (R_CAP, L(CT + "Hat1_albedo.jpg"), L(CT + "Hat1_normal.png"), L(CT + "Hat1_AO.jpg"), L(CT + "Hat1_roughness.jpg"), "R"),
    (R_SHOE, shoe_col, shoe_nrm, ("orm", shoe_orm), shoe_orm, "G"),
]
col = Image.new("RGB", (N, N), (128, 128, 128))
nrm = Image.new("RGB", (N, N), (128, 128, 255))
met = Image.new("L", (N, N), 0); ao = Image.new("L", (N, N), 255); det = Image.new("L", (N, N), 0); smo = Image.new("L", (N, N), 128)
for (x, y, w, h), c, n, a, r, rc in sets:
    sz = (w, h)
    col.paste(rgb(c, sz), (x, y)); nrm.paste(rgb(n, sz), (x, y))
    if a is not None:
        aim = chan(a[1], "R", sz) if isinstance(a, tuple) else chan(a, "R", sz)
        ao.paste(aim, (x, y))
    rough = chan(r, rc, sz); smo.paste(ImageOps.invert(rough), (x, y))
# PFD albedo has painted wrinkle blotches (they read as lumps on the smoothed foam): damp the mid band, keep print/fine detail
import numpy as np
from PIL import ImageFilter
PFD_BLOTCH = float(os.environ.get("PFD_BLOTCH", "0.3"))   # 1 = as painted, 0 = blotches gone
for (x, y, w, h) in (R_OR, R_BL):
    a = np.asarray(col.crop((x, y, x + w, y + h)), dtype=np.float32) / 255.0
    def blur(r): return np.asarray(Image.fromarray((a * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r)), dtype=np.float32) / 255.0
    lo, vlo = blur(3), blur(48)
    out = np.clip(vlo + PFD_BLOTCH * (lo - vlo) + (a - lo), 0, 1)
    col.paste(Image.fromarray((out * 255 + 0.5).astype(np.uint8)), (x, y))
# solid swatches (128 px, bottom strip of the shoe quadrant): albedo sRGB, metal, smoothness
SW = [((70, 72, 76), 0, 0.30),    # tape / webbing
      ((14, 14, 15), 0, 0.50),    # buckle plastic
      ((52, 34, 22), 0, 0.62),    # sunglasses frame (brown)
      ((10, 11, 13), 0.35, 0.92)] # polarised lens
for k, (c, m, s) in enumerate(SW):
    box = (Q + k * 128, N - 128, Q + (k + 1) * 128, N)
    col.paste(c, box); met.paste(int(m * 255), box); smo.paste(int(s * 255), box)
mask = Image.merge("RGBA", (met, ao, det, smo))
col.save(OUT + "/T_Sailor_Gear_BaseColor.png"); nrm.save(OUT + "/T_Sailor_Gear_Normal.png"); mask.save(OUT + "/T_Sailor_Gear_Mask.png")
for f in os.listdir(OUT): print(f, os.path.getsize(OUT + "/" + f))

# Body BaseColor + HDRP Mask from the baked skin mask: wetsuit (charcoal neoprene) vs skin, with a soft edge.
import sys, os
from PIL import Image, ImageChops, ImageFilter
A = os.environ.get("SAILOR_WORK", r"C:/FoilLabWork/sailor") + "/atlas"
m = Image.open(A + "/T_Sailor_Body_SkinMask.png").convert("L")
N = m.size[0]
suit = Image.new("RGB", m.size, (38, 40, 44))     # neoprene charcoal (sRGB)
skin = Image.new("RGB", m.size, (186, 136, 108))  # sun-tanned skin (sRGB)
col = Image.composite(skin, suit, m)
smo = Image.composite(Image.new("L", m.size, int(0.40 * 255)), Image.new("L", m.size, int(0.27 * 255)), m)
mask = Image.merge("RGBA", (Image.new("L", m.size, 0), Image.new("L", m.size, 255), ImageChops.invert(m), smo))  # B = detail mask on neoprene only
col.save(A + "/T_Sailor_Body_BaseColor.png"); mask.save(A + "/T_Sailor_Body_Mask.png")
print("composed", N)

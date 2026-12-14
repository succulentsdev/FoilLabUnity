"""Rectify measured wall bays and pack glass coverage for FoilLab Terrain."""
from pathlib import Path
from PIL import Image
import numpy as np
import sys

out = Path(__file__).resolve().parent
source = Path(sys.argv[1])
# Pixel corners in source photos, clockwise from top left, on equivalent joints.
for name, corners, size, gain in [
    ("hyatt", [(861,1004),(1102,987),(1102,1265),(863,1281)],256,1.02),
    ("east", [(1782,781),(2000,748),(1986,1043),(1771,1075)],256,1.65),
]:
    photo = Image.open(source / (name+".jpg")).convert("RGB")
    # Solve the inverse homography from the destination square to the original.
    rows = []
    for (u,v),(x,y) in zip([(0,0),(size,0),(size,size),(0,size)],corners):
        rows.extend([[u,v,1,0,0,0,-x*u,-x*v],[0,0,0,u,v,1,-y*u,-y*v]])
    h = np.linalg.solve(rows,np.ravel(corners))
    tile = photo.transform((size,size), Image.Transform.PERSPECTIVE,h,Image.Resampling.BICUBIC)
    rgb = np.asarray(tile,dtype=float)
    r,g,b = rgb.transpose(2,0,1)
    if name == "hyatt":
        glass = np.clip((161-r)/73,0,1)
    else:
        glass = np.clip((b-r-5)/17,0,1)*np.clip((110-r)/35,0,1)
    mask = np.stack([40*glass,255+0*glass,255*glass,51+171*glass],axis=-1)
    for suffix,data in [("Color",rgb*gain),("Mask",mask)]:
        Image.fromarray(np.clip(data,0,255).astype("uint8")).save(out/(name+suffix+".png"))
    print(name,round(glass.mean(),3))



"""Quick look: python quick_preview.py f,f,f [light] -> D:/FoilLabHullRollBake/quick.png (EXR via Blender-converted npy not needed: uses PNG from blender? uses exr->npy)"""
import sys, numpy as np
from PIL import Image
OUT = r"D:\FoilLabHullRollBake"
frames = [int(x) for x in sys.argv[1].split(',')]; light = sys.argv[2] if len(sys.argv) > 2 else "front"
tiles = []
raw = [np.load(f"{OUT}/render/f{f:02d}_{light}.npy") for f in frames]
sc = 1.0 / np.percentile(np.concatenate([(p[...,:3].mean(-1)/np.maximum(p[...,3],1e-4))[p[...,3]>0.5] for p in raw]), 99.5)
for f, px in zip(frames, raw):
    a = px[..., 3:]; rgb = px[..., :3] / np.maximum(a, 1e-4)
    rgb = np.clip(rgb * sc, 0, 1) ** (1 / 2.2)
    bg = np.array([20, 70, 80]) / 255.0
    tiles.append(np.clip(rgb * a + bg * (1 - a), 0, 1))
n = len(tiles); c = min(n, 4)
rows = [np.concatenate(tiles[i:i + c], 1) for i in range(0, n, c)]
Image.fromarray((np.concatenate(rows, 0) * 255).astype(np.uint8)).save(f"{OUT}/quick.png")

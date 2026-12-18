import sys, os
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.dirname(HERE))
from sd_common import *
import numpy as np
A = Anchor(32.6985, -117.1535)
GX = np.arange(-700, 521, 2.0); GY = np.arange(-580, 201, 2.0)
H = np.zeros((len(GY), len(GX)), np.float32); W = np.zeros_like(H)
for j, y in enumerate(GY):
    for i, x in enumerate(GX):
        w, h = dem(*A.latlon(x, y)); H[j, i] = h; W[j, i] = 1 if w else 0
np.savez(r"C:\Users\Grant\AppData\Local\Temp\claude\s\039730148563\scratchpad\blendassets\tenth-ave-terminal\dem2.npz", H=H, W=W, GX=GX, GY=GY)

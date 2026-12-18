import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))); from sd_common import *
import numpy as np
A = Anchor(32.7045, -117.1650)
xs=np.arange(-260,321,2.0); ys=np.arange(-280,161,2.0)
H=np.zeros((len(ys),len(xs)),np.float32); Wt=np.zeros_like(H)
for j,y in enumerate(ys):
    for i,x in enumerate(xs):
        la,lo=A.latlon(x,y); w,h=dem(la,lo); H[j,i]=h; Wt[j,i]=1 if w else 0
np.savez(r"C:/Users/Grant/AppData/Local/Temp/claude/s/039730148563/scratchpad/blendassets/marina-park-south/dem.npz",xs=xs,ys=ys,H=H,W=Wt)

import sys, os, math; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))); from sd_common import *
import bpy; print("VER", bpy.app.version_string)
A = Anchor(32.7081, -117.165403)
T = {"N": (32.708344,-117.165793,253.0), "S": (32.707844,-117.165013,0.0)}
for k,(la,lo,hd) in T.items():
    print(k, A.xy(la,lo), dem(la,lo))
print("grid  rows north->south, cols west->east, step 20 m from -120..120")
for n in range(120,-121,-20):
    row=""
    for e in range(-120,121,20):
        la,lo=A.latlon(e,n); w,h=dem(la,lo); row+=("  ~~ " if w else "%5.1f"%h)
    print("%4d"%n,row)
import numpy; print("numpy", numpy.__version__)

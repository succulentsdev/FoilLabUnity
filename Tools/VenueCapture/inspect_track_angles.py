"""Inspect an ordered COLMAP text model. Angles use first and last observations per track."""
import sys
from pathlib import Path
import numpy as np
import colmap_io as io

def inspect(path):
    m = io.read_text_model(path)
    images = m["images"]
    order = sorted(images, key=lambda k:images[k]["name"])
    centers = {k:np.asarray(io.camera_center(images[k])) for k in order}
    rotations = np.array([io.quat_to_rotmat(images[k]["qvec"]) for k in order])
    steps = np.diff([centers[k] for k in order],axis=0)
    extent = centers[order[-1]]-centers[order[0]]
    turns = np.degrees(np.arccos(np.clip(((rotations[1:]*rotations[:-1]).sum((1,2))-1)/2,-1,1)))
    angles = []
    for point in m["points3d"].values():
        ids = sorted((k for k,_ in point["track"]), key=lambda k:images[k]["name"])
        a,b = (centers[k]-point["xyz"] for k in (ids[0],ids[-1]))
        angles.append(np.degrees(np.arctan2(np.linalg.norm(np.cross(a,b)),a@b)))
    print(path, len(order), "reverse steps",int(sum(steps@extent<0)), "max rotation deg",round(max(turns),3),
          "track angle deg p10/50/90",np.percentile(angles,[10,50,90]).round(3),
          "under 2 deg %",round(np.mean(np.array(angles)<2)*100,1))

if __name__=="__main__":
    for arg in sys.argv[1:]:
        inspect(Path(arg))

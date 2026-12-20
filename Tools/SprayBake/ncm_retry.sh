#!/bin/bash
# robust NCM render: chunks of 4 frames, retry on CUDA crash (existing npy skipped). usage: ncm_retry.sh spray|hull SAMPLES RES
cd "$(dirname "$0")"
for s in $(seq 0 4 60); do
  for try in 1 2 3 4 5; do
    /c/Users/Grant/Desktop/FoilLabUnity/FoilLab-hdrp/Tools/BlenderThrottle/blender --background --python-exit-code 1 --python render_ncm.py -- $1 $s $((s+3)) $2 $3 && break
  done
done

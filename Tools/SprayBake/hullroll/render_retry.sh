#!/bin/bash
# robust render: chunks of 4 frames, retry on CUDA crash (existing EXRs are skipped). usage: render_retry.sh SAMPLES RES
cd "$(dirname "$0")"
for s in $(seq 0 4 60); do
  for try in 1 2 3 4 5; do
    /c/Users/Grant/Desktop/FoilLabUnity/FoilLab-hdrp/Tools/BlenderThrottle/blender --background --python-exit-code 1 --python render_blender.py -- $s $((s+3)) $1 $2 && break
  done
done

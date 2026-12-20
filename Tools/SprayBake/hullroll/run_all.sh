#!/bin/bash
# full bake: sim (3 parallel workers) -> render (6 lights) -> convert -> pack. env: SAMPLES (96), RES (512)
cd "$(dirname "$0")"
SAMPLES=${SAMPLES:-96}; RES=${RES:-512}
python sim_mesh.py 0 21 & python sim_mesh.py 22 42 & python sim_mesh.py 43 63 & wait
/c/Users/Grant/Desktop/FoilLabUnity/FoilLab-hdrp/Tools/BlenderThrottle/blender --background --python render_blender.py -- 0 63 $SAMPLES $RES &&
/c/Users/Grant/Desktop/FoilLabUnity/FoilLab-hdrp/Tools/BlenderThrottle/blender --background --python convert_exr.py -- 0 63 &&
python pack_atlas.py && python seam_check.py && python make_videos.py

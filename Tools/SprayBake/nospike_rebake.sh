#!/bin/bash
# 2026-12-19 no-spike re-bake of the spray clumps (original splash, needle axis capped): sim -> six-way render -> NCM render -> 4096 repack -> flow atlas -> review video.
set -e
cd "$(dirname "$0")"
BL=/c/Users/Grant/Desktop/FoilLabUnity/FoilLab-hdrp/Tools/BlenderThrottle/blender
VPY=/d/FoilLabSprayBake/venv/Scripts/python
export BOIL=0 NOSPIKE=1 SPIKECAP=1.3 WRITE_THICK=1 MESHDIR=mesh_ncm
python sim_mesh.py 0 15 & python sim_mesh.py 16 31 & python sim_mesh.py 32 47 & python sim_mesh.py 48 63 & wait
mkdir -p /d/FoilLabSprayBake/mesh && cp /d/FoilLabSprayBake/mesh_ncm/*.npz /d/FoilLabSprayBake/mesh/
echo "== sim done $(date +%T)"
$BL --background --python render_blender.py -- 0 63 96 512
$BL --background --python convert_exr.py -- 0 63
echo "== six-way done $(date +%T)"
bash ncm_retry.sh spray 96 512
echo "== ncm done $(date +%T)"
$VPY atlas4k.py spray
$VPY mv_atlas.py spray
$VPY make_clear_video.py spray || true
$VPY mvblend_compare.py spray || true
echo "== ALL DONE $(date +%T)"

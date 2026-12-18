# SprayBake: whitewater spray-clump flipbook

Bakes one burst of bow spray (64 frames) into two 2048x2048 linear PNG atlases for a six-way-lit particle shader.
Outputs: `Assets/FoilLab/Resources/FoilLabSprayClumps_RLT.png` (R right, G left, B top, A alpha) and
`FoilLabSprayClumps_BBF.png` (R bottom, G back, B front, A thickness). 8x8 cells of 256 px, row-major from top-left, 3 px empty gutter per cell.
Caches/renders live in `D:\FoilLabSprayBake\` (mesh/, render/, thick/, deliver/, preview.png). Never write caches to C:.

## Re-run
`bash run_all.sh` (env SAMPLES=96 RES=512), or by stage:
1. `python sim_mesh.py FIRST LAST` - procedural sim -> marching-cubes mesh per frame + Y-integrated thickness (numpy, scipy, scikit-image).
2. `D:\Blender\blender.exe --background --python render_blender.py -- FIRST LAST SAMPLES RES [lights]` - Cycles GPU, ortho camera, transparent film, one sun per direction.
3. `blender --background --python convert_exr.py -- FIRST LAST` then `python pack_atlas.py` (atlases + .meta + preview.png into D:\FoilLabSprayBake\deliver\...).
Stage 1 is RAM heavy (~1 GB/process); max ~4 parallel on a quiet machine. Solo it is ~5-20 s/frame; on a loaded machine up to 2 min.

## Method
Not Mantaflow: a Lagrangian sheet (40x70 particles; a jet emitting 0.3 s into a leaning fan) with gravity+drag; later rows catch up -> rim clumps.
Each particle is an oblate ellipsoid metaball; area stretch thins it (volume conserved) until it tears into elongated blobs -> holes, ligaments, beads. ~1500 shed droplets (1.6-5 mm).
Field perturbed by static Worley bubbles (9.5 mm and 4.2 mm cells), meshed at 256^3 over a 0.40 m box (1.56 mm voxel).
Material: white, rough, SSS (translucent) + Voronoi bubble bump. Camera ortho along +Y (screen right +X). Sun strength 3, 3.4 deg; travels -X (right), +X (left), -Z (top), +Z (bottom); back = behind clump toward camera; front = from camera.
Lighting stored monochrome with one global scale (99.5th percentile of all six lights) so channels are comparable; colour bled 10 px into the transparent surround; straight alpha.
Thickness = metres along the view axis / max over all frames. Frame time t = 0.03..0.80 s.

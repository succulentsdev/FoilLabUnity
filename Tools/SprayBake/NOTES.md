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

## NCM atlas (normal + clear mask) - `FoilLabSprayClumps_NCM.png` (+ .meta)
Same 8x8 / 256 px / frame order, timing, crop, gutter and 10 px bleed as RLT/BBF. 2048^2 linear 8-bit RGBA: R,G = camera-space normal x (screen right), y (screen up), `n*0.5+0.5` (nz = sqrt(1-x^2-y^2) > 0);
B = clear-water mask = 1 - aeration at the visible surface (1 clear glassy water, 0 white foam); A = RLT alpha (copied byte for byte). Geometry is unchanged, so RLT/BBF were NOT re-rendered.
**Aeration** `aer` 0..1 per particle (sim_mesh.py `make_particles`): sheet = `1-(1-0.85*stretch)*(1-0.75*age)` with `stretch = smoothstep(3.0,0.6, R0^3/(au*av)/BMIN)` (the tearing ratio, also rising before the tear) and `age = smoothstep(0.05,0.45, time since launch)`; droplets `0.05+0.30*smoothstep(0.10,0.50,age)`.
(No landing in this burst.) It is splatted with the same kernel as an extra weighted sum `num = sum(k*aer)`, `den = sum(k)` (both gaussian 0.6 like the field) and sampled trilinearly at the marching-cubes vertices as `num/den`
(0.5 where den < 2e-3) -> `mesh_ncm/fNN.npz` keys `v, f, aer` (v, f verified byte-identical to `mesh/`). thick is not rewritten (WRITE_THICK=1 to).
Commands: `python sim_mesh.py FIRST LAST` (now writes mesh_ncm; 3 parallel workers), then
`D:\Blender\blender.exe --background --python render_ncm.py -- spray FIRST LAST 32 512` (or `bash ncm_retry.sh spray 32 512`, resumes on CUDA crashes; emission-only material: camera-space Vector Transform normal + Attribute 'aer', Raw view transform, no denoise, 32 spl),
`python pack_ncm.py spray` (atlas + .meta + deliver/ncm_preview.png B-channel sheet + ncm_stats.txt), `python make_clear_video.py spray` (deliver/clear_front.mp4, 1080 px, 60 fps real time, 4 bursts; clear pixels = background through + fresnel sky + sun glint from the normal, white = six-way-lit foam, bg sRGB 20,70,80).

## Full-res 4096 atlases + motion atlas (MV)
RLT / BBF / NCM are now **4096x4096, 512 px cells** (same 8x8 layout, frame order, straight alpha; gutter 6 px, bleed 20 px), repacked from the existing 512 renders with no re-render by `atlas4k.py spray|hull` (venv `D:\FoilLabSprayBake\venv`, has numpy/scipy/PIL/opencv-python-headless/imageio-ffmpeg).
Global light scale is computed exactly as before (from the 2x-downsampled renders: spray 1.7070, hull 1.5139) so levels are unchanged; thickness (256 map) is upsampled bilinearly. Old 2048 atlases + metas: `D:\FoilLabSprayBake\backup_2048\` and `D:\FoilLabHullRollBake\backup_2048\`.
`FoilLabSprayClumps_MV.png` (+ hull `FoilLabHullRoll_MV.png`): 4096^2 linear 8-bit RGBA, **RG = forward optical flow frame f -> f+1 in cell UV units (1 = one cell), x right, y UP, rg = 0.5 + flow/(2*0.125)** (+-0.125 cell/frame), B = 1, A = RLT alpha.
Spray: last frame -> zero flow (rg 128). Hull roll: 63 -> 0 wraps. `mv_atlas.py spray|hull`: OpenCV Farneback (6 levels, win 25, 5 iter) on alpha + luminance of the six-way-summed frame at 512, nearest-covered fill into transparent pixels, gaussian sigma 2 px.
Spray stats: |flow| p99 0.058, p99.9 0.062, max 0.091 cell/frame (0 % clipped); error vs f+1 0.237 plain -> 0.090 warped (ratio 0.38). Details in deliver/mv_stats.txt.
Import: MV atlases are uncompressed, bilinear, linear, mipmapped, clamp; the others stay CompressedHQ trilinear, all maxTextureSize 4096 (`Assets/FoilLab/Editor/SprayClumpTextureImporter.cs`).
Review: `mvblend_compare.py spray|hull` -> deliver/mvblend_compare.mp4 (left plain crossfade, right flow-warped; 40 frames over 1.0 s x4 for spray, as `_PlayFrames` default), mvblend_compare_slow.mp4 (0.25x), fullres_crop.png (old 2048 vs new 4096, 1:1 + magnified).
Shader sample of the warped blend: cell A at uv - fr*flow(f), cell B at uv + (1-fr)*flow(f), lerp by fr (flow decode `(rg-0.5)*0.25`, y up).

## 2026-12-19 no-spike re-bake (Grant: the long spikes read fake; keep the sheet spray, clear water)
`sim_mesh.py` NOSPIKE=1 (default), SPIKECAP=1.3: the original splash with the sheet-thickness (normal) axis capped at 1.3x the torn-blob radius; a squeezed sheet piece's R0^3/(au*av) thickness used to blow up into a needle. Everything else (launch, timing, aeration, droplets) unchanged. Full pipeline: `nospike_rebake.sh` (sim -> six-way -> NCM via throttle -> atlas4k -> mv_atlas -> review). Spiky atlases + meshes/renders kept in D:\FoilLabSprayBake\backup_spiky.
BOIL=1 is a rejected experiment (round lumps; read as grapes/jelly). Known: early frames show a flat bottom edge at the launch row (old spikes hid it). The NCM clear mask has hard Voronoi-like patches inside the body (pre-existing, also in the old bake).
In game `SprayClumpView.LigamentShare` = 0 (was 0.34): no clumps are stretched into long ligament cards.

# HullRoll: foam roll along a hull waterline (looping flipbook)

Same pipeline, atlas packing, camera, six suns and shader contract as `../SprayBake` (RLT: right/left/top/alpha, BBF: bottom/back/front/thickness; 8x8 cells of 256 px; 0.40 m per cell).
Outputs: `Assets/FoilLab/Resources/FoilLabHullRoll_RLT.png` / `_BBF.png` (+ .meta, new guids). Caches/renders in `D:\FoilLabHullRollBake\` (mesh, thick, render, deliver).
Loop: 64 frames over **1.28 s** (20 ms/frame, 50 fps real time). Frame 63 -> 0 is seamless.

## Layout (cell coords)
View axis Y: camera at -Y looking +Y; hull is the plane y = +0.17 behind the foam, running along X; aft surface flow +X (0.30 m/s). Water z = 0 sits 12 % above the cell bottom; everything below z = -0.02 is cut flat (clean waterline base); field is also cut at the hull plane.

## Method (sim_mesh.py)
Fully periodic by construction (no crossfade): every emitter pattern repeats with period P=1.28 s (256 rows of 5 ms), all populations are deterministic functions of (pattern, age), so frame 64 == frame 0.
1. Sheet: 48 columns x 256 emission patterns along x -0.165..0 at the hull. Launch 1.5-3 m/s, 22-62 deg elevation, aft lean, gravity + drag 5.5/s. Weighted to the forward end (tall) and decaying aft. Oblate metaballs with area-stretch thinning/tearing exactly as SprayBake (volume conserved). Table integrated once; lands at z=0.
2. Landed lumps: every 8th sheet particle becomes a surface lump at its landing point (r ~ 0.010-0.02), relaxes to the aft flow, tumbles (+-0.25-0.8 rad about Y), lifts/settles, stretches along X with volume conservation (ligaments), then shrinks away (life 0.45-0.95 s).
3. Hull froth: 220 periodic billowing blobs (life P or P/2) forming the mound against the hull; height envelope 0.13 m x lumpy modulation, taller at the forward end.
4. Droplets/ligaments: 240 ballistic bits (1.6-5.8 mm, 22 % elongated 2.6x along velocity), up to ~0.25 m.
5. Field: splat (1-q)^3 kernels, Worley bubble perturbation (amplitudes 1.5x the spray bake for a bubblier crest), gaussian 0.6 vox, mask x ends/box edges, hull plane, waterline cut; marching cubes 256^3 (1.56 mm voxel), ~0.75 M tris/frame. Thickness = occupancy integrated along Y.
Render/convert/pack: render_blender.py (Cycles GPU, OIDN, same material), convert_exr.py, pack_atlas.py (same global scale, bleed, straight alpha; also writes deliver/preview.png contact sheet of front-lit frames). make_videos.py -> deliver/loop_front.mp4, loop_sweep.mp4 (1080p, 30 fps, 4 loops, real speed; six-way relight formula of SprayClump.shader, simplified transmission).

## Run
`bash run_all.sh` (env SAMPLES=96 RES=512). Look test: `FRAMES=0,8,16,... python sim_mesh.py` (env FRAMES works for sim/render/convert), then `python quick_preview.py 0,8,.. front`.
If Cycles dies with CUDA illegal address (GPU shared with other jobs): `bash render_retry.sh 96 512` (resumes, skips existing EXRs).
`python seam_check.py`: consecutive-frame mean |thickness diff| = 4.05 mm, seam 63->0 = 3.93 mm (ratio 0.97).

## Times (8 thread / 16 GB, loaded machine)
Sim 64 frames, 3 parallel: 4m53 (~15 s/frame each). Render 96 spl, 512 px, 6 lights: ~10 s/frame idle, 30+ min when the GPU was shared (one CUDA crash, resumed). Pack 1 min, videos 45 s.

## NCM atlas (normal + clear mask) - `FoilLabHullRoll_NCM.png` (+ .meta)
Same layout/contract as `../NOTES.md` (R,G camera-space normal x/y *0.5+0.5; B = 1 - aeration, 1 = clear water; A = RLT alpha; 8x8x256, 10 px bleed). Geometry unchanged (mesh_ncm v/f verified byte-identical to mesh/ for all 64 frames) so RLT/BBF were not re-rendered.
Aeration per particle (sim_mesh.py): sheet `1-(1-0.85*stretch)*(1-0.75*smoothstep(0.03,0.30,age))*(1-smoothstep(tl-0.12,tl,age))` (stretch = smoothstep(3.0,0.6,tearing ratio); fully white at landing); landed lumps = 1; hull froth blobs = 1; droplets `0.05 (ligaments 0.10)+0.30*smoothstep(0.02,life,age)`.
Weighted splat `num=sum(k*aer)`, `den=sum(k)` (gaussian 0.6), sampled at MC vertices as num/den (1.0 where den<2e-3) -> `mesh_ncm/fNN.npz` (v, f, aer).
Commands (from `..`): `python hullroll/sim_mesh.py FIRST LAST` (3 workers; writes mesh_ncm), `bash ncm_retry.sh hull 32 512`, `python pack_ncm.py hull`, `python make_clear_video.py hull` (deliver/ncm_preview.png, ncm_stats.txt, clear_front.mp4 1080 px 60 fps, 4 loops).

## Full-res 4096 atlases + motion atlas (MV)
RLT / BBF / NCM repacked at 512 px cells -> 4096x4096 (no re-render) and `FoilLabHullRoll_MV.png` added; the tools are shared with `../` (`atlas4k.py hull`, `mv_atlas.py hull`, `mvblend_compare.py hull`), see `../NOTES.md`.
Light scale 1.5139, tmax 0.3577 m unchanged. Old 2048 files: `D:\FoilLabHullRollBake\backup_2048\`. MV: forward flow f -> f+1 (63 -> 0 wraps), cell UV, y up, rg = 0.5 + flow/0.25.
Stats: see deliver/mv_stats.txt (|flow| p99 0.040, max 0.068; warp error ratio 0.54). Review clips: deliver/mvblend_compare.mp4 (1.28 s loop x4), _slow.mp4, fullres_crop.png.

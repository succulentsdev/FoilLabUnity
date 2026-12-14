# First COLMAP sparse solve: midway_to_hyatt aerial clip (plan 6.1)

Date 2026-12-14. Local experiment only; the clip is user-supplied with unverified rights and was never uploaded.
Everything lives outside the Unity project in `D:\Tools\sailborne-recon\` (C: had only 9.3 GB free, D: 897 GB).

## Install (isolated, no admin, no CUDA toolkit, no Visual Studio)

| Item | Value |
| --- | --- |
| COLMAP | 4.2.1 (commit bd1fcf6, 2026-09-29, CUDA build), `colmap-x64-windows-cuda.zip`, 414,666,626 bytes |
| URL | https://github.com/colmap/colmap/releases/download/4.2.1/colmap-x64-windows-cuda.zip |
| sha256 | `e9c5cbd84c2ea986d2e970a2473fc2d2e6b34a2cdcf5d3df2765c319a63af881` (matches the GitHub release digest) |
| Extracted to | `D:\Tools\sailborne-recon\colmap-4.2.1\` (zip kept in `dl\`) |
| Python venv | `D:\Tools\sailborne-recon\venv` (Python 3.12.10, numpy 2.5.5, matplotlib 3.11.2, pillow 13.0.0). Other Python installs untouched. |
| ffmpeg | imageio_ffmpeg bundled 9.0.2 |
| GPU | RTX 3080 10 GiB, driver 610.88. COLMAP's bundled CUDA SIFT ran on it. |

Flags were checked against `colmap <cmd> -h` of 4.2.1 before use (e.g. `--ImageReader.single_camera`, `--FeatureExtraction.max_image_size`, `--SiftExtraction.max_num_features`, `--SequentialMatching.overlap`, `--SequentialMatching.loop_detection`, `model_converter --output_type TXT`).

## Inputs

- Frames: `Shots/VideoFrames/midway_to_hyatt/` (102 frames, 3 fps, 2560x1440). Curation (`midway_to_hyatt_rejections.json`) kept 34.
- Source clip found at `C:\Users\Grant\Downloads\sandiegodowntownmidwaytohyattmiddaysunny.mp4`: H.264 2560x1440, 30 fps, 44.97 s (read-only). Presumably the origin of the 102 frames (the first 34 s at 3 fps); not byte-verified.
- 10 fps re-extraction (first 34 s, 340 frames): `ffmpeg -i <clip> -vf fps=10 -q:v 2 -t 34 frames_10fps/f_%05d.jpg`.

## Commands (reproduce with `Tools/VenueCapture/run_colmap.py`)

Each run does: `feature_extractor --ImageReader.single_camera 1 --ImageReader.camera_model <M> --FeatureExtraction.max_image_size <S> --SiftExtraction.max_num_features <N>`, then `sequential_matcher --SequentialMatching.overlap <O> --SequentialMatching.loop_detection 0`, then `mapper` (defaults), then `model_converter --output_type TXT`, then `colmap_io.solve_diagnostics`.

```
D:\Tools\sailborne-recon\venv\Scripts\python.exe Tools\VenueCapture\run_colmap.py ^
  --images Shots\VideoFrames\midway_to_hyatt --list-json Shots\VideoFrames\midway_to_hyatt_rejections.json ^
  --run-dir D:\Tools\sailborne-recon\runs\A_curated34_SR --camera-model SIMPLE_RADIAL
```
Variants: A2 same list with `--camera-model OPENCV`; B and C omit `--list-json` (all 102) with SIMPLE_RADIAL / OPENCV; D uses `--images D:\Tools\sailborne-recon\frames_10fps --camera-model SIMPLE_RADIAL --max-image-size 1280 --max-features 4096 --overlap 8`. Logs, databases, text models, plots and `summary.json` are in each run folder under `D:\Tools\sailborne-recon\runs\`.

## Results (solve resolution 2560x1440 unless noted; principal point fixed at image centre)

| Run | Images | Camera | Registered | Median px | p95 px | 3D pts | Focal (px) | Mapper time | Gates |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A | 34 curated | SIMPLE_RADIAL | 34/34 (100%) | 0.40 | 1.67 | 26,191 | 2461, k=-0.268 | 71 s | pass |
| A2 | 34 curated | OPENCV | 34/34 in model 1 (model 0 was a stray 2-image fragment) | 0.35 | 1.62 | 27,047 | fx 2019, fy 2035, k1 -0.196, k2 0.028 | 81 s | pass |
| B | all 102 | SIMPLE_RADIAL | 102/102 | 0.45 | 1.88 | 38,058 | 2447, k=-0.265 | 539 s | pass |
| C | all 102 | OPENCV | 102/102 | 0.40 | 1.83 | 40,733 | fx 2009, fy 1967, k1 -0.194, k2 0.027 | 526 s | pass |
| D | 340 at 10 fps, 1280 px features | SIMPLE_RADIAL | 340/340 | 0.56 | 2.22 | 30,546 | 1685, k=-0.124 | 2865 s | numbers pass, solution REJECTED |

Feature extraction 3-13 s, sequential matching 8-81 s per run. No observations fell behind a camera. Gates (>=90% registered, median <=1 px, p95 <=3 px) are satisfied by every run, but they are necessary, not sufficient.

## Honest assessment

- **Reconstructs: yes, for A, B, C.** One connected component each (the only extra model is a 2-image fragment in A2). Registration was 100% for the curated 34 and for all 102, so the 68 rejected frames were not needed but did no harm and gave ~45% more points.
- **Camera path (plots `camera_path_0.png` in each run folder):** an almost perfectly straight lateral strafe about 12.4 reconstruction units long, all cameras looking forward (+Z), smooth (longest step / median step 1.17 for all 102, 1.55 for 34). Scene points sit 8-50 units in front, so baseline-to-depth ratio is roughly 0.25-1.5 at the nearest structure and small (<0.25) for the farthest: good for near buildings, weak for the far skyline. Sparse points trace the building fronts plausibly.
- **Weak points:** a single straight line of cameras means depth along the viewing axis and scale drift are poorly constrained, and there is no loop closure. Scale is arbitrary (no metric info). Tilt/horizon and world orientation are unregistered (plan 6.2 needs control points).
- **Focal length is NOT pinned down.** SIMPLE_RADIAL gives f~2450 px (HFOV ~55 deg) with strong barrel k~-0.27; OPENCV gives f~2000 px (HFOV ~65 deg) with k1~-0.19. Both fit equally well (0.40 vs 0.45 px median), so focal and distortion trade off on a one-direction strafe. Both are plausible for a stabilised drone or action-camera crop, but unknown. The 10 fps run wandered to f=1685, confirming weak constraint. Don't fix intrinsics from this footage alone; prefer OPENCV for baking only if a calibration or EXIF source can confirm it.
- **Run D (10 fps) is a visually wrong solution despite passing gates:** the first ~100 frames climb ~5 units vertically (an L-shaped path with a 127x median step jump) before joining the lateral strafe. This is a bad initialisation from near-zero baseline pairs, and its median 0.56 / p95 2.22 px would still pass. Per plan 6.1 it is rejected. Higher frame rate did not help; the curated 3 fps set (or 102 frames) is better conditioned than 340 near-identical frames. Mapper time was also 5x longer (CPU bundle adjustment).
- **Not done / caveats:** no checkerboard/pixel-origin check (n/a for video), no ground-truth comparison, water and sky points were not filtered from the sparse cloud, repeated-window false matches not inspected, no undistorted-image export, mapper left at defaults (no tuned initial pair). Residuals measured by `colmap_io.solve_diagnostics` using SIMPLE_RADIAL/OPENCV projection from tracks.

## Code changes

- New `Tools/VenueCapture/run_colmap.py` (reproduces everything above, writes `summary.json` and plots).
- `Tools/VenueCapture/colmap_io.py` (untracked file): added read + project support for the COLMAP OPENCV model (`SUPPORTED_MODELS`, `EXPORT_MODELS` keeps the fixture exporter on PINHOLE/SIMPLE_RADIAL). The 18 existing tests still pass (`python -m unittest test_colmap_io`).
- Nothing committed. Nothing placed in Assets/Packages/ProjectSettings.

## gsplat training feasibility (read-only assessment, nothing installed)

Present: NVIDIA RTX 3080, 10 GiB (about 4.2 GiB already used by desktop apps and Unity, so about 6 GiB headroom), compute capability 8.6, driver 610.88 (CUDA 13.3 UMD), 15.9 GB RAM, `git`, `uv`, Python 3.12.10 and 3.9. Visual Studio 18 Community with MSVC 14.52.37025 (`cl.exe` and `vcvars64.bat` present).
Absent: `nvcc`/CUDA toolkit (no CUDA_PATH, no NVIDIA GPU Computing Toolkit), PyTorch and gsplat (in neither Python install), cmake, ninja.

Would need installing, all in an isolated environment:
1. A uv-managed Python 3.12 venv inside the recon folder (no admin).
2. PyTorch with a CUDA wheel (cu12x), about 2.5-3 GB. Its bundled runtime avoids needing the system driver CUDA toolkit for running.
3. gsplat: the CUDA extension is JIT-compiled unless a prebuilt wheel matches the torch/CUDA/OS combination (Windows wheels are limited). Compiling needs the CUDA Toolkit (`nvcc`, several GB, a system installer that normally needs admin) plus a host compiler nvcc accepts. The installed MSVC 14.52 (VS 2026) is likely newer than what current nvcc officially supports (would need `-allow-unsupported-compiler` or the older VS 2022 build tools); unverified.
4. ninja (pip) and possibly cmake (pip). Also an image loader and a COLMAP-to-gsplat data reader, which come with the gsplat examples requirements.

Capacity: 10 GiB with the desktop in use is enough for a small, moderate-resolution scene (tens of 1-2.5 MP images, a few hundred thousand to ~1 M Gaussians); not for city-scale training. Gate on user approval because step 3 needs a CUDA Toolkit install.

## Needs from the user

1. Decision whether to proceed with the CUDA Toolkit install (admin) and possibly VS 2022 Build Tools for gsplat, or try a prebuilt wheel path first.
2. Any lens info for the clip (drone model, FOV/crop, EXIF), to resolve the 2000 vs 2450 px focal ambiguity.
3. Whether to accept the footage as a seed for the sparse/camera test only (it is a single lateral strafe; additional passes at other angles would constrain geometry much better).

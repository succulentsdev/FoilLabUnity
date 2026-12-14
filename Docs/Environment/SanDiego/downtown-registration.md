# Downtown landmark check and training readiness

14 December 2026 · Master plan §§6.2–6.3

## Decision

Reject all three downtown camera sets for metric export or training. The roof tracks contradict the expected inland depth ordering. This supersedes the provisional preference in first-solve-report.md. No transform has been approved for Unity.

## Evidence and limits

The nine points are approximate roof picks in f_0000.png tracked through up to 18 images using pyramidal Lucas–Kanade, then triangulated from the solved cameras. Reference positions come from [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) via the project's cached [OpenFreeMap](https://openfreemap.org/) z14 building bounding boxes and render heights. Local origin is 32.709 N, 117.182 W. Approximate east/north meters use 93750 and 110900 m per degree. Heights are nominal above ground. Ground elevation, vertical datum and water level are unresolved. This is a coarse falsification test. It cannot validate 2–3 px accuracy.

The two Grande crowns set the zero line and approximate 85 m scale. Their agreement is by construction. In the first camera's horizontal plane, the refined solve puts Bayside about 10 m bayward (map about 3 m inland). One America Plaza lands about 85 m bayward (map about 177 m inland). The latter was tracked for seven views and excluded from fitting. A 262 m signed-depth discrepancy is large even allowing for roof pick offsets. Camera roll and the plane approximation limit precision. See D:/Tools/sailborne-recon/downtown01/depth-check.png.

Six candidate roof centers were used for the 7-parameter fit. The flat inland roof, One America Plaza and Pacific Gate were excluded from fitting. Pacific Gate leaves frame after two observations and is especially weak. Three unnamed candidate associations and roof heights remain uncertain. The three withheld targets are diagnostic checks, not three surveyed controls. The additional 2200 px trial was informed by skyline landmarks, so its evaluation is exploratory.

| Camera assumption | Images | Best consensus at 30 m | One America first-frame error at 1080p |
|---|---:|---:|---:|
| Refined 4977 px | 31 | 3 of 6 | 115 px |
| Fixed 3072 px | 31 | 3 of 6 | 557 px |
| Fixed 2200 px | 31 | 3 of 6 | 821 px |

Four inliers were required for this coarse check. No model met that threshold. Pixel errors above come from a fallback least-squares fit on all six anchors, reprojecting the withheld map point into the first camera. They are distinct from COLMAP's internal reprojection errors. The 2200 px run used a separate database copy, zero radial distortion, automatic initialization and a 2 degree minimum initial angle.

## Repeat locally

~~~powershell
$d = "D:/Tools/sailborne-recon"
foreach ($m in "solve/text/3","fixed/text","coarse2200/text") {
    & "$d/venv/Scripts/python.exe" Tools/VenueCapture/downtown_landmarks.py "$d/downtown01" $m
}
~~~

Each text model receives landmark_diagnostic.json. The transforms in those files are rejected. Next, recover a pass with multiple depths in view including fixed quay features, confirm source projection and stabilization, and acquire independently identifiable controls at multiple elevations. Recover metric cameras before using any city seed points. Keep held-out imagery separate and mask sky, reflections, moving objects and water per view.

The earlier Hyatt B run completed with 102/102 registered, median 0.451 px and p95 1.883 px. It has no geographic approval from this check.

## Local gsplat environment verified

Python 3.10.22, PyTorch 2.4.1+cu124, gsplat 1.5.3+pt24cu124 on RTX 3080 (10 GiB, driver 610.88). All 22 installed packages passed uv pip check. The prebuilt CUDA extension ran without a local compiler. The working environment lives outside Unity. To repeat from the checkout use the existing interpreter.

~~~powershell
$d = "D:/Tools/sailborne-recon"
& "$d/gs/Scripts/python.exe" Tools/VenueCapture/gsplat_smoke.py "$d/fixture02"
~~~

To recreate in a fresh folder with uv and the pinned Windows wheels use the following commands.

~~~powershell
$uv = "$d/train/Scripts/uv.exe"
& $uv venv --python 3.10.22 "$d/gs-copy"
& $uv pip install --python "$d/gs-copy/Scripts/python.exe" --extra-index-url https://download.pytorch.org/whl/cu124 -r Tools/VenueCapture/gsplat-win-cu124.txt
~~~

Fixture01 uses three asymmetric Gaussians, 192 x 128 pixels, two training views and one unseen central view, seed 42, Adam at 0.03 and 120 updates. Fixed exposure, direct RGB, no spherical harmonics, pruning or densification. Altering excluded pixels left gradients identical and gradients on excluded pixels were zero. Training MSE fell from 0.002908 to 0.000000736. Synthetic held-out PSNR reached 63.39 dB. Elapsed 12.27 s including setup, peak Torch allocation 8.36 MiB. These numbers have no predictive value for city quality or VRAM needs.

D:/Tools/sailborne-recon/fixture01 contains metrics.json, fixture.pt (means, wxyz rotations, linear scales, opacities and RGB), rgb.png, alpha.png and depth.png (expected depth divided by five for display). The fixture verifies differentiable rendering and optimization. A real venue still needs a calibrated image loader, per-view masks and an approved registration.

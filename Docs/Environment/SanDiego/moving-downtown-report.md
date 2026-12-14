# Moving downtown pass | 14 December 2026

## Decision

Keep downtownsandiegofrommidwaytopastdowntown.mp4 for visual reference and potential cross-pass matches. Reject all four current camera models for training, proxy projection and export. The later interval shows substantial viewpoint change, but the recovered foreground and background order is wrong. No registration matrix from this experiment should enter Unity.

## Input and split

Local source in sandiegogaussianreferences. SHA-256 9144862a0fddcd94557fa391e943406f689537836e9848cf55063a41657ee198. User supplied, rights unverified, local diagnostic only. All 681 decoded images were unique at 2560 × 1440 and 30 fps (22.7 s). The first ten seconds cover the downtown towers. The rest sweeps away toward the lower shoreline and was inspected and scored separately from the solve. Select the sharpest skyline region per ten frames, excluding 120–149 inclusive as a contiguous holdout. Verified all 27 lossless PNG hashes against decoded source pixels and checked the split. No interpolation. The mask regions are feature selection aids only. They do not segment all sky or transients.

## Measurements

| Run | Registered | Median / p95 px | Focal px | One America diagnostic error at 1080p |
|---|---:|---:|---:|---:|
| Skyline band | 27/27 | 0.823 / 2.528 | 619 | 125 px |
| Per-view pier regions | 27/27 | 0.578 / 2.227 | 478 | 118 px |
| Same matches, locked lens trial | 27/27 | 0.578 / 2.266 | 2200 | 129 px |
| Pier regions, 5.07–9.93 s, model 1 | 15/15 | 0.441 / 1.867 | 4660 | 133 px |

The locked case used a separate SQLite backup of pier/database.db with SIMPLE_RADIAL parameters [2200,1280,720,0], focal and extra parameter refinement disabled and minimum initial triangulation angle 2 degrees. This is a sensitivity check. The late run also emitted a discarded two-view model. The camera plots show ordered paths but unnaturally shallow or bowed building layouts.

Using the same approximate OpenStreetMap roof references via OpenFreeMap as [the earlier check](downtown-registration.md), all four got only three of six control points within 30 m. Four were required. The remaining three roofs were excluded from fitting. Listed pixel errors use the diagnostic six-point least-squares fallback, at the first accepted observation for One America. Unknown roof offsets, imprecise footprint heights and an unresolved vertical datum preclude survey accuracy.

The Grande towers set the approximate lateral scale and zero depth. In the 27-view pier solve One America Plaza sits about 9 m bayward instead of roughly 177 m inland. The late solve puts the pavilion roughly 248 m inland of the Grande line and One America about 68 m bayward. The pavilion estimate uses five observations and is approximate. This order contradicts the waterfront. The pier is an extra depth check, excluded from the fit.

Independent patch matching from frame 0 to 112 gives horizontal shifts of 768 px for the plaza apex and 766 px for the pavilion facade. At 224 the plaza moves 1592 px and the pavilion match becomes less reliable as the side view turns frontal. See near.jpg for crops centered on the plaza at frames 0,112,152,224. Lens projection, stabilization and camera translation cannot be separated reliably from these observations alone.

## Reproduce from the project root

~~~powershell
$d = "D:/Tools/sailborne-recon"
$py = "$d/venv/Scripts/python.exe"
$r = "$d/moving02"
& $py Tools/VenueCapture/downtown_pass.py sandiegogaussianreferences/downtownsandiegofrommidwaytopastdowntown.mp4 $r
& $py Tools/VenueCapture/downtown_pier.py $r pier
& $py Tools/VenueCapture/downtown_motion.py $r
Get-ChildItem "$r/frames" -Name | Sort-Object | Select-Object -Skip 12 | Set-Content "$r/late.txt" -Encoding ascii
& $py Tools/VenueCapture/run_colmap.py --images "$r/frames" --masks "$r/masks" --list "$r/late.txt" --run-dir "$r/late" --overlap 10 --max-features 6144
~~~

Inspect summary.json for full model IDs before rerunning moving_landmarks.py. The original D:/Tools/sailborne-recon/moving01 run uses solve/text/0, pier/text/0, locked/text and late/text/1 as its second argument, after the run root. Each diagnostic JSON is beside the corresponding text model.

## Projection fallback

Rebuilt the owned asymmetric fixture and ran bake_projection.py into moving01/fixture_bake. The manifest, water mask, occluder and camera round trip passed. Four training cameras provided 24.52% atlas coverage. The remaining 75.48% used existing colors. Two evaluation views were held out. This is a synthetic tooling result only.

Next test cross-pass ties to the sunny Hyatt pass on static buildings and quay corners, keeping cameras separate. Require agreement on independently located foreground controls before training. Prefer original uncropped footage with a known lens and sustained sideways travel if available.

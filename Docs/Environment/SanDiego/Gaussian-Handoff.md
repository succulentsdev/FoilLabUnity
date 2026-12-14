# San Diego Gaussian environment handoff

Updated 2026-12-14. This is incremental progress for the Gaussian hybrid plan; the master plan is unchanged.

## Progress

Progress [██░░░░░░░░] 5% target, M0 in progress. The inventory and coordinate-scale review are complete. M0 is not accepted until two unchanged captures pass the exposure-stability comparison.

## Checkout and preservation

- HDRP checkout: `C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp`, branch `hdrp-migration`, HEAD `c7f03c2`, ahead 2 of `origin/hdrp-migration`.
- Unity 6000.3.30f1, HDRP 17.3.0. The existing editor is connected to this checkout, open on `Assets/FoilLab/Scenes/FoilLab.unity`, idle in Edit mode.
- The working tree already contains numerous unrelated modified and untracked files (audio, water, weather, props, recovery assets, PhotoPilot, captures, patches and tests). This task has not edited those files or the Unity scene.
- Hardware observed: NVIDIA GeForce RTX 3080, 10 GiB VRAM; 5,434 MiB was in use at the inventory check. Driver 610.88. This is only a point-in-time reading.

## Inventory findings

- `TerrainQueries.S` is `0.7`; `GeoFrame.ToWeb` multiplies horizontal geographic metres by that scale exactly once. The San Diego frame is origin 32.709, -117.182 with +x bearing 202.5°, and matches `Tools/VenueBake/venues.json`.
- Thus the planned real-world 100 m–2 km range maps to about 70–1,400 Unity/world units in this venue. Continue using `GeoFrame.ToWeb` for lat/lon and `SimToUnity.Point` for the handedness conversion; do not apply 0.7 again.
- Existing San Diego content includes `Tools/VenueBake/blender_sandiego_heroes.py`, `Assets/FoilLab/Art/Venues/SanDiego/SanDiegoHeroes.fbx`, venue OSM/vector-tile caches, and prior water-view captures under `Shots/sandiego-harbor`. These are useful geometry and visual baselines, not a calibrated multi-view reconstruction.
- `Shots/PhotoPilot01` contains one Hyatt photograph and one San Diego context photograph, plus CDA trial images and prior A/B outputs. `Tools/PhotoPilot/README.md` records the Hyatt source as Bernard Gagnon, CC BY-SA 3.0, and CDA source as Ken Lund, CC BY-SA 2.0. The README says these isolated photos do not provide reconstruction coverage. No multi-view capture set or rights-cleared training set was found in the inspected project locations.
- Existing harbor shots include midday and sunset views, earlier reflection experiments, and close-up/shoreline captures. They are not a matched A/A exposure pair and have no comparison sidecar establishing identical camera and lighting state.

## Blocker and next exact action

The prescribed baseline runner, `Tools/CaptureSanDiego.ps1`, starts another Unity process against this same project. The live editor is already open, so it was not launched. Once the current editor is closed (or an approved isolated checkout is used), run from the HDRP checkout in PowerShell:

```powershell
$run = Join-Path $env:TEMP ("Sailborne-Gaussian-M0-" + (Get-Date -Format yyyyMMdd-HHmmss))
& ./Tools/CaptureSanDiego.ps1 -OutputDirectory (Join-Path $run "A1") -Sun 7
& ./Tools/CaptureSanDiego.ps1 -OutputDirectory (Join-Path $run "A2") -Sun 7
```

Compare corresponding `look0.png`–`look2.png` with a pixel-difference/contact-sheet tool. Confirm camera, sky, weather, exposure, and warmup settings from both logs before interpreting pixel differences. Retain both logs and outputs. If the difference is material, diagnose it before changing any visuals. Current capture script settings are 1920x1080, 24 warm renders, 12-second snapshots, three fixed San Diego looks, and nominal 7° sun.

## Not done yet

- No new A/A renders or pixel comparison. M0 remains in progress.
- No current moving-boat San Diego capture was made in this session.
- No real multi-view capture, camera solve, rights review, trained splat, or evidence of a production visual win.
- M1 fixture tooling has not yet been accepted. The standalone tooling and synthetic outputs are separate from the shipping scene and must remain labeled synthetic.
- No tests, player build, commit, or broad reimport was run.

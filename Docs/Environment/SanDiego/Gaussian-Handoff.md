# San Diego Gaussian environment handoff

Updated 2026-12-14. This is incremental progress for the Gaussian hybrid plan; the master plan is unchanged.

## Progress

Progress [██░░░░░░░░] 5% target, M0 in progress. Inventory and scale review are complete. An A/A pair was captured, but it fails the exposure-stability check and used the wrong displayed HDRI, so M0 is not accepted. A first synthetic tooling slice is implemented; M1 is not accepted.

## Checkout and preservation

- HDRP checkout: `C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp`, branch `hdrp-migration`, HEAD `c7f03c2`, ahead 2 of `origin/hdrp-migration`.
- Unity 6000.3.30f1, HDRP 17.3.0. The existing editor is connected to this checkout, open on `Assets/FoilLab/Scenes/FoilLab.unity`, idle in Edit mode.
- The working tree already contains numerous unrelated modified and untracked files (audio, water, weather, props, recovery assets, PhotoPilot, captures, patches and tests). This task added `Tools/VenueCapture/compare_aa.py`, updated this handoff, and changed `Assets/FoilLab/Editor/ShotTool.cs`. `Tools/VenueCapture/README.md`, `sector.schema.json`, and `venue_capture.py` were already tracked at HEAD and were exercised but not modified. `Tools/CaptureSanDiego.ps1` has no task diff. No scene file was edited or saved.
- The Unity editor is left in Edit mode on `FoilLab.unity`; the scene is clean. ShotTool's optional `FOILLAB_SHOT_KEEP_EDITOR=1` path allowed capture in the connected editor and returned to Edit mode.
- Hardware observed: NVIDIA GeForce RTX 3080, 10 GiB VRAM; 5,434 MiB was in use at the inventory check. Driver 610.88. This is only a point-in-time reading.

## Inventory findings

- `TerrainQueries.S` is `0.7`; `GeoFrame.ToWeb` multiplies horizontal geographic metres by that scale exactly once. The San Diego frame is origin 32.709, -117.182 with +x bearing 202.5°, and matches `Tools/VenueBake/venues.json`.
- Thus the planned real-world 100 m–2 km range maps to about 70–1,400 Unity/world units in this venue. Continue using `GeoFrame.ToWeb` for lat/lon and `SimToUnity.Point` for the handedness conversion; do not apply 0.7 again.
- Existing San Diego content includes `Tools/VenueBake/blender_sandiego_heroes.py`, `Assets/FoilLab/Art/Venues/SanDiego/SanDiegoHeroes.fbx`, venue OSM/vector-tile caches, and prior water-view captures under `Shots/sandiego-harbor`. These are useful geometry and visual baselines, not a calibrated multi-view reconstruction.
- `Shots/PhotoPilot01` contains one Hyatt photograph and one San Diego context photograph, plus CDA trial images and prior A/B outputs. `Tools/PhotoPilot/README.md` records the Hyatt source as Bernard Gagnon, CC BY-SA 3.0, and CDA source as Ken Lund, CC BY-SA 2.0. The README says these isolated photos do not provide reconstruction coverage. No multi-view capture set or rights-cleared training set was found in the inspected project locations.
- Existing harbor shots include midday and sunset views, earlier reflection experiments, and close-up/shoreline captures. They are not a matched A/A exposure pair.

## Implemented

- Existing `Tools/VenueCapture/venue_capture.py` generates a deterministic owned synthetic fixture and validates sector manifests; `sector.schema.json` describes its initial manifest contract. I added `compare_aa.py` to check matched ShotTool metadata and report image differences.
- Synthetic fixture generated at `%TEMP%\Sailborne-VenueFixture-20261214`: six 960x540 images (4 train, 2 held out), six water/dynamic exclusion masks, 54 stable surface IDs, hashed source ledger, and synthetic sector manifest. Projection round-trip error is below 0.00001 m; fixture ray check found the occluding block 56.57 m in front of the recessed test wall. These are tooling diagnostics only, not San Diego data.
- ShotTool now resets capture state when reused, supports `FOILLAB_SHOT_KEEP_EDITOR=1`, and writes JSON sidecars with image size, camera pose/matrices/FOV, venue, profile, sky preset, sun, water values, and warm-render count.

## A/A attempt and result

Output folders are under `%TEMP%\Sailborne-Gaussian-M0-20261214\A1` and `A2`; report: `night-diagnostic-aa.json`. Each contains `shot_0_12s.png`, `look0.png`–`look2.png`, sidecars, and image files. Both runs matched on metadata, camera matrices and FOV (50°), profile `Coastal_SanDiego`, actual sun 6.922°, 1920x1080, and 24 warm renders. Both actually displayed the `Night` HDRI, despite the low sun setting. The skyline/background visibly show the neon night environment, so this is not an accepted sunset baseline.

Measured A/A luma drift (A2 vs A1):

| View | RGB MAE | RGB p95 | Pixels with any channel delta >8 | Luma drift | EV drift |
|---|---:|---:|---:|---:|---:|
| look0 | 18.851 | 103 | 49.58% | -1.456 | -0.1387 |
| look1 | 17.838 | 66 | 84.43% | -3.446 | -0.3281 |
| look2 | 13.392 | 43 | 69.25% | +3.511 | +0.2198 |

Conclusion: the current auto-exposure procedure is too variable for a reliable baseline, and selecting the sky by sun angle alone leaves the Night HDRI active. `compare_aa.py` deliberately reports values without inventing a pass threshold. A follow-up should select `Golden hour` by preset name, set a fixed exposure based on its authored EV100 (approximately 9.83), record the actual sky in sidecars, and recapture two runs. The two A/A runs above remain diagnostic evidence only.

## Exact next action for the next agent

1. Finish a name-based `FOILLAB_SHOT_SKY` setting in `ShotTool` (do not use hardcoded preset indices) and a fixed-EV override controlled by `FOILLAB_SHOT_FIXED_EV100`. Ensure both are recorded in the sidecar, compile in the already-open Unity editor, and check the actual background and `HdriSkyManager.Shown`.
2. Reuse the connected editor with `FOILLAB_SHOT_KEEP_EDITOR=1`; choose the `Golden hour` preset, nominal sun 7°, fixed EV100 near 9.83, 1920x1080, and 24 warm renders. Capture A1/A2 into fresh unique folders and compare with `Tools/VenueCapture/compare_aa.py`.
3. Recheck the logs, camera/lighting sidecars, visible sky and measured drift. Only then decide whether M0 passes; retain the current Night pair and its report.
4. Continue M1 after M0: exercise manifest rejection cases, verify UV projection and true occlusion rejection against the fixture, then design production fallback integration. Do not treat generated imagery as a real splat.

```powershell
$fixture = Join-Path $env:TEMP 'Sailborne-VenueFixture-20261214'
python Tools/VenueCapture/venue_capture.py fixture --output $fixture
python Tools/VenueCapture/venue_capture.py validate --manifest (Join-Path $fixture 'sector.json')
```

## Not done yet

- No current moving-boat San Diego capture was made in this session.
- No real multi-view capture, camera solve, rights review, trained splat, or evidence of a production visual win.
- M1 remains partial: the existing manifest validator and synthetic scene checks pass, but UV projection/bake, camera solve, confidence rejection through a raster depth buffer, and Unity fallback swapping remain to be implemented.
- The Night A/A pair fails exposure stability. Do not use it as the visual baseline for B/C/D.
- No player build, commit, or broad reimport was run. Unity compiled ShotTool successfully; no console errors were found after capture.

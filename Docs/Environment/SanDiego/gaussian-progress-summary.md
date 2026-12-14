# San Diego harbor reconstruction and Unity handoff

14 December 2026

## Current direction

Build a cinematic skyline from a sailing camera, one landmark at a time. Keep the existing OSM and authored meshes for placement and scale. Use the footage to refine silhouettes, then compare projected photography and Gaussian appearance on individual surfaces. The first Hyatt mesh pass is installed. The first real training experiment was on Grande South. No citywide solve or Hyatt splat has been validated.

## Completed work

1. Established the reference inventory, coverage map, camera manifest, fallback design and LOD budget. Early captures had exposure and sky problems. Two subsequent [baseline runs](baseline-A-report.md) matched metadata on all 15 reachable views. The [repeatability thresholds](aa-acceptance.md) remain proposals.
2. Installed COLMAP 4.2.1 and set up local frame selection, masking, camera comparisons and path checks. Both curated [sunny reconstructions](first-solve-report.md) registered 34/34 frames with median errors below 0.41 px. The tracks had limited vertical coverage.
3. Checked the [downtown excerpt](downtown-registration.md) and [moving pass](moving-downtown-report.md) against landmark depth order. Rejected the resulting cameras for export and training. In [joint trials](joint-registration.md), learned matching linked six sunny and six closer views with 368 shared tracks. Independent geographic validation remains open. No reliable four-clip connection emerged.
4. Set up gsplat locally and trained 4,212 Gaussians on a 12 × 39 m west facade panel of [Grande South](grande-pilot.md) using the aerial solve with 27 registered cameras. On three held-out masks, direct projection scored 40.00 dB PSNR, live splats 38.07 and the splat bake 34.54. This small test favors projection as the first comparison for Hyatt. The exported textures lack fine detail and are experimental.
5. Refined the [Hyatt towers](hyatt-harbor-pass.md) using the closer, sunny and two newest waterfront videos. Changed only the two Hyatt landmark records, preserving anchors and OSM exclusions. Authored separate crowns, recessed glazing, stone divisions, window shade variation and podium trim. Updated the Blender generator, runtime bytes and FBX. No video textures or splat renderer were added to Unity.
6. Reviewed four matched harbor views at two lighting settings. Both Unity landmark test methods passed. The full bake uses 30,737 of 40,000 triangles, including 22,858 for Hyatt. No standalone performance result yet. Capture settings were restored. Unity showed unsaved scene changes after capture, left untouched.

## Next work in order

1. Review the [local comparison](file:///D:/Tools/sailborne-recon/hyatt/compare.html) at 500 m west and 250 m marina. Prioritize the Harbor Tower end wall and waterfront podium. Check unsaved scene changes before further capture work.
2. Select a visible Hyatt facade in the sunny and closer footage. Reserve fresh views for evaluation. Check roof corners, floor lines and parallax against independent controls. Mask foreground objects and reject inconsistent views. Retain existing materials where coverage is weak.
3. Compare the current material, corrected direct projection and a small gsplat bake on the same panel. Check alignment, baked shadows, repeated reflections and shimmer in motion. Use the simplest approach that improves the sailing view. Confirm source rights before distributing footage-derived assets.
4. Repeat daylight and golden-hour captures, check night lighting and profile a standalone build. Only 9,263 triangles remain in the current landmark budget. Prefer material detail and distance-based simplification before expanding geometry.
5. Apply the validated workflow to Marriott Marquis next, then prioritize remaining landmarks by visibility from the harbor.

## Local files

- Master plan in the Sailborne Sailing Unity Sailing Sim workspace, Sailborne-Gaussian-Hybrid-Master-Plan.md
- Unity project at C:/Users/Grant/Desktop/FoilLabUnity/FoilLab-hdrp
- Reconstruction tools and experiments at D:/Tools/sailborne-recon
- Hyatt captures, verification script and originals at D:/Tools/sailborne-recon/hyatt
- See the Hyatt report for rebuild commands and installed asset paths.

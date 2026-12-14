# Sailborne | Gaussian splatting hybrid environment master plan

Prepared for Grant and the next implementation agent · 14 December 2026 · v1

## Paste this into Claude with this file

> Read this entire plan and the live project's AGENTS.md. Work in the HDRP checkout identified below. Implement the next unfinished milestone, starting with M0 and the San Diego vertical slice. Use Gaussian splatting in the reconstruction and bake pipeline. Keep the current map, sailing simulation and water as the baseline. The acceptance view is a moving boat approximately 100 m to 2 km from land. Produce matched evidence, report progress with a meter at each milestone, preserve other work, and update the handoff at the end of each session. If real multi-view imagery is missing, build and test the tools with an owned synthetic scene, continue the independent work, and tell me exactly what real capture is missing. Label synthetic results. Do not claim a real splat or a visual win without evidence. Do not purchase, publish or upload private material without permission.

## 1. What to build

A player should recognize the venue from the water, see buildings move against one another as the boat sails, and see the same shoreline lighting reflected in the waves. Spend the detail budget on silhouettes, depth relationships, vegetation, glass, harbor lights and the narrow band where land meets water. Interiors, street exploration, individual distant leaves and modeled window frames are out of scope. Preserve existing usable geometry on close approaches. Never turn an LOD threshold into a sailing boundary.

**Decision** — Build a geographically aligned Gaussian reconstruction per small shoreline sector. Use it as an offline view generator, reference and gap-filling aid. Ship a relightable textured mesh by default. Evaluate live splats as a separate optional quality mode for exceptional sectors. This is a hybrid even when the player build contains zero Gaussians. The goal is a convincing sail past the shore at a stable frame rate. Decide between representations using a controlled comparison.

~~~text
Overlapping images + lens data + map control points
              ↓
Masks → camera calibration and poses → sparse reconstruction
                 ├─→ aligned source cameras → direct photo bake B
                 ├─→ trained Gaussian scene → held-out view checks
                 │           ├─→ confidence-weighted virtual views → hybrid bake C
                 │           └─→ optional live splat experiment D
                 └─→ optional dense geometry → correct selected proxy errors
Existing terrain, footprints, Blender heroes and shoreline → common proxy mesh
              ↓
UVs + base color + glass/material masks + emissions + LODs
              ↓
Unity HDRP → main camera + reflection proxy → moving-boat validation
~~~

Keep the source photographs. A conventional Gaussian scene represents appearance seen from different directions under the captured lighting. A splat file is neither a UV texture nor a reliable source of clean material properties. Direct photographs usually have the best supported detail. Virtual views can blend observations and reduce seams within captured coverage. They cannot supply accurate hidden façades, infer exact unlit color or turn a noon capture into night. Use conventional materials wherever confidence is poor.

## 2. Current state and project map

Local Windows checkout: `C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp`. The parent is another checkout. The conversation workspace is separate. Baseline observed on branch `hdrp-migration`, HEAD `c7f03c2`, with extensive local edits. Unity 6000.3.30f1, HDRP 17.3.0. Recheck versions and local changes before editing. Never infer that every change in the working tree belongs to this task.

~~~powershell
Set-Location -LiteralPath 'C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp'
Get-Content AGENTS.md
git rev-parse --show-toplevel
git status --short --branch
git worktree list
Get-Content ProjectSettings/ProjectVersion.txt
Get-Content Packages/manifest.json
Get-Process Unity -ErrorAction SilentlyContinue
~~~

Inspect scoped diffs and untracked assets. Coordinate with the existing editor before launching another instance on this project. Keep source imagery and training caches outside Assets. Use unique capture folders. Preserve existing scene, GUIDs, unrelated modifications and project settings. Avoid bulk reimports and commits unless requested. Follow AGENTS.md for project-specific testing.

**Completed before this plan** — A small façade trial used individual photographs of the Manchester Grand Hyatt and Coeur d'Alene Resort. Wall patches were rectified, repeated, masked for glass and applied to cloned materials. No local venue splat was trained or imported. No production scene change. No validation of terrain, live splat rendering, continuous travel or convincing night. The previous 100% meter applied only to the façade trial.

- Read `Tools/PhotoPilot/README.md`, `bake.py`, `PhotoPilot.cs`, `Run.ps1`, `compare.py` and `check.py` in that folder. The installer patches ShotTool in a disposable copy only. Check compatibility before reuse. Avoid material-name matching in production.
- Inspect `Shots/PhotoPilot01/hdri/sandiego.png` and `Shots/PhotoPilot01/hdri/cda.png`. Three poses × three skies × two venues produced 18 pairs. Use golden hour first. Daylight exposure drift invalidates brightness comparisons. Both batch logs reported a Unity SearchDatabase indexing exception. Check fresh logs.
- The resort window pattern improved most. Dark generic blocks still dominate San Diego. Zero extra draw calls in that trial says nothing about splat cost. Editor medians changed from 35.1 to 46.0 ms in San Diego and 45.6 to 43.0 ms at CDA. These are noisy editor measurements.
- Existing photo credits and derivative terms are in the pilot README and JSON. Do not assume those images are a sufficient training set. An earlier disposable copy at `D:\SailbornePhotoTest-1214a`, if present, has a patched capture harness. Keep it separate from the source checkout.

**Where to inspect** — Paths below are relative to `Assets/FoilLab` unless indicated.

| Area | Existing files | Integration intent |
|---|---|---|
| Scene and setup | Scenes/FoilLab.unity, Editor/ShotTool.cs, Runtime/Presentation/FoilLabMenu.cs | Venue content is assembled at runtime. Verify the actual profile and lake ID. |
| Coordinates | Runtime/Landmarks/GeoFrame.cs, Runtime/Presentation/TerrainQueries.cs, SimToUnity.cs in Presentation | Apply geographic scale and handedness once. |
| San Diego | Runtime/Landmarks/VenueHeroes.cs, VenueSkyline.cs, CityFacades.cs, SanDiegoWaterfront.cs, VenueProps.cs | Correct silhouette and apply per-building materials before combining geometry. |
| Lake | Runtime/Landmarks/CdaProps.cs, CdaCity.cs, CdaBakeFilter.cs | Preserve resort window groups, terrain filters, tree exclusions and marina clearances. |
| Ground | Runtime/Presentation/TerrainGroundView.cs, Shaders/TerrainGround.shader | Preserve DEM, coast, wave contact and gameplay heights. |
| Materials | Shaders/Terrain.shader, Runtime/Landmarks/CityFacadeLibrary.cs | Existing façade sampling uses repeating world-space coordinates. Unique projections require per-vertex UVs or an explicit separate material path. |
| Sky | Runtime/Presentation/Weather/SkyWeatherController.cs, HdriSkyManager.cs, Resources/FoilLabHdriSky.asset | Record both simulation clock and actual displayed sky. |
| Water | Runtime/Presentation/PlanarAndRefraction.cs, WaterUniformDriver.cs, Shaders/WaterRealistic.shader | Inspect active shader keywords and camera masks. Keep the mirror working. |
| DCC and bake at project root | Tools/VenueBake/blender_sandiego_heroes.py, blender_cda_resort.py, bake_venue_ground.py | Reuse generated coordinates, building IDs and terrain products. Preserve existing binary readers. |

## 3. Define the view before choosing triangle counts

Interpret Grant's 100 m–2 km as real geographic horizontal distance to the relevant shore or landmark. Also log Unity camera-to-bounds distance, actual camera FOV, display resolution and zoom. TerrainQueries.S is 0.7. GeoFrame.ToWeb applies map scale. SimToUnity.Point maps (x,y,z) to (x,y,−z). Do not multiply a second time. Verify vertical units on each importer separately. Check a surveyed footprint and known building height. Distinguish coast distance from distance to the building behind it.

| Real distance | Approx. horizontal Unity units | Primary representation | What should read |
|---|---:|---|---|
| Below 100 m | below 70 | Existing near meshes with local upgrades | No holes or abrupt disappearance if a boat gets closer |
| 100–250 m | 70–175 | Actual outer shell, roof profile, waterfront props, unique projected wall textures, instanced trees | Seawall, piers, windows, setbacks, balconies that break the silhouette |
| 250–700 m | 175–490 | Simplified shells, grouped canopy, material masks, fewer small props | Building separation, roof steps, tree masses, dock rhythm |
| 700–1,200 m | 490–840 | Block meshes at real depths, landmark silhouettes, terrain and coarse canopy | Glass and stone contrast, city depth, forest edge |
| 1,200–2,000 m | 840–1,400 | Low-poly districts, ridgeline meshes, selective depth-separated cards | Recognizable skyline, gaps, ridges, atmospheric falloff |
| Beyond 2 km | above 1,400 | Low-cost terrain and distant masses retained to horizon | No exposed map edge or skyline glued to camera |

These are starting bands. Choose LOD per object using bounds and projected error. A tower 2 km away can still need geometry. A pier piling at 300 m might vanish. Switch on the nearest visible part of large tiles. Start with 10–15% hysteresis, then adjust during slow pans and fast tacks. Never swap the entire shore at once.

**Pixel rule** — Approximate projected height in pixels = image height × object height / (2 × forward depth × tan(vertical FOV / 2)). Use consistent units and convert degrees to radians. At 1080p, 60° vertical FOV, a 3 m floor projects to about 28, 11, 5.6, 2.8 and 1.4 pixels at 100, 250, 500, 1,000 and 2,000 m. A 100 m tower is still about 47 pixels tall at 2 km. Recompute for 4K and tight camera views. Spend geometry on visible silhouette changes of roughly 1–2 pixels or more. Filter finer details into mipmaps. Do not make railings sparkle to demonstrate detail.

Size texture islands from the largest projected wall on the test routes. Example: a 100 m wall facing the camera at 100 m occupies about 935 pixels across at the reference FOV. Start near 1,024–2,048 texels across the wall if the source supports it. Share atlas pages among distant buildings. Avoid a separate 4K map per office block.

## 4. First two vertical slices

**San Diego first — one Embarcadero sector.** Center the test on both Hyatt towers, the low podium, a short seawall and marina strip, adjacent mid-rises and a deeper block visible between them. Include a sliver of the Marriott for a curved-glass stress test. Start with roughly 400–600 m of frontage. Choose exact boundaries along roads, courtyards or depth breaks. Exclude moving boats and open water from the reconstruction. Preserve real gaps to the sky. Keep the pier and waterline mesh independent.

**Coeur d'Alene second — resort plus one forested shoreline.** Use the resort, adjoining low buildings, boardwalk and nearby trees as one cell. Add a separate 300–600 m forested stretch with a visible ridge behind it. The resort tests projecting a distinctive building. The wooded sector tests the natural environment pipeline. Reporting success on the tower alone does not cover the lake.

**Seed camera poses from the old pilot** — Each tuple is latitude, longitude, camera height, target latitude, target longitude, target height in the ShotTool convention. These are framing references. Measure distance and check water clearance before treating them as range tests.

~~~text
sandiego
32.704,-117.175,3,32.71,-117.165,32
32.705,-117.172,3,32.71,-117.165,32
32.706,-117.169,3,32.71,-117.165,32

cda
47.667,-116.788,3,47.671,-116.7848,15
47.668,-116.785,3,47.671,-116.7848,15
47.669,-116.782,3,47.671,-116.7848,15
~~~

Build additional on-water positions at approximately 100, 250, 500, 1,000 and 2,000 m where geography allows. Sample both approach directions, lateral travel, and the widest camera angle a player can realistically reach. Mark unreachable samples explicitly. The minimum quality view is deck height. Include actual chase-camera height and any supported zoom. Do not derive camera position from a screenshot alone.

## 5. Acquisition and source control

### Make a coverage map first

1. Export the playable water mask, camera routes, landmark footprints, terrain, major vegetation and current geometry bounds to a local metric map. Plot sightlines from the actual playable corridor. Divide shore by visibility and natural boundaries. Start with 250–500 m source cells and about 15% overlap for alignment. Keep one owner for each final object.
2. Inventory Grant's existing Blender sources, `../ArtSource`, project imagery and recorded passes. Separate survey control, reconstruction input, material reference and validation-only photos. Do not assume personal photos, map tiles or downloaded models are approved for distribution.
3. For each input record creator, provider, stable ID or URL, source filename, checksum, date, location, optical data, acquisition conditions, usage rights for training and game distribution, attribution, derivative obligations and review status. Keep uncertain assets out of shipping output. Review tools, model weights, datasets and imagery separately. Do not scrape map services. Use appropriately licensed DEM, orthophotos and building data; preserve applicable attribution.
4. Prefer an owned or commissioned boat capture. Aerial photos help roofs, terrain and control if available and permitted. They rarely see the same walls as a deck camera. A single panorama or isolated camera rotation does not provide translation for reconstruction.

### Capture brief to give a photographer

- For each cell, photograph from a moving position along the visible waterfront, with a second pass offset in distance and oblique looks from both ends. Capture near and mid-range where available and a few wider context frames. Do not require travel to positions that are unavailable or outside permitted access.
- Favor consistent, bright overcast light for base materials. Capture sunset and evening separately for reference and emission patterns. Avoid training on different times of day or seasons in one unconditioned model. Prefer low wind for trees. Note water level, haze and construction changes.
- Use a fixed optical focal length per sequence, locked focus, exposure and white balance where practical. Preserve original files, metadata, timestamps and GPS. Avoid digital zoom, portrait blur, aggressive stabilization crops, watermarks, clipped whites, heavy compression and motion blur. Still images or high-quality video with sharp extracted frames can work.
- Start around 75–85% overlap between adjacent views with distinct camera positions. A first planning estimate is 100–300 useful frames for a compact urban section. Adjust to actual coverage. Dense video duplicates from the same position add little. For distant skyline depth, use a wider lateral baseline than for a nearby wall.
- Ask for full height coverage including roof edges, lower podiums, contact with shore, side walls, gaps between buildings and margin beyond both ends. Get enough observations that a fixed feature is sharp in at least three meaningfully separated views. Aim for more on important walls.
- Before leaving the venue, check an image contact sheet and run a small pose solve if possible. Identify missing side walls and return views. Record a separate continuous sailing pass for evaluation. Reserve roughly 15–20% as contiguous unseen stretches or a separate route, not every tenth near-duplicate frame. Never use held-out images for baking, training or tuning.
- Remove or mask people, faces, license plates, boats underway, water including reflections, wake, sky, foreground boat hardware, moving flags, propellers, swaying foliage, temporary cranes if inappropriate and strong changing highlights. Treat thin masts and rails as geometry. Keep separate masks for pose solving, splat training and baking. Verify whether each tool uses white for valid or invalid pixels.

### If acquisition is blocked

Continue with an owned synthetic fixture made from existing geometry and a deliberately asymmetric test pattern. Render known clean training and withheld views with logged camera matrices. Include a wall partly obscured by another building, a roof, branching trees, a reflective wall and a water plane excluded by a mask. Exercise alignment, UV projection, confidence rejection, mirrored-camera rendering and streaming. This validates tooling only. Keep real-world milestone status open and produce a missing-coverage map with requested directions, distance bands and rights requirements.

## 6. Reconstruction and geographic registration

Proposed starting stack: [COLMAP tutorial](https://colmap.github.io/tutorial.html) for structure from motion, [gsplat](https://github.com/nerfstudio-project/gsplat) and its [documentation](https://docs.gsplat.studio/main/) for a candidate training implementation, Blender for proxy correction and UV work, Python for reproducible bakes. Pin exact tested revisions, compatible GPU drivers, CUDA and dependencies in an isolated environment. Verify actual CLI flags from those versions. Never install training dependencies into the Unity project. If the available GPU cannot train, complete the direct projection and fixture tests while identifying the compute gap. Do not transfer private captures to a hosted service without permission.

### 6.1 Recover cameras

1. Ingest originals read-only. Normalize image orientation and color profiles, preserve camera metadata, hash and deduplicate. Score blur, clipping and coverage, then inspect the rejection list. Keep camera groups separate for differing lenses and crops.
2. Extract and match features on static, textured surfaces. Start with sequential matching for ordered passes and explicit links between passes. For smaller unordered sets compare exhaustive matching. Check repeated windows for false matches. Run sparse mapping, refine intrinsics and poses, inspect outliers, triangulation and bundle adjustment. Use stable corners at different depths. Do not use water or specular reflections as tie points.
3. Export a consistent camera set with image dimensions, intrinsics, principal point, distortion model, extrinsics and image ID. Either work in original distorted coordinates with the proper lens model or undistort images, masks and intrinsics together. Confirm image origin and pixel-center convention with a marked checkerboard.
4. Plot camera paths. Inspect disconnected components, flipped solutions, weak baselines, skewed horizon and implausible focal lengths. Initial diagnostics: aim for at least 90% of curated training cameras registered, median reprojection error near or below 1 pixel and 95th percentile within roughly 3 pixels at solve resolution. Report actual results. Reject a visually wrong reconstruction even with low residuals.

### 6.2 Align to the real world once

- Choose 8–15 widely separated, stable control points across each initial sector, including depth and elevation variation. Good candidates include fixed quay corners, distinct building corners, roof peaks and pier bases. Avoid floating structures as vertical anchors. Hold back at least three independent landmarks for verification. Satellite or GPS positions are only as precise as their sources.
- Declare coordinate reference, units, height datum and water level. Work in local east/north/up meters near the sector origin. Fit a robust seven-parameter similarity transform from reconstruction space into local metric space. Document scale, rotation, translation, outliers and residuals. A common camera convention uses world-to-camera coordinates x = R X + t; camera center is −Rᵀt. Verify with known points before converting.
- Keep the reconstruction physically scaled offline. Convert to the venue frame at export using the same basis as GeoFrame and existing importers. Apply handedness conversion exactly once, including winding and normals. For live splats also transform Gaussian covariance, orientation and view directions correctly; rotating positions alone can break anisotropic shapes and directional color. A reflected basis requires explicit handling.
- Prefer transforming camera rays into reconstruction space during offline baking to avoid reorienting trained directional coefficients. Save both forward and inverse transforms. Check a round trip, north direction, scale bar, waterline, tower order, near/far parallax and independent controls in Unity. Never vertically stretch an entire reconstruction to hide a datum error.
- Initial screen-space gate: controlled reference landmarks within about 2–3 pixels at 1080p at matched camera poses where source accuracy permits. Example: at 100 m a 1 m alignment error can be about 9 pixels. If the near view fails, correct the local proxy or use a seam buffer rather than pretending a single geographic tolerance works everywhere. Report residuals in meters and pixels.

### 6.3 Train and evaluate the Gaussian scene

- Seed a small static scene from aligned sparse points and training cameras. Use a trainer that actually honors masks, or implement loss masking and test it. A black replacement for the sky is still training data if the loss is not masked. Use a bounded region with overlap. Start with moderate image resolution. Increase only where held-out detail warrants it.
- Record random seed, loss settings, coordinate normalization, exposure handling, spherical harmonics degree, densification and pruning schedule, checkpoint, peak memory, time, point count and validation crops. Start with a lower directional degree and compare higher degrees on glass. Avoid letting angular color memorize glare or hide bad geometry.
- Render withheld views and short interpolated paths at deck height. Review a lateral sweep for floaters, stretched ellipses, duplicate roofs, translucent edges, shimmer, missing faces and holes. Inspect RGB, accumulated alpha and depth. Reject unsupported rays. Expected splat depth can average multiple surfaces; use proxy visibility and multi-view agreement before trusting it.
- Test masked PSNR/SSIM or another documented metric on static surfaces under comparable lighting. Report masks and camera calibration. Also inspect silhouettes, temporal stability and glass by eye. Metrics measured on the training views are diagnostic only. If held-out data is used to choose a model, reserve an additional untouched final pass.
- Save an interchange sample and verify that the chosen renderer interprets opacity, log scale, rotation ordering, SH layout, color space and coordinate axes correctly. An ordinary point-cloud PLY lacks the complete Gaussian attributes. Use a small asymmetric calibration asset before exporting a city.

## 7. Produce the shippable hybrid

### 7.1 Correct the proxy before adding detail

Keep the existing hard Blender map as the geographic scaffold. Compare proxy depth and silhouette to aligned cameras. Correct missing setbacks, roof crowns, curved faces, gaps, waterfront podiums, shoreline heights and dominant tree envelopes. Add only geometry needed for different angles, occlusion, shadow or reflection. Use optional dense multi-view stereo selectively. Never replace the gameplay terrain with a rough mesh extracted from translucent splats.

Give each building and wall a persistent ID. Split occluding planes, glass banks, roofs, ledges and material boundaries. Create unique non-overlapping UV islands for photographed surfaces, conventional tiled UVs for reusable materials and a fallback for unseen sides. Keep a stable transform and seam convention across LODs. Verify which UV channels survive the existing mesh builder, packing, runtime combination and depth passes before choosing a channel. Avoid overwriting vertex colors that encode unrelated behavior.

### 7.2 Bake B first, then C against the same mesh

**B — Direct projection baseline.** Rasterize each source camera against the complete proxy, including intervening buildings. Save depth, visible surface ID and valid mask. For each atlas texel recover its world point and normal. Project into eligible calibrated images. Reject points behind the camera, outside the crop, masked, back-facing, excessively grazing or hidden in that view. Compare linear depths in consistent units using a tolerance derived from local reconstruction uncertainty. Erode unreliable silhouette borders.

**C — Splat-assisted bake.** Render calibrated virtual views between good source cameras, especially where a wall meets a seam. Keep virtual cameras inside supported capture coverage. Generate validity, alpha, depth and agreement information. Reapply the same proxy occlusion test. Prefer sharp direct evidence where available. Add virtual samples only if they reduce a measured seam, improve angle coverage or give more consistent color. Never treat repeated renders of one model as independent photographs.

~~~text
for each visible atlas texel X:
    gather real observations passing mask, depth and backface tests
    rank by incidence, source pixels per meter, sharpness and consistency
    group near-duplicates and reject occluders or bright outliers
    choose a dominant source per coherent wall patch
    blend nearby valid samples in linear color along stable seams
    if coverage is weak, test supported virtual observations from the splat
    if agreement still fails, use the existing material
    write color, confidence, observation provenance and diagnostic flags
~~~

Use linearized images and solve modest per-image gain/white-balance corrections on overlapping diffuse regions. Prefer coherent source patches over indiscriminately averaging repeated windows. Keep material boundaries sharp. Use seam optimization or multiband blending on broad low-frequency transitions. Dilate valid island borders and provide mip-safe gutters. Start with 8–16 pixels at a 2K page and inspect all mips. Test compression and anisotropic filtering in the player. Keep uncertainty and source IDs available offline for inspection.

### 7.3 Recover materials and lighting

| Surface | Bake | Keep dynamic |
|---|---|---|
| Concrete, brick, roof | Neutralized diffuse detail, restrained weathering | Sun, sky fill, cast shadows, fog |
| Glass | Pane layout, mullions, blind variation, tint and roughness mask | Reflected sky, Fresnel response, daylight glints |
| Window lights | Stable window IDs, emission eligibility, room groups | Dusk ramp, deterministic occupancy, color temperature |
| Trees | Regional hue, crown density, forest coverage | Camera-facing LOD choice, restrained motion and shading |
| Waterline | Quay, riprap, stain bands and bank material | Waves, wakes, water level and reflected image |

Separate broad captured shading from surface texture using multiple observations, material segmentation and a low-frequency illumination estimate. Keep a neutral reference patch. Avoid aggressive division in deep shadow. A single photograph cannot yield exact intrinsic albedo. Replace strong captured sky reflections and obvious baked highlights with a glass shader. Do not double-apply ambient occlusion or paint permanent orange sunlight, haze, shadow directions or water into the albedo.

Start with sRGB base color and a linear mask for glass, roughness or smoothness, AO and optional emission eligibility. Check actual shader packing. The pilot shader uses blue for glass, alpha for smoothness, green for AO and red for metal. Do not reinterpret it as a generic HDRP mask. Use flat or authored normals where supported. Use stable facade-space window IDs so lights do not swim with the camera. Vary by room and floor, not pure pixel noise. Ensure sky highlights, stone brightness, lighting and haze agree in both cameras.

## 8. Venue recipes

### City and harbor

1. Start with the skyline outline as a black cutout over a real reference. Match tower separation, roof shapes, relative sizes, waterfront gaps and mid-rise density before texturing. Check a second side angle so the silhouette survives lateral travel.
2. Keep Hyatt crown geometry, stepped podium and Marriott curvature. Assign masks to specific wall groups. Avoid repeating the Hyatt pattern across unrelated buildings sharing an existing material. Build the secondary city from block meshes with approximate real footprints, roof steps, a small library of regional walls and selected unique projections.
3. Add a thin continuous foreground band of seawall, retaining walls, quay shadows, piers, small trees, awnings and dock lights. Keep marina slips, mast clusters and moving boats separate. Use instancing and stable LOD. Preserve the harbor entrance and visually readable navigation gaps.
4. Use muted local color variety, lit glass and sky fill to distinguish shaded buildings. Compare to a neutral gray test wall before brightening the entire scene. Test silhouette against bright sky in both view directions. No geographic skyline, mountains or water horizon from an unrelated HDRI should appear behind the mapped city.
5. At longer range simplify façades before losing tower silhouettes. Retain near, middle and far block groups at separate physical depths. A photo card is acceptable only if a full route test shows negligible sliding and no disocclusion failure. For a quick parallax estimate, pixel error ≈ focal length in pixels × lateral travel × |1/Z₁ − 1/Z₂| using consistent units. At 935 px focal length, 100 m of travel and depths of 1,000 and 1,200 m, flattening them together introduces about 16 px of error. Preserve the depth split.

### Coeur d'Alene and other wooded lakes

1. Use the existing DEM as the ground reference. Match the main ridge silhouette and a nearer tree-lined ridge independently. Correct real terrain gaps without changing buoyancy or navigable water. Align elevations to the lake's reference surface. Treat seasonal lake level differences as an explicit offset in the art source.
2. Use an appropriately licensed orthophoto for macro color and land-cover classification. Identify forest, exposed rock, clearings, fields, developed lots, beach and water. Remove imagery of water and shore shadows before blending. Use oblique views for steep banks; straight-down imagery stretches on cliffs.
3. Keep trunks and individual regional conifers near shore, grouped crown meshes farther inland, then slope-aware canopy surfaces with a broken silhouette against the sky. Use stable seeded placement and real clearings. Vary height, species mix, density and hue by patch. Preserve existing exclusion masks, beaches, roads, docks, houses and resort grounds. Avoid drawing a second forest over baked trees.
4. Use splats for static rocky banks, prominent houses, resort details and canopy color reference. Moving leaves and branches often reconstruct poorly. Prefer a conventional tree line if the splat flickers. Do not freeze reflections of trees into the lake or shadows beneath trees into every season.
5. Add visual depth with several physically separated ridge meshes. Let scene fog attenuate distance. Remove any duplicated haze baked into photos. Keep the tree line continuous when the boat rolls. Far forest cards need conservative alpha coverage, mip tests and mirrored-camera checks.
6. For a new venue repeat the data contract and change the geographic frame, DEM, species, waterfront materials, hero list, color samples, camera corridors and style profile. Do not reuse San Diego's glass, palms or coastal atmospheric tuning globally.

## 9. Unity integration and optional live splats

### Default baked mode

Create an opt-in venue-scoped replacement keyed by stable surface or chunk IDs. Proposed debug choices: A existing, B direct projection, C hybrid baked, D live splats. Keep A as the fallback until a venue passes. B and C use identical geometry, masks, exposure and render settings so the effect of splat assistance is measurable. If the proxy itself changes, add an A1 proxy-only control.

- Generate a compact manifest per sector with local bounds, owner ID, content version, source hashes, transform, dependency list, LODs, texture pages, reflection proxy and fallback. Load through the existing venue lifecycle after confirming how scene loads and releases work. Start with a single static sector. Add streaming only if measured residency or loading needs it.
- Assign unique atlas coordinates before runtime mesh merging. Preserve batchability using shared materials, texture arrays or atlas pages as appropriate. Never clone a material per building or per frame. Keep roofs and walls distinct. Hide original surfaces only after replacement data is valid and ready. On failure, retain the existing renderer. No overlapping shells, z-fighting or duplicate shadows.
- Group sectors by visibility, prefetch adjacent sectors using position and travel direction, keep recently used cells resident during tacks and budget uploads per frame. Use culling bounds expanded for tree motion. Release buffers, render textures, meshes and temporary materials on venue change. Test reloads and both directions through a seam.
- Share one representation decision between the main and reflection passes for a frame. Retain simplified but geographically faithful reflection geometry. The water must see roofline, window brightness, tree line and contact edge at the right coordinates. Avoid rendering a duplicate proxy in the main camera.
- Preserve sailing physics, race geometry, shore collision, input, vessel state, FFT timing, exposure metering, water displacement and existing non-target venues. Investigate baseline issues separately. Do not tune wave distortion to hide a bad projection.

### D — Live Gaussian experiment, isolated

Start with the [UnityGaussianSplatting repository](https://github.com/aras-p/UnityGaussianSplatting) and its HDRP example. It is a renderer for prepared assets. Clone or pin a reviewed revision in an isolated test project. Confirm the upstream example on the actual graphics API, then import a small owned calibration scene, then the San Diego sector. Do not assume an example targeting Unity 6 works without changes in this project's exact HDRP and camera setup. Keep example datasets and source PLYs out of shipping StreamingAssets unless explicitly intended.

1. Verify a known orientation and scale, directional color, near clipping, depth testing against opaque geometry and camera-relative coordinates. Inspect HDRP pass order, depth texture, transparent sails, water, fog, sky, post-processing, temporal antialiasing and exposure. Test boat rigging across the landmark and shoreline occlusion from both directions.
2. Prefer main-camera splats with a conventional aligned reflection mesh at first. In PlanarAndRefraction the mirror uses the main mask with an exclusion layer removed. A proxy needs explicit mirror-only inclusion or an appropriate per-camera render path. Marking an object as excluded from reflections cannot make it mirror-only. Confirm actual render callbacks and culling; some custom passes do not obey ordinary renderer masks. Exclude splats from unintended scene, preview, probe and refraction cameras.
3. Compare with native mirrored splats only after inspecting sorting buffers per camera, oblique water clipping, frustum, exposure, depth and cost. Below-water mirrored viewpoints can be outside the training set. Do not reuse main-camera sorting blindly. Inspect raw mirror targets before evaluating the final rippled water. Never bake a second reflected skyline into the shore.
4. Test whether live splats remain convincing throughout daylight, golden hour, night and fog. If lighting is locked, constrain the experiment to matching conditions and fall back to C elsewhere. Keep fallback transitions coherent across sky changes. A live success in a static still does not make it the default.
5. Compare frame cost, resident memory, import size and stability. The upstream README describes memory by rendering mode and directional degree. Estimate from the pinned implementation and measure actual allocation, including sorting scratch, per-camera resources and fallback textures. Avoid blindly copying demo performance claims.

## 10. Reproducible data and tooling

**Proposed layout.** These names are a design proposal. Only the existing project files and PhotoPilot described above are confirmed. Adapt to repository conventions. Do not create a second conflicting venue loader.

~~~text
<external art source>/Venues/<venue>/<sector>/
  raw/                 immutable captures, GPS, ownership records
  curated/             calibrated images, static masks, split lists
  control/             GCPs, independent checks, projection and datum
  solve/               camera models, sparse points, alignment transforms
  gaussian/            training config, checkpoints, exports, evaluation
  proxy/               Blender source, stable IDs, UVs, material regions
  bake/                direct and hybrid outputs, confidence, diagnostic maps
  reports/             metrics, rights ledger, bake logs and contact sheets
Tools/VenueCapture/    proposed reproducible tools, schemas and tests
Shots/<venue>/<unique-run>/  captures, timing, settings, logs and route
Docs/Environment/<venue>/   short handoff, decisions and coverage gaps
~~~

**Minimum per-sector record** — Example values are placeholders. Do not mark sources cleared or geometry aligned until checked.

~~~json
{
  "schema": 1,
  "venue": "sandiego",
  "sector": "embarcadero_hyatt_01",
  "state": "awaiting_capture",
  "distance_basis": "geographic_horizontal_m",
  "range_m": [100, 2000],
  "frame": {"local": "ENU_m", "origin_wgs84": null, "vertical_datum": null,
            "reconstruction_to_enu": null, "venue_scale_applied": false},
  "source_ledger": "raw/sources.csv",
  "camera_split": "curated/splits.json",
  "surface_ids": [],
  "training_revision": null,
  "proxy_hash": null,
  "outputs": {"direct": null, "hybrid": null, "live": null, "mirror": null},
  "fallback": "existing",
  "rights_status": "pending",
  "validation_run": null
}
~~~

Every output should be traceable to its source checksums, exact configuration, software versions, camera solution, stable IDs, units and random seeds. Design individually resumable stages: inventory → curate → solve → register → train → evaluate → mesh → bake B/C → pack → integrate → capture → compare. Store each stage's input hash and status. Changing a texture packer should not trigger retraining. Reject unknown units, singular transforms, duplicate IDs, overlapping ownership, absent rights information for release assets, missing files and inconsistent masks. Preserve previous valid output on failure.

## 11. Validation and budgets

### A fair comparison

Before editing visuals capture the current venue. Match build, quality, resolution, camera matrices, FOV, sky, cloud state, weather, wind, simulation time, wave seed, water style, boat pose, reflection resolution and exposure. Save a JSON sidecar with each image. Warm the camera and reflection histories after each teleport. Use fixed exposure derived from a settled baseline for A/B/C/D. Repeat with normal player auto-exposure afterward. Include a neutral reference surface or unchanged image region. If it drifts visibly, discard the brightness comparison. Alternate A/B order to detect warm-up bias.

The prior pilot's default Night HDRI showed an unrelated neon city at CDA. Procedural sky rendered black in some batch captures. The simulated sun angle alone did not select a corresponding panorama. Verify HdriSkyManager.Shown and the background pixels. Match preset by name and log its actual lighting. Do not hardcode old array indices. Use Partly cloudy, Golden hour and Sunset for continuity. Add clean overcast, fog and a location-neutral night before signoff. If no valid night sky exists, keep that test explicitly blocked. Log Unity errors and inspect captures even when the process exits successfully.

| Test | What to record | Initial pass condition |
|---|---|---|
| Fixed ranges | 100, 250, 500, 1,000, 2,000 m where attainable; left, head-on and right | Correct landmark order, clean shoreline, credible detail at native resolution |
| Held-out real view | Matched lens and pose, edge overlay, reference crops, residuals | No systematic offset, scale error, floating geometry or duplicate skyline |
| Lateral sail | 30–60 seconds each direction, normal boat speed, near and middle corridor | Independent depth movement, no sliding windows, ghost towers, swimming seams or holes |
| Approach and retreat | Cross LOD and tile boundaries slowly and at fast boat speed, including zoom | No obvious pop, oscillation, blank frame, exposed tile edge or double draw |
| Tacking and deck motion | Slow pan, rapid turn, roll, pitch, sails and rigging crossing horizon | Stable thin details, proper depth and occlusion, no sorting flash |
| Reflections | Calm, medium and rough water, matched raw mirror and final water | Same shoreline location, lights and silhouette, no sky duplicates, missing blocks or leaks |
| Light transitions | Day, low sun, night, haze, clouds and transition through dusk | No baked noon shadows, permanent sunset tint or unrelated skyline. Windows stay attached. |
| Reliability | Cold start, three venue swaps, fallback with missing cell, repeated route | Stable memory after warm-up, no missing assets, no new runtime errors |
| Performance | Representative player build on named GPU and CPU, same route and settings | Meets target frame time and memory with water, physics, boat and UI running |

### Starting engineering targets, subject to Grant's hardware goals

- First measure A. Record CPU main and render thread, GPU frame time, reflection pass, draw calls, triangles, texture and buffer residency, allocations, loading spikes and on-disk size. Use the same hardware, resolution, graphics API, render scale, refresh settings and build type. Record GPU model and VRAM. Use at least three repeat runs after warm-up. Report p50, p95 and p99, not only average FPS.
- Provisional reference is 1080p desktop at 60 fps, 16.67 ms for the entire frame. Begin with a maximum incremental p95 GPU cost of 1.5 ms for the visible environment upgrade including reflection overhead, about 0.5 ms additional CPU time and 256 MiB incremental residency across all active sectors. These are trial budgets, not measured performance or user requirements. If A already misses the goal, report absolute and incremental cost separately. Do not lower water quality to meet a venue target.
- Check a frame debugger and GPU profiler separately. Editor ShotTool timings are smoke tests. A stable draw count does not prove a cheaper frame. For live D compare main only, main plus proxy and native dual camera. Include asset upload, sorting and transitions. If D cannot hold budget or fails lighting and reflections, retain C.
- For visual selection use identical unlabelled crops and clips from fixed routes, include full-frame views, review at normal speed and native resolution, then inspect failures frame by frame. Prefer C over B only if it removes visible defects on unseen angles or materially reduces manual cleanup without degrading another view. Preserve the trained reference even if direct photography wins on a particular wall.

## 12. Execution order and session handoff

Use these as milestone weights for this new pipeline. Prior façade research is complete. M0 is pending. Award a milestone when its evidence exists. Record independent work separately when a dependency is blocked.

| Gate | Cumulative | Deliverable and acceptance evidence |
|---|---:|---|
| M0 | 5% | Inventory project, hardware and existing assets. Verify map scale and compare two unchanged A/A captures to prove exposure stability. |
| M1 | 15% | Build the owned asymmetric fixture, source ledger, stable IDs, coordinate round-trip tests, UV projection, occlusion rejection and fallback. Supply a repeatable command and example outputs. |
| M2 | 25% | Acquire approved multi-view San Diego data. Produce masks, camera solution, held-out split, coverage map and independent registration residuals. If missing, mark real data blocked. |
| M3 | 40% | Train a bounded real San Diego splat and render withheld viewpoints and a sweep. Record holes, memory, alignment and confidence failures. |
| M4 | 55% | Correct the proxy, bake B and C with common UVs and masks, compare against A or A1 from the water. Include close and far crops. |
| M5 | 65% | Verify mirrored geometry and lighting. Run live D in isolation or document a specific reason to defer. Choose representation by sector. |
| M6 | 80% | Repeat with CDA resort and a wooded shore, including DEM and canopy comparisons. Verify tree exclusions and shoreline contact. |
| M7 | 90% | Validate continuous travel, transitions, performance, missing-cell fallback and venue reloads. Include night and weather or report outstanding failures. |
| M8 | 100% | Package reproducible tools, two accepted venue slices, rights records, benchmarks and a reusable venue checklist. Treat bay-wide and lake-wide rollout as a separate production backlog. |

### First session, in priority order

1. Read the pilot files and inspect both comparison sheets. Confirm editor state and overlapping work. Verify actual venue generators and camera tools.
2. Fix the comparison procedure in isolation. Confirm stable A/A passes. Capture deck and chase views from San Diego seeds. Measure distances, add missing navigable range samples and save a camera manifest.
3. Inventory usable image sets and permissions. Make an overhead map of the Hyatt slice showing playable cameras, façade visibility, missing directions and controls. Keep the first training job small.
4. Build the deterministic fixture and test a round trip from known cameras to a uniquely textured mesh. Include a deliberately occluded wall to catch projection bleeding. Test the upstream HDRP example separately if suitable hardware and assets are available.
5. Report what actually ran and the next concrete command or action. Keep this master plan intact and record incremental progress in a separate venue handoff.

### Troubleshooting order

| Symptom | First checks |
|---|---|
| Buildings shift against water | Scale applied twice, mirrored Z, intrinsics, origin, water datum or pose convention |
| Façade smears at an angle | Proxy depth, missing side views, grazing angle or failed visibility mask |
| Skyline sparkles during panning | Pane contrast, mip gutters, alpha coverage, temporal history, splat size or sorting |
| Dark blocks at sunset | Actual HDRI, exposure, normals, ambient fill, glass, double shadows and material assignment |
| Frozen sky in windows | Captured reflection in base color or excessive directional content in bake |
| Flat forest ribbon | Terrain depth, canopy silhouette, depth groups and regional color variation |
| Main view good, mirror wrong | Layers, oblique clipping, pass order, proxy offset, duplicates, culling and stale camera buffers |
| High memory or loading stalls | Resident cells, duplicate atlases, compression, point count, sort scratch and synchronous uploads |
| Splat wins stills but fails in motion | Holdout coverage, weak baseline, calibration, transients and view dependence. Use mesh fallback on weak angles. |

### End-of-session template

~~~text
Progress [░░░░░░░░░░] __%     Milestone __     Venue / sector __
Checkout, commit and local changes preserved:
What was implemented and how to disable it:
Input provenance and rights status:
Versions, exact commands, configuration and output locations:
Reference and comparison images, clips, routes and ranges:
Camera alignment and coverage results:
Lighting, reflections, performance and memory:
Failed checks, untested cases and remaining blockers:
Decision for A / B / C / D and supporting evidence:
Next action, file and expected result:
~~~

### Technical references

- [Original Gaussian splatting research](https://repo-sam.inria.fr/fungraph/3d-gaussian-splatting/) — representation and view synthesis.
- [COLMAP tutorial](https://colmap.github.io/tutorial.html) and [camera model formats](https://colmap.github.io/format.html) — capture, calibration and coordinates.
- [gsplat project](https://github.com/nerfstudio-project/gsplat) and [documentation](https://docs.gsplat.studio/main/) — candidate trainer and offline rendering backend.
- [UnityGaussianSplatting](https://github.com/aras-p/UnityGaussianSplatting) — HDRP example, viewer, asset format and memory estimates. Check trainer, viewer and source rights separately.
- [Hyatt by Bernard Gagnon](https://commons.wikimedia.org/wiki/File:Manchester_Grand_Hyatt_Hotel,_San_Diego.jpg) and [resort by Ken Lund](https://commons.wikimedia.org/wiki/File:Coeur_d%27Alene_Resort,_hotel_buildings,_east_side.jpg) — previous texture trial only. Retain the credits and modification records.

Approve one convincing moving-camera sector per environment type before replicating it around the coastline. Spend capture effort on surfaces visible from the water.

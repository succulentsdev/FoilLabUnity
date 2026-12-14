# Sailborne | Offline geospatial + procedural HDRP environment master plan

Prepared for Grant and the next implementation agent · 14 December 2026 · v2 (supersedes v1, the Gaussian-first plan). Filename kept for continuity. **Status: draft for Grant's review. No code or Unity edits until approved.**

## Paste this into Claude with this file

> Read this entire plan and the live project's AGENTS.md. Work in the HDRP checkout identified below. Implement the next unfinished milestone, starting with M0 (Stabilize & Visually Verify). Do not start any new feature, background agent or bulk content job until M0 passes. Keep the current map, sailing simulation and water as the baseline. The acceptance view is a moving boat approximately 100 m to 2 km from land. Never stack unverified visual features: every visual change needs Play-mode screenshots before the next one starts. Produce matched evidence, report progress with a meter at each milestone, preserve other sessions' work, and update the handoff at the end of each session. Do not run COLMAP or train splats on screen-recorded, UI-overlaid or distant timelapse video. Do not purchase, publish or upload private material, and do not buy city models, without permission.

## 1. What to build

A player should recognize the venue from the water, see buildings move against one another as the boat sails, and see the same shoreline lighting reflected in the waves. Spend the detail budget on silhouettes, depth relationships, vegetation, glass, harbor lights and the narrow band where land meets water. Interiors, street exploration, individual distant leaves and modeled window frames are out of scope. Preserve existing usable geometry on close approaches. Never turn an LOD threshold into a sailing boundary.

**Decision (v2)** — Ship a **100% offline, Steam-shippable geospatial + procedural HDRP pipeline**: free public geodata and a few hand-scripted hero landmarks, all baked and stored locally. No Cesium, no Google 3D Tiles or other streaming, no runtime API calls, zero runtime fees. Dynamic day, golden hour and night lighting and planar water reflections must work on everything shipped. Gaussian splatting and COLMAP are **demoted to an optional, deferred R&D appendix (Appendix A)** and are not on the critical path of any milestone.

**Why the pivot** — Available footage is screen-recorded, UI-overlaid or distant timelapse video. COLMAP has already failed on the waterline Hyatt and Point Loma timelapse clips, and the Grande South pilot showed direct projection outscoring splats. A splat also cannot be relit or turned into night, which conflicts with the dynamic-lighting requirement. Existing videos are used **only as references** for color, silhouette, lighting and roof style.

~~~text
USGS 3DEP 1 m DEM ─┐                    OSM / Overture footprints ─┐
NAIP 0.6 m ortho ──┤                    LiDAR DSM−DTM heights/roofs ┤
                   ↓                                               ↓
 terrain mesh + slope masks (rock/beach/forest)     urban massing + roof profiles
                   ↓                                               ↓
 GPU-instanced conifers + canopy ridges     shared PBR façade/roof trim sheets,
                   │                         glass + interior-mapped/emissive night glass
                   │      Blender heroes (5–8 per venue, silhouette-first)
                   │      VenueHouses instanced residential + pitched-roof LOD
                   ↓                                               ↓
        Unity HDRP: dynamic sky/sun, volumetric clouds, haze, PlanarAndRefraction mirror
                                  ↓
                  moving-boat validation at 100 m – 2 km
~~~

### Scope rules for hand-authored content

- **Blender hero landmarks, Claude-authored Python, zero paid models.** Only the **~5–8 primary heroes per venue** (San Diego: Hyatt, Marriott, Seaport Village and the other main downtown hotels; Coeur d'Alene: the Resort). Model **accurate silhouettes, stepped crowns, setbacks and clean material/window-grid zones** that read at 100 m–2 km. Do not spend tokens on micro-architectural detail that disappears past 100 m. **Never hand-author filler buildings in Blender**; filler comes from footprints + heights + trim sheets.
- Everything else is data-driven and deterministic (seeded), so a rebuild reproduces the same scene.
- Video-derived palettes are sampled into a data file (regional color palettes), not projected as textures.

## 2. Current state and project map

Local Windows checkout: `C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp` (branch `hdrp-migration`, GitHub `succulentsdev/FoilLabUnity`). The parent is another checkout. Unity 6000.3.30f1, HDRP 17.3.0 as last observed. **Recheck HEAD, versions and local changes before editing** (v1 recorded HEAD `c7f03c2`; it has moved). Other sessions are active in this tree: never assume every change belongs to this task.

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

### 2.1 What exists today (reported by Grant; verify each against the tree before relying on it)

| Item | State |
|---|---|
| `WallPbrPacker.cs` | Built, **uncommitted**. Packs wall PBR material data. |
| `VenueHouses.cs` | Built, **uncommitted**. GPU-instanced California house variant system. |
| Spanish colonial decimation + 6 California house variants | Built, **uncommitted**. |
| Hyatt / Seaport Village work | In progress, **uncommitted** (heroes, waterfront). |
| `house_bungalow` | **Uses 20 materials**. Violates the batching budget. Must become 1–2 shared materials with glossy glass. |
| `VenueTests` | **2 draw-call budget tests failing.** |
| Low-rise `WallPbr` buildings (`<= 28 m`) | Read as windowless flat-roofed boxes; no window/glass overlay, no roof style. |
| Ochre "middle-eastern" stucco texture | Mismatched to San Diego. Replace or drop. |
| Grande South pilot | Direct projection **outscored** splats. |
| COLMAP on waterline Hyatt clip and Point Loma timelapse clip | **Failed.** Do not retry on this footage. |
| CC-BY credit (`kelp.strewn`) | Not yet in the rights ledger. |
| Point Loma beyond ~650 m | Visibly pops into flat OSM boxes inside the 100 m–2 km band. No pitched-roof LOD yet. |

Earlier façade trial (v1 §2, retained for provenance): wall patches from Manchester Grand Hyatt and Coeur d'Alene Resort photos were rectified, masked for glass and applied to cloned materials. Credits and derivative terms are in `Tools/PhotoPilot/README.md` and its JSON. Its editor timings were noisy smoke tests only; its default Night HDRI showed an unrelated neon city at CDA and procedural sky rendered black in some batches (see §11).

### 2.2 Where to inspect

Paths are relative to `Assets/FoilLab` unless indicated.

| Area | Existing files | Integration intent |
|---|---|---|
| Scene and setup | Scenes/FoilLab.unity, Editor/ShotTool.cs, Runtime/Presentation/FoilLabMenu.cs | Venue content is assembled at runtime. Verify the actual profile and lake ID. |
| Coordinates | Runtime/Landmarks/GeoFrame.cs, Runtime/Presentation/TerrainQueries.cs, SimToUnity.cs in Presentation | Apply geographic scale and handedness once. |
| San Diego | Runtime/Landmarks/VenueHeroes.cs, VenueSkyline.cs, CityFacades.cs, SanDiegoWaterfront.cs, VenueProps.cs, VenueHouses.cs | Correct silhouette and apply per-building materials before combining geometry. |
| Lake | Runtime/Landmarks/CdaProps.cs, CdaCity.cs, CdaBakeFilter.cs | Preserve resort window groups, terrain filters, tree exclusions and marina clearances. |
| Ground | Runtime/Presentation/TerrainGroundView.cs, Shaders/TerrainGround.shader | Preserve DEM, coast, wave contact and gameplay heights. |
| Materials | Shaders/Terrain.shader, Runtime/Landmarks/CityFacadeLibrary.cs, WallPbrPacker.cs | Existing façade sampling uses repeating world-space coordinates. Unique projections need per-vertex UVs or a separate material path. |
| Sky | Runtime/Presentation/Weather/SkyWeatherController.cs, HdriSkyManager.cs, Resources/FoilLabHdriSky.asset | Record both simulation clock and actual displayed sky. |
| Water | Runtime/Presentation/PlanarAndRefraction.cs, WaterUniformDriver.cs, Shaders/WaterRealistic.shader | Inspect active shader keywords and camera masks. Keep the mirror working. |
| DCC and bake (project root) | Tools/VenueBake/blender_sandiego_heroes.py, blender_cda_resort.py, bake_venue_ground.py | Reuse generated coordinates, building IDs and terrain products. Preserve existing binary readers. |
| Tests | VenueTests (draw-call budget tests) | Must be green before any new feature (M0). |

## 3. Define the view before choosing triangle counts

Interpret Grant's 100 m–2 km as real geographic horizontal distance to the relevant shore or landmark. Also log Unity camera-to-bounds distance, actual camera FOV, display resolution and zoom. **`TerrainQueries.S` is 0.7.** `GeoFrame.ToWeb` applies map scale. **`SimToUnity.Point` maps (x,y,z) to (x,y,−z).** Do not multiply a second time. Verify vertical units on each importer separately. Check a surveyed footprint and known building height. Distinguish coast distance from distance to the building behind it.

| Real distance | Approx. horizontal Unity units | Primary representation | What should read |
|---|---:|---|---|
| Below 100 m | below 70 | Existing near meshes with local upgrades | No holes or abrupt disappearance if a boat gets closer |
| 100–250 m | 70–175 | Actual outer shell, roof profile, waterfront props, trim-sheet walls with glass overlay, instanced trees and houses | Seawall, piers, windows, setbacks, balconies that break the silhouette |
| 250–700 m | 175–490 | Simplified shells, grouped canopy, material masks, fewer small props, house pitched-roof LOD | Building separation, roof steps, tree masses, dock rhythm |
| 700–1,200 m | 490–840 | Block meshes at real depths, landmark silhouettes, terrain and coarse canopy | Glass and stone contrast, city depth, forest edge |
| 1,200–2,000 m | 840–1,400 | Low-poly districts, ridgeline meshes, selective depth-separated cards | Recognizable skyline, gaps, ridges, atmospheric falloff |
| Beyond 2 km | above 1,400 | Low-cost terrain and distant masses retained to horizon | No exposed map edge or skyline glued to camera |

These are starting bands. Choose LOD per object using bounds and projected error. A tower 2 km away can still need geometry. A pier piling at 300 m might vanish. Switch on the nearest visible part of large tiles. Start with 10–15% hysteresis, then adjust during slow pans and fast tacks. Never swap the entire shore at once.

**Pixel rule** — Approximate projected height in pixels = image height × object height / (2 × forward depth × tan(vertical FOV / 2)). Use consistent units and convert degrees to radians. At 1080p, 60° vertical FOV, a 3 m floor projects to about 28, 11, 5.6, 2.8 and 1.4 pixels at 100, 250, 500, 1,000 and 2,000 m. A 100 m tower is still about 47 pixels tall at 2 km. Recompute for 4K and tight camera views. Spend geometry on visible silhouette changes of roughly 1–2 pixels or more. Filter finer details into mipmaps. Do not make railings sparkle to demonstrate detail.

Size texture islands from the largest projected wall on the test routes. Example: a 100 m wall facing the camera at 100 m occupies about 935 pixels across at the reference FOV. Start near 1,024–2,048 texels across the wall where a unique texture is warranted. Share atlas/trim-sheet pages among distant buildings. Avoid a separate 4K map per office block.

**Parallax rule** — pixel error ≈ focal length in pixels × lateral travel × |1/Z₁ − 1/Z₂|. At 935 px, 100 m travel and depths of 1,000 and 1,200 m, flattening them together introduces about 16 px of error. Preserve depth splits; photo cards are acceptable only after a full route test shows negligible sliding.

## 4. Primary pipelines by environment type

### 4.1 Terrain and wooded lakes (Coeur d'Alene, Point Loma hills)

- **Inputs (free, public domain):** USGS 3DEP 1 m LiDAR DEM and NAIP 0.6 m orthophotos. Record tile IDs, acquisition dates and checksums in the rights ledger. Keep the raw tiles outside `Assets`.
- **Terrain:** generate the heightfield and mesh LODs automatically. Align elevations to the lake or sea reference surface; treat seasonal lake level as an explicit offset. Preserve gameplay heights, buoyancy and navigable water; never change terrain under the water to fix a look.
- **Masks:** derive slope-based rock, beach, forest, clearing, developed-lot and water masks from DEM slope plus NAIP color classification. Strip water and shore shadow from the orthophoto before blending. Straight-down ortho stretches on cliffs, so use slope-driven rock shading there.
- **Vegetation:** seeded, GPU-instanced regional conifer packs near shore, grouped canopy ridges inland, and a broken canopy silhouette against the sky. Vary height, species mix, density and hue per patch. Preserve existing exclusion masks (beaches, roads, docks, houses, resort grounds); do not draw a second forest over baked trees.
- **Depth:** several physically separated ridge meshes; scene fog does the attenuation. Keep the tree line continuous under boat roll. Any far forest cards need conservative alpha coverage, mip tests and mirrored-camera checks.

### 4.2 Urban massing and roofs (San Diego)

- **Inputs:** OSM and Overture footprints; LiDAR **DSM-minus-DTM** heights and roof profiles where available (fall back to OSM height/levels tags, then a seeded class default). Never claim a height is surveyed if it was defaulted; carry a provenance flag per building.
- **Massing:** extrude footprints to measured heights with roof profiles (flat, gable, hip, terracotta, shingle) from LiDAR where available. Each building has a persistent ID.
- **Façades and roofs:** shared PBR façade/roof **trim sheets** (no per-building material clones). Glossy window-grid shader with Fresnel sky reflection, plus **interior-mapped / emissive night glass** driven by stable window IDs (vary by room and floor, not pixel noise).
- **Low-rise fix (`<= 28 m` `WallPbr`):** add the window/glass overlay and a proper roof style (terracotta tile or dark shingle by regional palette) so they stop reading as windowless flat-roofed boxes.
- **Palette:** data-driven regional color palettes sampled from the reference videos (a small JSON of hues/values per district), applied to trim-sheet tints. **Replace or drop mismatched textures**, starting with the ochre "middle-eastern" stucco.
- **Heroes:** the 5–8 Blender heroes (§1 scope rules) replace their footprints' generic massing; the generic pass must skip hero IDs.

### 4.3 Residential hills (Point Loma and similar)

- Keep the `VenueHouses` GPU-instanced California variant system, now with hard gates:
  - `house_bungalow`: bake from 20 materials down to **1–2 shared materials** with glossy glass.
  - Every house variant: ≤ 2 materials, shared across instances; no per-instance material clones.
  - Add a cheap **pitched-roof LOD (< 400 tris, 1 material)** active from **650 m to ~1.5–2 km**, so Point Loma never visibly pops into flat OSM boxes inside the sailing band. Use hysteresis; never hard-swap a whole hillside.
  - Wire **CC-BY credits (e.g. `kelp.strewn`)** into the rights ledger before any build that includes the asset.
- Art/perf gate: a house change is not accepted without a screenshot at 500 m and 1 km plus draw-call/triangle numbers from the budget tests.

## 5. Source control and rights

1. **Ledger first.** Every input records creator/provider, stable ID or URL, filename, checksum, date, location, license (training/derivative/game distribution), attribution text, derivative obligations and review status. Uncertain assets stay out of shipping output. Do not scrape map services; use appropriately licensed DEM, orthophotos and building data and preserve attribution (USGS 3DEP and NAIP are public domain but still logged; OSM requires ODbL attribution; Overture per-theme licenses; CC-BY assets need credit lines).
2. **Reference-only media.** Grant's videos and screenshots are color/silhouette/lighting/roof-style references. They are not texture sources, training data or distributable content unless the rights status says so.
3. **No paid models.** City geometry comes from footprints + LiDAR + trim sheets + the Blender heroes. Do not purchase, download or import paid or unlicensed city models.
4. **Privacy.** Do not upload private captures or the project to hosted services without permission.
5. **Credits screen.** The ledger feeds an in-game credits file; a release build fails the check if an asset in use has no ledger row.

## 6. Hero landmark workflow (Blender, Claude-authored Python)

1. Reference first: pull a silhouette outline from the videos/photos as a black cutout. Match tower separation, roof shapes, relative sizes, and **check a second side angle** so the silhouette survives lateral travel.
2. Script in `Tools/VenueBake/blender_*.py` using the existing coordinate and ID conventions. Model: overall massing, **stepped crowns, setbacks, podiums, curved faces** (Marriott), roof equipment masses that break the sky line. Assign **clean material and window-grid zones** (UV-zoned for the trim sheets and glass shader). Skip mullions, balcony rails, signage lettering and anything under ~1–2 px at 100 m.
3. Budget: one shared façade material family per hero, ≤ 2–3 materials, LOD0 for 100–700 m, simplified shell beyond. Export with persistent IDs; the generic massing pass must exclude them.
4. Verify against the pixel rule before adding any extra geometry. If a feature does not change the silhouette or a material zone at 100 m, delete it.
5. Heroes per venue: San Diego (Hyatt, Marriott, Seaport Village, other main downtown hotels, ≤ 8 total); Coeur d'Alene (Resort and, if needed, one or two adjacent landmarks, ≤ 5).

## 7. Unity integration

- **Venue-scoped, opt-in, keyed by stable surface/chunk IDs.** Keep the existing renderer as fallback until the replacement passes validation. No overlapping shells, z-fighting or duplicate shadows.
- Materials: shared trim-sheet materials, GPU instancing and atlas/array pages. Never clone a material per building. Assign unique UV islands before runtime mesh merging; verify which UV channels survive the existing mesh builder, packing, combination and depth passes. Do not overwrite vertex colors that encode other behavior.
- **Reflections (`PlanarAndRefraction`):** the mirror must see the same geographically correct roofline, window brightness, tree line and contact edge as the main camera. In `PlanarAndRefraction` the mirror uses the main mask with an exclusion layer removed, so a mirror-only proxy needs explicit inclusion or a per-camera path. Share one LOD decision between main and mirror per frame. Check raw mirror targets before judging the rippled water. Never bake a reflected skyline into the shore.
- **Lighting:** sun/sky/haze stay dynamic. Bake neutral albedo only; no permanent orange sunlight, haze, shadow direction or water in textures. Glass reflects the live sky; emission follows a dusk ramp with deterministic occupancy.
- Preserve sailing physics, race geometry, shore collision, input, vessel state, FFT timing, exposure metering, water displacement and non-target venues. Do not tune wave distortion to hide a bad projection.
- Load through the existing venue lifecycle; release meshes, textures and temporary materials on venue change. Test reloads and both directions through an LOD seam.

## 8. Reproducible data and tooling

**Proposed layout** (design proposal; adapt to repo conventions, do not create a second venue loader):

~~~text
<external art source>/Venues/<venue>/
  geodata/             raw DEM, NAIP, footprints, LiDAR tiles (outside Assets)
  palettes/            video-derived regional palettes (JSON), reference stills
  heroes/              Blender sources, stable IDs, UV zones
  reports/             rights ledger, bake logs, contact sheets
Tools/VenueBake/       reproducible geodata→terrain/massing bakes (existing home)
Shots/<venue>/<unique-run>/   captures, timing, settings, logs and route
Docs/Environment/<venue>/     short handoff, decisions and gaps
~~~

**Per-venue record** (placeholders; do not mark cleared until checked):

~~~json
{
  "schema": 2,
  "venue": "sandiego",
  "pipeline": "offline_geospatial_procedural",
  "distance_basis": "geographic_horizontal_m",
  "range_m": [100, 2000],
  "frame": {"local": "ENU_m", "origin_wgs84": null, "vertical_datum": null,
            "venue_scale_applied": false},
  "sources": {"dem": null, "ortho": null, "footprints": null, "heights": null},
  "heroes": [],
  "palette": "palettes/sandiego.json",
  "rights_ledger": "reports/sources.csv",
  "rights_status": "pending",
  "fallback": "existing",
  "validation_run": null
}
~~~

Every output is traceable to source checksums, exact configuration, software versions, IDs, units and seeds. Stages are individually resumable (inventory → fetch → terrain → masks → massing → heroes → pack → integrate → capture → compare). Reject unknown units, duplicate IDs, overlapping ownership, missing rights rows and missing files. Preserve previous valid output on failure. Changing a texture packer must not re-fetch geodata.

## 9. Validation and budgets

### 9.1 A fair comparison (A/A exposure-locked)

Before editing visuals, capture the current venue. Match build, quality, resolution, camera matrices, FOV, sky, cloud state, weather, wind, simulation time, wave seed, water style, boat pose, reflection resolution and exposure. Save a JSON sidecar with each image. Warm camera and reflection histories after each teleport. **Prove stability with two unchanged A/A captures under locked exposure** before any A/B. Include a neutral reference surface; if it drifts, discard the brightness comparison. Repeat with player auto-exposure afterward. Alternate order to detect warm-up bias.

Sky: the pilot's default Night HDRI showed an unrelated neon city at CDA, procedural sky rendered black in some batch captures, and the sim sun angle alone did not select a panorama. Verify `HdriSkyManager.Shown` and background pixels; match preset by name, not array index. Use Partly cloudy, Golden hour and Sunset first; add overcast, fog and a location-neutral night before signoff, and keep night explicitly blocked if no valid sky exists. Inspect captures and Unity logs even when the process exits 0.

| Test | What to record | Initial pass condition |
|---|---|---|
| Fixed ranges | 100, 250, 500, 1,000, 2,000 m where attainable; left, head-on, right | Correct landmark order, clean shoreline, credible detail at native resolution |
| Lateral sail | 30–60 s each direction, normal boat speed | Independent depth movement, no sliding windows, ghost towers, popping hillsides or holes |
| Approach and retreat | Cross every LOD boundary (incl. house LOD at 650 m) slowly and fast | No obvious pop, oscillation, blank frame or double draw |
| Reflections | Calm, medium, rough; raw mirror and final water | Same shoreline location, lights and silhouette; no duplicates or missing blocks |
| Light transitions | Day, golden hour, dusk, night, haze, clouds | No baked noon shadows or permanent tint; window lights stay attached to windows |
| Reliability | Cold start, three venue swaps, repeated route | Stable memory after warm-up, no new runtime errors |
| Performance | Player build, named GPU/CPU, same route | Meets budget with water, physics, boat and UI running |

### 9.2 Performance and memory budgets

- First measure the baseline. Record CPU main and render thread, GPU frame time, reflection pass, **draw calls**, triangles, texture residency, allocations, loading spikes and disk size on the same hardware, resolution, API, render scale and build type. Record GPU model and VRAM. At least three warmed runs; **report p50, p95 and p99**, not average FPS.
- Provisional target: 1080p at 60 fps (16.67 ms). Trial increments: **≤ 1.5 ms p95 GPU** for the environment upgrade including reflection, **~0.5 ms CPU**, **256 MiB** incremental residency. These are trial budgets, not measured facts. Do not lower water quality to meet them.
- The `VenueTests` draw-call budget tests are hard gates, not advisory. Editor ShotTool timings are smoke tests only; confirm with the frame debugger and GPU profiler.

## 10. Milestones (reordered for fast cinematic trailer/ad readiness)

Goal: authentic in-engine "Option 2" footage for trailers and ads as early as possible. Award a milestone only when its evidence exists. Record independent work separately if a dependency is blocked.

| Gate | Cum. | Deliverable and acceptance evidence |
|---|---:|---|
| **M0 Stabilize & Visually Verify** (mandatory gate) | 10% | See §10.1. Nothing else starts until this passes. |
| **M1 San Diego baseline** | 25% | Draw-call tests green; low-rise windows + roof styles; `house_bungalow` at 1–2 materials; house pitched-roof LOD and material budgets; ochre stucco replaced; rights ledger updated; **verified 500 m and 1 km screenshots** (downtown/Hyatt and Point Loma) plus A/A stability proof. |
| **M2 Coeur d'Alene cinematic vertical slice** | 45% | USGS 1 m DEM + NAIP ortho terrain and masks; instanced regional conifers + canopy ridges; CDA Resort hero (silhouette-first); HDRP volumetric clouds and haze; golden-hour water reflections. Fastest photorealistic ad showcase: deliver a short in-engine clip plus stills at 100 m–2 km. |
| **M3 San Diego golden-hour and dusk pass** | 65% | Backlit 1–2 km skyline silhouettes; glossy Fresnel + emissive window shader; HDRP aerial perspective; clean planar reflections; polished Hyatt/Marriott/Seaport hero silhouettes; LiDAR heights/roofs integrated where available. Trailer-ready clip. |
| **M4 Lighting, night and weather polish** | 80% | Dusk ramp, night glass, fog/overcast, location-neutral night sky; transitions verified. |
| **M5 Continuous sailing signoff** | 90% | Lateral/approach/tack routes, p50/p95/p99 performance and memory vs budgets, venue reload and fallback tests. |
| **M6 Scalable rollout** | 100% | Reusable venue checklist and tooling; bay-wide/lake-wide rollout recorded as a separate production backlog. |

### 10.1 M0 — Stabilize & Visually Verify (mandatory before any new feature or background agent)

1. **Checkpoint current work cleanly alongside other active sessions.** Inspect scoped diffs; identify which uncommitted files (`WallPbrPacker.cs`, `VenueHouses.cs`, decimated Spanish colonial assets and the 6 variants, Hyatt/Seaport work) belong to this task. Commit only those, in logical commits, with no bulk reimport and no unrelated changes. Coordinate with any open Unity editor before launching another instance.
2. **Fix the 2 failing `VenueTests` draw-call budget tests** (diagnose; do not loosen the budget to pass).
3. **Fix `house_bungalow`** (20 → 1–2 shared materials, glossy glass).
4. **Capture verified Play-mode screenshots** at **500 m and 1 km** for **downtown/Hyatt** and **Point Loma**, with JSON sidecars (camera, FOV, sky, time, exposure lock), after an A/A stability check.
5. **Rule:** never stack multiple unverified visual features. Each visual change is followed by screenshots before the next begins. No background agents until M0 passes.

Exit evidence: clean `git status` for this task's files, green `VenueTests`, four screenshots with sidecars, A/A drift report.

### 10.2 First session after approval

1. Run the inspection commands in §2, list uncommitted files and owners.
2. Execute M0 steps 1–4 in order; stop and report after the screenshots.
3. Only then start M1 items one at a time, each with screenshots.

### Troubleshooting order

| Symptom | First checks |
|---|---|
| Buildings shift against water | Scale applied twice (`TerrainQueries.S` 0.7), mirrored Z (`SimToUnity`), origin, water datum |
| Low-rises look like blank boxes | Window overlay missing, trim sheet UVs, roof style not assigned, lighting too flat |
| Hillside pops at ~650 m | House LOD hysteresis, LOD bounds vs projected error, simultaneous swap |
| Draw-call test fails | Per-instance material clones, multi-material meshes (`house_bungalow`), instancing flags off |
| Skyline sparkles when panning | Pane contrast, mip gutters, alpha coverage, temporal history |
| Dark blocks at sunset | Actual HDRI, exposure, normals, ambient fill, glass, double shadows |
| Flat forest ribbon | Terrain depth, canopy silhouette, depth groups, regional color variation |
| Main view good, mirror wrong | Layers, oblique clipping, pass order, culling, stale camera buffers |
| High memory or loading stalls | Duplicate atlases, compression, resident tiles, synchronous uploads |

### End-of-session template

~~~text
Progress [░░░░░░░░░░] __%     Milestone __     Venue / sector __
Checkout, commit and local changes preserved:
What was implemented and how to disable it:
Input provenance and rights status:
Versions, exact commands, configuration and output locations:
Reference and comparison images, clips, routes and ranges:
Screenshots verified (distance, venue, sidecar path):
Lighting, reflections, performance (p50/p95/p99) and memory:
Failed checks, untested cases and remaining blockers:
Next action, file and expected result:
~~~

## Appendix A. Deferred R&D: COLMAP and 3D Gaussian Splatting (not on the critical path)

**Status: parked.** No milestone depends on this appendix.

- **Do not** run COLMAP on screen-recorded, UI-overlaid or distant timelapse video. Those attempts already failed (waterline Hyatt, Point Loma timelapse).
- **Revisit only if** we acquire **clean, raw, close-range (< 500 m) lateral boat footage** (or stills) with original metadata, locked exposure and focus, no UI, no stabilization crop, sufficient baseline and overlap (~75–85%), and clear rights for training and distribution.
- **Direct photo projection before splats.** The Grande South pilot showed direct projection outscored splats, so any re-entry starts with direct photo projection onto the proxy (rectified, masked, visibility- and depth-tested), and only adds splat-assisted baking if it measurably reduces seams.
- If re-entered, carry over v1's rigor: pinned tool versions in an isolated environment (never inside the Unity project), camera registration targets (≥ 90% cameras, median reprojection ≤ ~1 px), 8–15 control points with held-out checks and a single similarity transform applied once, loss masking, held-out views, no use of splats as relightable materials, and a live-splat experiment only in an isolated project with explicit mirror handling for `PlanarAndRefraction`.
- Full v1 text for these procedures remains in git history (this file, v1).

## References

- [USGS 3DEP](https://www.usgs.gov/3d-elevation-program) and [NAIP imagery](https://www.usgs.gov/centers/eros/science/usgs-eros-archive-aerial-photography-national-agriculture-imagery-program-naip) — free public-domain terrain and orthophotos.
- [OpenStreetMap](https://www.openstreetmap.org/copyright) and [Overture Maps](https://overturemaps.org/) — footprints and attributes; check attribution terms.
- Appendix A only: [COLMAP](https://colmap.github.io/tutorial.html), [gsplat](https://docs.gsplat.studio/main/), [UnityGaussianSplatting](https://github.com/aras-p/UnityGaussianSplatting).
- [Hyatt by Bernard Gagnon](https://commons.wikimedia.org/wiki/File:Manchester_Grand_Hyatt_Hotel,_San_Diego.jpg) and [resort by Ken Lund](https://commons.wikimedia.org/wiki/File:Coeur_d%27Alene_Resort,_hotel_buildings,_east_side.jpg) — earlier texture trial only. Retain credits and modification records.

Approve one convincing moving-camera sector per environment type before replicating it around the coastline. Spend effort on surfaces visible from the water.

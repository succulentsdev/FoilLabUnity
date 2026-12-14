# HDRP performance audit (read-only), `hdrp-migration`

Date 2026-12-14. Nothing in the project was changed. The only things run were read-only queries in the live editor, and one throwaway frame sampler that kept its results in `SessionState`.

## 1. Measurement conditions and limits

| Item | Value |
|---|---|
| GPU / CPU | RTX 3080 (10 GB), D3D12 / i7-9700K, 8 threads |
| Resolution | 2560x1301 Game view, Quality level `PC`, vSync 0, no frame cap |
| Mode | **Editor Play Mode**, Scene view closed, San Diego (`Lake=sandiego`), 600 consecutive frames |
| Not measured | **Coeur d'Alene** (switching venue would change the user's session), a **standalone Development Build**, and the 2 failing `VenueTests` (EditMode tests can't run while the editor is in Play Mode). Treat anything about those as inference. |
| Editor-only overhead seen | `GameView.Render` 5.1 ms, `IMGUIContainer`/`OnGUI` 5.0 ms, `UIElementsUtility.DoDispatch(Repaint)` 5.2 ms, `UIR.DrawChain` 8.3 ms (one sample; part of this is editor chrome, part is the in-game IMGUI/UI Toolkit panels, and the split was not isolated). |

### Frame stats, San Diego, 600 frames (ms unless noted)

| Metric | p50 | p95 | p99 | max |
|---|---|---|---|---|
| Frame delta | 15.1 (66 fps) | 20.4 | 25.9 | **1216** (one hitch) |
| CPU main thread | 13.5 | 18.1 | 22.5 | 1139 |
| CPU render thread | 5.3 | 7.1 | 11.5 | 20.9 |
| GPU | 11.8 | 15.5 | 20.5 | 27.9 |
| Draw calls | 3,390 | 3,528 | n/a | 7,097 |
| SetPass calls | 186 | 359 | n/a | 394 |
| Triangles | 12.3 M | 15.9 M | n/a | 25.3 M |
| GC alloc / frame | 30 KB | 46 KB | n/a | 279 KB (about 590 allocations per frame) |

One-off counter snapshots (Render category) read 3,015 to 4,160 batches, 20 M triangles, 22 M vertices, 1,083 shadow casters, 494 SetPass calls, and 165 render textures holding 1.18 GB.

Memory: Gfx 3.99 GB, textures 4.30 GB, meshes 671 MB, GC heap reserved 2.56 GB, 28k objects, 1,049 materials.

## 2. Verdict

**Mostly CPU main-thread-bound, with the GPU close behind, plus a hitch/spike problem.**

- CPU main 13.5 ms against GPU 11.8 ms at p50. At p95 the two are 18.1 and 15.5, so neither side has real headroom for 90+ fps.
- The render thread (5.3 ms) is not the limiter. Draw submission is heavy (3.4k draws) but absorbed there.
- It is not GC-bound on average (30 KB per frame), but the 1.2 s hitch and the 2.5 GB reserved GC heap point to load or streaming stalls (see item 7).
- 66 fps average with a 26 ms p99 matches "runs poorly". Part of the CPU cost is Editor overhead (see section 1), so confirm in a Development Build before spending effort on items 1 and 7.

## 3. Top root causes, ranked

### 1. In-game IMGUI and UI Toolkit repaint on the main thread (about 5 to 8 ms, **estimated**, partly Editor)
- Counters: `OnGUI` 4.98 ms, `IMGUIContainer` 5.07 ms, `UIElementsUtility.DoDispatch(Repaint)` 5.16 ms, `UIR.DrawChain` 8.33 ms.
- Scripts with `OnGUI` that can be live every frame: `FpsCounter.cs:98` (always-on readout), `BoatDebugHud.cs:69`, `Look/GraphicsTuningPanel.cs:160`, `Look/LookDevMode.cs:213`, plus `SailingSimUI` (UI Toolkit).
- A build would show how much of this is Editor chrome. Even so, IMGUI relayouts every event, so it is the cheapest item to rule in or out.

### 2. Draw and geometry volume: 3.4k draws, 12 to 25 M tris per frame (CPU render 5.3 ms, GPU share large)
- Scene census (read-only, live):
  - 1,807 renderers and 1,595 LODGroups.
  - `Lake shore props`: 1,594 separate renderers (1.38 M tris), **all 1,594 are shadow casters**. Total shadow-casting renderers: 1,761.
  - `Midway` carrier: 121 renderers (404k tris), 89 casters.
  - Terrain: 777k tris (`terrain.near` and `terrain.mid` cast shadows).
- `PropInstancer.cs:238` uses `Graphics.RenderMeshInstanced`, one call per submesh per cell per 1,023 instances. This path bypasses the SRP Batcher and is repeated in each of the 4 shadow cascades and in the mirror view. Instanced draws counted: 2,330.
- `PropInstancer.DrawCell` allocates a new `RenderParams` for every submesh of every drawn cell, every frame (`:233-234`). This is small CPU waste, not a leak.
- Houses (`VenueHouses.cs:21-24`): drawn instanced out to **NearRange 2000 m** per 200 m cell, per variant, per submesh. House props are excluded from shadow casting past 300 m (`SmallShadowReach`, `:52`), which is already good.
- Not verified: the "house_bungalow, 20 materials" and "3,297 Point Loma houses" claims. The live `PropInstancer.Ready` was null in the sampled session, so I could not read per-prop cell and submesh counts.

### 3. Shadow cascades: 4 cascades out to 2,200 m on San Diego
- `SkyWeatherController.cs:164-173` sets `maxShadowDistance` 2200 m, 4 cascades (splits 55 / 264 / 1200 m), only for San Diego. This is already tuned down from 6,500 m, per the comment.
- `FoilLabHDRP.asset`: `directionalShadowsDepthBits: 32`, `maxDirectionalShadowMapResolution: 2048`, `directionalShadowFilteringQuality: 1`, soft shadows on the sun.
- CPU side is modest (`RenderShadowMaps` 1.58 ms, `Shadows.DrawSRPBatcher` 0.89 ms). GPU side is unmeasured, but every one of the 1,761 casters is redrawn into up to 4 cascades.
- `Contact Shadows` are enabled by `SkyWeatherController.cs:180` (35 m reach), and `SSAO` is on in the volume (0.23 ms CPU).

### 4. Water mesh and shader (largest single mesh: 2.89 M tris, ~1.4 M vertices)
- Live: `Water` renderer = 2,889,600 tris, material `FoilLab/Water`, `ZWrite Off`, `Cull Off`, transparent queue (`WaterRealistic.shader:71-80`).
- Mesh comes from `WaterUniformDriver.GridAxisDense` (`:775-815`). The code comment says "Ultra" is 1.39 M vertices, High 0.83 M, Medium 0.56 M, SteamDeck 0.36 M. `EnvironmentView.cs:24` auto-picks the tier.
- The vertex shader loops over `NW = 14` waves per vertex (`Generated/WaterVS.hlsl:8,15`). The fragment shader has about 10 loops and `WaterFS.hlsl` is 1,524 lines (`:66,:91,:691 (3x3 taps),:728,:933,:1018,:1077,:1148,:1361,:1448`).
- No timing was captured for the water alone, so its GPU cost is **not measured**. It is the most probable top GPU item, and the renderer runs `_FL_REFR` plus `_FL_PLANAR` multi-compile variants.

### 5. Planar reflection camera renders every frame (estimated 2 to 4 ms CPU+GPU, **estimate only**)
- `PlanarAndRefraction.cs:91-141`: `RenderMirror` is called from `Update()` (`:88`) every frame, submitted as a full `RenderPipeline.SubmitRenderRequest`.
- Resolution is 0.75 of the main view, ARGBHalf, 24-bit depth, mip chain (`:103-108`). Far plane is 9,000 m on San Diego and 60,000 m elsewhere (`:21-23,73`).
- Already stripped well: `StripForCapture` (`FoilLabPipelineGlobals.cs:288-311`) turns off shadows, volumetrics, SSAO, SSR, contact shadows, motion vectors, custom pass, post, volumetric clouds. LOD bias 0.6 for the mirror.
- Still drawn: terrain, skyline chunks, props, boats. `cullingMask` is the main camera's minus the no-reflect layer (`:119`), and the mirror eye is skipped only when the camera looks above the horizon (`:100-101`).
- `Camera.CustomRender` showed 4.27 ms and `Inl_HDRenderPipelineAllRenderRequest` 4.89 ms on the main thread. These include the mirror and the main-camera work, so the mirror's own share is not isolated.

### 6. Terrain: 777k triangles, two meshes cast shadows
- `terrain.near` 295k and `terrain.mid` 281k tris cast shadows, `terrain.far` 200k does not. Mostly a GPU-side cost, small.

### 7. Memory and spikes
- 1.2 s frame hitch in 600 frames, one 20 ms+ render-thread spike, and p99 frame time 26 ms.
- Gfx memory 3.99 GB, textures 4.30 GB, 165 RTs at 1.18 GB, meshes 671 MB. This is a lot for a 10 GB card that also hosts the Editor. Check for streaming or first-use stalls.
- `AUDIT_CLEANUP_PERF.md` already lists first-use synchronous work (for example `BoatMaterialDetails.cs:328`, `BoatCockpitKit.cs:271` and `CatamaranCrewController.cs:432` use `Texture2D.Apply` and CPU mip generation on first use). Not re-measured here.

### 8. Settings that are already fine (so not the problem)
- SSR off, SSGI off, SSS off, decals off, MSAA 1x, motion vectors off, volumetric fog off, volumetric clouds off by default (`SkyWeatherController.cs:38-39`), dynamic resolution off, ray tracing off, `realtimeReflectionProbes: 0`.
- SRP Batcher on. GPU Resident Drawer **off** (`gpuResidentDrawerSettings.mode: 0`, `FoilLabHDRP.asset:522-523`). Camera AA is SMAA (cheap).

## 4. Draw-call budget tests (`VenueTests`)

Not run (editor in Play Mode). Source of the two budget asserts:
- `VenueTests.cs:160`: `meshes.Count < 120` ("draw calls: chunks per venue").
- `VenueTests.cs:192`: `d.Parts.Count < 150` ("draw calls: detail parts", San Diego).

Likely mechanism (static reading, not confirmed): `VenueSkyline.cs:16,76,97` keys chunks by 500 m cell **and** facade-library set, so the facade variants multiply the chunk count. `VenueDetail.cs:15,48` creates one part per OSM2World texture, and window overlays are separate parts. Materials are not cloned per building (`CityFacades.cs:56-60` and `VenueDetail.cs:127-129` cache by key), so the cost is mesh count, not material count. `WallPbrPacker` was not inspected.

## 5. Fix plan (awaiting approval, none applied)

### Quick wins (settings or tiny code, testable right away)
1. Confirm Editor vs build first: capture the same 600-frame sample in a Development Build, with `FpsCounter`, `BoatDebugHud`, `GraphicsTuningPanel` and `LookDevMode` hidden. This sets how much of items 1 and 7 is real.
2. Hide or gate the always-on IMGUI (`FpsCounter.cs:98` and the debug panels). Expected: up to a few ms of main thread, estimate.
3. Water: drop one mesh tier (High or Medium via `GrowthFor` / `EnvironmentView` tier), and test the wave count `NW` (14). Expected: GPU gain, unmeasured.
4. Mirror: render at 0.5 instead of 0.75 resolution, or every second frame, or cap `_far` below 9,000 m. Expected: 1 to 2 ms, estimate.
5. Shadows: drop to 3 cascades or a shorter `range` than 2,200 m, 24-bit depth instead of 32 (`FoilLabHDRP.asset`), and disable shadow casting on `terrain.mid` and the carrier's small parts.
6. House `NearRange` 2000 m to about 1200 m, and test.
7. Try enabling GPU Resident Drawer for the 1,594 shore-prop renderers (mode 1). Instanced props from `RenderMeshInstanced` are unaffected.

### Structural fixes
1. Merge the 1,594 `Lake shore props` renderers per chunk and material, with one LOD per chunk and no shadow casting on far chunks.
2. Move `PropInstancer` to `BatchRendererGroup` or indirect instancing with GPU culling, so one call covers all cells and cascades. Cache `RenderParams` per cell until its LOD changes.
3. Rebuild the skyline and detail bakes to fit the budgets: merge facade variants into an atlas or texture array so a chunk is one mesh, and merge overlay parts.
4. Water: vertex-shader LOD (fewer waves past about 150 m), and consider tessellation or a clipmap with far geometry replaced by a cheaper shader.
5. Texture streaming and budget: 4.3 GB of textures is heavy, so enable mip streaming and compress what the log flags (for example `chart-na.png`, 4096x3109, is not a multiple of 4 and cannot compress).

### Open measurements still needed
- Coeur d'Alene baseline.
- Development-build baseline.
- Water-only and mirror-only GPU cost (Frame Debugger or GPU capture, needs a paused game).
- The two failing test values (EditMode run with Play Mode stopped).

---

## 6. Follow-up measurements (live A/B in Editor Play Mode, 240-260 frames per phase, noise about +-1 ms)

Constraint from the owner: **do not change how the water looks.** Two edits made earlier in this pass (mirror 0.75 -> 0.5 resolution, Auto water tier Ultra -> High) both alter the water, so they were **reverted**. `git status` shows no code changes from this audit (the audio edits in the tree are not part of it).

| Venue | Phase | Frame p50 | CPU main p50 | GPU p50 |
|---|---|---|---|---|
| **Coeur d'Alene** | baseline | 6.3 ms (158 fps) | 4.9 | 4.8 |
| CdA | all 9 `OnGUI` scripts disabled | 5.8 | 4.4 | 3.9 |
| **San Diego** | baseline (3 runs) | 14.8 / 15.0 / 15.4 | 13.6-14.0 | 14.7-15.5 |
| SD | mirror camera OFF (measure only) | 14.2 | 12.6 | **9.9 (-4.9)** |
| SD | `PropInstancer` OFF (measure only) | **10.8 (-4.0)** | **9.5 (-4.1)** | 10.9 (-3.9) |
| SD | 1,594 "Lake shore props" renderers OFF (measure only) | 13.4 | 11.6 (-2.0) | 12.1 (-2.7) |
| SD | water renderer OFF (measure only) | 15.0 | 13.8 | 12.3 (-2.4) |
| SD | shore-prop + terrain.mid shadow casting OFF | 16.0 | 14.7 | 14.5 (no gain) |
| SD | SSAO volume off | 16.4 | 15.1 | 15.6 (no gain) |
| SD | shadow distance 2200 -> 1000 | 14.9 | 13.6 | 13.6 (about -0.5, within noise) |
| SD | instancer skips off-view non-casting cells (prop draws 400 -> 88) | 16.0 | 14.7 | 15.6 (**no gain, reverted**) |

What this changes in the ranking:
- **San Diego is 2.4x slower than Coeur d'Alene** (15 vs 6.3 ms). The extra cost is spread across props (about 4 ms), the planar mirror (about 4.9 ms GPU), shore-prop chunks (about 2 ms) and water (about 2.4 ms GPU).
- **The mirror camera is the largest single GPU item (4.9 ms)** but it is the water's reflection, so it is off limits unless the owner approves.
- **Shadows and SSAO are not the problem** (no measurable gain), so audit items 3 and the shadow part of quick win 5 are downgraded.
- **OnGUI and the debug HUDs** are only about 0.5 ms; the `OnGUI` time seen earlier is mostly editor chrome.
- **Draw-call count in the instancer is not the cost.** Cutting its calls by 78% changed nothing, so the cost is the geometry the props send through the main view, 4 cascades and the mirror (about 3.6 M tris per view).

### Next candidates that do not touch the water (not applied, need a decision)
1. Cut props' triangle load: lower LOD distances / far LODs for palms, yachts (`motor_yacht_small` 84k tris at lod0) and `j80_sailboat` (67k), and shorten the shadow reach for non-small props. Measurable ceiling is the 4 ms from "PropInstancer OFF".
2. Merge the 1,594 shore-prop renderers per chunk and material (ceiling about 2 ms CPU, 2.7 ms GPU).
3. Water-adjacent, only with approval: keep the mirror's resolution and look, but draw less into it (for example no instanced props beyond a set distance). Ceiling about 4.9 ms GPU.

Test-harness note: San Diego takes several minutes to stream in the editor and the Play Mode session resets to Coeur d'Alene after every recompile, which made A/B runs slow.

### 6b. Prop triangle trim (applied, owner-approved)

`PropInstancer.StandIns` (`Runtime/Landmarks/PropInstancer.cs:47-48`): the swap from the heavy moored boats to their light stand-ins now happens at **60 m** for `motor_yacht_small` (84.7k -> 8.5k tris) and **80 m** for `j80_sailboat` (66.9k -> 2.9k tris), was 110 m for both. Inside those distances both boats are unchanged, so they stay fully recognisable up close.

Measured effect at the San Diego spawn view: **none**. A census of every prop cell with the stand-in rule applied gave 2.06 M triangles with the new distances and 2.05 M with the old 110 m, because no heavy boat sits between 60 and 110 m of the spawn camera. The change only helps when sailing past moored boats in that band. Total frame triangles stayed about 12.5 M (p50 12.7 M vs 12.3 M before; frame time varied 14.8-20.6 ms between sessions, so it cannot resolve a change this small).

Also learned: prop triangles are not what makes "PropInstancer OFF" worth 4 ms. At spawn the whole prop set is only about 2 M triangles (sailboat_cruiser 348 instances = 0.99 M, motor_yacht_40m 58 = 0.49 M, palms and buoys the rest), so the cost is more likely the many small cells, alpha-tested palm and shrub foliage, and their shadow casting inside 300 m. That needs a proper GPU capture to confirm.

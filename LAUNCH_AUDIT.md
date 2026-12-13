# Foil Lab (FoilLab-hdrp): launch audit

Read-only static audit. Checkout `FoilLab-hdrp`, branch `hdrp-migration`, HEAD `4379ac2`, 2026-12-13. Working tree also holds uncommitted edits to `TerrainGround.shader`, `SkyWeatherController.cs`, `ShoreBoulders.cs`, `FoilSim.cs`/`SimTypes.cs` and the new `VenueProp*` files. I read those as they are on disk.

**Method and limits.** I read code, shaders, assets, scene YAML and the existing test logs (`Logs/orbital-base.xml`, `Logs/orbital-95.xml`). I did not run Unity, capture frames or profile. Only one source of measured data exists: the `ShotTool perf` lines in `Logs/*.log`, which are editor render timings (AGENTS.md says to label them estimates). Every "ms" figure below is therefore either quoted from those lines or marked *estimate*. Line numbers are from the working tree.

**Relation to `AUDIT_CLEANUP_PERF.md`** (written at `74bb3df`). I re-checked its headline items against the tree. Already fixed, so left out here: debug panels gated behind `UNITY_EDITOR || DEVELOPMENT_BUILD` (`GraphicsTuningPanel.cs:53`, `BoatDebugHud.cs:34`, `VisualPresets.cs:126`, `WeatherDriver.cs:70`), lens flare off (`FoilLabHDRP.asset:272-273`), light caps lowered (`:309-319` = 4 dir / 64 punctual / 32 shadow requests), the water-graph spike deleted, `FantasyFeatures.cs` deleted. Not re-verified: its P0-3 (FFT mip build on the main thread; `FftOceanUpload.cs` gained 64 lines since).

---

## 1. Performance and bottleneck audit

### 1.1 Only real data: CdA is a triangle-bound scene, and trees are ~85% of it
`ShotTool perf` lines from `Logs/*.log` (CdA, Ultra):

`render 24.1 ms, batches 495, draw calls 495, setpass 140, tris 5.46 M, trees lod0 6136 lod1 30151 far 18758`

Per-tree triangle counts come from the `ConiferKit.cs` header (LOD0 ~300-310, LOD1 ~85-95):
- LOD0: 6,136 x ~305 = **~1.9 M tris**
- LOD1: 30,151 x ~90 = **~2.7 M tris**
- Together ~4.6 M of 5.46 M, so trees are about **84% of the frame's triangles** (far cones add more).
- San Diego frames in the same logs run 0.29-0.36 M tris and 98-247 batches, so the cost is a CdA/forest problem, not a global one.

Code behind it:
- `TerrainView.cs:299` `TreeLod0 = 220f, TreeLod1 = 1500f`. LOD choice is **per tile** by `b.bounds.SqrDistance(camera)` (`:598-603`). Any tile whose bounding box is within 1,500 m draws *every* tree in it at 90 tris, including trees far inside the tile.
- `ConiferKit.cs:150,171` `whorls = lod==0 ? 14-15 : 6`, `per = lod==0 ? 5 : 3`, 4 tris per card.
- Each tile is one `Graphics.RenderMeshPrimitives(rp, mesh, 0, b.count)` (`TerrainView.cs:605`), so draw calls are fine. Triangle and shadow cost are the problem.
- Shadow casting for trees comes from the bake's `CastShadow` flag (`TerrainView.cs:224`). I did not check which tree batches carry it. If they do, a 90-tri tree is redrawn per cascade. Check this first.

### 1.2 Top 5 optimizations by FPS payoff

| # | Change | Where | Expected effect |
|---|---|---|---|
| 1 | **Cut the CdA tree triangle budget.** Per-tile LOD is too coarse. Options in order of effort: (a) `TreeLod1` 1500 -> ~700 and `TreeLod0` 220 -> ~120; (b) add a 12-tri crossed-card LOD2 between LOD1 and the bake cone; (c) force `ShadowCastingMode.Off` for LOD1/LOD2 batches. | `TerrainView.cs:299, 598-605`, `ConiferKit.cs` | Largest single win. Halving LOD1 range roughly quarters its area, so ~2 M tris saved *(estimate)*. Possible visible pop: check from the helm camera. |
| 2 | **Throttle the planar mirror.** A full second HDRP camera render every frame at 0.75 scale, ARGBHalf, with mips. | `PlanarAndRefraction.cs:78, 87, 91` | Likely the next-largest GPU cost after the main view *(estimate, unmeasured)*. 0.5 scale on Mid tier, every 2nd frame while the eye is slow, a tight `cullingMask`. Keep `autoGenerateMips`: `WaterRealistic.shader:590` samples it with `SAMPLE_TEXTURE2D_LOD`. |
| 3 | **Make volumetric clouds a tier decision.** `enableVolumetricClouds = true` by default (`SkyWeatherController.cs:39`), 32-36 primary steps, 3-4 light steps, micro-erosion, cloud shadows (`:296-308`), plus volumetric fog (`:308`) and the `CloudLayer`. The old audit recorded this default as `false`. | `SkyWeatherController.cs:39, 296-308`; `FoilLabHDRP.asset:229` (`supportVolumetricClouds: 1`) | Typically a multi-ms pass at 1440p *(estimate)*. Ship `false` below an "High" tier; keep the baked `CloudLayer` as fallback. Measure first (see 4.10). |
| 4 | **FFT ocean upload off the main thread.** CPU mip chain plus `SetPixelData`/`Apply` for 2 cascades at 30 Hz on the main thread (prior audit P0-3). | `FftOceanUpload.cs`, `SpectralOcean.cs` `FillGpu` | Removes a 30 Hz frame-time sawtooth. [HIGH-RISK]: physics reads the same arrays and `GerstnerGpuParityTests` pins the layout. Do it only with a Profiler capture and the parity tests as the gate. |
| 5 | **Shadow budget.** San Diego now renders shadows out to **6,500 m** with 4 cascades (`SkyWeatherController.cs:163-168`, uncommitted) and the bake flags `terrain.mid` as a caster (`bake_venue_ground.py` `CAST_MID`, `TerrainGround.shader` new `ShadowCaster` pass). Every cascade re-renders the mid terrain ring and any casting prop. | `SkyWeatherController.cs:163-168`, `TerrainGround.shader:~214-245` | SD-only, so it cannot hurt other venues, but it lands on the benchmark venue. Make the range a quality-tier value; drop to ~2,500 m on Mid. Check `shadowResolutionDirectional` in `FoilLabHDRP.asset:335` (I did not read the value). |

### 1.3 Per-frame allocations and lookups (what is left)
A scripted scan of every `Update/LateUpdate/FixedUpdate/OnGUI` body found 57 flagged lines. Almost all are fine. The ones worth touching:

| Location | Issue | Verdict |
|---|---|---|
| `TerrainView.cs:587` | At night, `foreach` over `TerrainLookData.GroundNight` with a string compare `e.Name == "uHazeDensity"` every frame, then `SetFloat`. Prior audit P1-8, still there. `:569-575` also still does `WaterMaterial.GetVector(uMoonDir)` then `SetVector` x2 on every terrain material per frame. | Small, trivial fix (resolve once in `ApplyMode`). |
| `TerrainView.cs:591` | `Camera.main` per frame. | Cached internally by Unity 2020+; ignore. |
| `DeckWalkController.cs:607,618` | `new GUIContent(...)` plus `CalcSize` in `OnGUI` while a prompt shows. | GC every IMGUI pass during deck-walk prompts. Cache by string. |
| `R2akRace.cs:252-255`, `SkyWeatherPanel.cs:40-43` | `new GUIStyle`/`GUIContent` in `OnGUI`; `FindFirstObjectByType` polling every 32nd frame. | Dev-only after the gating fix. Low. |
| `WaterStyleDriver.cs:17` | `GetComponent` every frame while the target is missing. | Low. |
| `Sim/HobieRig.cs:62-119` | `new Rod(...)` in `Update`. `Rod` is a `struct` (`HobieRig.cs:11`). | **No allocation.** Ignore. |
| `EnvironmentView.cs:510` | `new FftOceanUpload()` inside `LateUpdate`, guarded by `== null`. | Once. Ignore. |

Confirmed clean: `FoilLab.Sim` allocates nothing per step; `SimRunner.cs:137` allocates only on the NaN-reset path.

### 1.4 GPU resource lifetime (missing `Release`/`Destroy`)
Scanned every runtime file that creates `RenderTexture`, `Mesh`, `Texture2D`, `Material` or `ComputeBuffer` and counted releases and lifecycle methods. Nothing here causes a per-frame leak. Items that never release:

| File | What | Severity |
|---|---|---|
| `Presentation/Hdrp/FoilLabPipelineGlobals.cs:34, 183-189` | Static `RenderTexture _cube, _face` (ARGBHalf cube plus a 24-bit-depth face), created once and never released. | Low in a player. In the editor with domain reload off they pile up per Play. |
| `Landmarks/CdaProps.cs:40`, `CityFacades.cs:41-52`, `VenueHeroes.cs:134-143` | Static `Dictionary<string, Material>` caches that are never destroyed. Reads are null-checked, so a destroyed material is rebuilt. | Low, but the statics pin the facade textures across venue switches. |
| `CityFacades.cs:41-52` | The cache key is `e.name` (plus `#bay` for San Diego) and **ignores `baseMat`**. A second caller with a different base material silently gets the first caller's material. | Latent bug, not a leak. Key on `(baseMat.GetInstanceID(), name)`. |
| `Landmarks/ConiferKit.cs:22-23` | Static mesh `Cache` and the atlas/normal `Texture2D` are process-lifetime. | By design. ~1 MB. |
| `Presentation/FantasyWaterworks.cs`, `FantasyMapViewSetpieces.cs` | Create meshes/materials with no `OnDestroy`. | Fantasy venues are deferred (AGENTS.md); skip. |
| `Presentation/FantasyEffects.cs`, `FantasyMapView.cs` | `ComputeBuffer`s. The prior audit confirmed `Dispose`/`OnDestroy`. | OK. |

Verified OK: `PlanarAndRefraction.cs:90,162` releases and destroys the RT; `FftOceanUpload.cs:190-194` releases `_fa/_fb/_fd`, the material and the command buffer; `TerrainView.OnDestroy` (`:629-638`) destroys textures, materials and meshes; `TerrainGroundView` destroys its meshes (`:142-146`).

---

## 2. Cross-venue visual and shader consistency

The risk pattern: **shared shaders read global floats that are set per venue by one component, and venue checks are hard-coded as `lake == "sandiego"` strings in shared code.** Four concrete problems, then a hack inventory.

### 2.1 [BUG] Venue look globals go stale when the next venue has no `LakeShoreProps`
`SetTerrainLook(lake)` (`ShoreBoulders.cs:~192-201`) sets these shader globals:

| Global | Value | Shader consumer |
|---|---|---|
| `_FlSnowLine` | Tahoe 430, else 0 | `TerrainGround.shader:116` |
| `_FlCliffTint` | Garda 0.8, else 0 | `TerrainGround.shader:121` |
| `_FlBedSilt` | SD 1, else 0 | `TerrainGround.shader:145` |
| `_FlSheenCut` | SD 0.75, else 0 | `TerrainGround.shader:164` |
| `_FlCoastal` | SD 1, else 0 | `TerrainGround.shader:126-140` (new, uncommitted) |
| `_FlRippleCut` | CdA/SD 0.85, else 0 | ground shader |
| `_FlShoreFoamCut` | CdA 0.85, else 0 | `WaterRealistic.shader:101, 646, 677-678` |

It runs only from `LakeShoreProps.Start`. The component is created only if `Boot` (`ShoreBoulders.cs:106`) passes. Boot bails when `DeferWorldForMenu`, `TestMode`, `Game == "fantasy"` or **`!Lakes.ContainsKey(FoilLabLaunch.Lake)`**. The `Lakes` table (`:85-96`) has no entry for `sydney`, `goldengate`, `ocean`, `r2ak` or the `""` default, all of which the scene's lake list serves (`Scenes/FoilLab.unity:1558-1700`).

Shader globals survive `SceneManager.LoadScene`. Failure scenario: sail San Diego (silt bed, coastal strata, no sheen), pick "Change boat/venue" (`SailingSimUIHost.cs:194`), pick Sydney or any fantasy map. `_FlBedSilt=1`, `_FlCoastal=1`, `_FlSheenCut=0.75`, `_FlRippleCut=0.85` all stay on and the new venue renders with San Diego's ground grade. The same applies to going CdA -> Sydney (`_FlShoreFoamCut` 0.85 leaks into the water shader).
**Fix:** call `SetTerrainLook` for every scene load from a static hook (before the `Lakes` guard), with all seven globals reset to 0 for unknown ids.

### 2.2 [BUG, verify in play] `MapEnvironmentController` is only re-installed for San Diego
`MapEnvironmentController.cs:104-111`: `Install()` (AfterSceneLoad) creates the controller once per process, but `InstallForScene` (every later scene load) calls `EnsureController()` **only when `Lake == "sandiego" && InGame && !TestMode`**. The scene has no reference to the component (0 GUID hits in `FoilLab.unity`), so after the menu reloads the scene the controller exists only for San Diego. For any other venue, `look.exposureBias`, `look.fogMul`, wave/wind/clarity profile values and bloom stop being applied after the first venue switch. Verify with `FindFirstObjectByType<MapEnvironmentController>()` after picking Tahoe from the menu. If it returns null this is a launch blocker for every non-SD venue.

### 2.3 [DEAD CONFIG] All 14 map profiles write a bloom that never renders
- Every `Resources/MapProfiles/*.asset` has `overrideBloom: 1, bloomIntensity: 0.15, bloomThreshold: 1.8` (14/14 identical).
- `ApplyBloom` (`MapEnvironmentController.cs:~188-197`) writes it to the first Volume that is **not** under a `SkyWeatherController`, i.e. the scene volume at priority 0 (`FoilLab.unity:1779`).
- `SkyWeatherController.cs:220-223` creates its own runtime Bloom at **priority 100** with intensity 0.085, threshold 1.15, scatter 0.54, and these are `Override`n, so they win.
- The static asset `Resources/FoilLabHDRPVolume.asset` carries yet another Bloom (threshold 1.2, intensity 0.2, scatter 0.7) and `Tonemapping mode 0` (None), also dead under the runtime ACES profile.

Net: bloom is identical on every map (0.085/1.15), the profile fields are no-ops, and anyone tuning them will see nothing. Pick one owner, ideally the profile: pass `p.bloomIntensity/threshold` into `SkyWeatherController` instead.

### 2.4 Hard-coded venue branches inside shared rendering code
| Where | Hack | Regression risk |
|---|---|---|
| `SkyWeatherController.cs:158-169` | `if (Lake == "sandiego")` adds an `HDShadowSettings` override: range 6500, 4 cascades at 55/264/1200 m. Every other venue gets HDRP's defaults. | Other venues have no authored shadow range at all, and CdA/Tahoe may be far off the cost/quality of SD. Make a per-venue table. |
| `SkyWeatherController.cs:505` | `relief = Lake=="sandiego" ? lowSunRelief - 1.15f : lowSunRelief` (0.6 -> -0.55). A sunset exposure hack inside the shared exposure path. | Any other harbor venue (Auckland, Newport, Solent, Kiel) inherits the *non-SD* sunset exposure with no tuning. |
| `SkyWeatherController.cs:584-593`, `VenueAtmosphere.cs:20` | Marine haze: `HazeMul 1.8`, `MinHazeTop 380 m`, albedo `(0.84,0.91,1.0)`, `MiddayLift 0.1`. Only `"sandiego"` has an entry; all else is `Default`. | Newport, Solent, Auckland, Golden Gate (also marine) read as clear-air lakes. Fine for now, but it is an unfinished table, not a design. |
| `MapEnvironmentController.cs:110` | SD-only install (see 2.2). | See 2.2. |
| `Terrain.shader:430, 458, 472` | `_FlHarborActive` (a global float set by SD's reflection probe, `ShoreBoulders.cs:229`) switches lamp luminance **550 vs 70** (`lampL`) and the window-bar overlay. The probe exists only for SD; `OnDestroy` resets it (`:235`). | Safe today (reset on destroy). If a second harbor gets a probe, the 550 cd constant is SD-tuned. |
| `CityFacades.cs:45-53` | `bay = FoilLabLaunch.Lake == "sandiego"` changes glass `_FacadeGlassRemap` to `(0,1,0.14,0.30)` and the cache key. | Contained by the `#bay` key. Fine. |
| `VenueHeroes.cs:~131` | Hero facade remap `(0f,1f,.18f,.30f)` and `_FacadePbr (.20,.87,.16,1)` hard-coded for every hero. Heroes exist only for SD today. | The first non-SD hero will inherit SD's glass look. |
| `Terrain.shader:387, 416` | `_FacadeGlassRemap.w > 0.001` is the flag for "harbor palette": warm lit faces, cool shaded faces. A material-keyed branch, not a venue branch. | Safe, but the **default** (`_FacadeGlassRemap.w = 0`) is the CdA look, so CdA is the implicit baseline. |
| `TerrainView.cs:36, 103, 137, 212, 216, 258` | Six `cda` / `sfbay` conditions: the CdA bake filter, CdA conifers swap, and "sfbay: drop bake trees (wrong biome)". | Intentional per-venue content. Keep, but list them in one place. |
| `WeatherDriver.cs:92, 107` | Falls back to the **CdA** `GeoFrame` and `"cda"` id when the lake is unset or unknown. | A venue with a missing `GeoFrame` silently gets Idaho's sun/weather latitude. |

### 2.5 What is consistent (no action)
- `WaterRealistic.shader` has no venue hard-codes of its own: every venue input is a global (`_FlShoreFoamCut`) or a profile value (`MapEnvironmentController`). It is the cleanest of the four.
- `Terrain.shader` and `TerrainGround.shader` declare their per-venue globals outside `UnityPerMaterial` (`TerrainGround.shader:44-47` and the new `_FlCoastal`), so they are not SRP-Batcher-breaking per-material data. Good.
- The new `TerrainGround` `ShadowCaster` pass (uncommitted) is only drawn for meshes the bake flags with FLTG flag 1 (`TerrainGroundView.cs:81`), so venues whose bakes lack the flag pay nothing. Only the SD bake sets it (`CAST_MID`). The curvature constant `0.87 / (2*4459700)` is duplicated across `Terrain.shader` and this pass; keep them in sync.

---

## 3. Broken tests and repo hygiene

Baseline from `Logs/orbital-base.xml` (2026-12-13): 7 failures: `FleetAccelerationBenchmark`, `EveryClassHasANeutralTuningAsset`, `WiredInSceneLakeLists` x5. All three diagnoses below are reproduced from the file contents. The logs and sources agree; I did not re-run Unity.

### 3.1 `EveryClassHasANeutralTuningAsset` (the "Hobie 1.25" failure)
- **Message:** `totalMass` 1.25 where the test expects 1.0 (`orbital-base.xml:1654-1656`, "strings differ at index 47"). It stops at `hobie` only because `BoatClasses.Ids` (`BoatClasses.cs:10`) starts with `hobie`.
- **Root cause:** the test is stale. `PerfAndTuningTests.cs:62-75` asserts every `Resources/BoatTuning/<id>.asset` serialises identically to a default `BoatTuningPreset`. Commit `efb7a96` (2026-12-11, "Sail realism ... per-boat tuning presets") shipped deliberately non-neutral presets. **All 16 assets** set `sheetSeconds > 0` (default 0) and `addedSurge: 3` (default 1): ac72 8, ac75 6, f50 5, hobie 3, and so on. Many also set `sailFillTau` and `totalMass` (`hobie` 1.25, `hobie16` 1.35, `ac40`/`nacra17` 1.1, `ac50` 1.2). Fixing hobie's mass alone cannot turn this green.
- **Cleanest fix:** do **not** zero the assets (that would undo the sail-realism work). Rewrite the test to assert what is still true: the asset exists for every id, every field is inside its `[Range]`, and a small allow-list of fields may differ from default (`totalMass`, `sailFillTau`, `sheetSeconds`, `addedSurge`, `inertia`). Rename it `EveryClassHasAValidTuningAsset`. Needs Grant's call on that allow-list. AGENTS.md says to avoid editing data just to pass tests, and here the test is what changed meaning.

### 3.2 `FleetAccelerationBenchmark` (AC75 @ 18 kt)
- **Message:** `ac75 @18  Expected >= 23.835, was 22.267` (`orbital-base.xml:788-790`), asserted at `FleetPhysicsBenchmarkTests.cs:51`: `t.T90 >= b.T90 * 0.9`. So baseline T90 = 26.48 s and the tuned AC75 reaches 90% in 22.27 s, which is 16% *quicker*.
- **Root cause (partly inferred):** `T90` is "time to 90% of *that run's own* steady speed" (`:28-29`, `Reach(sp, 0.9 * r.Steady)`). The metric is self-relative, so any change in the tuned run's steady speed or takeoff timing moves `T90` even if the boat accelerates no faster in absolute terms. ac75's preset differs from neutral only in `sheetSeconds: 6` and `addedSurge: 3` (the same `addedSurge` as ac72, which passes), so the likely mechanism is a lower or earlier-settling tuned steady speed at 18 kt. I could not confirm this: **the test prints its table only after the loop** (`:55`, `Debug.Log(sb)`), and an `Assert` failure skips it, so the baseline/tuned numbers are not in any log.
- **Cleanest fix:** (1) move `Debug.Log(sb)` into a `finally` so the table survives a failure and read the ac75 @18 row first; (2) change the assertion to an absolute comparison, e.g. "tuned speed at `t = b.T90` is not above baseline speed x 1.1" or compare T90 against the **baseline's** steady speed: `Reach(spTuned, 0.9 * b.Steady)`. That is what "a heavier, lagged boat never builds speed faster than baseline" actually means (`:48`). Avoid loosening the 0.9 factor.

### 3.3 `WiredInSceneLakeLists` x5 (sandiego, auckland, newport, solent, kiel)
- **Root cause (confirmed):** **CRLF line endings**, not missing wiring. `Scenes/FoilLab.unity` in the working tree is CRLF (`git ls-files --eol`: `i/lf w/crlf`; core.autocrlf=true; `.gitattributes` forces LF only for `*.cs`, `:2`). The test searches for the literal `"- id: sandiego\n"` (`VenueTests.cs:268`). In the file the text is `- id: sandiego\r\n`, so `IndexOf` never matches, `entries` stays 0 and the failure is at `:277` (`entries >= 1`). I reproduced this with Python on the actual scene: 0 hits for all five ids, while `Scenes/FoilLab.unity:1663` contains the full `sandiego` block with `bakePath`, `demNearPath`, `groundPath` all present. The scene wiring is correct.
- **Cleanest fix:** (1) in the test, `scene = scene.Replace("\r\n", "\n")` after `ReadAllText` (`VenueTests.cs:262`); (2) add `*.unity text eol=lf`, `*.asset text eol=lf`, `*.prefab text eol=lf`, `*.meta text eol=lf` to `.gitattributes` so Windows checkouts stop rewriting Unity YAML (a CRLF scene is also the reason `git diff` shows CRLF warnings on every touched Unity file). The lakes block also lists `ocean/sydney/goldengate/r2ak/tahoe/...`; the test's `Ids` covers only the five harbor venues.

### 3.4 Large assets in `Resources/` to migrate before a Steam build
Everything reachable from `Resources/` is built into the player and loaded as a unit on first `Resources.Load`. Measured on disk:

| Item | Size | Why it hurts | Target |
|---|---|---|---|
| `Resources/VenuePropLibrary.asset` (new, uncommitted) -> **104 referenced assets** in `Art/VenueProps` | **104 MB** (Trees 50, Boats 41, Waterfront 14); 82 MB is source textures | One `Resources.Load` (`VenuePropLibrary.cs:65`) pulls the library's whole closure for all venues into memory: the cruise ship (4.0 MB mesh), the carrier (3.3 MB), the frigate (3.3 MB) and the Douglas-fir packs load even on a lake. | Split per venue; reference the venue's library from `VenueCatalog`/a per-venue ScriptableObject loaded only for that venue, or use Addressables/AssetBundles. Cap prop textures at 1K and drop unused LODs. |
| `Resources/BoatPbrLibrary.asset` -> **29 textures** under `Art/Materials/BoatPBR` | **153 MB** source PNG; each imports at `maxTextureSize 2048` (up to ~5.6 MB BC7 with mips *(estimate)*, so ~160 MB if all 29 are 2K) | Loaded by `BoatPbrLibrary.Load()` (`:22`) for every boat. Many are 11-15 MB sources of detail/albedo for boats the player may never pick. | Load per boat class, or bundle per class; reduce rope/cable/steel to 1K. |
| `Resources/CityFacadeLibrary.asset` -> 16 textures | **39.7 MB** source | Used by every venue with a skyline. Reasonable, but 5 sets x 2K. | Keep; check imported size. |
| `Resources/Skylines/` | **8.0 MB**: `sandiego-detail.bytes` 5.0, `sandiego.bytes` 0.58, `kiel.bytes` 0.40, `auckland` 0.29, `solent` 0.20, `newport` 0.17, plus `Detail/*.png` 1.4 MB | Loaded by `VenueSkyline.cs:20` / `VenueDetail.cs:19` via `Resources.Load<TextAsset>`. Per-venue data, shipped for all. | **Move to `StreamingAssets/baked/skylines/`** and load with `FoilLabBakedStream.LoadSync` (as `CdaCity.cs:35`, `VenueHeroes.cs:36` already do). |
| `Resources/FoilLabMenu/` | **1.0 MB** | Duplicates `StreamingAssets/menu` (4.3 MB), per the prior audit §1.12. | Delete one copy. |
| `Resources/FoilLabHDRPVolume.asset` | 16 KB | Dead under the runtime profile (see 2.3). | Remove from `Resources/` or document as parked. |

Already correct: `Data/Baked` is stripped from the scene and copied to `StreamingAssets/baked` by `FoilLabWebGLStreamBuild.cs` (a `Windows` build copies to `<name>_Data/StreamingAssets/baked`, `:77-91`). The seven ground bakes are ~10 MB each (`Data/Baked/terrain-ground-*.bytes`, 6.9-11.0 MB) and the tracked `.bytes` are Git LFS (`.gitattributes:3`), so a fresh checkout without LFS gets pointer files. `Data/` is 346 MB and `Art/` 309 MB. The `FoilLabBakedStream` cache is cleared on venue change (`SailingSimUIHost.cs:194`).

Hygiene notes:
- Untracked: `Assets/FoilLab/Art/VenueProps/` (104 MB), `Shots/`, `tests-ocean.xml`. Repo root (`FoilLabUnity`): `tests-sail.log`/`.xml`, `uss-midway.zip`. Keep the logs and zip out of git.
- 47 `Shader.Find` call sites remain (prior P2-10). A shader missing from `Resources/FoilLabShaderRefs.asset` renders pink in the player only. Add the EditMode test that every `Shader.Find("...")` literal is in the refs asset.

---

## 4. 80/20 pre-launch punch list (top 10, ordered by payoff / effort)

Each brief is meant to be pasted into a fresh session. Effort: S under ~1 h, M a half day, L a day or more.

**1. Windows player smoke build + shader-refs guard.** *Payoff: catches pink shaders and missing venue data that no EditMode test can. Effort S.*
- Brief: Add an EditMode test that every `Shader.Find("...")` literal under `Assets/FoilLab/Runtime` appears in `Resources/FoilLabShaderRefs.asset`. Then run FoilLab/Release > Refresh shader references > Build Windows (x64) into a **new** folder.
- Launch the player on CdA, San Diego and Hood River for 60 s each; check `Player.log` for shader errors and that `<name>_Data/StreamingAssets/baked` holds the venue `.bytes`.
- Done when: all three venues render with no pink and no "file not found" lines; report the build size.

**2. Green the EditMode suite.** *Payoff: a trustworthy gate for everything below. Effort S.*
- Brief: Fix the three failing groups per LAUNCH_AUDIT 3.1-3.3: normalise CRLF in `VenueTests.WiredInSceneLakeLists`; add `*.unity/*.asset/*.prefab/*.meta text eol=lf` to `.gitattributes`.
- Rewrite `EveryClassHasANeutralTuningAsset` as a range/allow-list check (ask Grant for the allow-list). Move `Debug.Log(sb)` in `FleetAccelerationBenchmark` into a `finally`, read the ac75 @18 row, then compare against the baseline's own 90% speed.
- Done when: 575 total with 0 failures; do not edit any boat tuning asset or golden data.

**3. Reset venue look globals on every scene load.** *Payoff: stops one venue's ground/water grade leaking into the next. Effort S.*
- Brief: Move `SetTerrainLook` (`ShoreBoulders.cs:~192-201`) to a `static void VenueLook.Apply(string lake)` called from a `sceneLoaded` hook before the `Lakes.ContainsKey` guard in `Boot` (`:106`), covering fantasy, `TestMode`, and unknown ids.
- Reset all seven globals (`_FlSnowLine, _FlCliffTint, _FlBedSilt, _FlSheenCut, _FlCoastal, _FlRippleCut, _FlShoreFoamCut`) and `_FlHarborActive` to 0 for any venue that does not set them.
- Done when: a play session San Diego -> Sydney -> Tahoe shows no silt bed or coastal strata on the later venues; add a test that applying a venue then `""` returns every global to 0.

**4. Cut the CdA tree triangle budget.** *Payoff: biggest FPS gain on the forest venue (trees ~84% of 5.46 M tris). Effort M.*
- Brief: In `TerrainView.cs:299,598-605` and `ConiferKit.cs`, lower `TreeLod1` to ~700 m and `TreeLod0` to ~120 m, add a 12-tri crossed-card LOD2, and force shadows off for LOD1/LOD2 batches. Check first which tree batches carry the bake's `CastShadow` flag.
- Capture the CdA `look0-2` shots (`Tools/CaptureSanDiego.ps1` style, new output folder, daylight `-Sun 42`) before and after.
- Done when: `ShotTool perf` tris drop below ~3 M with no visible popping from the helm camera; report before/after tris and render ms (as editor estimates).

**5. Throttle the planar mirror.** *Payoff: second full camera render removed from half the frames. Effort S.*
- Brief: In `PlanarAndRefraction.cs:78-91`, add a tier value: scale 0.75 -> 0.5 on Mid, render every 2nd frame when the camera speed is low, and restrict `cullingMask` to sky, terrain and boats. Keep `autoGenerateMips` (`WaterRealistic.shader:590` samples mips).
- Compare water reflections at sunset (`-Sun 7`) and daylight on San Diego and CdA before and after.
- Done when: the reflection is visually unchanged at default tier and the mirror pass costs less in a Profiler capture.

**6. Make volumetric clouds a quality tier.** *Payoff: removes a multi-ms pass on mid hardware. Effort S.*
- Brief: `SkyWeatherController.cs:39` defaults `enableVolumetricClouds = true`. Set it from `quality` (`:40`, `DetectTier`): on for High only; the baked `CloudLayer` carries the sky otherwise. Consider `supportVolumetricClouds: 0` in a Mid HDRP asset (`FoilLabHDRP.asset:229`).
- Measure the pass with a Profiler/PIX capture on Hood River, day, helm camera, 60 s, High vs Mid.
- Done when: Mid tier has no volumetric-cloud cost and the sky still reads correctly at sunset and noon.

**7. Fix the look pipeline owner (controller install + dead bloom).** *Payoff: every non-SD venue gets its authored profile; one place to tune bloom. Effort S-M.*
- Brief: In `MapEnvironmentController.cs:104-111` make `InstallForScene` call `EnsureController()` for every in-game venue (not only San Diego). Pass `p.bloomIntensity/threshold` into `SkyWeatherController` (`:220-223`) and delete the dead scene-volume write in `ApplyBloom`.
- First confirm the bug: pick Tahoe from the menu and log whether a `MapEnvironmentController` exists.
- Done when: switching venues keeps the controller alive, and changing a profile's `bloomIntensity` visibly changes bloom.

**8. Slim `Resources/` for the Steam build.** *Payoff: lower install size, load time and RAM. Effort M.*
- Brief: Move `Resources/Skylines/*.bytes` to `StreamingAssets/baked/skylines/` and load through `FoilLabBakedStream.LoadSync` (`VenueSkyline.cs:20`, `VenueDetail.cs:19`). Delete the duplicate `Resources/FoilLabMenu` art.
- Split `VenuePropLibrary` per venue so a lake build does not load the cruise ship, carrier and frigate. Cap `Art/VenueProps` textures at 1K and BoatPBR rope/cable/steel at 1K.
- Done when: the Windows build size drops, a CdA launch no longer loads San Diego props (check with the Memory Profiler), and all venue tests still pass.

**9. Move the FFT mip/upload off the main thread.** *Payoff: removes the 30 Hz frame-time sawtooth. Effort L, high risk.*
- Brief: In `FftOceanUpload.cs` and `SpectralOcean.cs` `FillGpu`, build the mip pyramid on the worker thread when the slot is synthesised and upload only on the main thread. `GerstnerGpuParityTests` must stay green.
- Profile first with a Profiler capture on a 20-knot sea; skip the task if the sawtooth is under ~0.5 ms.
- Done when: the main-thread cost of `FftOceanUpload` drops measurably and the parity tests pass with the physics arrays unchanged.

**10. Venue look table (one data file, not string checks).** *Payoff: new venues stop inheriting San Diego's tuning or CdA's defaults. Effort M.*
- Brief: Extend `VenueAtmosphere` into a per-venue record holding shadow range, `lowSunRelief` delta, haze, midday lift, glass remap and probe flag. Replace the `lake == "sandiego"` branches at `SkyWeatherController.cs:158, 505`, `CityFacades.cs:45` and `VenueHeroes.cs:~131`.
- Give Auckland, Newport, Solent and Kiel real values (they are marine harbors with no entry today) and review each at `-Sun 7` and `-Sun 42`.
- Done when: no `"sandiego"` literal remains in shared rendering code and San Diego captures are pixel-identical before and after.

---

### Not covered / follow-ups
- No profiler data exists for the player. Items 1.2 #2-#5 and punch-list 5/6/9 need a Hood River, CdA and San Diego capture first (day, Ultra, helm camera, 60 s) before any claim of an FPS gain is made.
- I did not read `WaterRealistic.shader` line by line for ALU cost, `FoilLabHDRP.asset` shadow-map resolutions, or the Fantasy venues (deferred per AGENTS.md).
- Sailing feel (physics tuning) is outside a static audit. The only evidence is the benchmark in 3.2; the full baseline-vs-tuned table needs the `finally` fix to appear.

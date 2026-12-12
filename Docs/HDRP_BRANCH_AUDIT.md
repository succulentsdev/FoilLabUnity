# Foil Lab — HDRP Branch (`hdrp-migration`) Technical Audit

- **Target Branch & Worktree:** `hdrp-migration` at `FoilLab-hdrp/` (HEAD `1177d73` + 18 modified tracked files & 2 untracked PlayMode test files).
- **Engine / Pipeline:** Unity `6000.3.30f1`, HDRP `17.3.0`, Input System `1.20.1` (`activeInputHandler: 1`).
- **Audit Mode:** Strictly read-only inspection (zero source, shader, asset, scene, or package modifications).
- **Structural Health Checks:**
  - `.meta` integrity: **0** missing `.meta` files, **0** orphan `.meta` files.
  - Broken GUIDs inside `Assets/FoilLab/`: **0** (all **171** unresolved GUIDs live inside the 7 dead URP assets in `Assets/Settings/`).
  - Pure C# Sim Core (`Assets/FoilLab/Runtime/Sim/FoilLab.Sim.asmdef`): **PASS** (`noEngineReferences: true`, zero `UnityEngine` / `UnityEditor` references across all 43 `.cs` files).

---

## 1. Top 5 Highest-Impact Fixes

1. **Eliminate 254.95 MiB Eager Scene Payload, Redundant Title-Menu World Build, & 58 MB Eager Class-Boat/Cloud Startup Work**
   - `Assets/FoilLab/Scenes/FoilLab.unity` directly serializes 97 unique `.bytes`/`.json` `TextAsset`s (**254.95 MiB**, `267,337,881 B`) — with the `lakes[13]` array duplicated 3× across `Environment`, `Terrain`, and `Landmarks` (`FoilLab.unity:718-887,1524-1693,1888-2057`) — forcing synchronous pre-`Awake` deserialization of every unused venue on launch and on every `SceneManager.LoadScene` reload.
   - `ClassBoatView.Awake()` (`Assets/FoilLab/Runtime/Presentation/ClassBoatView.cs:104,120-175`) eagerly decompresses and builds all 15 class boats (**58.35 MB raw**, including **56 MB** of RGBA32 sail textures CPU-mipmapped via `tx.Apply(true, true)`) and immediately deactivates all 15 (`SetActive(false)`).
   - A Frame-1 execution-order race builds `FwCloudField` (**1,194,480 verts / 398,160 tris**, ~3.58M `Math.Sin` calls; `FirewatchView.cs:116`, `FwClouds.cs:42-77,141-158`) AND renders a 6-face HDRP environment cubemap (`FoilLabPipelineGlobals.cs:151-178`) at order 0/100, then throws both away milliseconds later when `SkyWeatherController` (order 400) enables `ExternalSky = true` (`SkyWeatherController.cs:328-329`).
   - `EnvironmentView.Awake()` synchronously builds a **1.39M-vertex (2.77M-tri, 58.08 MB managed)** water grid (`EnvironmentView.cs:174,232-263`), while `terrain-high.bytes` and `terrain-ground.bytes` decompress/parse the same **354,660-vert** ground meshes twice, and `WorldMapStage.Build()` (`WorldMapStage.cs:62-119`) synchronously decodes and CPU-DXT-compresses **394.8 MB** of raw chart PNGs when clicking "Lake Sim".

2. **Fix Player-Build-Breaking Shader Stripping (`FoilLabCopyDepth.shader`, 4 `shader_feature_local` Keywords, & Inverted `FoilLabBuild.cs:62` Filter)**
   - `Assets/FoilLab/Shaders/FoilLabCopyDepth.shader` (`Hidden/FoilLab/CopyDepth`) is **absent** from both `Assets/FoilLab/Resources/FoilLabShaderRefs.asset` and `ProjectSettings/GraphicsSettings.asset`, causing `Shader.Find("Hidden/FoilLab/CopyDepth")` (`FoilLabCustomPasses.cs:67`) to return `null` in player builds and silently breaking `_FlSceneColor` / `_FlSceneDepth` (water refraction, shoreline alpha, intersection/contact foam, and godrays).
   - 4 runtime-enabled keywords (`_FL_WAKE` in `Water.shader:89` & `WaterRealistic.shader:86`; `_FL_WATER_LITE` in `Water.shader:88`; `_FL_ATM_BAKE` & `_FL_ATM_LOW` in `Atmosphere.shader:25-26`) use `#pragma shader_feature_local` with zero serialized `.mat` references, so Unity strips all 4 enabled variants in player builds.
   - `Assets/FoilLab/Editor/FoilLabBuild.cs:62` filters `!p.Contains("/HDRP/")` (leftover from URP), causing `FoilLabShaderRefs.asset:44-46,52` to force-include 3 Built-In RP glTFast shaders and 1 URP Clearcoat glTFast shadergraph while stripping HDRP glTFast shaders.

3. **Fix `Water.shader` `UsePass` Missing 8 `WaterRealistic` Properties & Double `_ReflStrength` Scaling**
   - `EnvironmentView.cs:119-121` instantiates `new Material(Shader.Find("FoilLab/Water"))`, which pulls in `WaterRealistic` via `UsePass` (`Water.shader:167`). Because `UsePass` does not inherit `Properties`, 4 un-driven properties (`_CapillaryStrength`, `_TroughShade`, `_WakeFoam`, `_ContactFoam`) evaluate to **`0.0`** at runtime — turning wave troughs black (`WaterRealistic.shader:450`), killing capillary ripples (`:385-388`), GPU wake foam/contact blobs (`:543-552`), and waterline foam collars (`:563`).
   - `_Turbidity` is also missing from `Water.shader`, so `UnderwaterPass.cs:97` (`water.HasProperty(Turbidity)`) is always `false`. `_SubPixelRough`, `_DistRough`, and `_GrazeReflect` are also missing (killing Schlick grazing Fresnel if `GraphicsTuningPanel` hasn't run).
   - `WaterRealistic.shader:482,572` multiplies `_ReflStrength` twice (once on `reflTone *= _ReflStrength;` and again in `lerp(bodyTone, reflTone, saturate(F * _ReflStrength))`).

4. **Fix `Volume.profile` Cloning Bug Detaching `SkyWeatherController` & Resolve Multi-Script Execution-Order Collisions**
   - `SkyWeatherController.cs:145` assigns `_volume.sharedProfile = _profile;` and caches overrides inside `_profile`. `MapEnvironmentController.cs:169-170`, `FirewatchView.cs:139-141`, and `FoilLabGraphicsPanel.cs:172-174` iterate `FindObjectsByType<Volume>` and read `v.profile`, silently cloning the profile and severing all subsequent sky, cloud, fog, exposure, and color updates.
   - Conflicting per-frame writers: `GraphicsTuningPanel` (order 500, `:97,113`) unconditionally stomps `MapEnvironmentProfile` bloom and `_DetailFadeDist` every frame even while hidden; `VisualPresets` (priority 200, `:252-260,297`) masks F4 `GraphicsTuningPanel` `ColorAdjustments`/fog; `MapEnvironmentController` (order 300, `:182-195`) overwrites F8 `WaterStyleControls` (order 200, `:136-150`); `EnvironmentView` (order 100) runs `PlanarAndRefraction`/`UnderwaterPass` before `SkyWeatherController` (order 400), causing Frame-1 `0f` exposure and 1-frame lag.

5. **Trim Unused HDRP Pipeline Features, 9 Unused Packages, & 7 Broken URP Settings Assets**
   - `Assets/Settings/FoilLabHDRP.asset` compiles unused variants and allocates large VRAM atlases for `supportDecals: 1` (`4096²` atlas, `L264,355-356`), `lightProbeSystem: 1` (Adaptive Probe Volumes with `1024 MB` budget + `128 MB` blending, `L277-285`), `supportShadowMask: 1` (`L213`), `supportSubsurfaceScattering: 1` (`L218`), `supportDistortion: 1` (`L246`), `supportTransparentBackface/DepthPrepass/DepthPostpass: 1` (`L247-249`), `4096²` 32-bit punctual & area shadow atlases (`L325,329`), `2048²` cookie atlas (`L290`), `4096` reflection probe cache (`L300`), and `availableMaterialQualityLevels: -1` (`L546`).
   - 9 unused packages in `Packages/manifest.json` (`com.unity.visualeffectgraph`, `visualscripting`, `ai.assistant`, `ai.inference`, `ai.navigation`, `timeline`, `multiplayer.center`, `pipeline`, `collab-proxy`) add compile/domain-reload/shader-variant bloat. **CRITICAL pitfall:** `com.unity.cloud.gltfast` (`6.21.0`) is currently ONLY a transitive dependency of `com.unity.ai.assistant` (`Packages/packages-lock.json`) — explicitly add `com.unity.cloud.gltfast` to `Packages/manifest.json` before removing `com.unity.ai.assistant` or all 15 `.glb` boats will break.
   - 7 leftover URP assets in `Assets/Settings/` (holding all **171 broken GUIDs**) + `ProjectSettings/URPProjectSettings.asset` + `ProjectSettings/GraphicsSettings.asset:69`.

---

## 2. Detailed Findings by Category

### Category 1: Excessive Load Times & Startup Bottlenecks

#### 1.1 Eager 254.95 MiB Scene Payload & 3× Venue Array Duplication
- **Severity:** `CRITICAL`
- **Location:** `Assets/FoilLab/Scenes/FoilLab.unity:718-887,1524-1693,1888-2057`
- **Problem:** All 13 non-CdA venues (`tahoe`, `sfbay`, `garda`, `hoodriver`, `ocean`, `sydney`, `goldengate`, `r2ak`, `sandiego`, `auckland`, `newport`, `solent`, `kiel`) have their `bake`, `demNear`, `demMid`, `demFar`, `ground`, and `landmarks` `.bytes` `TextAsset`s serialized directly into `FoilLab.unity` across 3 components (`Landmarks`, `Environment`, `Terrain`), alongside 15 `ClassBoatView` bakes and default CdA assets. Unity eagerly deserializes all **97 unique `Data/Baked/` assets (254.95 MiB)** synchronously before `Awake()` runs, even though only 1 venue and 1 boat are active. `FoilLabBakedStream.cs` already supports `*Path` async streaming, but all `*Path` fields in `FoilLab.unity` are empty.
- **Recommended Fix:** Extend `FoilLabWebGLStreamBuild.cs` / `FoilLabBakedStream.cs` to Desktop/HDRP builds and strip direct `TextAsset` references from `FoilLab.unity` in favor of `*Path` strings loaded on demand. Requires Inspector/Build pipeline verification.

#### 1.2 Single-Scene Architecture Builds Gameplay World Behind Title Menu, Then Reloads
- **Severity:** `CRITICAL`
- **Location:** `ProjectSettings/EditorBuildSettings.asset:7-9`, `Assets/FoilLab/Runtime/SailingSimUI/Bridge/SailingSimUIHost.cs:22-276`, `Assets/FoilLab/Scenes/FoilLab.unity:109-2123`
- **Problem:** Only 1 scene (`Assets/FoilLab/Scenes/FoilLab.unity`) is registered. On initial launch (`FoilLabLaunch.InGame == false`), all gameplay systems (`EnvironmentView`, `TerrainView` ×2, `ClassBoatView`, `BoatBakeView`, `BoatRigView`, `BoatSailsView`, `BuoysView`, `FirewatchView`, `SailingAudioController`, and 5 legacy UI Toolkit panels) initialize synchronously on the main thread behind `SiteMenu`. Clicking **Sail** calls `SceneManager.LoadScene(...)`, destroying and synchronously rebuilding everything a second time.
- **Recommended Fix:** Either split a lightweight `Menu.unity` boot scene in `EditorBuildSettings.asset` or gate heavy gameplay `Awake()`/`Start()` initialization on `FoilLabLaunch.InGame` (building the world once when Sail is clicked). Requires manual scene/Inspector verification.

#### 1.3 All 15 Class Boats Eagerly Decompressed, JSON-Parsed & Mipmapped in `Awake()`
- **Severity:** `CRITICAL`
- **Location:** `Assets/FoilLab/Runtime/Presentation/ClassBoatView.cs:104,120-175`, `Assets/FoilLab/Runtime/Presentation/BoatBakeView.cs:50,86-146`
- **Problem:** `ClassBoatView.Awake()` loops over all 15 `class-*.bytes` (`4.96 MB` gz → `58.35 MB` raw), runs `TerrainBake.Read` (GZip + FNV) + `Newtonsoft.Json.JsonConvert.DeserializeObject<Root>` (`:130`), builds all 15 node hierarchies and meshes, copies **56 MB** of RGBA32 sail textures (`7 boats × 4 × 2 MB`) pixel-by-pixel into `new Color32[]` and generates CPU mipmaps (`tx.Apply(true, true)`), then immediately deactivates all 15 (`:172`). The default boat (`hobie`) does not even use `ClassBoatView`, yet `BoatBakeView.Awake()` also builds `boat-hobie.bytes` (`12,804 verts / 22,612 tris`) even when another boat class is selected.
- **Recommended Fix:** In `ClassBoatView.Awake()`, build only the active `FoilLabLaunch.Boat` class (if non-Hobie), and build `BoatBakeView` only when `hobie` is active; defer loading the remaining 14 boats until the Step 2 Fleet carousel opens (or load asynchronously). Safe code refactor with Scene/PlayMode verification.

#### 1.4 Missing `FoilLabCopyDepth.shader` & Inverted `FoilLabBuild.cs:62` Shader Filter
- **Severity:** `CRITICAL`
- **Location:** `Assets/FoilLab/Shaders/FoilLabCopyDepth.shader`, `Assets/FoilLab/Resources/FoilLabShaderRefs.asset:16-53`, `Assets/FoilLab/Editor/FoilLabBuild.cs:60-66`, `Assets/FoilLab/Runtime/Presentation/Hdrp/FoilLabCustomPasses.cs:67`
- **Problem:** `FoilLabCopyDepth.shader` (`Hidden/FoilLab/CopyDepth`) is missing from both `FoilLabShaderRefs.asset` and `GraphicsSettings.asset`, so `Shader.Find` (`FoilLabCustomPasses.cs:67`) returns `null` in player builds and `SceneCopyPass.Execute` (`:71`) early-returns — breaking `_FlSceneColor`/`_FlSceneDepth` (water refraction, shoreline alpha, intersection/contact foam, and godrays). Meanwhile, `FoilLabBuild.cs:62` still filters `.Where(p => !p.Contains("/HDRP/") && !p.Contains("/Export/"))` (backwards from URP), causing `FoilLabShaderRefs.asset:44-46,52` to include 3 Built-In RP glTFast shaders and 1 URP Clearcoat shadergraph while excluding HDRP glTFast shaders.
- **Recommended Fix:** Invert `FoilLabBuild.cs:62` to exclude `/Built-In/` and `/URP/` instead of `/HDRP/` (and re-run `FoilLab/Release/Refresh shader references` so `FoilLabCopyDepth.shader` and HDRP glTFast shaders are included and Built-In/URP glTFast shaders are removed). Safe to auto-fix `FoilLabBuild.cs`, then regenerate `FoilLabShaderRefs.asset` in Unity.

#### 1.5 Runtime-Toggled `shader_feature_local` Keywords Stripped in Player Builds
- **Severity:** `CRITICAL`
- **Location:** `Assets/FoilLab/Shaders/Water.shader:88-89`, `Assets/FoilLab/Shaders/WaterRealistic.shader:86`, `Assets/FoilLab/Shaders/Atmosphere.shader:25-26`, `Assets/FoilLab/Runtime/Presentation/EnvironmentView.cs:122,130,163-164`
- **Problem:** `_FL_WAKE` (`Water.shader:89`, `WaterRealistic.shader:86`), `_FL_WATER_LITE` (`Water.shader:88`), and `_FL_ATM_BAKE` / `_FL_ATM_LOW` (`Atmosphere.shader:25-26`) are declared as `#pragma shader_feature_local`, yet have **0 occurrences** in any `.mat`, `.unity`, `.prefab`, or `.shadervariants` asset (materials are created dynamically via `new Material(...)`). Unity strips all 4 enabled variants in player builds, breaking GPU wake displacement/foam and atmosphere baking.
- **Recommended Fix:** Change all 4 pragmas from `shader_feature_local` to `multi_compile_local` (or drop `_FL_WATER_LITE` / `_FL_ATM_LOW` if desktop HDRP never uses Lite/Low modes). Safe to auto-fix.

#### 1.6 Unused HDRP Pipeline Features & Unstripped Debug Variants Inflating Shader Compile & VRAM
- **Severity:** `HIGH`
- **Location:** `Assets/Settings/FoilLabHDRP.asset:213-356,546`, `Assets/HDRPDefaultResources/HDRenderPipelineGlobalSettings.asset:45`
- **Problem:** `FoilLabHDRP.asset` enables unused HDRP features (`supportDecals: 1` with `4096×4096` atlas `L264,355-356`; `lightProbeSystem: 1` Adaptive Probe Volumes with `1024 MB` budget + `128 MB` blending `L277-285`; `supportShadowMask: 1` `L213`; `supportSubsurfaceScattering: 1` `L218`; `supportWaterExclusion: 1` `L234`; `supportWaterDecals: 1` `L236`; `supportDistortion: 1` `L246`; `supportTransparentBackface/DepthPrepass/DepthPostpass: 1` `L247-249`; `4096²` 32-bit punctual & area shadow atlases `L325,329`; `2048²` cookie atlas `L290`; `4096` reflection probe cache `L300`; `availableMaterialQualityLevels: -1` `L546`). Additionally, `HDRenderPipelineGlobalSettings.asset:45` sets `m_StripDebugVariants: 0`.
- **Recommended Fix:** Disable unused HDRP features in `FoilLabHDRP.asset` / `FoilLabHdrpSetup.cs`, shrink unused atlases (e.g., punctual/area shadow atlases if unused, APV off unless needed), limit `availableMaterialQualityLevels`, and set `m_StripDebugVariants: 1`. Needs Inspector/visual verification in Unity.

#### 1.7 Frame-1 Execution-Order Race Builds 1.19M-Vert `FwCloudField` & 6-Face Cubemap, Then Hides Both
- **Severity:** `HIGH`
- **Location:** `Assets/FoilLab/Runtime/Presentation/FirewatchView.cs:116`, `Assets/FoilLab/Runtime/Presentation/FwClouds.cs:42-77,115-158`, `Assets/FoilLab/Runtime/Presentation/EnvironmentView.cs:352,512`, `Assets/FoilLab/Runtime/Presentation/Hdrp/FoilLabPipelineGlobals.cs:151-178`, `Assets/FoilLab/Runtime/Presentation/Weather/SkyWeatherController.cs:328-329`
- **Problem:** `EnvironmentView.Awake()` calls `RequestEnvironmentBake()`, and on Frame 1 `LateUpdate` `FoilLabPipelineRunner` (order 0) renders 6 HDRP `128²` cubemap faces + mip generation + GPU readback before `SkyWeatherController` (order 400) enables `PhysicalOverride`. Immediately after, `EnvironmentView` (order 100) sees `ExternalSky == false` and calls `firewatch.ApplyFrame()`, synchronously building `FwCloudField` (**51 clusters, 144 clouds, 2,212 lobes = 1,194,480 verts / 398,160 tris**, ~3.58M `Math.Sin` calls). Milliseconds later, `SkyWeatherController.Step()` (order 400) sets `ExternalSky = true`, permanently hiding `FwCloudField` and ignoring the baked cubemap.
- **Recommended Fix:** Defer `FwCloudField` construction and `FoilLabPipelineGlobals` cubemap baking until `ExternalSky == false` after `SkyWeatherController` has initialized (so F3 toggle to legacy sky still builds them lazily on demand). Safe code fix; verify F3 toggle in PlayMode.

#### 1.8 Synchronous 1.39M-Vertex Water Grid Construction Without `UploadMeshData(true)`
- **Severity:** `HIGH`
- **Location:** `Assets/FoilLab/Runtime/Presentation/EnvironmentView.cs:174,232-263`, `Assets/FoilLab/Runtime/Presentation/WaterUniformDriver.cs:500-518`
- **Problem:** On GPUs with `>= 10 GB` VRAM (`Ultra` tier), `EnvironmentView.Awake()` synchronously generates a `1177×1177` grid (**1,385,329 verts / 2,765,952 tris**), allocating **58.08 MB** of managed arrays (`Vector3[]`, `Vector2[]`, `int[8.3M]`), winding-flipping 8.3M indices, and never calling `mesh.UploadMeshData(true)` — keeping a duplicate CPU mesh copy in RAM forever (and doing this even on the title menu).
- **Recommended Fix:** Call `mesh.UploadMeshData(true)` after setting bounds, reuse/cache grid topology across reloads or build only when entering game, and evaluate whether `High` (`830k` verts) or a tighter growth curve suffices while keeping the `0.25 m` core out to `28 m` (`I0 = 112`) for `< 2 cm` sync. Verify `< 2 cm` sync with `GerstnerGpuParityTests`.

#### 1.9 Duplicate Ground Mesh Parsing, Double `ShoreField` Decoding, & Heavy CPU Distance Transforms
- **Severity:** `HIGH`
- **Location:** `Assets/FoilLab/Runtime/Presentation/TerrainView.cs:138-145,183,207-219`, `Assets/FoilLab/Runtime/Presentation/TerrainBake.cs:67-132`, `Assets/FoilLab/Runtime/Presentation/TerrainGroundView.cs:25-64,91-113`, `Assets/FoilLab/Runtime/Presentation/EnvironmentView.cs:143,151-154`, `Assets/FoilLab/Runtime/Presentation/TerrainQueries.cs:27-86,130-179`
- **Problem:**
  - `terrain-ground.bytes` (`10.17 MB` gz → `20.13 MB` raw, **354,660 verts / 577,114 tris**) is parsed float-by-float (`3.55M` `ReadSingle` + `1.73M` `ReadUInt32` calls, no `UploadMeshData(true)`), AND the exact same 5 ground meshes (`93.8%` of verts / `98.6%` of tris) sit inside `terrain-high.bytes` (`15.95 MB` gz → `28.08 MB` raw) where `TerrainView.Build()` immediately skips them (`drawGround == false`) yet retains `TerrainBake` in managed RAM.
  - `TerrainBake.Read` copies `MemoryStream.ToArray()` (2× buffer), computes full-buffer `Fnv(raw)`, and `Floats()` allocates a temp `byte[]` before `BlockCopy`. `TerrainView.Build()` uploads **417+ synchronous `RGBAFloat` `Texture2D`s** (`Apply(false, true)`).
  - `EnvironmentView.Awake()` (`:143`) and `TerrainView.Awake()` (`:138`) decode `shore-field.png.bytes` (`1024²`) and `shore-sdf.bin.bytes` (`2.10 MB`) **twice**; `TerrainGroundView.LoadOrtho` (`:102-113`) decodes two `2048²` JPGs (`32 MB` raw) and CPU row-flips them (`64 MB` peak); `TerrainQueries` runs two 2-pass Chamfers on 2.36M DEM pixels and (`Shore == null` lakes) two full `1024²` CPU 2D EDTs in `Awake()`.
- **Recommended Fix:** Strip duplicated ground meshes from `terrain-high*.bytes` (or share one bake), share the decoded `ShoreField` instance between `EnvironmentView` and `TerrainView`, release `TerrainView.Bake` after `Build()`, add `UploadMeshData(true)` in `TerrainGroundView`, and bake lake SDFs offline or move EDT off the main thread. Requires rebake/EditMode parity verification.

#### 1.10 Synchronous Decoding & CPU DXT Compression of 394.8 MB Chart PNGs in `WorldMapStage`
- **Severity:** `HIGH`
- **Location:** `Assets/FoilLab/Runtime/SailingSimUI/Bridge/WorldMapStage.cs:62-98,110-119,156-197`, `Assets/FoilLab/Runtime/SailingSimUI/Menu/SiteMenu.cs:69-74,99,236`, `Assets/FoilLab/Runtime/SailingSimUI/Menu/SiteKit.cs:76-85`
- **Problem:** Clicking "Lake Sim" triggers `WorldMapStage.Build()`, which synchronously loads `chart-index.json` and all 17 chart PNGs (`4096²`, `4096×3724`, `4096×3109`, and 14× `2048²` = **394.8 MB raw RGBA32**) via `File.ReadAllBytes` + `LoadImage` + **CPU `Texture2D.Compress(false)`** + `Apply(false, true)`, causing a multi-second freeze. `SiteMenu.Start()` also synchronously reads and decodes 13 `StreamingAssets/menu/*.jpg` files.
- **Recommended Fix:** Pre-bake compressed textures as Unity assets / Addressables / DDS/KTX or load/compress regional and venue chart PNGs lazily/asynchronously when zoomed in instead of all 17 upfront. Needs PlayMode UI verification.

#### 1.11 `BoatDebugView` Rebuilt 4–5× Redundantly at Startup
- **Severity:** `MEDIUM`
- **Location:** `Assets/FoilLab/Runtime/Presentation/BoatDebugView.cs:27-86`, `BoatBakeView.cs`, `BoatSailsView.cs`, `ClassBoatView.cs`, `GlbBoatView.cs`
- **Problem:** `BoatDebugView.Start()` plus `Refresh()` calls from `BoatBakeView`, `BoatSailsView`, `ClassBoatView`, and `GlbBoatView` trigger 4–5 full `Rebuild()` passes during startup — regenerating meshes, calling `Shader.Find("FoilLab/BoatLit")` ~20 times, and leaking materials/meshes on every `Destroy(_root)`.
- **Recommended Fix:** Coalesce rebuilds via a dirty flag (or suppress `BoatDebugView` build until explicitly requested/when no class/bake/GLB view is active) and cache the `Material` / `Shader`. Safe code fix.

#### 1.12 Large Synchronous Audio Loads, Duplicated `Resources/FoilLabMenu`, & `sandiego-detail.bytes` in `Resources/`
- **Severity:** `MEDIUM`
- **Location:** `Assets/FoilLab/Audio/Sailing/Recorded/*.wav.meta`, `Assets/FoilLab/Editor/FoilLabBuild.cs:154-166`, `Assets/FoilLab/Resources/Skylines/sandiego-detail.bytes`, `Assets/FoilLab/Resources/FoilLabMenu/*.jpg`
- **Problem:**
  - 5 large ambient `.wav` clips (`lake_waves.wav` 17.43 MB, `rain_wind_glass.wav` 5.05 MB, `rain_skylight.wav` 5.05 MB, `frogs.wav` 5.05 MB, `cotton_flapping.wav` 3.47 MB) use `loadType: 1` (`CompressedInMemory`) with `preloadAudioData: 0` and `loadInBackground: 0`, forcing synchronous main-thread loading on first `Play()`.
  - `Assets/FoilLab/Resources/Skylines/sandiego-detail.bytes` (**4.98 MB**) sits in `Resources/` and is parsed synchronously in `LakeShoreProps.Start()` (`VenueDetail.cs:19`).
  - `Assets/FoilLab/Resources/FoilLabMenu/` holds 21 `.jpg`s (`0.85 MB`), 16 of which duplicate `Assets/StreamingAssets/menu/*.jpg`. All 21 are non-POT (`800×500` / `560×350`) imported as `textureType: 0` with `enableMipMap: 1` and `nPOTScale: 1` (rescaled to `1024×512` + mipmaps = +33% VRAM); legacy `FoilLabMenu.OnEnable()` still loads 2 of them before being disabled.
- **Recommended Fix:** Set the 4–5 large ambient `.wav` loops to `loadType: 2` (`Streaming`) or `loadInBackground: 1` (reconciling `FoilLabBuild.cs:154-166` for desktop HDRP); move `Resources/Skylines/` to `Data/Baked` / `StreamingAssets`; remove duplicate `Resources/FoilLabMenu/` once `FoilLabMenu` is retired. Needs Inspector/Audio verification.

#### 1.13 `Fantasy*.shader` Unreachable Variant Explosion (25% Dead Variants)
- **Severity:** `MEDIUM`
- **Location:** `Assets/FoilLab/Shaders/FantasyFx.shader:46,48-49` and 9 sibling Fantasy shaders (`FantasyBillow:25-26`, `FantasyFall:19-20`, `FantasyGorge:26-27`, `FantasyParticles:32-33`, `FantasySheet:25-26`, `FantasySky:18-19`, `FantasySpray:24-25`, `FantasyTrail:29-30`, `FantasyWater:21-22`), `Assets/FoilLab/Runtime/Presentation/FantasyMapView.cs:102-105`
- **Problem:** All 10 Fantasy shaders declare separate `#pragma multi_compile _ FA_ULTRA` and `#pragma multi_compile _ FA_STYLIZED` (4 variants each, 2 global keyword slots), even though `FantasyMapView.WantUltra` is always `true` whenever `WantStylized` is `true` — making the `(_, FA_STYLIZED)` combination unreachable (25% dead shader variants).
- **Recommended Fix:** Collapse into a single 3-way `#pragma multi_compile_local _ FA_ULTRA FA_STYLIZED` (adjusting `FA_STYLIZED` shader checks to imply `FA_ULTRA` or keeping `EnableKeyword("FA_ULTRA")` when stylized is off). Safe code/shader fix; verify Fantasy looks.

#### 1.14 9 Unused Packages & 16 Unused Built-In Modules in `Packages/manifest.json`
- **Severity:** `MEDIUM`
- **Location:** `Packages/manifest.json:4-57`, `Packages/packages-lock.json`
- **Problem:** 9 installed packages have zero references in `Assets/FoilLab`: `com.unity.visualeffectgraph` (`17.3.0`, heavy HDRP shader/compile cost), `com.unity.visualscripting` (`1.9.13`), `com.unity.ai.assistant` (`2.9.0-pre.2`), `com.unity.ai.inference` (`2.6.1`), `com.unity.ai.navigation` (`2.0.17`), `com.unity.timeline` (`1.8.13`), `com.unity.multiplayer.center` (`1.0.1`), `com.unity.pipeline` (`0.5.0-exp.1`), `com.unity.collab-proxy` (`2.14.0`), plus 16 unused `com.unity.modules.*` entries (`xr`, `vr`, `physics2d`, `tilemap`, `terrain`, `terrainphysics`, `video`, `vehicles`, `wind`, `cloth`, `director`, `androidjni`, `ai`, `umbra`, `unityanalytics`, `adaptiveperformance`).
- **Recommended Fix:** **First explicitly add `"com.unity.cloud.gltfast": "6.21.0"` to `Packages/manifest.json`** (currently pulled only transitively via `com.unity.ai.assistant`!), then remove the 9 unused packages and unused modules. Verify clean compile and GLB loading in Unity.

#### 1.15 Startup `FindObjectsByType` Storm (~55+ Scene Scans)
- **Severity:** `LOW`
- **Location:** `Assets/FoilLab/Runtime/SailingSimUI/Bridge/SailingSimUIHost.cs:236`, `Assets/FoilLab/Runtime/Presentation/FoilLabMenu.cs:87`, plus `CatamaranCrewController.cs:98-101`, `WeatherDriver.cs`, `VisualPresets.cs`, `MapEnvironmentController.cs`
- **Problem:** ~55+ scene-wide `Find*ByType` scans run during boot, including **27** full `FindObjectsByType<TerrainView>` scans across `SailingSimUIHost.cs:236` (13× in a loop) and `FoilLabMenu.cs:87` (14×).
- **Recommended Fix:** Cache `TerrainView[]` once before looping over venues, and share a lightweight scene registry or serialized references for runtime-spawned controllers. Safe code fix.

---

### Category 2: Deprecated, Legacy & Leftover Migration Code

#### 2.1 Dead URP Pipeline Assets & Broken URP References (171 Unresolved GUIDs)
- **Severity:** `HIGH`
- **Location:** `Assets/Settings/UniversalRenderPipelineGlobalSettings.asset`, `DefaultVolumeProfile.asset`, `PC_RPAsset.asset`, `PC_Renderer.asset`, `Mobile_RPAsset.asset`, `Mobile_Renderer.asset`, `SampleSceneProfile.asset`, `ProjectSettings/URPProjectSettings.asset`, `ProjectSettings/GraphicsSettings.asset:69`, `Assets/FoilLab/Settings/FwGradeMaterial.mat`, `Assets/TextMesh Pro/Shaders/TMP_SDF-{URP,HDRP}*.shadergraph`
- **Problem:** 7 of 8 assets in `Assets/Settings/` are leftover URP configs holding all **171 broken script/shader GUIDs** in the repo. `ProjectSettings/GraphicsSettings.asset:69` still maps `UniversalRenderPipeline` to `UniversalRenderPipelineGlobalSettings.asset`, `ProjectSettings/URPProjectSettings.asset` references a missing URP Editor script (`guid: 247994e1f5a72c2419c26a37e9334c01`), `FwGradeMaterial.mat` is only referenced by dead `PC_Renderer.asset:47`, and 4 unused TMP URP/HDRP `.shadergraph` files (`1.12 MB`) sit unreferenced.
- **Recommended Fix:** Remove line 69 (`UniversalRenderPipeline`) from `ProjectSettings/GraphicsSettings.asset` and delete the 7 URP assets, `URPProjectSettings.asset`, `FwGradeMaterial.mat`, and the 4 unused TMP shadergraphs (see Safe Deletion List). Verify Unity Project Settings > Graphics cleanly in Editor.

#### 2.2 Unused URP-Era Scaffolding Scripts (`FoilLabLookSetup`, `BoatCinemachineRig`, `BoatVfx`)
- **Severity:** `MEDIUM`
- **Location:** `Assets/FoilLab/Runtime/Presentation/FoilLabLookSetup.cs:1-50`, `Assets/FoilLab/Runtime/Presentation/BoatCinemachineRig.cs:1-70`, `Assets/FoilLab/Runtime/Presentation/BoatVfx.cs:1-30`
- **Problem:** Zero references anywhere in scenes, prefabs, code, or tests. `FoilLabLookSetup` also uses legacy Built-In `ReflectionProbe.RenderProbe()` without `HDAdditionalReflectionData` and leaks its runtime `VolumeProfile`.
- **Recommended Fix:** Delete all three scripts + `.meta` files (if Cinemachine is not planned for adoption, `com.unity.cinemachine` can also be removed afterward). Safe to auto-fix.

#### 2.3 Dead WebGL Build Pipeline & Template on HDRP Branch (+ `Mono2x` Desktop Setting)
- **Severity:** `MEDIUM`
- **Location:** `Assets/FoilLab/Editor/FoilLabBuild.cs:38,109-230`, `Assets/WebGLTemplates/FoilLab/index.html`
- **Problem:** `FoilLabBuild.cs` retains WebGL build menus/CI entrypoints (`ApplyWebGLSettings`, `BuildWebGL`) and `Assets/WebGLTemplates/FoilLab/`, even though `Docs/HDRP_WATER_AND_6DOF.md:14,20` explicitly states HDRP will not start on WebGL. Meanwhile, `FoilLabBuild.cs:38` sets Windows Standalone scripting backend to `ScriptingImplementation.Mono2x` instead of `IL2CPP`.
- **Recommended Fix:** Gate or remove WebGL-only template/menus on the HDRP branch (while preserving `FoilLabBakedStream` logic if reused for Desktop streaming), and evaluate switching Windows release builds to `IL2CPP` for performance/code protection. Needs build verification.

#### 2.4 Legacy Physics Defaults, `SmallCatRealistic` Split-Brain, & Duplicate Wave Spectrum
- **Severity:** `MEDIUM`
- **Location:** `Assets/FoilLab/Runtime/Presentation/FoilLabSimSettings.cs:17`, `Assets/FoilLab/Data/SimSettings.asset:34`, `Assets/FoilLab/Runtime/Sim/FoilSim.cs:372-373,562-563,611,752`, `Assets/FoilLab/Runtime/Sim/Waves/WaveModel.cs:76-108` vs `SeaSpectrum.cs:26-61`
- **Problem:**
  - `FoilLabSimSettings.cs:17` defaults `physicsModel = PhysicsModel.Legacy` while `SimSettings.asset:34` sets `physicsModel: 1` (`Realism`) — any fallback `CreateInstance<FoilLabSimSettings>()` (`SimRunner.cs:55`) silently runs `Legacy`.
  - When `Model == PhysicsModel.Legacy` and `Boat.Realism.SmallCatRealistic == true` (`FoilSim.cs:372-373`), `Step()` executes `StepRealism(dt)` (`_rz = true`), yet `FoilSim.cs:611` checks `Model == PhysicsModel.Realism` (skipping weather gusts/veer) and `:752` writes `o.Model = Model` (reporting `Legacy`).
  - `FoilSim.cs:562-563` contains a dead branch (`const int upSide = -1; if (_segsMain[i].Side != upSide)` — always true).
  - `WaveModel.JonswapSea` duplicates the JONSWAP math in `SeaSpectrum` (kept for legacy golden tests).
- **Recommended Fix:** Change `FoilLabSimSettings.cs:17` default to `PhysicsModel.Realism`, replace `Model == PhysicsModel.Realism` at `FoilSim.cs:611` with `_rz` (and check whether `o.Model` should reflect `_rz`), and remove dead `upSide` check. Keep Legacy physics & `JonswapSea` intact while EditMode golden parity tests remain active.

#### 2.5 Obsolete Unity 6 / TMP 4.0 `enableWordWrapping` API (`CS0618`)
- **Severity:** `MEDIUM`
- **Location:** `Assets/FoilLab/Runtime/SailingSimUI/Core/UIKit.cs:4,245`, `Assets/FoilLab/Runtime/SailingSimUI/Menu/MainMenuController.cs:195`, `SiteHudPanel.cs:50,194`, `SiteHudTop.cs:51,61,70`, `SiteMenu.cs:105,285`
- **Problem:** Uses obsolete `TMP_Text.enableWordWrapping` (`UIKit.cs:4` suppresses `CS0618` with a `#pragma warning disable`).
- **Recommended Fix:** Migrate all 8 sites to `textWrappingMode = TextWrappingModes.Normal` / `TextWrappingModes.NoWrap` and remove the `#pragma warning disable CS0618`. Safe to auto-fix; verify UI text wrapping in PlayMode.

#### 2.6 Legacy URP / Built-In Lighting, Bias, & Material Property APIs in HDRP
- **Severity:** `MEDIUM`
- **Location:** `Assets/FoilLab/Runtime/Presentation/MapEnvironmentController.cs:160,197-204`, `Assets/FoilLab/Runtime/SailingSimUI/Menu/BoatShowroomController.cs:76,243-244,269-274`, `Assets/FoilLab/Runtime/Landmarks/R2akRace.cs:176-192,213`, `Assets/FoilLab/Runtime/Presentation/EnvironmentView.cs:312-313,350`, `Assets/FoilLab/Runtime/Presentation/FirewatchView.cs:124`
- **Problem:**
  - `MapEnvironmentController.cs:160` writes `sun.shadowBias` / `sun.shadowNormalBias`, which HDRP ignores (HDRP reads `HDAdditionalLightData.slopeBias` / `normalBias`).
  - `BoatShowroomController.cs:269-274` and `EnvironmentView.cs:312-313` write `RenderSettings.ambientMode`, `RenderSettings.ambientLight`, and `RenderSettings.fogColor`, which have no effect in HDRP's native pipeline.
  - `R2akRace.cs:178,189-192` and `BoatShowroomController.cs:243-244` set URP properties (`_Smoothness`, `_Surface`, `_Blend`, `_SURFACE_TYPE_TRANSPARENT`) on `FoilLab/BoatLit` (which uses `_Roughness`) and `FoilLab/UnlitAdditive`, or fall back to `"Standard"` / `"Unlit/Color"` (magenta in HDRP). `R2akRace.cs:213` also spawns legacy 3D `TextMesh`.
- **Recommended Fix:** Update `BoatLit` property writes to `_Roughness` and remove `"Standard"`/`"Unlit/Color"` fallbacks; write `HDAdditionalLightData` shadow biases where needed; guard/remove dead `RenderSettings` writes. Safe code fixes; verify visually in Editor.

#### 2.7 Unused `UIInput.cs` Legacy Branch, Inconsistent Input Guards, & Dead `FwFog.hlsl`
- **Severity:** `LOW`
- **Location:** `Assets/FoilLab/Runtime/SailingSimUI/Core/UIInput.cs:40-54,68`, `Assets/FoilLab/Runtime/Presentation/WaterStyleControls.cs:117` (vs `VisualPresets.cs:208`), `Assets/FoilLab/Shaders/Generated/FwFog.hlsl`, plus URP comments in 13 `.shader`/`.hlsl` files
- **Problem:** `UIInput.cs` contains dead `#else` legacy `UnityEngine.Input` / `StandaloneInputModule` code (compiled out under `activeInputHandler: 1`); `WaterStyleControls.cs:117` and 8 other scripts reference `UnityEngine.InputSystem` without `#if FOILLAB_INPUT_SYSTEM` while `VisualPresets`/`BoatDebugHud` guard it; `FwFog.hlsl` has 0 `#include` references (`fwFog()` is inlined in `FwFlatGround.hlsl`/`FwFlatTree.hlsl`/`FwUnify.hlsl`).
- **Recommended Fix:** Delete `FwFog.hlsl` and clean dead `#else` legacy input blocks & stale URP comments. Safe to auto-fix.

#### 2.8 Leftover Experimental HDRP Water Master Stack Spike
- **Severity:** `LOW`
- **Location:** `Assets/FoilLab/Editor/FoilLabWaterGraphSpike.cs`, `Assets/FoilLab/Runtime/Presentation/Hdrp/HdrpWaterGraphSpike.cs`, `Assets/FoilLab/Shaders/HdrpSpike/FoilLabSeaWaterSG.hlsl`, `Assets/FoilLab/Runtime/Presentation/EnvironmentView.cs:99,471`, `Assets/FoilLab/Runtime/Presentation/WaterStyleControls.cs:174`
- **Problem:** Timeboxed Water Master Stack spike code remains in the branch even though `WaterRealistic` is the shipping path (`Docs/HDRP_WATER_AND_6DOF.md:23-25`).
- **Recommended Fix:** Once confirmed no longer needed for A/B testing, delete the 3 spike files and remove the `PublishSeaGlobals` / `HdrpWaterGraphSpike` hooks in `EnvironmentView.cs` and `WaterStyleControls.cs`. Safe after confirmation.

---

### Category 3: Bad Code, Bugs & Multi-Session Merge Artifacts

#### 3.1 Missing `UsePass` Properties in `Water.shader` Silently Zero Out `WaterRealistic` Features
- **Severity:** `CRITICAL`
- **Location:** `Assets/FoilLab/Shaders/Water.shader:40-69,167`, `Assets/FoilLab/Shaders/WaterRealistic.shader:23,43-48,61-62,385-388,450,459,466,489,543-563`, `Assets/FoilLab/Runtime/Presentation/UnderwaterPass.cs:97`, `Assets/FoilLab/Runtime/Presentation/MapEnvironmentProfile.cs:44`
- **Problem:** `EnvironmentView.cs:119-121` builds the water material from `FoilLab/Water`, which pulls in `WaterRealistic` via `UsePass`. Because `UsePass` drops `WaterRealistic.shader`'s `Properties` block, **8 properties** added to `WaterRealistic.shader` are missing from `Water.shader`:
  - **`_CapillaryStrength`** (`WaterRealistic.shader:44`, default `1`): 0 C# setters → **`0.0`** (disables capillary ripples & capillary roughness `L385-388,459` and planar breakup `L489`).
  - **`_TroughShade`** (`WaterRealistic.shader:48`, default `0.78`): 0 C# setters → **`0.0`** (`L450` `lerp(0, 1, crestH)` turns wave troughs black).
  - **`_WakeFoam`** (`WaterRealistic.shader:61`, default `1.2`): 0 C# setters → **`0.0`** (`L543-544,552`: hides all GPU wake foam, aerated wake tint, and contact foam blobs).
  - **`_ContactFoam`** (`WaterRealistic.shader:62`, default `1`): 0 C# setters → **`0.0`** (`L563`: hides all hull/strut/foil waterline foam collars).
  - **`_Turbidity`** (`WaterRealistic.shader:23`, default `0.9`): `UnderwaterPass.cs:97` checks `water.HasProperty(Turbidity)`, which returns **`false`** for undeclared properties — so `UnderwaterPass` never receives per-map turbidity.
  - **`_SubPixelRough`** (`1`), **`_DistRough`** (`1`), **`_GrazeReflect`** (`0.6`): missing from `Water.shader`; only set when `GraphicsTuningPanel` happens to run (otherwise `_GrazeReflect == 0` kills grazing Fresnel `L466`).
  - **Default mismatches:** `_GlintIntensity` is `2.5` in `Water.shader:48` vs `1.6` in `WaterRealistic.shader:29`; `_DetailFadeDist` is `380` in `Water.shader:56` (`WaterStyleControls.cs:44`) vs `120` in uncommitted `WaterRealistic.shader:43` (`MapEnvironmentProfile.cs:44`).
- **Recommended Fix:** Mirror all 8 properties and reconciled defaults into `Water.shader`'s `Properties` block (or instantiate `FoilLab/WaterRealistic` directly when in Realistic mode). Safe to auto-fix; visually inspect water troughs, wake foam, and contact collars afterward.

#### 3.2 `Volume.profile` Cloning Bug Detaches `SkyWeatherController`'s Runtime Volume
- **Severity:** `CRITICAL`
- **Location:** `Assets/FoilLab/Runtime/Presentation/Weather/SkyWeatherController.cs:145`, `Assets/FoilLab/Runtime/Presentation/MapEnvironmentController.cs:169-170`, `Assets/FoilLab/Runtime/Presentation/FirewatchView.cs:139-141`, `Assets/FoilLab/Runtime/Presentation/FoilLabGraphicsPanel.cs:172-174`
- **Problem:** `SkyWeatherController` assigns `_volume.sharedProfile = _profile;` and caches component references inside `_profile`. Meanwhile, `MapEnvironmentController`, `FirewatchView`, and `FoilLabGraphicsPanel` iterate `FindObjectsByType<Volume>(FindObjectsSortMode.None)` (arbitrary order) and access **`v.profile`** without skipping `SkyWeatherController`'s volume. Reading `Volume.profile` when only `sharedProfile` is set instantiates a clone and swaps the Volume onto it — silently disconnecting `SkyWeatherController`'s cached overrides so all sky, cloud, fog, exposure, and color updates are dropped and the cloned `VolumeProfile` leaks. (`VisualPresets.cs:306-308` and `GraphicsTuningPanel.cs:73` already noted and worked around this.)
- **Recommended Fix:** Read `v.sharedProfile` instead of `v.profile` (or explicitly match the scene's `Global Volume` / skip `SkyWeatherController`'s volume) in all 3 scripts. Safe to auto-fix.

#### 3.3 Buffer Overflow (`IndexOutOfRangeException`) in Unused Burst `WaveSampler` on `WaveSpectrum.Sea`
- **Severity:** `CRITICAL`
- **Location:** `Assets/FoilLab/Runtime/Presentation/WaveSampler.cs:69-70,79`, `Assets/FoilLab/Runtime/Sim/Waves/WaveModel.cs:403-415`
- **Problem:** `WaveSampler` allocates `_waves` and `_stage` for `WaveModel.NW * WaveModel.ExportStride` (`14 * 7 = 98` doubles), whereas `WaveModel.ExportActive` writes `f.Displaced * 7` doubles for `WaveSpectrum.Sea` — **126** (Lake), **154** (Bay), **168** (Ocean) — causing an immediate `IndexOutOfRangeException` if `WaveSampler.Schedule()` is called. `WaveHeightJob` also lacks `SeaField`'s per-band swell factors, shoaling, and wave-group envelopes.
- **Recommended Fix:** Size `WaveSampler` buffers for `SeaField.MaxSlots * WaveModel.ExportStride` (or guard/update `WaveHeightJob` to support `SeaField` before wiring any callers). Safe code fix.

#### 3.4 Multi-Session Execution-Order & Volume-Priority Collisions
- **Severity:** `HIGH`
- **Location:** `Assets/FoilLab/Runtime/Presentation/Look/GraphicsTuningPanel.cs:45,90,97,113`, `Assets/FoilLab/Runtime/Presentation/Look/VisualPresets.cs:49-87,105,252-260,297`, `Assets/FoilLab/Runtime/Presentation/WaterStyleControls.cs:117,136-150`, `Assets/FoilLab/Runtime/Presentation/MapEnvironmentController.cs:182-195`, `Assets/FoilLab/Runtime/Presentation/EnvironmentView.cs:28,416,489`, `Assets/FoilLab/Tests/PlayMode/WaterShotList.cs:41-42`
- **Problem:**
  - `GraphicsTuningPanel` (order 500) unconditionally overrides `_bloom` (`:97`) and `_DetailFadeDist` (`:113`) every frame even while hidden — clobbering `MapEnvironmentProfile` and `FoilLabGraphicsPanel` — and writes `_sky.look` (`:90`) *after* `SkyWeatherController.LateUpdate()` (order 400) already ran (1-frame lag). Also has unused field `_lastMap` (`:45`).
  - `VisualPresets` (priority 200) puts `ColorAdjustments` and `Fog.meanFreePath` above `SkyWeatherController` (priority 100), masking F4 contrast/saturation sliders; its `ExposureComp` table (`:49-87`, fallback `0.5f` at `:105`) predates `SkyWeatherController`'s new `exposureCompensation = 0f` and `lowSunRelief = 0.6f`.
  - `MapEnvironmentController` (order 300, `:182-195`) overwrites F8 `WaterStyleControls` Realistic styles (order 200, `:136-150`) every `LateUpdate()`, making F8 Realistic cycling a visual no-op on every map.
  - `EnvironmentView.LateUpdate()` (order 100) runs `_optics?.Update()` (`PlanarAndRefraction`) and `_under?.Update()` (`UnderwaterPass`) before `SkyWeatherController` (order 400), causing Frame-1 `0f` exposure in planar reflections and 1-frame-stale underwater optics.
  - Uncommitted `WaterShotList.cs:41-42` sets legacy `env.Day` / `fw.SetSky`, which are ignored when `SkyWeatherController.physical == true`.
- **Recommended Fix:** Apply look/profile/style changes only on dirty state or user change rather than overwriting every frame, place `PlanarAndRefraction` / `UnderwaterPass` after `SkyWeatherController` (e.g. order 450), and unify `ColorAdjustments`/Bloom ownership. Needs PlayMode visual & F3/F4/F7/F8/F10 verification.

#### 3.5 `WaterRealistic.shader` & `FoilLabHDRP.hlsl` Math Bugs and `NaN` Risks
- **Severity:** `HIGH`
- **Location:** `Assets/FoilLab/Shaders/WaterRealistic.shader:91-92,364,430,452,482,507,510,558,562,572`, `Assets/FoilLab/Shaders/Include/FoilLabHDRP.hlsl:103,117,185,230`
- **Problem:**
  - `WaterRealistic.shader:482` (`reflTone *= _ReflStrength`) + `L572` (`saturate(F * _ReflStrength)`) applies `_ReflStrength` quadratically.
  - `WaterRealistic.shader:364` calls legacy `waveShade(p, footprint, 1.0, ...)` instead of passing `i.shoreAndFog.x`, leaving full normals/whitecaps on flattened shore water.
  - `WaterRealistic.shader:452` (`normalize(L + N * 0.35)`), `:507` (`normalize(L + V)` — `NaN` when anti-solar), and `FoilLabHDRP.hlsl:103,117` (`normalize(_FlMainLightDir.xyz)` — `NaN` if `sun == null`) lack zero-length guards.
  - `WaterRealistic.shader:558,562` compute `smoothstep(0.0, 0.03, thick + 0.02)` and `smoothstep(0.0, 0.015, thick + 0.01)` — because `thick >= 0`, both are always `>= 0.74` and never fade to `0` at `thick == 0`. `_GrazeReflect` scales reflection Fresnel (`L466`) but is omitted from glint Fresnel (`L510`). Lines `91-92` are an empty `#if defined(_FL_REFR)` block.
  - `FoilLabHDRP.hlsl:185` returns `_FlFogParams.x * z` for both `FogMode.Exponential` (mode 2) and `ExponentialSquared` (mode 3), instead of `.y * z` for mode 2 (off by `sqrt(ln 2)`). Line `230` lacks a zero guard on `(_MipFogParameters.y - _MipFogParameters.x)`.
- **Recommended Fix:** Fix double `_ReflStrength`, pass `i.shoreAndFog.x` to `waveShade`, guard `normalize()` inputs with `max(dot(v,v), 1e-8)`, fix `smoothstep` bounds, fix mode-2 fog in `FoilLabHDRP.hlsl:185`, and guard `mipFogFar - mipFogNear`. Safe to auto-fix; visually verify water/fog.

#### 3.6 `< 2 cm` Wave Sync Hazards (Grid Centering, Foam Trails, Wake Height, Wind Veer)
- **Severity:** `HIGH`
- **Location:** `Assets/FoilLab/Runtime/Presentation/WaterUniformDriver.cs:195,198,220,329,500-511`, `Assets/FoilLab/Shaders/Include/FoilLabGerstner.hlsl:123`, `Assets/FoilLab/Runtime/Presentation/FoamSprayView.cs:107-108`, `Assets/FoilLab/Runtime/Sim/Waves/WaveModel.cs:533-545`, `Assets/FoilLab/Runtime/Presentation/EnvironmentView.cs:462`, `Assets/FoilLab/Runtime/Presentation/WaterStyleControls.cs:56,63,161`, `Assets/FoilLab/Runtime/Presentation/SimRunner.cs:109`
- **Problem:**
  - `GridAxisDense` snaps its `28 m` fine `0.25 m` core around the **camera** (`WaterUniformDriver.cs:198`), not the boat. Under F10 shore cameras or zoomed-out Orbit (`> 28 m` from boat), cell spacing under the boat grows to `2.1–5.7 m+`, causing `FoilLabGerstner.hlsl:123` to filter out wind-sea waves visually while `SeaField.Sample` still rides them at full amplitude (`>> 2 cm` error).
  - `FoamTrails` (`FoamSprayView.cs:107-108`) uses only the 14 legacy slots (`uWaveA`/`uWaveB`) at `d.Time` rather than `SeaField` + `d.SeaTime`, so foam trails float/sink relative to `WaterRealistic` in Bay/Ocean regimes. `WaterUniformDriver.cs:195,220` (`CamUnder` and piercings) and `EnvironmentView.cs:462` (legacy `uTime`) also read `t` instead of `SeaTime`.
  - `WaterStyleControls.cs:56` sets `uWakeHeight = 0.2f`, displacing the drawn surface vertically ±7 cm (`WaterRealistic.shader:185`) without physics seeing it; `SimRunner.cs:109` and `WaterUniformDriver.cs:329` hardcode `-π/2` wind direction ignoring `WeatherDriver` wind veer.
- **Recommended Fix:** Keep the `0.25 m` fine core centered on the boat (or smoothly follow the boat when camera is far away) to preserve `< 2 cm` waterline sync from any camera angle; evaluate `FoamTrails` against `SeaField` at `SeaTime`. Verify with `GerstnerGpuParityTests` and F10 shore cameras.

#### 3.7 Unmanaged GPU/Native Resource & Event Leaks
- **Severity:** `HIGH`
- **Location:** `EnvironmentView.cs:174,539-555`, `PlanarAndRefraction.cs:76,115`, `ShoreBoulders.cs:111-202`, `FoilLabPipelineGlobals.cs:46,184-215,271`, `FoilLabSteam.cs:27`, `BoatDebugView.cs:36,53-81`, `SailingAudioController.cs:91-96`, `BoatAudio.cs:36`, `FoilLabLookSetup.cs:28-30`, `R2akRace.cs:251`, `BoatShowroomController.cs:234,244`, `WaterShotList.cs:13-26`
- **Problem:**
  - `EnvironmentView` never calls `Destroy` on the 1.39M-vert runtime water `Mesh` in `OnDestroy()`.
  - `PlanarAndRefraction` calls `_rt.Release()` without `Object.Destroy(_rt)` on resize and `Dispose()`.
  - `LakeShoreProps` (`ShoreBoulders.cs`) creates runtime materials and all venue/skyline/bridge/boulder meshes with no `OnDestroy()`.
  - `FoilLabPipelineGlobals` subscribes an unremovable lambda to `RenderPipelineManager.beginContextRendering` and never releases static `_cube`, `_face`, `_black`, `_bakeCam`, `_skyDome`; `FoilLabSteam.cs:27` leaks an anonymous `SceneManager.sceneLoaded` lambda across domain-reload-off Play sessions.
  - `BoatDebugView.Rebuild()`, `BoatShowroomController`, `SailingAudioController`/`BoatAudio` (procedural `AudioClip`s), `R2akRace` (`new Texture2D(1,1)` in `OnGUI`), and `WaterShotList` leak native/GPU objects.
- **Recommended Fix:** Implement proper `OnDestroy()` / `Dispose()` cleanup (`Destroy` meshes, materials, `RenderTexture`s, `Texture2D`s, procedural `AudioClip`s) and replace anonymous event lambdas with named methods paired with `-=`. Safe to auto-fix.

#### 3.8 Silent `NaN`, Div-by-Zero, Destroyed-`??`, & Stale-Ref Bugs
- **Severity:** `MEDIUM`
- **Location:** `Assets/FoilLab/Runtime/Sim/FoilSim.Hull.cs:67,237,250,262`, `FoilSim.Aero.cs:80,96`, `FoilSim.cs:204-209,502,660`, `SailingAudioController.cs:119-127,291`, `SimBoatAudioTelemetry.cs:68,77-78,82,86`, `CameraRig.cs:56,163-180,813`, `R2akRace.cs:163,176,187`, `CatamaranCrewController.cs:438`, `BoatShowroomController.cs:243`
- **Problem:**
  - `FoilSim.Hull.cs:67` divides by `UprightVolume()` without a `> 1e-6` guard; lines `237,250,262` cast `float` to `int` in `Math.Min((int)f, ...)` which throws `IndexOutOfRangeException` on `NaN` (`(int)NaN == int.MinValue`).
  - `FoilSim.Aero.cs:80` divides by `SailClK * SailClK` unguarded; `:96` + `FoilSim.cs:660` evaluate `ilca` (`JibArea = 0`) dividing by `chord = 0` inside `Math.Exp(-dt * aws / (R.LiftLagChords * chord))` every substep; `FoilSim.cs:502` divides by `PL.FrFull - PL.FrStart` unguarded.
  - `FoilSim.cs:204-209` replaces `Boat = BoatClasses.Create(Boat.Id)` when `SmallCatRealistic` toggles off, silently discarding `BoatTuningPreset` multipliers.
  - `SailingAudioController.cs:119-120` caches `BoatRig` once (`_rigFound = true`), throwing `MissingReferenceException` if the boat is rebuilt; unguarded divisions by `maxBoatSpeed`/`maxWindSpeed`/etc. in `SailingAudioController` & `SimBoatAudioTelemetry` can `NaN`-poison `SmoothDamp`; `SimBoatAudioTelemetry.cs:77-78,86` leaves `Rain = 0` (`WeatherDriver.LastRain` is ignored, so rain audio never plays) and fakes `WaveHeight` instead of reading `runner.Waves.Hs()`.
  - `CameraRig.cs:813` calls `Quaternion.LookRotation(tU - pU, Vector3.up)` without a zero-vector guard; `:56,163-180` (`lockCursorInHelm`) is dead/unreachable.
  - `R2akRace.cs:176,187`, `CatamaranCrewController.cs:438`, `BoatShowroomController.cs:243` use C# `??` on `UnityEngine.Object` (`Shader`), bypassing Unity's destroyed-object check; `R2akRace.cs:163` hardcodes `U0 = 0.8` overriding `SimSettings.startSpeed` (`3f`).
- **Recommended Fix:** Add finite/epsilon guards in `FoilSim.Hull`/`Aero`/`Sim`, clamp divisors in audio telemetry and wire `WeatherDriver.LastRain` & `Waves.Hs()`, guard `LookRotation` in `CameraRig`, replace `??` with `!= null` checks on Unity objects, and fix `WaterShotList.cs:41-42` + `LogAssert.ignoreFailingMessages` cleanup. Safe code fixes; run EditMode parity tests after `FoilSim` edits.

#### 3.9 `FoilLab.Sim` Pure C# Isolation Check
- **Severity:** `PASS` (No issue)
- **Location:** `Assets/FoilLab/Runtime/Sim/FoilLab.Sim.asmdef:4,13` and all 43 `.cs` files under `Assets/FoilLab/Runtime/Sim/`
- **Problem:** None — `"noEngineReferences": true`, `"references": []`, and zero `UnityEngine` / `UnityEditor` references exist in code (only in comments).
- **Recommended Fix:** Preserve this boundary; keep any new simulation code free of `UnityEngine` types.

---

### Category 4: Runtime Performance & GC Allocation Hotspots

#### 4.1 120 Hz Physics-Step Heap Allocations (Up to 360+ Allocs/Sec)
- **Severity:** `HIGH`
- **Location:** `Assets/FoilLab/Runtime/Presentation/CourseAutopilot.cs:169-175,419`, `Assets/FoilLab/Runtime/Presentation/SimRunner.cs:100-106`, `Assets/FoilLab/Runtime/Landmarks/R2akRace.cs:92-98,236-244`, `Assets/FoilLab/Runtime/Presentation/FantasyMapView.cs:196-215`, `Assets/FoilLab/Runtime/Presentation/FantasyMapViewVoyage.cs:67-74`
- **Problem:**
  - `CourseAutopilot.Send()` allocates `new ControlPatch { ... }` every 120 Hz step, and `SimRunner.FixedUpdate()` allocates both `ControlPatch.From(settings.controls)` and `settings.controls.Clone()` whenever controls change (**360 heap allocations/sec** during autopilot sailing).
  - `FantasyMapView.WindBegin` (`:214`) allocates a capturing lambda every 120 Hz step, and `FantasyMapViewVoyage.VoyageWindBegin` (`:73`) wraps it in a second capturing lambda (**240 closure allocations/sec**).
  - `R2akRace.OnStep()` (`:242`) builds `_hud` strings via concatenation/interpolation **120 times/sec**.
- **Recommended Fix:** Convert `ControlPatch` to a `struct` (or reuse one instance), copy fields into `_appliedControls` without `MemberwiseClone`, replace `WindBegin`'s returned `Action` with an explicit `WindEnd(sim)` call or preallocated struct token, and build `R2akRace` HUD text lazily in `OnGUI`/10 Hz instead of 120 Hz. Safe to auto-fix.

#### 4.2 Per-Frame Scene Scans, Allocations, & Unthrottled UI Churn
- **Severity:** `HIGH`
- **Location:** `SailingSimUIHost.cs:257-276`, `FoilLabPanel.cs:248-250,314`, `BoatBakeView.cs:68-75`, `BoatRigView.cs:153,168-169`, `MapEnvironmentController.cs:112,176`, `PlanarAndRefraction.cs:104`, `FantasyMapView.cs:275-276,305,526`, `FantasyMapViewVoyage.cs:99-108,123-129,217`, `MenuStage.cs:122`, `SailingAudioController.cs:119`, `FoilLabPipelineGlobals.cs:116-122`, `FirewatchView.cs:136-142`, `SiteHudDock.cs:135-158`, `SiteHud.cs:122-128`, `SiteHudPanel.cs:173,197-206`, `FoilLabTelemetry.cs:60-88,122`, `FoilLabHud.cs:49,64-98`, `WorldMapUI.cs:326,329`, `WorldMapStage.cs:132`, `TerrainView.cs:550`, `R2akRace.cs:134`, `CatamaranCrewController.cs:377`, `FantasyEffects.cs:61`
- **Problem:**
  - `SailingSimUIHost.HideOldUi()` runs **4 `Find*ObjectsByType` scans every 0.4 s forever** (`:257-276`); `FantasyMapViewVoyage` runs 6 `FindObjectsByType` scans every 0.5 s (`:123-129`) and `new GUIStyle` every `OnGUI` event (`:217`).
  - `FoilLabPanel` formats 7+ interpolated strings every frame even when hidden; `BoatBakeView` calls `Foil.ToString()` + 4× `SetActive` every frame; `BoatRigView` calls `"tell" + i` + 2× `GetComponent` every frame; `MapEnvironmentController` concatenates 5 strings + `.name` every frame; `PlanarAndRefraction`, `FantasyMapView`, and `MenuStage` allocate `new RenderPipeline.StandardRequest` every frame; `SailingAudioController` calls `_root.Find("BoatRig")` every frame forever on non-Hobie boats.
  - `FoilLabPipelineGlobals` (`:116-122`) and `FirewatchView` (`:136-142`) call `FindObjectsByType` every render/frame if sun or bloom is missing; `TerrainView`, `R2akRace`, `CatamaranCrewController`, `FantasyMapViewVoyage`, and `MenuStage` call `Camera.main` every frame.
  - `SiteHudDock`, `SiteHudPanel`, `FoilLabTelemetry`, and `FoilLabHud` allocate ~20–30 strings (`new string('0', dp)`, rich-text interpolations) per 10 Hz tick even when values are unchanged. `WorldMapUI` calls `_stage.SetView(_vNow)` + `GetComponent<Image>()` every frame while open.
- **Recommended Fix:** Cache component/transform/`Camera.main` references and `RenderPipeline.StandardRequest` instances, guard `SetActive`/text updates with dirty checks, stop `HideOldUi` once legacy UI is disabled (or remove legacy UI objects), and replace `new string('0', dp)` with static format strings. Safe to auto-fix.

#### 4.3 GPU Custom Pass, Half-Res Mirror, RTHandle Thrashing, & Heavy Volumetrics
- **Severity:** `HIGH`
- **Location:** `Assets/FoilLab/Runtime/Presentation/Hdrp/FoilLabCustomPasses.cs:50-84`, `Assets/FoilLab/Runtime/Presentation/FantasyMapView.cs:290-307`, `Assets/FoilLab/Runtime/Presentation/Weather/SkyWeatherController.cs:225-272,466-699`, `Assets/FoilLab/Runtime/Presentation/BoatDebugView.cs:183-239`, `Assets/FoilLab/Runtime/Presentation/PlanarAndRefraction.cs:67-110`
- **Problem:**
  - `SceneCopyPass` (`FoilLabCustomPasses.cs:62-84`) runs unconditionally on **every non-Preview camera** (including Scene View and `FantasyMirrorCam`) even when refraction & godrays are off, AND shares single `_color`/`_depth` RTHandles across cameras — reallocating full-res `B10G11R11` + `R32_SFloat` RTHandles twice every frame whenever two cameras of different resolutions render.
  - `FantasyMirrorCam` (`FantasyMapView.cs:290-307`) lacks `HDAdditionalCameraData` / `HdrpCameraSetup.StripForCapture`, running full HDRP shadows, volumetrics, post-processing, and CustomPasses at half-res every frame.
  - `SkyWeatherController` (`HighPC`) stacks 96-step `VolumetricClouds` (micro-erosion on, `Medium256` shadow) + `1024` `CloudLayer` + `VolumetricFog` + `LocalVolumetricFog`, calls ~30 Volume `.Override()` methods every frame, and continuously re-uploads a `768² RGBAFloat` (**9.4 MB**) `_mapTex` every ~3 s even when weather/time is paused.
  - `BoatDebugView.LateUpdate()` (`:183-239`) runs `SetVertices` + `RecalculateNormals()` every frame even when debug parts are hidden.
- **Recommended Fix:** Key `SceneCopyPass` RTHandles per camera (or skip non-main/mirror cameras via `CameraType` / `StripForCapture`), disable `SceneCopyPass` when refraction & godrays are off, add `StripForCapture` to `FantasyMirrorCam`, skip `SkyWeatherController` cloud-map uploads when weather parameters haven't changed, and early-return in `BoatDebugView.LateUpdate()` when hidden. Verify in Unity Frame Debugger / Profiler.

#### 4.4 ~95+ Uncached String-Keyed Shader Property Calls & Redundant Material Writes Per Frame
- **Severity:** `MEDIUM`
- **Location:** `WaterStyleControls.cs:128-162,195` (22–25 calls + per-frame `EnableKeyword`/`DisableKeyword`), `Godrays.cs:106-135` (19 calls), `BoatLookDriver.cs:28-53` (14 calls), `FantasyMapView.cs:490-518` (13 calls), `FirewatchView.cs:107-130` (9 calls + 9× `Array.IndexOf`), `MapEnvironmentController.cs:182-195` (25 redundant writes/frame), `GraphicsTuningPanel.cs:88-114` (9+2 writes/frame), `TerrainGroundView.cs:116`, `TerrainView.cs:528,534`, `BuoysView.cs:144`, `FleetStage.cs:245-246`, `WorldMapStage.cs:132`
- **Problem:** ~95+ uncached string-keyed `Shader.SetGlobal*` / `Material.Set*` calls execute every `LateUpdate()` (even for constants like `_FresnelF0`, `_FlRimPow`), plus redundant per-frame keyword toggling (`_FL_PLANAR`, `_FL_REFR`).
- **Recommended Fix:** Cache `static readonly int` `Shader.PropertyToID` IDs across all drivers, move constant material/keyword writes to change handlers, and dirty-check `MapEnvironmentController` / `GraphicsTuningPanel`. Safe to auto-fix.

#### 4.5 Unbatched Draw Calls, Unnecessary Shadow Casters, & Always-On Release `OnGUI` / Canvas Dirtying
- **Severity:** `MEDIUM`
- **Location:** `BuoysView.cs:57-72`, `R2akRace.cs:193-220`, `FwClouds.cs:146-157`, `FoamSprayView.cs:99-117`, `FantasyEffects.cs:169`, `SailingHUDController.cs:123-161`, `SiteHudPanel.cs:96-98,241`, plus 11 `OnGUI()` scripts (`SkyWeatherPanel.cs:35`, `GraphicsTuningPanel.cs:117`, `VisualPresets.cs:317`, `ShoreCameraBookmarks.cs:115`, `CatamaranCrewController.cs:374`, `BoatDebugHud.cs:65`, `R2akRace.cs:246`, `FantasyMapViewVoyage.cs:214`, `FoilLabBakedStream.cs:149`, `WaterStyleControls.cs:107`, `HdrpWaterGraphSpike.cs:34`)
- **Problem:**
  - 6 debug/tuning `OnGUI()` scripts auto-spawn in Release builds without `#if UNITY_EDITOR || DEVELOPMENT_BUILD`, and none of the 11 `OnGUI()` scripts set `useGUILayout = false`.
  - `SailingHUDController` updates TMP text and `RectTransform`s every frame (unthrottled), and `SiteHudPanel` animates pip/dot `.color` every frame, forcing full uGUI Canvas rebuilds.
  - `BuoysView` (~5 draw calls/buoy) and `R2akRace` (6 primitives/gate) are unbatched and leave `ShadowCastingMode.On` on distant markers; `FoamSprayView` calls `_trailMesh.SetIndices` twice per frame and uploads the full `_sprayMesh` buffer.
- **Recommended Fix:** Set `useGUILayout = false` on all `OnGUI` classes (or migrate prompts to UI Toolkit / gate dev panels behind `DEVELOPMENT_BUILD`), throttle `SailingHUDController` updates, disable shadows on distant buoys/gates (or combine/instance buoy meshes), and optimize `FoamSprayView` mesh uploads. Verify in Profiler.

---

### Category 5: Licensing & Repo Hygiene Red Flags

#### 5.1 Triple-Nested Git Repositories & Worktree Clutter on Disk
- **Severity:** `HIGH`
- **Location:** `C:\Users\Grant\Desktop\FoilLabUnity\` (outer `main` clone), `C:\Users\Grant\Desktop\FoilLabUnity\FoilLab\` (nested `main` clone), `C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp\` (worktree of `FoilLab/.git/worktrees/FoilLab-hdrp`)
- **Problem:** Outer `FoilLabUnity/` is a stale `main` checkout (`behind 17`, 8 dirty URP/project files, untracked `CLAUDE.md`, `tests-sail.log` 838 KB, `tests-sail.xml` 216 KB) containing **both** `FoilLab/` (a second `main` repo with 3 dirty files + untracked `Shots/`) and `FoilLab-hdrp/` as untracked folders inside it. IDEs, Unity Hub, or git commands run at the outer root can easily target the stale copy or corrupt nested worktrees.
- **Recommended Fix:** Move `FoilLab-hdrp/` (via `git worktree move` or re-create as a sibling directory next to `FoilLab/`) out of the outer stale `FoilLabUnity/` repo, and archive/delete the stale outer `FoilLabUnity/` git checkout. Manual workspace reorganization.

#### 5.2 Audio Provenance / Licensing Documentation Gap (36.32 MB `.wav` Recordings)
- **Severity:** `HIGH`
- **Location:** `Assets/FoilLab/Audio/Sailing/Recorded/*.wav` (`lake_waves.wav` 17.43 MB, `frogs.wav` 5.05 MB, `rain_skylight.wav` 5.05 MB, `rain_wind_glass.wav` 5.05 MB, `cotton_flapping.wav` 3.47 MB, `parachute.wav` 0.20 MB, `sheet_pulley_loop.wav` 0.09 MB)
- **Problem:** All 7 `.wav` files are tracked via Git LFS (`*.wav`), and no raw Sonniss bundle files were detected (`lake_waves.wav` contains a `24bit ZOOM Handy Recorder H2` RIFF tag). However, unlike `Tools/VenueBake/CREDITS.md` (which documents ODbL / MIT / CC0 sources for venue data and detail textures), there is **zero license or provenance documentation** (`CREDITS.md` / `LICENSE.txt`) in `Assets/FoilLab/Audio/` confirming ownership or commercial Steam distribution rights for these recordings.
- **Recommended Fix:** Verify the origin of each of the 7 `.wav` files and add an explicit `Assets/FoilLab/Audio/CREDITS.md` (recording author / CC0 / license terms) or replace any unlicensed clips before Steam release. Manual verification required.

#### 5.3 Uncommitted Working Tree Drift, Untracked PlayMode Test, & CRLF Warnings
- **Severity:** `MEDIUM`
- **Location:** `FoilLab-hdrp/.gitattributes`, 18 modified tracked files (`14` `MapProfiles/*.asset`, `MapEnvironmentProfile.cs`, `SkyWeatherController.cs`, `FwGrade.shader`, `WaterRealistic.shader`), untracked `Assets/FoilLab/Tests/PlayMode/WaterShotList.cs` (+ `.meta`)
- **Problem:** 18 files have uncommitted edits with LF→CRLF line-ending warnings on `.asset` and `.shader` files (`.gitattributes` only sets `eol=lf` on `*.cs`), plus an untracked PlayMode test file (`WaterShotList.cs`) that sets legacy sky properties and leaks `RenderTexture`/`Texture2D`/`LogAssert.ignoreFailingMessages`.
- **Recommended Fix:** Commit or stash intentional realism/preset edits cleanly, fix `WaterShotList.cs` leaks before committing (or remove if temporary), and consider adding `*.shader text eol=lf` / `*.hlsl text eol=lf` to `.gitattributes`.

#### 5.4 Large Non-LFS Tracked Files & Stale URP-Era Root Planning Docs
- **Severity:** `MEDIUM`
- **Location:** `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset` (2.21 MB), `Assets/FoilLab/Tests/EditMode/Golden/BoatSails-hobie.txt` (1.53 MB), and root files `AUDIT_REPORT.md`, `HANDOFF.md`, `PHASE1_PLAN.md`, `MAP_DETAIL_PLAN.md`, `PHYSICS_REFACTOR_PLAN.md`
- **Problem:** Two tracked files > 500 KB sit outside Git LFS (`LiberationSans SDF.asset` and `BoatSails-hobie.txt`; all 235 `.bytes`/`.glb`/`.wav`/`.png`/`.jpg`/`.gz` binaries are properly in LFS). Five URP-era planning/audit markdown files clutter the root directory alongside `Docs/HDRP_*.md`.
- **Recommended Fix:** Move or archive the 5 root markdown docs under `Docs/Archive/` (or delete if superseded); optionally track `*.asset` / large golden `.txt` if edited frequently. Safe cleanup.

#### 5.5 Placeholder Steam `AppId = 480` Hardcoded in `FoilLabSteam.cs`
- **Severity:** `LOW`
- **Location:** `Assets/FoilLab/Runtime/Steam/FoilLabSteam.cs:14`
- **Problem:** `public const uint AppId = 480;` still holds Valve's Spacewar test App ID.
- **Recommended Fix:** Replace `480` with the registered Foil Lab Steam App ID prior to any `-steam` depot upload.

---

## 3. Safe Deletion List

### 3A. Verified Zero-Reference Safe Deletions (Delete `.meta` alongside each asset)

| Path (relative to `FoilLab-hdrp/`) | Size | Verification Notes |
|---|---:|---|
| `Assets/Settings/DefaultVolumeProfile.asset` (+ `.meta`) | 25.0 KB | Only referenced by dead `UniversalRenderPipelineGlobalSettings.asset` |
| `Assets/Settings/UniversalRenderPipelineGlobalSettings.asset` (+ `.meta`) | 26.5 KB | Remove line 69 (`UniversalRenderPipeline`) from `ProjectSettings/GraphicsSettings.asset` simultaneously |
| `Assets/Settings/PC_RPAsset.asset` (+ `.meta`) | 4.8 KB | 0 external references |
| `Assets/Settings/PC_Renderer.asset` (+ `.meta`) | 4.9 KB | Only referenced by dead `PC_RPAsset.asset` |
| `Assets/Settings/Mobile_RPAsset.asset` (+ `.meta`) | 4.8 KB | 0 external references |
| `Assets/Settings/Mobile_Renderer.asset` (+ `.meta`) | 2.4 KB | Only referenced by dead `Mobile_RPAsset.asset` |
| `Assets/Settings/SampleSceneProfile.asset` (+ `.meta`) | 3.9 KB | Only referenced by dead `PC_RPAsset.asset` & `Mobile_RPAsset.asset` |
| `ProjectSettings/URPProjectSettings.asset` | 0.5 KB | Orphaned URP settings referencing missing URP Editor GUID |
| `Assets/FoilLab/Settings/FwGradeMaterial.mat` (+ `.meta`) | < 1 KB | Only referenced by dead `PC_Renderer.asset:47` (`GradePass` loads shader at runtime) |
| `Assets/FoilLab/Shaders/Generated/FwFog.hlsl` (+ `.meta`) | ~1 KB | 0 `#include` references (`fwFog()` is inlined in `FwFlatGround`/`FwFlatTree`/`FwUnify`) |
| `Assets/TextMesh Pro/Shaders/TMP_SDF-URP Lit.shadergraph` (+ `.meta`) | 296 KB | 0 references anywhere in `Assets/` |
| `Assets/TextMesh Pro/Shaders/TMP_SDF-URP Unlit.shadergraph` (+ `.meta`) | 289 KB | 0 references anywhere in `Assets/` |
| `Assets/TextMesh Pro/Shaders/TMP_SDF-HDRP LIT.shadergraph` (+ `.meta`) | 300 KB | 0 references anywhere in `Assets/` |
| `Assets/TextMesh Pro/Shaders/TMP_SDF-HDRP UNLIT.shadergraph` (+ `.meta`) | 292 KB | 0 references anywhere in `Assets/` |
| `Assets/FoilLab/Runtime/Presentation/BoatCinemachineRig.cs` (+ `.meta`) | ~3 KB | 0 references across all scenes, code, and tests |
| `Assets/FoilLab/Runtime/Presentation/BoatVfx.cs` (+ `.meta`) | ~1 KB | 0 references across all scenes, code, and tests |
| `Assets/FoilLab/Runtime/Presentation/FoilLabLookSetup.cs` (+ `.meta`) | ~2 KB | 0 references across all scenes, code, and tests |
| `Assets/WebGLTemplates/FoilLab/index.html` (+ `.meta`, folder) | ~2 KB | 0 references on HDRP (`FoilLabBuild.cs` WebGL target cannot run HDRP) |

### 3B. Conditional Deletions (Remove Small Known References First)

1. **HDRP Water Graph Spike** (`Assets/FoilLab/Editor/FoilLabWaterGraphSpike.cs`, `Assets/FoilLab/Runtime/Presentation/Hdrp/HdrpWaterGraphSpike.cs`, `Assets/FoilLab/Shaders/HdrpSpike/FoilLabSeaWaterSG.hlsl` + `.meta`s): safe once 3 hook lines in `EnvironmentView.cs:99,471` and `WaterStyleControls.cs:174` are removed.
2. **Duplicate Menu Thumbnails & Legacy UI Panels** (`Assets/FoilLab/Resources/FoilLabMenu/*.jpg` [21 files, `0.85 MB`], plus `FoilLabMenu.cs`, `FoilLabPanel.cs`, `FoilLabHud.cs`, `FoilLabTelemetry.cs`, `FoilLabGraphicsPanel.cs`): safe once verified `SailingSimUIHost` replaces all 5 panels and those 5 hidden GameObjects are removed from `FoilLab.unity`.
3. **9 Unused Packages in `Packages/manifest.json`**: safe once **`"com.unity.cloud.gltfast": "6.21.0"` is explicitly added** before removing `com.unity.ai.assistant`, and `BoatCinemachineRig.cs` is deleted before removing `com.unity.cinemachine`.
4. **Outer Stale Workspace Clutter** (`FoilLabUnity/Assets/`, `tests-sail.log`, `tests-sail.xml`): outside `FoilLab-hdrp/`; archive/clean after moving `FoilLab-hdrp/` out as a sibling of `FoilLab/`.

---

## 4. Proposed Cleanup Plan (3 Safe, Testable Batches)

### Batch 1 — Critical Correctness, Build Integrity & Dead URP Purge *(Zero Wave-Sync Risk)*
1. Mirror all 8 missing `WaterRealistic` properties (`_CapillaryStrength`, `_TroughShade`, `_WakeFoam`, `_ContactFoam`, `_Turbidity`, `_SubPixelRough`, `_DistRough`, `_GrazeReflect`) into `Water.shader` with reconciled defaults; fix double `_ReflStrength` (`WaterRealistic.shader:482,572`), legacy `waveShade` shore fade (`:364`), `FoilLabHDRP.hlsl` mode-2 fog (`:185`), and unguarded `normalize()` calls.
2. Add `FoilLabCopyDepth.shader` to `FoilLabShaderRefs.asset`, switch `_FL_WAKE`, `_FL_WATER_LITE`, `_FL_ATM_BAKE`, and `_FL_ATM_LOW` to `multi_compile_local`, and invert `FoilLabBuild.cs:62` to include `/HDRP/` while excluding `/Built-In/` and `/URP/`.
3. Fix the `Volume.profile` cloning bug (`MapEnvironmentController.cs:170`, `FirewatchView.cs:140`, `FoilLabGraphicsPanel.cs:173` → skip `SkyWeatherController`'s volume / use `sharedProfile`) and resolve `GraphicsTuningPanel`/`MapEnvironmentController`/`WaterStyleControls`/`VisualPresets` writer collisions + execution order (`PlanarAndRefraction`/`UnderwaterPass` after `SkyWeatherController`).
4. Delete all Section 3A zero-reference URP assets and dead scripts; remove line 69 (`UniversalRenderPipeline`) from `ProjectSettings/GraphicsSettings.asset`.
5. Fix `WaveSampler.cs:69-70` buffer sizing and `FoilSim.Hull.cs:67,237,250,262` / `FoilSim.Aero.cs:80,96` `NaN`/div-by-zero guards; update `FoilLabSimSettings.cs:17` default to `Realism`.
- **Verification Gate:** Clean Unity compile (0 errors, 0 missing-script warnings), 100% EditMode test pass (including `GerstnerGpuParityTests` `< 2 cm` wave sync and all golden parity traces), and a Windows standalone smoke build verifying refraction, wake foam, contact collars, and physical sky.

### Batch 2 — Load-Time & Startup Bottleneck Reduction *(High Impact, Scene/Build Verification)*
1. Prune unused HDRP features in `FoilLabHDRP.asset` (decals, APV, shadowmask, SSS, distortion, transparent pre/postpass, oversized punctual/area shadow atlases) and remove the 9 unused packages in `Packages/manifest.json` (pinning `com.unity.cloud.gltfast` first!).
2. Generalize `FoilLabWebGLStreamBuild.cs` / `FoilLabBakedStream.cs` to Desktop/HDRP so `FoilLab.unity` uses `*Path` strings instead of `254.95 MiB` of serialized `TextAsset`s; deduplicate `ShoreField` loading between `EnvironmentView` and `TerrainView`, and strip redundant ground meshes from `terrain-high*.bytes`.
3. Lazy-load `ClassBoatView` boats (build active boat only in `Awake()`, load carousel boats on Step 2) and gate `BoatBakeView` on `hobie`; defer `FwCloudField` (1.19M verts) and `FoilLabPipelineGlobals` 6-face cubemap bake until `ExternalSky == false`; call `UploadMeshData(true)` on static water/terrain meshes; set large ambient `.wav` clips to `Streaming` (`loadType: 2`); optimize `WorldMapStage` chart loading/compression.
- **Verification Gate:** Benchmark Editor Play-Mode enter time, Windows cold-start time, and peak RAM before/after; re-run full EditMode suite + `GerstnerGpuParityTests`; verify F3 legacy/physical sky toggle (`FwCloudField` builds on demand), venue switching, and Step 2 Fleet carousel.

### Batch 3 — Runtime GC, Frame-Time, Resource Leaks & Repo Hygiene
1. Eliminate 120 Hz heap allocations (`CourseAutopilot`, `SimRunner`, `R2akRace`, `FantasyMapView`, `FantasyMapViewVoyage`), stop `SailingSimUIHost.HideOldUi` 0.4 s `FindObjectsByType` scans, cache `Shader.PropertyToID` across all presentation drivers, disable hidden `FoilLabPanel`/`BoatDebugView` per-frame work, and gate debug `OnGUI` behind `#if UNITY_EDITOR || DEVELOPMENT_BUILD` with `useGUILayout = false`.
2. Key `SceneCopyPass` RTHandles per camera (and skip when refraction & godrays are off), apply `HdrpCameraSetup.StripForCapture` to `FantasyMirrorCam`, skip `SkyWeatherController` cloud uploads when paused/unchanged, and fix all GPU/RT/Mesh/Material/Event leaks (`EnvironmentView.OnDestroy`, `PlanarAndRefraction`, `ShoreBoulders`, `FoilLabPipelineGlobals`, `FoilLabSteam`, `BoatDebugView`).
3. Keep `WaterUniformDriver` fine `0.25 m` core centered on the boat (or blend boat+camera) for `< 2 cm` sync under F10 shore cameras, and align `FoamTrails` with `SeaField` + `RenderTime`.
4. Complete repo hygiene: document audio provenance in `Assets/FoilLab/Audio/CREDITS.md`, migrate TMP `enableWordWrapping` → `textWrappingMode`, add `*.shader`/`*.hlsl` LF rules to `.gitattributes`, archive stale root `.md` plans to `Docs/Archive/`, untangle the nested `FoilLabUnity/` worktrees, and replace `FoilLabSteam.AppId = 480` prior to Steam release.
- **Verification Gate:** Unity Profiler check confirming ~0 B/frame GC in `FixedUpdate` and steady-state `LateUpdate` on CdA & Ocean; clean EditMode + PlayMode pass; `< 2 cm` wave sync confirmed on both Chase and F10 Shore cameras.

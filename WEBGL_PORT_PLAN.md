# WebGL Port Plan: `origin/hdrp-migration` -> WebGL build (read-only audit)

Audited 2026-12-11. Nothing was modified, committed or switched.

## Phase 0: Targets
- **Branch relationship:** `origin/hdrp-migration` is 30 commits ahead of `origin/main` (c41d13b) and 0 behind. `origin/main` is an ancestor of it. The local `main` checkout (d735e85) is 17 commits behind `origin/main`, so diff against `origin/main`, not local `main`.
- **Diff size:** 570 paths, ~384 non-meta. 425 added, 140 modified, 2 deleted, 2 renamed. About +20k/-1k lines.
- **WebGL target:** `origin/main` (URP 17.3.0, Unity 6000.3.30f1). `origin/gh-pages` holds the last WebGL deploy (2026-12-10). `Tools/DeployWebGL.ps1`, `Editor/FoilLabWebGLStreamBuild.cs` and `Assets/WebGLTemplates/FoilLab` exist on main.
- **hdrp-migration pipeline:** `com.unity.render-pipelines.high-definition` replaces URP in the manifest. It adds `FoilLabHDRP.asset`, `HDRPDefaultResources` and `HDRPProjectSettings`.
- **Graphics API:** WebGL 2.0. `WebGLSupport` has `m_APIs: 0b000000` (GLES3) on both branches. There is no WebGPU.
- **WebGL player settings:** memory 32 MB with geometric growth, no threads (`webGLThreadsSupport: 0`), no compression set.
- **Shader targets:** shaders request `#pragma target 4.5`. This builds today, but compute and UAV paths will not run.

**Important mismatch:** several things you named do not exist on `hdrp-migration` or on `origin/main`:
- `DeckWalkController`
- `SheetSeconds`
- Test Mode
- IMOCA foredeck, pads and hatches. Only `build_imoca.py`, `class-imoca.bytes` and `imoca/model.glb` exist, and none of them changed in this diff.
- `BoatMaterialDetails.cs` exists only on `origin/claude/boat-materials` (commit 8b6b6cd, "clear coat, procedural detail maps, sail translucency, SSAO"). It was not audited here.

Those features may live on another branch or in an uncommitted state. Name the branch and I will re-audit.

## Phase 1: Buckets

### 1. Drop-in portable (pure C#, no HDRP types)
- `Runtime/Sim/Boat/FoilSim.Guard.cs`, `Boat/SimEvents.cs`
- `Runtime/Sim/Hydro/Grounding.cs`, `Hydro/LiftingSurface.cs`
- Edits to `FoilSim.cs`, `FoilSim.Aero.cs`, `FoilSim.Realism.cs`, `Foils.cs`, `BoatParams.cs`, `SimTypes.cs`, `CameraModel.cs`
- `Runtime/Sim/Weather/*` (14 files: Astro, Solar/Lunar, WeatherSim, CloudLayer, SquallFront, WindAloft, presets and others). `CloudSystemState.cs` mentions HDRP in a comment or reference; check it before copying.
- `Runtime/Sim/Waves/*` except `SpectralOcean.cs` (see bucket 3): `WaveModel.cs` (moved from `Sim/`), `SeaField`, `SeaSpectrum`, `SeaState`, `ShelterGrid`, `WaveSample`, `Fft2D`, `OceanCascade`, `OceanSpectrum`
- Tests: `Tests/EditMode/Waves/*`, `Physics/HullFoilPhase3Tests.cs`, `PhysicsGatesTests.cs`, `EnvironmentTests/SimWeatherTests.cs`
- **Caveat:** `WaveModel.cs` moved to `Sim/Waves/` and gained +210 lines. Water and boat views on main depend on it. Port its callers together with it.
- **Caveat:** the `GerstnerGpuParityTests`, `HdrpRenderSmokeTests` and `SkyWeatherControllerTests` tests are HDRP-dependent. Skip them.
- **UI and menu (mostly portable):** `SailingSimUI/Menu/*` (SiteHud*, FleetUI, WorldMapUI, SiteMenu, SiteKit), `Bridge/SiteHudHost`, `UIKit`, `UIInput`, and `StreamingAssets/menu` (47 files, 94 with metas, +624 lines). Re-check:
  - `WorldMapStage` and `SiteKit` use `File.ReadAllBytes` on StreamingAssets. This fails on WebGL, which needs `UnityWebRequest`.
  - `FleetStage` and `WorldMapStage` live in `Bridge/` and drive a 3D stage via `MenuStage`. `MenuStage` is HDRP-flavoured (bucket 3).
- **Baked data:** `Data/Baked/areas`, `terrain`, `boat/class-*.bytes`, `Resources/MapProfiles`, `Skylines/Detail`. Watch build size (see Phase 2).

### 2. Portable with adaptation
- **Boat model:** only `StreamingAssets/boats/ac40/model.glb` changed (AC40 v11, a 2-line binary diff). It is cheap to take. Also take `Tools/BoatPipeline/builders/build_ac40.py` and `Tools/ClassBoatBake`. Check tri count and glb size on gh-pages before and after.
- **`BoatLit.shader` (+90) and `BoatSail.shader` (+76):** the hdrp version has `RenderPipeline = HDRenderPipeline`, `ForwardOnly` and `DepthOnly` passes, and `#include FoilLabHDRP.hlsl`. Main's version is URP (`UniversalForward`, `UniversalFragmentPBR`). Take only:
  - the roughness, cavity and slope micro-relief maths
  - the sail cloth micro-relief and roughness variation
  - Keep main's URP passes and `ShadowCaster`.
  - Replace HDRP clear-coat and contact shadows with an extra spec lobe (`UniversalFragmentPBR` plus a small clear-coat term) or drop them.
- **Look and Graphics code:** `Look/VisualPresets.cs`, `GraphicsLook.cs`, `ShoreCameraBookmarks.cs`, `GraphicsTuningPanel.cs`. Presets are portable if you remap the HDRP Volume fields (exposure, bloom, fog) to URP Volume overrides. `VisualPresets` and `GraphicsTuningPanel` reference HDRP types and need the fields rewritten. Note that `claude/visual-presets*` branches already did URP presets.
- **Weather views:** `Weather/SkyWeatherController`, `WeatherDriver` and `SkyWeatherPanel`. The driver is portable. The controller sets HDRP physical sky and volumetric clouds and must be rewritten to drive `FwSky`/`FwClouds` or `Sky.shader`.
- **`WaterUniformDriver.cs` (+137):** mostly uniform plumbing. Take the new uniforms that the URP `WaterRealistic` needs.
- **`WaterRealistic.shader` (+355):** see bucket 3.
- **Camera:** `CameraRig.cs` carries the look controls from foil-lab. HDRP-specific camera data (SMAA vs TAA) must be guarded.
- **Procedural materials:** not in this diff (see Phase 0 mismatch). For the `boat-materials` branch, plan on 256-512 px generated maps with `anisoLevel` <= 4 and `TextureFormat.RGBA32` or DXT. Generation runs on the main thread in WASM.

### 3. Needs fallback or rewrite for WebGL
- **Spectral FFT ocean is CPU, not compute.** This is the good news. `SpectralOcean.cs`, `Fft2D.cs` and `OceanCascade.cs` are pure C#, 128/128/64 cascades. Uploads are via `FftOceanUpload.cs` as `RGBAFloat` and `RGBAHalf` `Texture2D`s, read with `Load` in the vertex stage.
- **Blockers:**
  1. `SpectralOcean.cs` starts a `System.Threading.Thread` worker. WebGL cannot run it. Use `Synchronous: true`, which the code already supports and which produces bit-identical grids. Budget: roughly three 128² FFT grids (about 2 × 128² + 64² points, complex) at 30 Hz on the main thread. Profile on a mid laptop and likely reduce to 15 Hz or one cascade, 64² on weak devices. Time-slice across frames.
  2. `ShelterGridBuilder.BuildAsync` uses `Task.Run` (and `EnvironmentView` polls `_shelterTask`). On WebGL this runs inline or fails. Build it synchronously during a loading screen, or in coroutine chunks.
  3. Vertex-stage `Load` from `RGBAFloat` needs vertex texture fetch plus float texture support. WebGL2 supports it, but filtering of 32-bit floats is not guaranteed, and it uses `Load` anyway. Keep `Load`, not `Sample`.
  4. `#pragma target 4.5` water shader: check compile in WebGL, and measure browser shader compile time.
- **Fallback path:** `uFft[0].x = 0` already switches `WaterRealistic` back to the Gerstner sea (`FoilLabGerstner.hlsl`, the main-branch behaviour). The WebGL default should be Gerstner, with FFT as an optional "High" tier. `Waves/WaveModel.cs` plus `WaveProfileSyncTests` stay valid because the C# sea is shared.
- **`GerstnerParity.compute` plus `GerstnerGpuParityTests`:** compute shader, not available on WebGL2. Editor-only, so exclude it from WebGL builds.
- **`FoilLabPipelineGlobals.cs`:** uses `AsyncGPUReadback` on an `ARGBHalf` cube for ambient SH. On WebGL, `AsyncGPUReadback` is unsupported. Replace it with analytic SH from the weather state.
- **`FoilLabCustomPasses.cs` (`SceneCopyPass`):** HDRP custom pass with `R32_SFloat` scene depth. URP equivalent is `ScriptableRenderPass` or the opaque/depth texture options (`_CameraOpaqueTexture`, `_CameraDepthTexture`). `R32_SFloat` render targets need `EXT_color_buffer_float`. Prefer the camera depth texture.
- **Float and half RTs:** `ARGBHalf` render textures in `PlanarAndRefraction`, `MenuStage`, `WakeFieldView` and `FantasyMapView`. WebGL2 needs `EXT_color_buffer_float`/`half_float`. `WakeFieldView` already tests `SupportsRenderTextureFormat` and `FantasyMapView` should do the same. Add checks plus an `ARGB32` fallback.
- **Planar reflection:** `PlanarAndRefraction` at full-resolution `ARGBHalf` plus mips is costly. Use half or quarter resolution on WebGL.
- **Volumetric clouds, physical sky, fog:** HDRP Volume features. WebGL needs `FwSky`/`FwClouds`/`Sky.shader` from main (the cheaper fake clouds), plus a few weather presets mapped on to them.
- **Underwater and godrays:** `UnderwaterPass.cs` and `Underwater.shader` are new. `Godrays.cs` was rewritten. Both need per-camera URP renderer features or skipped on WebGL.
- **`System.IO`:** `File.ReadAllText` and `File.ReadAllBytes` in `WorldMapStage`, `SiteKit` and `VenueSkyline`/`VenueDetail` need the StreamingAssets web-request route (main already has this for boat GLBs in `GlbBoatView`).

### 4. HDRP-only: do not port
- `Assets/HDRPDefaultResources/*`, `Assets/Settings/FoilLabHDRP.asset`, `ProjectSettings/HDRPProjectSettings.asset`, `VFXManager.asset` changes, the `GraphicsSettings.asset` and `QualitySettings.asset` edits, and the manifest and lock changes
- `Resources/FoilLabHDRPVolume.asset`
- `Editor/FoilLabHdrpSetup.cs`, `Editor/FoilLabWaterGraphSpike.cs`
- `Runtime/Presentation/Hdrp/HdrpWaterGraphSpike.cs`, `Shaders/HdrpSpike/FoilLabSeaWaterSG.hlsl`, `Shaders/Include/FoilLabHDRP.hlsl`
- `Tests/PlayMode/HdrpRenderSmokeTests.cs` and its asmdef
- `Docs/HDRP_*.md` (read for ideas only)
- `FoilLabCopyDepth.shader` (HDRP copy pass)
- Deletions on this branch (`FantasyTripSetup`, `FantasyTripFeature`, `FoilLabGodraysFeature`) must not be applied to the WebGL branch.

## Phase 2: Roadmap

### Batch 1: quick wins (pure C#, low risk). Effort: 1-2 days.
1. Copy `Sim/Boat`, `Sim/Hydro`, the `Sim/` edits, `Sim/Waves/*` (except `SpectralOcean`), `Sim/Weather/*`, and the matching EditMode tests.
2. Run EditMode tests, including `WaveProfileSyncTests`, `PhysicsGatesTests` and `HullFoilPhase3Tests`. Note `WaveModel.cs` moved folders, so cherry-pick the file move together with its callers.
3. Port the in-game HUD and menu (SiteHud*, Fleet, WorldMap, `StreamingAssets/menu`). Replace `File.*` with `UnityWebRequest`.
- **Risks:** many commits touch both sim and presentation (`a831735`, `4eeba40`, `e8d4c16`), so a plain cherry-pick will conflict. Copy files by path, then fix compile. Total WebGL download growth from the menu photos and baked data: measure with `Tools/DeployWebGL.ps1` and compare to gh-pages.

### Batch 2: visuals and boats. Effort: 2-4 days.
1. Take `ac40/model.glb` v11 plus `build_ac40.py`. Check tri count and glb size.
2. Port `BoatLit`/`BoatSail` maths into the URP shaders (cavity, roughness, cloth micro-relief).
3. Separately evaluate `claude/boat-materials` for `BoatMaterialDetails.cs`, and the IMOCA and deck work, once the branch is named.
- **Risks:** shader variant count and browser compile time (keep keywords minimal). Texture memory against the 32 MB initial heap with geometric growth.

### Batch 3: water and atmosphere (best effort). Effort: 1-2 weeks.
1. Port the Gerstner changes first (`FoilLabGerstner.hlsl`, `WaterUniformDriver`, `WaterRealistic` Gerstner path). Keep FFT off by default.
2. FFT as an optional tier: force `Synchronous`, 64² or one cascade, 15-30 Hz, time-sliced. Guard float-texture support.
3. Weather: `WeatherDriver` into `FwSky`/`FwClouds`, with presets mapped to existing URP volumes. Skip volumetrics and `AsyncGPUReadback`.
4. Optional: underwater pass, godrays.
- **Risks:** main-thread FFT stalls, `RGBAFloat` upload bandwidth (about 0.8 MB at 30 Hz per the file's own comment), float RT support, single-threaded `Task.Run` calls.

## Open questions
- Which branch holds `DeckWalkController`, `SheetSeconds`, Test Mode and the IMOCA foredeck work?
- Should I cherry-pick from `origin/hdrp-migration` in a new worktree, or only report?

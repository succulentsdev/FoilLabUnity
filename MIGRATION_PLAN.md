# FoilLab HDRP → URP → WebGPU migration plan

Phase 0 inventory, 2026-12-15. Project: `FoilLab-hdrp` (Unity 6000.3.30f1, HDRP 17.3.0, branch `hdrp-migration`).

This is a static audit, done with grep and YAML reads. UnityMCP was offline and an editor was open on the project, so nothing was compiled or run.

Paths are relative to `Assets/FoilLab/` unless noted.

## 0. Decisions before Phase 1

1. **Where to port.** `hdrp-migration` is the main desktop/Steam line. Doing the port in place ends HDRP there. Recommended: cut a new branch (`urp-webgpu`) off `hdrp-migration` and leave HDRP intact until URP reaches parity.
2. **Prior art to reuse:**
   - The repo root `main` is already on **URP 17.3**. It has `Assets/Settings/PC_RPAsset`, `PC_Renderer`, `Mobile_RPAsset`, `Mobile_Renderer` and `DefaultVolumeProfile`, plus the earlier URP renderer features (`FantasyTripFeature`, `FoilLabGodraysFeature`, Firewatch grade).
   - `origin/webgl-port` (`61e8033`, uncompiled WIP) already contains the following:
     - BoatLit, BoatSail, Water, WaterRealistic, Underwater and Unlit ported to URP (at target 3.5)
     - HDRP-only code removed
     - a slim URP `SkyWeatherController` and `MenuStage`
     - synchronous FFT and shelter build on Web
     - menu files fetched over HTTP
   - Both are starting points, not drop-ins: `hdrp-migration` has moved on since (water look, sails, boats).
3. **Uncommitted work.** `hdrp-migration` has about 96 dirty paths, including `FoilLabHDRPVolume.asset`, `FoilLabLocalFluid.compute` and many presentation scripts. Commit or park them before branching.

## 1. Render pipeline assets and settings

| Item | Current HDRP state | URP action |
|---|---|---|
| `Packages/manifest.json` | `com.unity.render-pipelines.high-definition` 17.3.0, no URP | Swap to `com.unity.render-pipelines.universal` 17.3.0 |
| `Assets/Settings/FoilLabHDRP.asset` (GraphicsSettings default) | See the list below | New URP asset: HDR, Depth and Opaque Texture on, MSAA 4x or TAA, soft shadows, 4 cascades |
| `Assets/HDRPDefaultResources/HDRenderPipelineGlobalSettings.asset`, `DefaultSettingsVolumeProfile.asset` | Default volume has HDRISky (exposure 11), PBS skyType 1, Tonemapping 2 (ACES), shadows 150 m / 4 cascades, AO 0.5 / r1.5, Bloom 0.2, contact shadows, WaterRendering | Replace with URP global settings and `DefaultVolumeProfile` |
| `Resources/FoilLabHDRPVolume.asset` (runtime volume) | See the list below | URP profile with Tonemapping ACES, Bloom, ColorAdjustments; SSAO via the URP renderer feature |
| `ProjectSettings/QualitySettings.asset` | Two levels, PC and Mobile. Both inherit the Graphics asset. Built-in shadows are 40 m / 2 cascades (ignored by HDRP, but URP-relevant) | Assign PC_RPAsset and Mobile/Web_RPAsset per level |
| DiffusionProfiles | `ThirdParty/BotD/Art/DiffusionProfileFoliage*.asset`, unused because SSS is off | Drop |

The HDRP asset (`FoilLabHDRP.asset`):
- Forward-only, with an RGBA16F color buffer and MSAA off.
- Supported: SSAO, volumetrics, volumetric clouds, Water, custom pass, motion vectors.
- Off: SSR, SSS, decals, planar probes.

The runtime volume (`FoilLabHDRPVolume.asset`):
- Exposure Fixed, EV 0, driven at runtime.
- Tonemapping **None**. The final grade comes from the custom `FwGrade` pass.
- Bloom: threshold 1.2, intensity 0.2, scatter 0.7.
- SSAO: 0.9 / r0.45, half resolution.
- Fog, SSR and contact shadows are all off.

Exposure note: HDRP runs fixed-EV with tone mapping None, and a custom grade does the final look. The URP calibration target is therefore the `FwGrade` output, not HDRP ACES. Shaders read `FL_Exposure()` (`GetCurrentExposureMultiplier`), which becomes a uniform in URP.

## 2. Shaders

All of these live in `Shaders/`. Every `.shader` uses the `"RenderPipeline"="HDRenderPipeline"` tag and target 4.5.

There are **no geometry shaders, no tessellation stages and no wave intrinsics** in FoilLab's own code.

### 2.1 Choke point: the include shims

- `Include/FoilLabHDRP.hlsl` includes HDRP `ShaderVariables.hlsl`. It does the following:
  - Converts camera-relative positions to absolute world space via `GetAbsolutePositionWS` and `GetCameraRelativePositionWS`.
  - Provides `FL_MATRIX_M_ABS` and `FL_Exposure()`.
  - Reads `_FlMainLight*`, `_FlSH*`, `_FlFog*` and `_FlSpecCube`, which are set by `Hdrp/FoilLabPipelineGlobals.cs`.
  - Reads `_FlSceneColor` and `_FlSceneDepth`, which are set by `Hdrp/FoilLabCustomPasses.cs`.

  A URP version of this file (URP `Core.hlsl`, no camera-relative offset, `_CameraOpaqueTexture`/`_CameraDepthTexture`) fixes most shaders at once.
- `Include/FoilLabSun.hlsl` uses HDRP `Lighting.hlsl` cascade shadows. Replace with URP `MainLightShadow` / `GetMainLight(shadowCoord)`.
- `Include/FoilLabBoatSurface.hlsl` and `FoilLabBoatPatch.hlsl` use HDRP `Material/NormalBuffer.hlsl`. Drop that dependency.
- `Include/FoilLabConiferData.hlsl` is the full HDRP Lit data path. Rewrite it.

### 2.2 Shader inventory

| Shader | Role | HDRP passes/deps | WebGPU risk | Port |
|---|---|---|---|---|
| `WaterRealistic.shader` | **core** ocean (FFT + Gerstner + wake + bow) | SRPDefaultUnlit; scene color/depth; exposure | **31 texture declarations (> 16 per stage)**; 12 ddx/ddy | high |
| `Water.shader` (+ `Generated/WaterFS*.hlsl`) | **core** web-parity ocean; includes WaterRealistic via UsePass | ForwardOnly | **38 texture declarations** in WaterFS; Lite has 21 | high |
| `CrestFoam.shader` | core crest foam | FFT and Gerstner includes | many FFT textures | med |
| `BowSheet.shader` | core bow wave sheet | SRPDefaultUnlit | – | med |
| `WakeMask.shader`, `WakeSim.shader` | core wake field (ARGB32 / ARGBHalf RT) | core includes only | – | low |
| `FoamTrails.shader`, `FineSpray.shader` | wake foam and spray | SRPDefaultUnlit, Generated | soft particles need depth | low |
| `Underwater.shader` | underwater overlay | reads scene depth | – | med |
| `BoatLit.shader`, `BoatSail.shader` | core boat | ForwardOnly, DepthForwardOnly, ShadowCaster | – | med |
| `Terrain.shader`, `TerrainGround.shader` | terrain and trees | DepthOnly/DepthForwardOnly, ForwardOnly, ShadowCaster | Terrain has 23 texture declarations | high / med |
| `FoilLabConiferFoliage.shader` | conifers (15 materials) | full HDRP Lit (GBuffer, Forward, MotionVectors, LightLoop) | – | high: replace with URP Lit / Shader Graph |
| `Atmosphere`, `Sky`, `FwSky`, `FwClouds`, `FantasySky` | sky domes and clouds (Generated) | ForwardOnly | loop-heavy clouds | low–med |
| `Fantasy*` (10 shaders) | fantasy venues (deferred content) | ForwardOnly | – | low |
| `Godrays`, `LensDroplets`, `FwGrade`, `FantasyTrip`, `FoilLabCopyDepth` | fullscreen post | CustomPass, `Blit.hlsl`, `SAMPLE/LOAD_TEXTURE2D_X` | XR `_X` macros | med (URP Blitter) |
| `HarborLights`, `LandmarkGlows`, `TerrainLights`, `UnlitAdditive`, `UnlitTexture` | emissive props | ForwardOnly | – | low |
| `HdrpWater/FoilLabSeaWaterSG.hlsl` and `Resources/FoilLabSeaWater.shadergraph` | HDRP Water System variant (F12 toggle) | HDRP Water | – | **drop** |

`Shaders/Generated/*.hlsl` is transpiled from foil-lab-src `env.js` by `unity/tools/glsl2hlsl.py`. Pipeline changes belong in the `.shader` wrappers and the compat include (`Include/FoilLabGlslCompat.hlsl`), not in the generated bodies. Any edit to a generated body must also be ported to `env.js`.

### 2.3 Shader Graphs (all HDRP target)

- `ThirdParty/BotD/Shaders/BotD/`:
  - `BotD_Graph_Lit` (101 materials)
  - `BotD_Graph_Lit_TranslucentAlphaCutoff` (40)
  - **`BotD_Graph_Lit_Tessellation` (25 materials, tessellation, unsupported on URP/WebGPU)**
  - HDRP-only subgraphs (`HDRP_DetailAlbedoBlend` and others)
- Plan: retarget to the URP Lit target. The Tessellation graph's materials move to the plain Lit graph, with a normal map substituted for displacement.

### 2.4 Compute shaders and RW textures

| Compute | Kernels (group size) | RW resources | WebGPU notes |
|---|---|---|---|
| `Resources/FoilLabWakeWave.compute` | Step, ShiftHeight, ShiftFoam (8×8) | `RWTexture2D<float>` RFloat; `RWTexture2D<float4>` ARGBHalf; `StructuredBuffer` stamps | Write-only and ping-ponged (good). `r32float` and `rgba16float` write-only storage are in core WebGPU. Verify Unity's mapping. |
| `Resources/FoilLabLocalFluid.compute` | Step, StepWithBudget, Exchange (64), ResolveExchange | `RWTexture2D<float4>` ARGBHalf; **`RWTexture2D<float2>` RGFloat**; `RWStructuredBuffer<int4>` with **`InterlockedAdd`** | `rg32float` storage is **not** core WebGPU: switch it to RGBA16F/RGBA32F or a buffer. Atomics on i32 storage buffers are fine. |
| `Resources/FoilLabLocalFluidBudget.compute` | ClearSource, MeasureTiles, SumTiles (256) | structured buffers; groupshared memory under 4 KB | fine |
| `Shaders/Compute/GerstnerParity.compute` | Displace, DisplaceSea, DisplaceFft (64) | `RWStructuredBuffer<float4>` | test harness only |

There are no typed UAV loads, and the existing gates use `SupportsRandomWriteOnRenderTextureFormat`.

## 3. CPU/GPU wave sync contract (must not change)

- **GPU side:** `Shaders/Include/FoilLabGerstner.hlsl` and `Include/FoilLabFft.hlsl`.
  - `FoilLabGerstner.hlsl`: `FL_WaveDisp`, `FL_WaveAtten`, `FL_SeaDisp`/`FL_SeaDispF`/`FL_SeaFactors`/`FL_Shoal`, uniforms `uWaveA/B[14]`, `uTime`, `uGridOffset`, `uSeaA/B/Cfg0..2`, `uWaveAtten`.
  - `FoilLabFft.hlsl`: `FL_FftDisp`, `FL_FftFactors`, `FL_FftFoam`, `uFft[]`.
- **CPU side:** `Runtime/Sim/Waves/SeaField.cs`, `WaveModel.cs`, `SeaSpectrum.cs`, `ShelterGrid.cs`. Uploads go through `Runtime/Presentation/Water/WaveFieldUpload.cs` and `FftOceanUpload.cs`.
- **Gates:**
  - `Tests/EditMode/Waves/GerstnerGpuParityTests.cs`: CPU vs `GerstnerParity.compute`, ≤ 2 cm.
  - `WaveProfileSyncTests.cs`, `EnvironmentParityTests.cs`, `WakeFieldParityTests.cs`, `FoamSprayParityTests.cs`.
- These includes only need core texture macros, so they are pipeline-agnostic. Phase is evaluated in double on the CPU, and positions are relative to the mesh origin, so `float` is enough. Rule for Phases 2 and 3: **no `half` in wave or world-position math**. `FoilLabFft.hlsl` has 3 `half` uses to check.

## 4. C# referencing HDRP

Three asmdefs reference `Unity.RenderPipelines.HighDefinition.*`:
- `Runtime/FoilLab.Runtime.asmdef`
- `Editor/FoilLab.Editor.asmdef`
- `Tests/PlayMode/FoilLab.Tests.PlayMode.asmdef`

The EditMode test asmdef is clean.

| File | HDRP APIs | URP replacement | Effort |
|---|---|---|---|
| `Runtime/Presentation/Hdrp/FoilLabCustomPasses.cs` | CustomPass ×4 (listed below) | One `ScriptableRendererFeature` (RenderGraph). SceneCopy is replaced by URP Opaque and Depth textures. | M–L |
| `Hdrp/LensDropletsPass.cs` | CustomPass, BeforePostProcess | Full Screen Pass feature | S |
| `Hdrp/FoilLabPipelineGlobals.cs` | HDAdditionalCameraData, FrameSettings, SubmitRenderRequest, AsyncGPUReadback of SH | URP globals, `UniversalAdditionalCameraData` | L |
| `Hdrp/HdrpOceanSwitch.cs`, `Editor/FoilLabHdrpWaterGraph.cs` | WaterSurface, HDRP Water graph | delete | S |
| `Hdrp/BoatReflectionCube.cs`, `Hdrp/MenuStage.cs`, `FantasyMapView.cs` | SubmitRenderRequest | Same API on URP, or `RenderToCubemap` / targetTexture | S–M |
| `PlanarAndRefraction.cs` | HDAdditionalCameraData, SubmitRenderRequest | Same camera-based planar approach; `UniversalAdditionalCameraData` (shadows and post off on the mirror cam) | M |
| `Weather/SkyWeatherController.cs` | PhysicallyBasedSky, VolumetricClouds, CloudLayer, HDRISky, Fog, Exposure, Tonemapping, HDAdditionalLightData (sun and moon) | **Largest item.** Procedural or atmosphere sky material (`Atmosphere.shader`/`FwClouds` exist), a cloud dome, URP volume overrides, plain `Light` | L |
| `FoilLabGraphicsPanel.cs` | HDAdditionalCameraData, HdrpCameraSetup | URP AA / renderScale | S |
| `Landmarks/ShoreBoulders.cs` | HDAdditionalReflectionData, RequestRenderNextUpdate | `ReflectionProbe.RenderProbe()` | M |
| `Landmarks/VenueHeroes.cs`, `DeckWalk/DeckWalkController.cs`, `Editor/FoilLabBuild.cs`, `Editor/BotdPropImporter.cs`, `ConiferMaterials.cs`, `VenuePropImporter.cs` | `Shader.Find("HDRP/Lit"/"HDRP/Unlit")`, `HDMaterial.ValidateMaterial` | URP Lit / Unlit names | S each |
| `Editor/FoilLabHdrpSetup.cs` | HDRP asset and volume bootstrap | New `FoilLabUrpSetup` | M |
| `Editor/ShotTool.cs` | HDRP feature toggles for A/B shots | Strip the HDRP toggles; keep the env-var interface | M |
| Tests: `PlayMode/HdrpRenderSmokeTests.cs`, `PlayMode/CloudFrameTime.cs`, `EditMode/VenuePropLibraryTests.cs`, `VenueSectorReplacementTests.cs` | HDRP asset and shader-name asserts | Retarget to URP (assert intent, not HDRP types) | S |

The four passes in `FoilLabCustomPasses.cs`:

| Pass | Injection point | URP replacement |
|---|---|---|
| SceneCopy | BeforeTransparent | URP Opaque and Depth textures |
| Godrays | BeforePostProcess; quarter-res raymarch, blur, composite | renderer feature pass |
| Trip | BeforePostProcess | renderer feature pass |
| FwGrade | AfterPostProcess | renderer feature pass |

## 5. Materials

| Shader | Count | Plan |
|---|---|---|
| HDRP/Lit | 220 (`Art/VenueProps/**`) | URP/Lit. Of these, 165 use BaseColor, 73 Normal and 49 MaskMap. 51 are double-sided with alpha clip. None use detail, emissive maps, SSS, refraction or transparency. |
| BotD graphs | 166 | Retarget the graphs (see 2.3) |
| FoilLabConiferFoliage | 15 | New URP foliage shader |
| FoilLabSeaWater.shadergraph | 1 | drop |
| FwGrade, TMP | 1, 2 | FwGrade goes to the feature; TMP has URP shaders bundled |

Mask map remap: HDRP stores R = metallic, G = AO, B = detail mask, A = smoothness. URP Lit reads metallic from R and smoothness from A of `_MetallicGlossMap`, and AO from G of `_OcclusionMap`. So **assign the same texture to both slots, with no repack**. Verify per texture that A is smoothness and not roughness.

## 6. Sky, lighting and reflections

- The sun intensity is set at runtime (`HDAdditionalLightData.m_Intensity` is 0 in the scene) by `HdriSkyManager` and `SkyWeatherController`, in lux. The scene's sun colour is (1, 0.957, 0.839).
- URP needs a lux-to-intensity mapping calibrated against the Phase 0 captures. HDRP was fixed EV with a custom grade, so the ratio is EV-dependent.
- HDRIs: 12 EXRs in `Art/Sky/`, about 235 MB of source. They are packed into `Resources/FoilLabHdriSky.asset` as **BC6H, which is unavailable on Web**. Web needs RGBA16F or RGB9E5 cubes at 512–1024, with a per-platform override.
- Reflection probes are runtime-made: `FoilLabLookSetup` adds a realtime time-sliced probe, and `ShoreBoulders` adds the Embarcadero probe. Planar reflection is already a custom camera (`PlanarAndRefraction.cs`).
- Scene camera: TAA (sharpen 0.5), FOV 60, near 0.3, far 1000.

## 7. Web / WebAssembly concerns

| Severity | Location | Issue |
|---|---|---|
| Blocker | `Landmarks/ShoreBoulders.cs:139` | glTFast is given a filesystem path into StreamingAssets |
| Blocker | `SailingSimUI/Bridge/WorldMapStage.cs:89-264`, `SailingSimUI/Menu/SiteKit.cs:80-83` | `File.Exists` / `File.ReadAll*` on StreamingAssets (webgl-port has a `MenuFiles` HTTP fix) |
| High | `GlbBoatView.cs:69, 95` | `Path.Combine` with `streamingAssetsPath` |
| High | `EnvironmentView.cs:193, 313, 637` → `ShelterGridBuilder.BuildAsync` | `Task` on a worker thread. Needs a sync or time-sliced path on Web (webgl-port has one). |
| Medium | `WaveSampler.cs` | Burst `IJobParallelFor` runs single-threaded on Web. Measure it. |
| Medium | `FoilLabPerfLog`, `WakeDiagnosticsLog`, `Look/HelmSequenceCapture` | file writes; guard or exclude |
| Medium | `FoilLabMenu.cs:107`, `SailingSimUIHost.cs:176` | `processorCount <= 4` picks the mobile tier, which will trip on Web |
| Medium | AsyncGPUReadback in `WakeWaveSimulator:274`, `LocalHullFluidBudget:78`, `FoilLabPipelineGlobals:190` | Gated by `supportsAsyncGPUReadback`. Verify on WebGPU, because wake heights read back to the CPU. |
| OK | `FoilLabBakedStream.cs` | already has a Web `UnityWebRequest` path; the pattern to follow |

There are no native plugins, `.jslib`, raw threads, sockets or `DllImport`.

Delivery size:
- StreamingAssets is 80 MB: `landmarks/uss-midway.glb` 38 MB, boats 36 MB, menu 4.3 MB.
- BotD has 8K TIFFs (up to 72 MB source).
- Web needs `maxTextureSize` overrides (the webgl-port capped boat and city PBR at 512) and lazy GLB streaming.

Player settings:
- WebGL is GLES3-only (WebGL2), so WebGPU must be added.
- Template `WebGLTemplates/FoilLab` has no WebGPU check.
- Brotli, max 2048 MB memory, threads off, IL2CPP.
- `Tools/DeployWebGL.ps1` and `Editor/FoilLabWebGLStreamBuild.cs` exist.

## 8. Phase 0 baseline capture

**Status (2026-12-15): skipped at Grant's request.** No fresh HDRP captures were taken and no full test run was done. The visual reference is the earlier HDRP captures in `D:\FoilLabSDCompare\`. They come from before the Dec 15 water-look change (choppiness 1.2, emerald crest SSS), so they are approximate. The commands below can be run later against `hdrp-migration` to get an exact A/B.

All capture tooling goes through `Editor/ShotTool.cs` (`FoilLab.EditorTools.ShotTool.Begin`, env-var driven). It needs the GPU and an exclusive project lock.

```powershell
$base = "D:\FoilLabHdrpBaseline\" + (Get-Date -Format yyyyMMdd-HHmm)
$env:FOILLAB_SHOT_FIXED_EV100 = "12"; $env:FOILLAB_SHOT_WARM = "24"; $env:FOILLAB_SHOT_ORBIT = "1"
# 1 boat on water, 2 bow wave, 3 stern wake, 4 horizon/sky (+ orbit_25m_* sky/horizon)
./Tools/AgentShots.ps1 -Out "$base\cda" -Sun 25 -Views "9,1.5,40,0,1;3.5,0.5,25,1.5,0.2;4,0.5,-155,0,0.2;14,0.7,0,40,12"
# San Diego benchmark: across bay, downtown, Embarcadero (+ the bow views)
$env:FOILLAB_SHOT_BOWCAM = "9,1.5,40,0,1;3.5,0.5,25,1.5,0.2;4,0.5,-155,0,0.2"
./Tools/CaptureSanDiego.ps1 -OutputDirectory "$base\sd-sunset" -Sun 7
./Tools/CaptureSanDiego.ps1 -OutputDirectory "$base\sd-day" -Sun 42
```

Also available:
- `Tests/PlayMode/WaterShotList.cs`: 4 lightings × 4 angles (chase, low, aerial, sunward), written to `Logs/shots/`.
- Earlier HDRP captures in `D:\FoilLabSDCompare\` (`sunsetVerified`, `optics*`, `harbor*`).

Caveats:
- `AgentShots.ps1` passes `FOILLAB_SHOT_BOAT=hobie`; confirm that it resolves to `hobie16`.
- Check the `ShotTool hulls ... wet imm spd` log line to confirm the bow wave is active at T = 10 s.

**Test baseline.** There is no current full-suite result. Last-known partial runs:
- `tests-sail.xml` (Dec 10, run from the root project): 299 of 307 passed, 3 failed (Hobie 16 loaded transom; Terrain harbor bakes for sydney and goldengate).
- `tests-ocean.xml`: 57 of 57 passed.
- `tests-sd.xml`: 11 of 12 passed (`WiredInSceneLakeLists("sandiego")`).

A full EditMode and PlayMode run on HDRP is needed first, so that pre-existing failures are not blamed on the port.

## 8b. Reference: Noniv/web-ocean (MIT, hand-written WebGPU/WGSL)

Grant flagged this as the look to aim for (repo https://github.com/Noniv/web-ocean, demo https://ocean-noniv.vercel.app/). It is not a Unity project, so the techniques get ported into HLSL; no code is dropped in. The parts that matter for Phases 2–3:

- **FFT cascades as one `texture_2d_array` per quantity.**
  - Six 256² cascades.
  - The displacement, derivative and slope-moment arrays are `rgba16float`, with mips.
  - Written with write-only `rgba16float` storage textures, which WebGPU core supports.

  This is the fix for the >16-textures-per-stage problem in `WaterRealistic` and `WaterFS`.
- **LEAN-style slope second moments in the mips.** Glints stay crisp near the boat and settle into a correct roughness at the horizon without shimmering. This is the Phase 2 specular-AA target.
- **Foam:** Jacobian-fold injection with decay and downwind advection, in camera-centred clipmaps (128 m and 1024 m).
- **Sun:** anisotropic Gaussian slope distribution with Smith masking and a finite solar disc, so the glitter path holds up at grazing angles.
- **Sky:** Hillaire atmosphere LUTs (transmittance, multiscatter, sky-view), plus an env cube that re-renders one face per frame, plus two flat cloud layers. This is a cheap replacement candidate for HDRP PhysicallyBasedSky and VolumetricClouds.
- **Rendering:** HDR, 4× MSAA, bloom and AgX tonemapping. The demo runs at about 6–8 ms GPU at 1440p on an RTX 5070 Ti.
- **Wave sync caution.** The CPU sim mirrors our own spectrum and cascades (`FftOceanUpload`, `GerstnerGpuParityTests`). Adopt its packing, shading, foam and sky, but keep FoilLab's spectrum and cascade definitions unless the CPU side changes in lockstep.
- **What it does not have:** boats, wakes, shoreline, planar reflection and refraction. FoilLab's bow, wake and planar code stays.

## 9. Phase plan (summary)

| Phase | Work | Exit gate |
|---|---|---|
| 1 | Packages; URP PC and Web assets and renderers; asmdefs; `FoilLabURP.hlsl` shim; URP renderer feature (godrays, grade, droplets, trip); globals; sky controller rewrite; URP/Lit and BotD material conversion; tests retargeted | Compiles clean; EditMode equals the HDRP baseline; smoke render |
| 2 | Port the water stack (WaterRealistic, Water, CrestFoam, BowSheet, wake, spray, underwater) onto Opaque/Depth textures, planar reflection, URP main-light shadows; GGX sun calibration | GerstnerGpuParity and the wake/foam parity tests pass; captures A/B'd against section 8 |
| 3 | Web target with WebGPU; texture budget ≤ 16 per stage (pack FFT cascades into a `Texture2DArray`); compute format fixes (RGFloat); Web I/O and thread fixes; BC6H replacement; texture size caps | Clean WebGPU build; runs in Chrome |
| 4 | Full suite, A/B against baseline, gap list | 100% of the baseline-passing tests pass |

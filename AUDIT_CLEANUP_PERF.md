# Foil Lab HDRP: Cleanup & Performance Audit (read-only)

**Scope.** Worktree `FoilLab-hdrp/`, branch `hdrp-migration`, HEAD `74bb3df`, plus the 4 uncommitted files (`CityFacades.cs`, `VenueDetail.cs`, `VenueProps.cs`, `Terrain.shader`). Line numbers are from that working tree. I looked at `Assets/FoilLab/` (271 `.cs`, 32 shaders, ~45 HLSL includes), `Assets/Settings/FoilLabHDRP.asset`, the volume profile, the scene, texture/audio `.meta` import settings, `Packages/manifest.json` and the latest compile log.

**Method.** Static analysis only: scripted scans of every `Update`/`LateUpdate`/`FixedUpdate`/`OnGUI` body, a count of GPU resources created vs released in each file, GUID reference sweeps for assets, then manual reads of every flagged site. **Nothing was profiled.** Where a cost is given as "per frame", it comes from reading the code, not from a Profiler capture. No code, shader or asset was changed; this file is the only output.

**Relation to `Docs/HDRP_BRANCH_AUDIT.md` (written at `1177d73`, 31 commits ago).** I re-checked its headline load-time items. These are **fixed** now, so they are left out below:
- the scene's venue `lakes[]` arrays are empty, and venues stream through `FoilLabBakedStream` (the scene references only 19 baked files, about 5 MB);
- `ClassBoatView.Awake` only indexes bakes, and boats are built lazily;
- the water grid calls `UploadMeshData(true)`;
- `FoilLabCopyDepth.shader` exists;
- the shader-refs filter in `FoilLabBuild.cs` is correct.

I did not re-verify the items there that I didn't touch (chart PNG decode, `FindObjectsByType` storm, package and module bloat, Fantasy variant count). Treat that doc as the source for those.

**Clean areas (no action):**
- `FoilLab.Sim` has `noEngineReferences: true` and zero `UnityEngine` usings. It allocates nothing per step (all scratch arrays are `readonly` fields, and the one `new double[]` is a static initialiser).
- There are no empty `catch {}` blocks and no unbalanced `+=` event handlers in Runtime.
- No runtime LINQ.
- Texture imports are sane: BC7/BC5 with mips at 2048 max, packed data maps linear, nothing CPU-readable.
- `FftOceanUpload` and `EnvironmentView` release what they create in `OnDestroy`.

---

## P0: High impact

**P0-1. All debug and look-dev IMGUI panels install themselves in release players**
- **Location:**
  - `Runtime/Presentation/Look/GraphicsTuningPanel.cs:50-57`
  - `Runtime/Presentation/BoatDebugHud.cs:31-36`
  - `Runtime/Presentation/Look/VisualPresets.cs:125-132` (adds `ShoreCameraBookmarks` too)
  - `Runtime/Presentation/Weather/WeatherDriver.cs:70` (`SkyWeatherPanel`)
- **Issue:** Each one is a `[RuntimeInitializeOnLoadMethod]`, or is added next to a real component, with no `DEVELOPMENT_BUILD` guard. Only `WaterStyleControls` and `HdrpWaterGraphSpike` are guarded. A Steam build therefore has 5–6 live `OnGUI` components. Unity runs each `OnGUI` at least twice per frame (Layout + Repaint) and builds the IMGUI layout for each. `SkyWeatherPanel.OnGUI` (`SkyWeatherPanel.cs:40`) also calls `FindFirstObjectByType<BoatDebugHud>()` every 32nd frame from inside `OnGUI`, so several times on that frame, until it finds one. The hidden panels also leave debug hotkeys (F3/F4/F7) open to players.
- **Risk:** [SAFE]
- **Fix:** Wrap each `Install()`/`AddComponent` in `#if UNITY_EDITOR || DEVELOPMENT_BUILD`, or check `Debug.isDebugBuild` first. Keep `WeatherDriver` and `SkyWeatherController` unconditional and gate only `SkyWeatherPanel`. Add `useGUILayout = false` to panels that use only `GUI.*` (`BoatDebugHud`, `SkyWeatherPanel`).

**P0-2. The planar reflection is a full second HDRP camera render every frame**
- **Location:** `Runtime/Presentation/PlanarAndRefraction.cs:78, 81-93`
- **Issue:** `RenderMirror` renders the scene into a 0.75-scale ARGBHalf RT with `autoGenerateMips = true` every frame while the eye is above 0.02 m. `StripForCapture` already removes shadows and post, but on HDRP this is still a full culling, lighting and GBuffer/forward pass. It is likely the single largest GPU cost after the main camera.
- **Risk:** [SAFE] (shipping water look depends on it, so A/B the result)
- **Fix, cheapest first:**
  1. Drop the scale to 0.5 on Mid/Steam Deck tiers.
  2. Render every 2nd frame while the camera moves slowly, reusing the last RT.
  3. Restrict `cullingMask` to sky, terrain and boats, with no props or small landmarks.
  4. Turn off `autoGenerateMips` unless the water shader samples a blurred LOD (check `WaterFS.hlsl` for `SAMPLE_TEXTURE2D_LOD` on the planar texture).

**P0-3. Per-frame CPU mip chain build and upload of the FFT ocean on the main thread** [HIGH-RISK]
- **Location:**
  - `Runtime/Presentation/FftOceanUpload.cs:102-125`
  - `Runtime/Sim/Waves/SpectralOcean.cs:608-650` (`FillGpu`, CPU mips into `_mipF`)
- **Issue:** The FFT itself runs on a worker thread, which is good. `FillGpu` (mip pyramid on the CPU) and then `SetPixelData` + `Apply` run on the main thread for each new slot (30 Hz) on 2 cascades × (RGBAFloat D + RGBAHalf N chain) + the RGHalf detail chain. That is several MB per tick of CPU→GPU bandwidth plus a main-thread mip loop, and it shows up as a 30 Hz sawtooth in frame time.
- **Risk:** [HIGH-RISK]: `FftOceanUpload.cs`. The physics reads the same arrays, and `GerstnerGpuParityTests` pins the layout.
- **Fix:**
  1. Short term: build the mips on the worker thread when the slot is synthesized, and upload only on the main thread.
  2. Long term: upload level 0 only and run `GenerateMips` on a `RenderTexture` copy, or move the IFFT to a compute shader.
  3. Capture a Profiler frame before and after, and gate on the parity tests.

---

## P1: Medium impact

**P1-1. String-keyed global shader property sets every frame**
- **Location:** `Runtime/Presentation/BoatLookDriver.cs:29-53`
- **Issue:** It makes 17 `Shader.SetGlobal*("_Fl…")` calls per `LateUpdate`, each hashing a string. Most of the values (rim power, nav range, nav colours) are inspector constants that rarely change.
- **Risk:** [SAFE]
- **Fix:** Use `static readonly int` IDs (the pattern `*Ids` classes already follow elsewhere). Push the constants only when the day factor or the inspector values change, and keep only `_FlBncTime`/`_FlSailTime`/`_FlNavP*`/`_FlRimSun` per frame.

**P1-2. `BoatRigView.LateUpdate`: two `GetComponent` calls, about 35 string dictionary lookups and 3 string allocations per frame**
- **Location:** `Runtime/Presentation/BoatRigView.cs:154, 167, 169, 170` and `PutRod` at `:139-141`
- **Issue:**
  - `GetComponent<BoatSailsView>()` and `GetComponent<BoatBakeView>()` run every frame.
  - `_rods["…"]` and `_fit["…"]` are hashed by string about 35 times.
  - `"tell" + i` allocates 3 strings per frame (steady GC).
  - `SetActive(r.Visible)` is called every frame even when visibility has not changed.
- **Risk:** [SAFE]
- **Fix:** Cache both components in `Awake`. Resolve rods and fittings once into `Transform` fields or an array indexed by an enum. Replace `"tell"+i` with a `static readonly string[] Tell = {"tell0","tell1","tell2"}`. Call `SetActive` only when `activeSelf != r.Visible`.

**P1-3. Repeated `FindFirstObjectByType` polling that never stops when the target is absent**
- **Location:**
  - `Runtime/Presentation/MapEnvironmentController.cs:196`: every frame while `_style == null`
  - `Runtime/Presentation/EnvironmentView.cs:431-447`: every 32 frames until the terrain has `Queries`
  - `Runtime/Presentation/Weather/WeatherDriver.cs:123`: every 64 frames
  - `Runtime/Presentation/Look/LookDevMode.cs:189`
  - `Runtime/Presentation/Hdrp/HdrpWaterGraphSpike.cs:49`
- **Issue:** `FindFirstObjectByType` scans the whole scene. On venues or modes where the target never exists, these scans run forever. Example: a fantasy map has no `TerrainView` with DEM queries, and `WaterStyleControls` is missing when `EnvironmentView` is absent. `MapEnvironmentController` is the worst case: it runs every frame.
- **Risk:** [SAFE]
- **Fix:** Have the target register itself: a static `Instance` set in `OnEnable` and cleared in `OnDisable`, which `LookDevMode.Instance` already does. Or give each search a flag such as `_searched = true` after N tries.

**P1-4. Shadow casting on small boat hardware**
- **Location:**
  - `Runtime/Presentation/BoatCockpitKit.cs:162`: every kit part, including bezels, levers, LEDs and line tails
  - `Runtime/Presentation/HardwareAnimator.cs:124`: every animated fitting
  - `Runtime/Presentation/BoatCrewDraw.cs:43`
  - `Runtime/Presentation/GlbBoatView.cs`: no shadow policy at all, so all glTFast nodes default to `On`
- **Issue:** Each caster is drawn again into every directional cascade that covers the boat. Sub-10 cm parts add draw calls and shadow-map texels without any visible shadow at gameplay distance. (`BoatRigView` rods are already `Off`, which is right.)
- **Risk:** [SAFE]
- **Fix:** Set a size threshold when building, for example `bounds.size.magnitude < 0.15f → ShadowCastingMode.Off`. In `GlbBoatView`, after instantiation, apply the same rule (or a node-name list: cleat, block, shackle, bolt, pin, ring). Keep hull, mast, boom, sails and crew `On`.

**P1-5. HDRP features enabled in the pipeline asset that nothing uses**
- **Location:** `Assets/Settings/FoilLabHDRP.asset`
  - `supportScreenSpaceLensFlare: 1` (`:272`) and `supportDataDrivenLensFlare: 1` (`:273`): there is no `LensFlare` component or override anywhere in Runtime or the scene.
  - `supportVolumetricClouds: 1` (`:229`) while `SkyWeatherController.enableVolumetricClouds` defaults to `false` (`SkyWeatherController.cs:39`).
  - `maxPunctualLightsOnScreen: 512`, `maxDirectionalLightsOnScreen: 16`, `maxShadowRequests: 128` (`:309-319`), far above what the scene uses.
- **Issue:** Supported features keep their shader variants, which slows the build, and their render-graph resources and buffers stay allocated. The light-list caps size GPU light buffers.
- **Risk:** [SAFE] (check visually after each toggle)
- **Fix:**
  - Turn both lens-flare supports off.
  - Keep volumetric clouds only if the tier toggle ships. Otherwise make a second "Mid" HDRP asset without them.
  - Set the light caps to realistic numbers, for example 4 directional / 64 punctual / 32 shadow requests.

**P1-6. The volume profile carries overrides for features that are off or unsupported**
- **Location:** `Assets/FoilLab/Resources/FoilLabHDRPVolume.asset`
  - `ScreenSpaceReflection` component (`:496`) while the asset has `supportSSR: 0`
  - `ContactShadows` (`:322`) with `enable: 0`
  - `Fog.enableVolumetricFog` overridden to 0 (`:40`)
- **Issue:** These cost nothing at runtime, but they are misleading. Someone flipping `supportSSR` on later gets SSR settings nobody tuned. The profile is also described as "legacy" and sits under the runtime Volume at priority 100 (`SkyWeatherController.cs:5`).
- **Risk:** [SAFE]
- **Fix:** Remove the SSR and ContactShadows components from the profile, or document them as intentionally parked. Decide whether this profile still needs to be in `Resources/`, which forces it into every build.

**P1-7. Runtime procedural boat detail textures built on the CPU at first boat build**
- **Location:** `Runtime/Presentation/BoatMaterialDetails.cs:40-52, 318-330`
- **Issue:** 7 patterns × 256² RGBA32 with a full CPU mip chain (`GenerateMips` → `SetPixels32` per level) are generated synchronously the first time each pattern is used. `BoatPbrLibrary` (the packed PBR set) has superseded most of them, but `Get()` is still called. For example, `Pattern.CarbonWeave` is used for sails at `:302`, and the cockpit kit and tiller bar call `Set()`. This is a first-load stall of tens of ms (not measured) and duplicates what the PBR packer already does offline.
- **Risk:** [SAFE]
- **Fix:** Bake the 7 patterns to `.png`/`.asset` once through an editor menu (the generator is already deterministic; tests use `GenerateMips`) and reference them from `BoatPbrLibrary`. Keep `Build()` only as an editor fallback.

**P1-8. Per-frame `Material.GetVector` round-trip and a string loop at night**
- **Location:**
  - `Runtime/Presentation/TerrainView.cs:550-552`: `WaterMaterial.GetVector(uMoonDir)` then `SetVector` ×2 on every terrain material, every frame
  - `TerrainView.cs:557`: at night, a `foreach` over `TerrainLookData.GroundNight` with a string compare `e.Name == "uHazeDensity"` every frame
  - `Runtime/Presentation/EnvironmentView.cs:559`: also reads `uMoonDir` back
- **Issue:** The value is already known in C#: `EnvironmentView` computes the light direction (`ExternalSky` light dir, `EnvironmentView.cs:89`). Reading back from the material and re-pushing to N materials every frame is redundant, and the night string search is a constant that could be resolved once.
- **Risk:** [SAFE]
- **Fix:**
  1. Expose the sun/moon direction as a property on `EnvironmentView` and push it with `Shader.SetGlobalVector` once per frame, or only on change.
  2. Resolve the `uHazeDensity` value once in `ApplyMode()`.

**P1-9. Every buoy, and every fleet halo, writes its own material each frame**
- **Location:**
  - `Runtime/Presentation/BuoysView.cs:144`: `it.bulb.SetVector("_Emissive", …)`, a string key, per buoy, per frame, at night
  - `Runtime/SailingSimUI/Bridge/FleetStage.cs:281-282`: `GetColor("_BaseColor")` and `SetColor("_BaseColor", …)`, string keys, per slot, per frame
- **Issue:** These are per-instance material copies, which break SRP Batcher compatibility per object and hash a string on every call.
- **Risk:** [SAFE]
- **Fix:** Use a `MaterialPropertyBlock` and `Shader.PropertyToID`. In FleetStage, keep the alpha in a float field instead of reading it back from the material.

**P1-10. Leftover HDRP Water Master Stack spike while water support is off**
- **Location:**
  - `Runtime/Presentation/Hdrp/HdrpWaterGraphSpike.cs`
  - `Editor/FoilLabWaterGraphSpike.cs`
  - `Shaders/HdrpSpike/FoilLabSeaWaterSG.hlsl`
  - the `EnvironmentView.PublishSeaGlobals` hook
- **Issue:** `FoilLabHDRP.asset:232` has `supportWater: 0`, so the spike can only draw a grey plane (its own header says so). It is not in the scene and is only added by the editor menu. It is dead code and a maintenance trap.
- **Risk:** [SAFE]
- **Fix:** Delete the spike trio. If the A/B is still wanted, move it to a branch. Then remove `PublishSeaGlobals` if nothing else sets it: check `EnvironmentView.cs` for other readers first.

**P1-11. Long ambient loop loaded fully into memory**
- **Location:** `Assets/FoilLab/Audio/Sailing/Recorded/lake_waves.wav` (18 MB source). The other loops `frogs`, `rain_*` and `cotton_flapping` are 3.5–5 MB each.
- **Issue:** `loadType: 1` (CompressedInMemory, Vorbis). Long continuous beds are better streamed.
- **Risk:** [SAFE]
- **Fix:** Set `loadType: Streaming` for `lake_waves`, and probably the rain beds, and keep short one-shots compressed in memory. Turn on `loadInBackground` for all of them.

**P1-12. Static `CityFacades` material cache ignores its `baseMat` argument**
- **Location:** `Runtime/Landmarks/CityFacades.cs:41-52` (uncommitted edits in progress). The same pattern appears in `VenueDetail.Material`, `VenueDetail.cs:125-130`, but there the cache is supplied by the caller.
- **Issue:** The cache key is `e.name` only. A second caller with a different `baseMat` (another venue's props material, or day/night variants) silently gets the first one's material. The materials are also never destroyed, which is acceptable for a process-lifetime cache but should be stated.
- **Risk:** [SAFE]
- **Fix:** Key the cache on `(baseMat.GetInstanceID(), e.name)`, or clear it when the venue changes.

---

## P2: Low impact / safe cleanup

**P2-1. Orphaned CityPBR sets**
- **Location:** `Art/Materials/CityPBR/Facade001_2K-JPG/` and `Facade005_2K-JPG/` (6 PNGs, 12 MB source)
- **Issue:** No `.asset`, `.mat`, `.prefab` or `.unity` file references their GUIDs. `CityFacadeLibrary` uses the other 5 sets.
- **Risk:** [SAFE]
- **Fix:** Move them to `ArtSource/`, or add them to the library if they were meant to ship. Re-check after the uncommitted `CityFacades.cs` work lands.

**P2-2. Orphan shader include**
- **Location:** `Shaders/Generated/FwFog.hlsl`
- **Issue:** No shader includes it. (The `uFwFog*` names in `EnvLookData.cs` are uniforms, not the file.)
- **Risk:** [SAFE]
- **Fix:** Delete it, or stop the generator from emitting it (`unity/tools/extract_*`).

**P2-3. Unused generated type**
- **Location:** `Runtime/Presentation/Generated/FantasyFeatures.cs`
- **Issue:** It is referenced nowhere in C#. The shader side uses `FA_F(i)` directly.
- **Risk:** [SAFE]
- **Fix:** Drop it from the generator output, or start using it in `FantasyMapView` instead of magic bit numbers.

**P2-4. Unused enum in Sim**
- **Location:** `Runtime/Sim/Race/RaceDirector.cs:9` (`RaceFormat`)
- **Issue:** No references.
- **Risk:** [HIGH-RISK] (inside `Runtime/Sim/`, though trivially so)
- **Fix:** Delete it, or wire it into `RaceDirector`.

**P2-5. Obsolete TMP API (CS0618)**
- **Location:**
  - `Runtime/SailingSimUI/Menu/MainMenuController.cs:195`
  - `SiteHudPanel.cs:50, 194`
  - `SiteHudTop.cs:51, 61, 70`
  - `UIKit.cs:4` (suppressed there by `#pragma`)
- **Issue:** `enableWordWrapping` is obsolete. It is the only warning in `Logs/compile4.log` (2 hits).
- **Risk:** [SAFE]
- **Fix:** Replace with `textWrappingMode = TextWrappingModes.Normal/NoWrap`, then remove the `#pragma` in `UIKit.cs`.

**P2-6. Telemetry sample buffer trims from the front**
- **Location:** `Runtime/Presentation/FoilLabTelemetry.cs:95-96`
- **Issue:** `RemoveAt(0)` in a loop on a `List<Vector2>` of up to 1200 items. Each call is O(n), run at 10 Hz. Minor.
- **Risk:** [SAFE]
- **Fix:** Use a fixed ring buffer (`Vector2[1200]` + head index).

**P2-7. Telemetry string building at 10 Hz**
- **Location:** `Runtime/Presentation/FoilLabTelemetry.cs:66-89`
- **Issue:** About 12 `ToString`/interpolated strings per tick, even when the value has not changed. This is small steady GC, already throttled to 0.1 s.
- **Risk:** [SAFE]
- **Fix:** Compare against the last value, or a quantised int, before formatting.

**P2-8. Silent JSON failure**
- **Location:** `Runtime/Presentation/FantasyMapViewSetpieces.cs:56`
- **Issue:** `try { … FromJson … } catch { return; }`: a malformed set-piece file makes set pieces quietly vanish with no log.
- **Risk:** [SAFE]
- **Fix:** Use `catch (Exception e) { Debug.LogWarning($"set pieces: {e.Message}"); return; }`.

**P2-9. Per-frame `GetComponent` fallbacks**
- **Location:**
  - `Runtime/Presentation/WaterStyleDriver.cs:17`
  - `SailingSimUI/Menu/FleetUI.cs:125`
  - `SiteKit.cs:105`
  - `WorldMapUI.cs:306, 329`
- **Issue:** These cache after the first hit, but they call `GetComponent` every frame while the component is missing.
- **Risk:** [SAFE]
- **Fix:** Resolve in `Awake`. `WaterStyleControls` already adds `WaterStyleDriver`, so pass the reference in.

**P2-10. `Shader.Find` at 47 call sites**
- **Location:** across Runtime (for example `FirewatchView.cs:116`). All are in build/`Awake` paths, none per frame.
- **Issue:** Shipping relies on `Resources/FoilLabShaderRefs.asset` to keep these shaders in the build. A missed shader turns pink in the player only.
- **Risk:** [SAFE]
- **Fix:** Prefer the `[SerializeField] Shader` fields that already exist (`cloudShader`, etc.) and fall back to `Shader.Find`. Add an EditMode test that every `Shader.Find("…")` literal is present in `FoilLabShaderRefs`.

**P2-11. Many OnGUI components even in dev builds**
- **Location:** 14 `OnGUI` methods; see P0-1.
- **Issue:** Even with P0-1 fixed, dev builds pay IMGUI for every panel.
- **Risk:** [SAFE]
- **Fix:** Set `enabled = visible` on toggle, so hidden panels skip `OnGUI` entirely, instead of `if (!visible) return;`.

**P2-12. Editor-only package in the manifest**
- **Location:** `Packages/manifest.json` (`com.coplaydev.unity-mcp` git package)
- **Issue:** An unpinned git URL makes package resolution non-reproducible.
- **Risk:** [SAFE]
- **Fix:** Pin it to a commit hash (`#<sha>`). See also the module list in `HDRP_BRANCH_AUDIT.md` §1.14.

**P2-13. `Resources/` holds things that don't need to be there**
- **Location:**
  - `Resources/Skylines/` (8 MB)
  - `Resources/FoilLabMenu/` (1 MB, which duplicates `StreamingAssets/menu`, per the prior audit §1.12)
  - `Resources/FoilLabHDRPVolume.asset`
- **Issue:** Everything in `Resources/` is in the build and in the startup index, whether a venue uses it or not. Skylines are per venue.
- **Risk:** [SAFE]
- **Fix:** Move the skyline `.bytes` to `StreamingAssets/baked` and load them through `FoilLabBakedStream`, like the terrain. Drop the duplicate menu art.

**P2-14. A test scene's 20,000-iteration loop**
- **Location:** `Tests/EditMode/Waves/SeaSpectrumTests.cs:356`
- **Issue:** This is the only large loop in 312 tests, and it is fine. No `[Timeout]`, `Thread.Sleep` or `WaitForSeconds` was found. There are no obvious flaky patterns.
- **Risk:** [SAFE]
- **Fix:** None needed. Consider a `[Category("Slow")]` tag if the suite grows.

**P2-15. Debug-only `Debug.DrawRay` work in `BoatDebugHud.Update`**
- **Location:** `Runtime/Presentation/BoatDebugHud.cs:45-61`
- **Issue:** It already early-outs when hidden. It only matters because of P0-1.
- **Risk:** [SAFE]
- **Fix:** Covered by P0-1.

---

## High-risk areas reviewed (no defect found)
- **`Runtime/Sim/`:** no per-step allocations, no engine references, NaN guard in `SimRunner.FixedUpdate:134-139` resets the boat.
- **`WaterUniformDriver.cs`:** all buffers are preallocated `readonly` fields. `foreach` over `List<Piercing>` and `Contact[]` uses struct enumerators, so there is no GC. Leave it alone.
- **`FoilLabFft.hlsl` / `BoatLit.shader`:** not read line by line for ALU waste in this pass. `BoatLit` declares `UnityPerMaterial` and has no multi_compile pragmas. If shader cost becomes a target, profile in RenderDoc or PIX first.
- **`FftOceanUpload.cs`:** only P0-3, about upload cost. No leak.

---

## Safe Quick Wins (suggested first batch)

- [ ] **P0-1** Gate `GraphicsTuningPanel`, `BoatDebugHud`, `VisualPresets`/`ShoreCameraBookmarks` and `SkyWeatherPanel` installs behind `UNITY_EDITOR || DEVELOPMENT_BUILD`.
- [ ] **P1-2** `BoatRigView`: cache the 2 components and the rod/fitting transforms, and use a static telltale name array.
- [ ] **P1-1** `BoatLookDriver`: switch to property IDs and push constants only when they change.
- [ ] **P1-3** Replace polling `FindFirstObjectByType` (`MapEnvironmentController:196` first) with static `Instance` registration.
- [ ] **P1-4** Add a small-part shadow cutoff in `BoatCockpitKit`, `HardwareAnimator` and the `GlbBoatView` post-instantiate pass.
- [ ] **P1-5** Turn off both lens-flare supports in `FoilLabHDRP.asset` and lower the light-list caps.
- [ ] **P1-9** `BuoysView` and `FleetStage`: use `MaterialPropertyBlock` and property IDs.
- [ ] **P1-10** Delete the HDRP water-graph spike (3 files and its hook).
- [ ] **P2-1 / P2-2 / P2-3** Remove the orphan Facade001/005 sets, `FwFog.hlsl` and `FantasyFeatures.cs`.
- [ ] **P2-5** Replace `enableWordWrapping` with `textWrappingMode` to clear the only compiler warning.

Before and after a batch, take one Profiler capture on Hood River: day, Ultra, helm camera, 60 s. That gives real numbers for P0-2/P0-3, which the static pass can only estimate.

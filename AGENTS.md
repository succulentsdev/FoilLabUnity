# Sailborne development guide

Read this first when working in FoilLab-hdrp. Sailborne is the game. FoilLab is the existing Unity project and code name. Keep serialized names, asset GUIDs, namespaces and build identifiers stable unless a task explicitly changes them.

## What we are building

A photorealistic sailing and racing game in recognizable real places, with approachable, semi-arcade controls. The player can walk the deck, read the wind and waves, trim sheets and compete. Assistance determines which tasks the player takes on. Preserve the option to steer and trim manually. Make the world convincing from eye level on a moving boat.

- San Diego Harbor is the primary visual benchmark. Lake Coeur d’Alene is the second environment and a check on shared features.
- Use the existing low-sun views for comparisons. Daylight quality is still an open goal. Check daylight when changing materials or lighting.
- Fictional and mystical venues are deferred. Leave them intact and out of new work unless Grant asks for them.
- Prefer high-quality prebuilt assets wherever suitable. Grant plans to use Quixel Megascans, PBR libraries and professional third-party models. Use procedural systems for geographic placement, variation, streaming and simulation. Spend custom modeling time on distinctive gaps and functional boat parts.

## Start each task

1. Read Grant’s latest request. This guide records standing direction. Older handoffs, audits and plans describe earlier snapshots. Check the live code and current assets before relying on them.
2. Run the following from the checkout and inspect existing changes in the files you intend to edit.

~~~powershell
git rev-parse --show-toplevel
git status --short --branch
git worktree list
Get-Content ProjectSettings/ProjectVersion.txt
~~~

3. The local HDRP project is C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp, historically on hdrp-migration. The enclosing directory is itself a checkout. The sibling FoilLab and FoilLab-webgl trees have separate purposes. Keep HDRP tasks here. The separate foil-lab-src checkout powers the live website. Treat it as reference material unless the task explicitly includes website work.
4. Check for overlapping work, including untracked assets. Preserve other edits. Use new output directories for captures. Avoid branch changes, resets, bulk reimports, deletions and publishing as incidental cleanup. Coordinate with an existing Unity session before launching another editor against the same project.
5. For visual changes, capture the current state first. For behavior changes, reproduce the issue or identify the expected behavior and relevant tests.

## Where things live

Unity 6000.3.30f1 and HDRP 17.3.0 were installed when this guide was written. ProjectSettings/ProjectVersion.txt and Packages/manifest.json determine the actual versions. Open the directory containing Assets, Packages and ProjectSettings. The playable scene is [FoilLab.unity](Assets/FoilLab/Scenes/FoilLab.unity). Many systems and meshes are created at runtime.

Paths below are relative to Assets/FoilLab unless they start with Tools, Docs or Assets.

| Task | Start here | What to preserve |
|---|---|---|
| Boat dynamics | Runtime/Sim/FoilSim.cs, BoatParams.cs, BoatClasses.cs | Fixed 120 Hz stepping, class-specific behavior and existing units |
| Unity bridge and controls | Runtime/Presentation/SimRunner.cs, ManualHelm.cs, SimToUnity.cs | Shared controls, assist levels, interpolated pose and telemetry |
| Deck walking and racing | Runtime/Sim/DeckWalk, Runtime/Presentation/DeckWalk, Runtime/Sim/Race/RaceDirector.cs | Moving deck coordinates, accessible interactions, race lanes and mark clearance |
| Menu, HUD and launch | Runtime/SailingSimUI/Bridge/SailingSimUIHost.cs, Runtime/Presentation/FoilLabMenu.cs | Boat and venue selection across scene reloads |
| Geography | Runtime/Landmarks/GeoFrame.cs, VenueCatalog.cs, Runtime/Presentation/TerrainQueries.cs | The existing geographic transform, land/water boundary and true bearings |
| Harbor placement | Runtime/Landmarks/ShoreBoulders.cs (LakeShoreProps), VenueProps.cs, SanDiegoWaterfront.cs | Terrain checks, keep-outs, route clearance, stable variation and LODs |
| City | Runtime/Landmarks/VenueHeroes.cs, VenueSkyline.cs, VenueDetail.cs, CityFacades.cs, Editor/CityPbrPacker.cs | Landmark footprint exclusions, facade masks and material grouping |
| Profile and weather | Resources/MapProfiles, Runtime/Presentation/MapEnvironmentController.cs, Runtime/Presentation/Weather, Runtime/Presentation/Look/VisualPresets.cs | Venue climate, clock, profile ownership and explicit player overrides |
| Water | Runtime/Sim/Waves, Runtime/Presentation/EnvironmentView.cs, WaterUniformDriver.cs, PlanarAndRefraction.cs | The rendered surface and the boat’s simulation must sample the same wave state |
| Rendering | Shaders/Terrain.shader, TerrainGround.shader, BoatLit.shader, BoatSail.shader, Water.shader, WaterRealistic.shader, Shaders/Include/FoilLabSun.hlsl | HDRP camera-relative positions, shadow/depth passes, exposure and reflection camera behavior |
| Source and baked data | Tools/VenueBake, Tools/BoatPipeline, Tools/ClassBoatBake, Assets/StreamingAssets/baked | Trace each generated file to its producer and loader. Preserve formats and regenerate only affected data |

## Asset-first environment workflow

Use the [ranked asset sourcing list](Docs/ASSET_PRIORITIES.md) before sourcing or building environment content.

**Before building another procedural object, look for a suitable existing model or material.** This applies especially to moored boats, marina equipment, buildings, palms, conifers, rocks, seawalls and street furniture. The current generated examples are useful placeholders and distant fallback geometry.

1. **Specify the need.** Record the real location, visual reference, dimensions, closest camera distance, required interactions and expected number of instances. Prioritize silhouettes and features visible from the water. Compare against photographs taken from similar heights and bearings.
2. **Inventory and source.** Check existing project assets and Grant’s available source library first. Evaluate Megascans, professional PBR sets, vegetation libraries, marina kits and accurate architectural models. Check the specific asset’s Unity and distribution rights. Record provider, asset ID or URL, license, attribution, source location and modifications. Obtain authorization for purchases. If a model is missing, identify exactly what is needed and keep the existing fallback usable.
3. **Import cleanly.** Preserve vendor originals and metadata. Keep large raw archives and DCC sources in the existing source library where appropriate. Follow existing project folders for imported assets and game-ready prefab variants. Avoid importing sample scenes, incompatible render pipelines or project-wide settings with asset packs. Keep Unity .meta files with their assets.
4. **Validate scale and orientation.** Use a known real measurement. TerrainQueries.S is 0.7 for geographic placement. GeoFrame.ToWeb already applies it. Use SimToUnity.Point or the established mesh conversion once. MeshKit mirrors Z and reverses winding. Check the boat’s own physical scale separately. Verify pivots, waterline, freeboard, normals, tangent space and culling in Unity.
5. **Prepare materials.** Prefer HDRP Lit for ordinary opaque surfaces. Import color as sRGB and masks as linear data. Verify normal map convention, UV density, metallic, roughness versus smoothness, and mip behavior. Standard HDRP masks use R metallic, G AO, B detail mask, A smoothness. FoilLab’s custom city shader uses B for glass coverage. Inspect actual packed textures before applying remaps. In C#, normalize thresholds with InverseLerp before SmoothStep.
6. **Integrate through placement code.** Reuse venue transforms, shoreline queries, footprint exclusions and route checks. Replace the visible placeholder only when the prefab is loaded. Avoid duplicate silhouettes and overlapping colliders. Keep decorative boats out of race lanes. Verify hull ends and dock spacing, including low tide or wave motion where applicable. Maintain deterministic placement across reloads.
7. **Scale cost to the view.** Hero assets need close-range detail. Repeating props need shared materials, sensible texture sizes, instancing or spatial batching, lower LODs and appropriate shadow distance. Check transitions while sailing and walking. Record GPU time, memory, load cost and scene complexity when available. A proposed desktop target is 1440p at 60 FPS, pending target hardware and profiling.
8. **Review in context.** Check from the cockpit, deck, waterline and across the bay. Look for floating objects, buried bases, repetitive spacing, incorrect sun response, crawling highlights, reflection seams and excessive darkening. Preserve a clear view of marks, competitors, sails and instruments.

## Lighting and water checks

- Confirm actual runtime values after scene load. A selected profile can be overridden by a later startup preset. San Diego’s current benchmark expects Coastal_SanDiego, Bay climate and regime, 0.5 m swell, 15 kt wind, clarity 8, SSS 1.1 and synchronized waves. Update checks intentionally if the authored profile changes.
- FoilLab/Water includes the realistic pass via UsePass. Check enabled passes and keywords before inferring the active rendering path from the material name.
- Check both casting and receiving. Inspect renderer flags, shader passes, the sun, cascade distances and camera settings. Maintain matching displacement and alpha clipping across visible, depth and shadow passes. Keep cloud attenuation and geometry visibility consistent.
- Respect HDRP pre-exposure and final tone mapping. Check the main view and reflected scene separately. Avoid sampling a probe during its own capture. The Embarcadero cubemap is shared and approximate. Check for stale reflections, repeated sun discs and incorrect brightness.
- Keep venue-specific choices in profiles or venue code. Recheck Coeur d’Alene after modifying shared shaders, exposure, weather, simulation or asset loaders.

## Reproduce the sunset comparison

Run from the HDRP root in PowerShell with the GPU available. The output directory must be new. [CaptureSanDiego.ps1](Tools/CaptureSanDiego.ps1) launches the editor and waits for completion. [ShotTool.cs](Assets/FoilLab/Editor/ShotTool.cs) controls the camera and timing.

~~~powershell
$run = Join-Path $env:TEMP ("Sailborne-" + (Get-Date -Format yyyyMMdd-HHmmss))
& ./Tools/CaptureSanDiego.ps1 -OutputDirectory (Join-Path $run "before") -Sun 7 -CheckShadows
# Make the requested changes, then use the same settings.
& ./Tools/CaptureSanDiego.ps1 -OutputDirectory (Join-Path $run "after") -Sun 7 -CheckShadows
~~~

- look0.png is across the bay, look1.png is downtown and look2.png is the Embarcadero. The nominal 7° sunset has measured about 6.92°. Preserve camera positions, resolution, weather, exposure settings and warmup. Report any differences. Use a separate output folder and -Sun 42 for daylight.
- Inspect unity.log for shader errors, exceptions, actual profile, sun, wave state and ShotTool perf. Open all frames. For shadow verification compare castersN.png, no-castersN.png and restoredN.png at fixed EV100 11.5. Compare the two enabled frames to estimate temporal variation. The normal look images use gameplay exposure.
- Show Grant matching before and after Unity renders with full-resolution links. Include a comparison slider when practical. Label editor render timings as estimates. Measure player performance separately.
- Existing local examples may be available under D:\FoilLabSDCompare. They are machine-specific. If a fresh checkout lacks the script, check the local working tree and use the ShotTool entry point with the same environment variables. Preserve local work before synchronizing.

## Tests and builds

Example focused EditMode run for harbor work. Adjust the filter for the task. Use PlayMode or a player for camera behavior, input, race flow and rendering.

~~~powershell
$version = ((Get-Content ProjectSettings/ProjectVersion.txt -First 1) -split ' ')[1]
$unity = Join-Path $env:ProgramFiles "Unity\Hub\Editor\$version\Editor\Unity.exe"
$testDir = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ("Sailborne-tests-" + [guid]::NewGuid()))
$arguments = '-batchmode -projectPath "{0}" -runTests -testPlatform EditMode -testFilter "SanDiegoHeroTests;VenueTests.MarinasStayOutOfTheLanes" -testResults "{1}\results.xml" -logFile "{1}\unity.log"' -f $PWD.Path,$testDir.FullName
$process = Start-Process -FilePath $unity -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
[xml]$report = Get-Content -LiteralPath (Join-Path $testDir.FullName 'results.xml') -Raw
$report.'test-run' | Select-Object result,total,passed,failed,skipped
if ($process.ExitCode -ne 0 -or $report.'test-run'.result -ne 'Passed' -or [int]$report.'test-run'.passed -lt 1) { throw "Inspect $testDir" }
~~~

- Inspect [EditMode tests](Assets/FoilLab/Tests/EditMode) and [PlayMode tests](Assets/FoilLab/Tests/PlayMode). Record failures and compare with a baseline before attributing them. Avoid changing golden data just to make tests pass.
- For a requested Windows build, review [FoilLabBuild.cs](Assets/FoilLab/Editor/FoilLabBuild.cs). The FoilLab/Release menu includes Refresh shader references and Build Windows (x64). Building changes release settings and recreates Builds/Windows. Preserve any needed prior output first. Verify runtime-loaded shaders, venue data and prefabs in the player.
- Check git status and the scoped diff after Unity exits. Include required sources, assets and .meta files together. Keep local logs, caches, raw vendor archives and unrelated edits out of change sets.

## Current priorities and handoff

1. Replace San Diego’s temporary moored boats, palms, waterfront surfaces and dock furniture with authored assets. Keep the placement rules. Check the Hyatt, Marriott and Convention Center against real reference views.
2. Improve glass reflections, daylight exposure, clouds and shoreline continuity. Verify changes at sunset and in daylight.
3. Reuse proven systems at Coeur d’Alene with regional assets. Continue boat, deck, assistance and racing work according to Grant’s priorities.

At the end of a task, report the checkout, behavior changed, tests and renders, asset provenance where relevant, and remaining limitations. Distinguish implemented features from proposed work. Update this guide when durable workflows change. Keep transient progress and known failures in the appropriate handoff.

## Further reading

[Boat materials](Docs/HDRP_BOAT_MATERIALS.md) · [Deck walking](Docs/HDRP_DECK_WALK.md) · [Water and dynamics](Docs/HDRP_WATER_AND_6DOF.md) · [Sky and weather](Docs/HDRP_SKY_WEATHER.md) · [Visual presets](Docs/HDRP_VISUAL_PRESETS.md) · [UI](Docs/SailingSimUI.md) · [Boat pipeline](Tools/BoatPipeline/README.md) · [Class boat bakes](Tools/ClassBoatBake/README.md)

- Water look (2026-12-15): wave Choppiness 1.0 -> 1.2 (SeaState presets and WaveModel.SEA; MaxKH cap 0.8 unchanged, so the surface still cannot fold). WaterFS.hlsl crest SSS is a fixed emerald #0E5A58 masked by crestMaskF() * pow(saturate(dot(V, -SunDir)), 3), independent of uSSSColor. WaterFS.hlsl is generated from foil-lab-src env.js; port the same edit there when the generator is next run, or this one is overwritten.

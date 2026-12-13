# Handoff: San Diego terrain shading (uncommitted, hdrp-migration)

Real 3DEP DEM kept as is. Changes: SoCal coastal biome colours and OSM land cover in the ground bake, a mid ring that casts shadows, a ShadowCaster pass, San Diego shadow range 2,200 → 6,500 m (cascade splits at 55 / 264 / 1,200 m), and a `_FlCoastal` shader block (sandstone strata, scrub breakup, smoothness 0.16). `dotnet build` passes with 0 errors. The channel check is clean: no bay vertex more than 40 m from shore sits above y 0. The only dry DEM pixel mid-channel is 1 px at 32.7148, -117.1998, left as is.

**Not done:** EditMode tests, before/after captures and the frame-time check (the editor was in use). Nothing is committed.

## Modified, uncommitted files (paths from FoilLab-hdrp)
- `Tools/VenueBake/bake_venue_ground.py`
- `Assets/FoilLab/Data/Baked/terrain-ground-sandiego.bytes` (re-baked: 776,560 tris, 10.18 MB, was 9.87 MB)
- `Assets/FoilLab/Shaders/TerrainGround.shader`
- `Assets/FoilLab/Runtime/Presentation/Weather/SkyWeatherController.cs`
- `Assets/FoilLab/Runtime/Landmarks/ShoreBoulders.cs`

## Backups (C:\Users\Grant\AppData\Local\Temp\claude\s\891512617775\scratchpad)
- `orig\`: the five pre-change files (the .cs files equal git HEAD).
- `newv\`: the four changed Unity files. The new `bake_venue_ground.py` exists only in the working tree, not in `newv\`.
- `capture.ps1`: the capture runner (ShotTool, FOILLAB_SHOT_WARM=24, 1920x1080, sandiego profile).

## Run once the Unity editor is closed (PowerShell, from FoilLab-hdrp)

### 1. San Diego EditMode tests
The known `WiredInSceneLakeLists` failure is expected.

```powershell
$unity = "$env:ProgramFiles\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe"
$t = New-Item -ItemType Directory (Join-Path $env:TEMP ("SD-tests-" + [guid]::NewGuid()))
Start-Process $unity -Wait -WindowStyle Hidden -ArgumentList ('-batchmode -projectPath "{0}" -runTests -testPlatform EditMode -testFilter "SanDiegoHeroTests;VenueTests;TerrainGroundBakeTests" -testResults "{1}\results.xml" -logFile "{1}\unity.log"' -f $PWD.Path, $t.FullName)
([xml](Get-Content "$t\results.xml" -Raw)).'test-run' | Select-Object result,total,passed,failed
```

### 2. Captures
Run the "after" set first (the current tree). Then swap the originals in for "before", and restore the new versions afterwards.

```powershell
$S = "C:\Users\Grant\AppData\Local\Temp\claude\s\891512617775\scratchpad"; $run = Join-Path $env:TEMP ("SD-terrain-" + (Get-Date -Format yyyyMMdd-HHmmss))
$mid = "32.7065,-117.180,3,32.718,-117.160,40;32.7065,-117.195,3,32.690,-117.245,60;32.712,-117.185,3,32.692,-117.140,30"   # downtown + hills, Point Loma, Coronado / bridge / eastern mountains
$sun = "32.700,-117.205,3,32.715,-117.150,40"                                                                                 # sunset bay: haze layers
& "$S\capture.ps1" -OutputDirectory "$run\after-midday" -Sun 55 -Look $mid
& "$S\capture.ps1" -OutputDirectory "$run\after-sunset" -Sun 5 -Look $sun
$map = @{ "terrain-ground-sandiego.bytes" = "Assets\FoilLab\Data\Baked"; "TerrainGround.shader" = "Assets\FoilLab\Shaders"; "ShoreBoulders.cs" = "Assets\FoilLab\Runtime\Landmarks"; "SkyWeatherController.cs" = "Assets\FoilLab\Runtime\Presentation\Weather" }
foreach ($f in $map.Keys) { Copy-Item "$S\orig\$f" (Join-Path $map[$f] $f) -Force }   # before state
& "$S\capture.ps1" -OutputDirectory "$run\before-midday" -Sun 55 -Look $mid
& "$S\capture.ps1" -OutputDirectory "$run\before-sunset" -Sun 5 -Look $sun
foreach ($f in $map.Keys) { Copy-Item "$S\newv\$f" (Join-Path $map[$f] $f) -Force }   # restore the new versions
git status --short   # expect exactly the five files above
```

### 3. Frame-time check
- Compare the `ShotTool perf ... render X ms, batches, draw calls` lines that `capture.ps1` prints for each before/after pair. These are editor CPU-side estimates.
- If the "after" set is clearly slower, isolate the cost of the 6.5 km mid-ring shadow cascade. Temporarily set `const float range = 2200f;` in SkyWeatherController.cs and run the after-midday capture again. Then restore the file from `newv\`.
- Also check whether building shadows look softer at 1.2–2 km and whether the 29 m mid grid shows shadow acne.

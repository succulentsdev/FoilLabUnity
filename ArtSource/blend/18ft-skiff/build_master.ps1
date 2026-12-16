# Rebuild 18ft-skiff_master.blend: seed (builder blockout) -> hull -> appendages -> wings -> rig -> lint.
# Run from the FoilLab-hdrp root. Writes the master only if lint passes; the previous master is kept as .prev.blend.
param([string]$Blender = "D:\Blender\blender.exe")
$ErrorActionPreference = "Continue"
$here = Join-Path (Get-Location) "ArtSource\blend\18ft-skiff"
$work = Join-Path (Get-Location) "Tools\BoatPipeline\workspace\18ft-skiff-integrated\build"
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force $work | Out-Null
$seed = Join-Path (Get-Location) "Tools\BoatPipeline\workspace\18ft-skiff\master.blend"
& $Blender -b $seed -P (Join-Path $here "seed_master.py") -- (Join-Path $work "s0.blend") 2>&1 | Select-String "@@|Traceback"
$prev = "s0"
foreach ($p in "hull", "appendages", "wings", "rig") {
    & $Blender -b (Join-Path $work "$prev.blend") -P (Join-Path $here "edit_$p.py") -- (Join-Path $work "s_$p.blend") 2>&1 | Select-String "Traceback"
    if (-not (Test-Path (Join-Path $work "s_$p.blend"))) { throw "edit_$p.py produced no output" }
    $prev = "s_$p"
}
& $Blender -b (Join-Path $work "$prev.blend") -P (Join-Path $here "lint_master.py") -- --json (Join-Path $work "lint.json") 2>&1 | Select-String "@@"
if ($LASTEXITCODE -ne 0) { throw "lint failed; master not written (see $work\lint.json)" }
$master = Join-Path $here "18ft-skiff_master.blend"
if (Test-Path $master) { Copy-Item $master (Join-Path $here "18ft-skiff_master.prev.blend") -Force }
Copy-Item (Join-Path $work "$prev.blend") $master -Force
Write-Output "master written: $master"

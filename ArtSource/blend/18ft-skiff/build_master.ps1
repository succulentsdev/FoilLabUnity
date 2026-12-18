# Rebuild 18ft-skiff_master.blend: seed (builder blockout) -> hull -> appendages -> wings -> rig -> hull_detail (reads CaseTrunk, mast base) -> materials (last: PBR textures, glTF-safe) -> lint -> photo profile gate.
# Run from the FoilLab-hdrp root. Writes the master only if lint and the profile gate pass; the previous master is kept as .prev.blend.
param([string]$Blender = "D:\Blender\blender.exe", [switch]$AllowProfileFail)
$ErrorActionPreference = "Continue"
$here = Join-Path (Get-Location) "ArtSource\blend\18ft-skiff"
$work = Join-Path (Get-Location) "Tools\BoatPipeline\workspace\18ft-skiff-integrated\build"
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force $work | Out-Null
$seed = Join-Path (Get-Location) "Tools\BoatPipeline\workspace\18ft-skiff\master.blend"
& $Blender -b $seed -P (Join-Path $here "seed_master.py") -- (Join-Path $work "s0.blend") 2>&1 | Select-String "@@|Traceback"
$prev = "s0"
foreach ($p in "hull", "appendages", "wings", "rig", "hull_detail", "materials") {
    & $Blender -b (Join-Path $work "$prev.blend") -P (Join-Path $here "edit_$p.py") -- (Join-Path $work "s_$p.blend") 2>&1 | Select-String "Traceback"
    if (-not (Test-Path (Join-Path $work "s_$p.blend"))) { throw "edit_$p.py produced no output" }
    $prev = "s_$p"
}
& $Blender -b (Join-Path $work "$prev.blend") -P (Join-Path $here "lint_master.py") -- --json (Join-Path $work "lint.json") 2>&1 | Select-String "@@"
if ($LASTEXITCODE -ne 0) { throw "lint failed; master not written (see $work\lint.json)" }
# Photo overlay gate: the hull's side silhouette against every traced reference (refs\profile_trace_*.json).
# Overlays land in $work\profile; look at them. -AllowProfileFail writes the master anyway (say why in NOTES.md).
& $Blender -b (Join-Path $work "$prev.blend") -P (Join-Path $here "profile_dump.py") -- (Join-Path $work "profile\profile.json") 2>&1 | Select-String "Traceback"
python -I (Join-Path $here "profile_gate.py") (Join-Path $work "profile\profile.json") (Join-Path $work "profile") @(Get-ChildItem (Join-Path $here "refs\profile_trace_*.json") | ForEach-Object FullName)
if ($LASTEXITCODE -ne 0 -and -not $AllowProfileFail) { throw "profile gate failed; master not written (see $work\profile)" }
# Camera-matched side scan (Tools/BoatPipeline side-scan): fits heel/pitch/yaw to each refs\side_scan_*.json photo,
# renders the boat from that camera and reports outline error. Same override switch.
$env:BLENDER_PATH = $Blender
python (Join-Path $here "..\..\..\Tools\BoatPipeline\boat_pipeline.py") side-scan 18ft-skiff --input (Join-Path $work "$prev.blend") --out-dir (Join-Path $work "side_scan") | Select-String "@@SCAN|passed"
if ($LASTEXITCODE -ne 0 -and -not $AllowProfileFail) { throw "side scan failed; master not written (see $work\side_scan)" }
$master = Join-Path $here "18ft-skiff_master.blend"
if (Test-Path $master) { Copy-Item $master (Join-Path $here "18ft-skiff_master.prev.blend") -Force }
Copy-Item (Join-Path $work "$prev.blend") $master -Force
Write-Output "master written: $master"

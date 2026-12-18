<#
 Runs pure-C# NUnit test files without Unity (tests that use FoilLab.Sim only: no UnityEngine, no fixtures or SetUp).
 Usage: powershell -File run-tests.ps1 -Tests Assets\FoilLab\Tests\EditMode\WakeSpectralReferenceTests.cs [-Filter Name] [-ExtraFiles FoilLab.Sim=path,...]
 Builds FoilLab.Sim with check-cs.ps1 (-ExtraFiles as there), compiles the test files with NUnitLite.cs against it and
 Unity's nunit.framework.dll, and runs every [Test] / [TestCase]. Exit 1 if any fails.
#>
param(
  [Parameter(Mandatory)][string[]]$Tests,
  [string]$Filter,
  [switch]$Runtime,   # also build FoilLab.Runtime and reference it + UnityEngine managed dlls (tests that touch Runtime types but no native engine calls)
  [string[]]$ExtraFiles = @('FoilLab.Sim=Assets\FoilLab\Runtime\Sim\Waves\WakeSpectralReference.cs'),
  [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Data'
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = (Resolve-Path (Join-Path $here '..\..')).Path
$out = Join-Path $env:TEMP ('offlinecheck\' + ([BitConverter]::ToString([Security.Cryptography.MD5]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($PSScriptRoot.ToLower()))) -replace '-','').Substring(0,8))
$proj = if ($Runtime) { 'FoilLab.Runtime' } else { 'FoilLab.Sim' }
& powershell -NoProfile -File (Join-Path $here 'check-cs.ps1') -Project $proj -Unity $Unity -ExtraFiles ($ExtraFiles -join ',') | Write-Host
if ($LASTEXITCODE -ne 0) { exit 1 }
$bin = Join-Path $out 'tests'
New-Item -ItemType Directory -Force $bin | Out-Null
Copy-Item (Join-Path $out 'FoilLab.Sim.dll') $bin -Force
$extraRefs = @()
if ($Runtime) {
  foreach ($n in 'FoilLab.Runtime','SailingSim.UI') { if (Test-Path (Join-Path $out "$n.dll")) { Copy-Item (Join-Path $out "$n.dll") $bin -Force; $extraRefs += "-r:`"$(Join-Path $bin "$n.dll")`"" } }
  $um = Join-Path $Unity 'Managed\UnityEngine'
  foreach ($d in Get-ChildItem $um -Filter *.dll) { Copy-Item $d.FullName $bin -Force; $extraRefs += "-r:`"$(Join-Path $bin $d.Name)`"" }
  foreach ($d in Get-ChildItem (Join-Path $root 'Library\ScriptAssemblies') -Filter *.dll -ErrorAction SilentlyContinue) { if ($d.Name -notmatch '^(FoilLab|SailingSim|Assembly)') { Copy-Item $d.FullName $bin -Force; $extraRefs += "-r:`"$(Join-Path $bin $d.Name)`"" } }
}
$nunit = Get-ChildItem (Join-Path $root 'Library\PackageCache') -Recurse -Filter nunit.framework.dll | Select -First 1
if (-not $nunit) { Write-Host 'nunit.framework.dll not found under Library\PackageCache'; exit 2 }
Copy-Item $nunit.FullName $bin -Force
$dotnet = Join-Path $Unity 'NetCoreRuntime\dotnet.exe'
$fw = (Get-ChildItem (Join-Path $Unity 'NetCoreRuntime\shared\Microsoft.NETCore.App') | Select -First 1).FullName
$refs = Get-ChildItem $fw -Filter *.dll | ?{ $_.Name -match '^(System|Microsoft|netstandard|mscorlib)' -and $_.Name -notmatch 'Native' } | %{ "-r:`"$($_.FullName)`"" }
$dll = Join-Path $bin 'OfflineTests.dll'
$src = @($Tests | %{ $_ -split ',' } | ?{$_} | %{ $f = if ([IO.Path]::IsPathRooted($_)) { $_ } else { Join-Path $root $_ }; "`"$f`"" })
$rsp = @('-nologo','-nostdlib+','-target:exe','-optimize+','-langversion:9.0','-nowarn:1701,1702',"-out:`"$dll`"","-r:`"$(Join-Path $bin 'FoilLab.Sim.dll')`"","-r:`"$(Join-Path $bin 'nunit.framework.dll')`"") + $refs + $extraRefs + "`"$(Join-Path $here 'NUnitLite.cs')`"" + $src
$rspFile = Join-Path $bin 'build.rsp'; Set-Content $rspFile $rsp -Encoding ASCII
& $dotnet (Join-Path $Unity 'DotNetSdkRoslyn\csc.dll') "@$rspFile" | Write-Host
if ($LASTEXITCODE -ne 0) { Write-Host 'test build failed'; exit 2 }
$ver = Split-Path $fw -Leaf
Set-Content (Join-Path $bin 'OfflineTests.runtimeconfig.json') ('{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"' + $ver + '"}}}') -Encoding ASCII
$a = @($dll); if ($Filter) { $a += $Filter }
& $dotnet @a
exit $LASTEXITCODE

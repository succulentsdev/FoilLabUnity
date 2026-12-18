<#
 Offline numeric checks of the spectral wake's CPU reference (no editor).
 Usage: powershell -File check-wakemath.ps1 [-Only fft,mode,footprint,static,kelvin,hobie,bounded,hold,laws] [-Quick]
 Builds FoilLab.Sim with check-cs.ps1 (adding WakeSpectralReference.cs while Unity has not listed it in the csproj),
 compiles WakeMathCheck.cs against it and runs it. The full run takes several minutes (1024x1024 FFTs on the CPU); -Quick about one.
#>
param(
  [string]$Only,
  [switch]$Quick,
  [switch]$Nine,   # hobie check: only the 9 kt, 1024 grid case
  [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Data'
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $env:TEMP ('offlinecheck\' + ([BitConverter]::ToString([Security.Cryptography.MD5]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($PSScriptRoot.ToLower()))) -replace '-','').Substring(0,8))
& powershell -NoProfile -File (Join-Path $here 'check-cs.ps1') -Project FoilLab.Sim -Unity $Unity `
  -ExtraFiles 'FoilLab.Sim=Assets\FoilLab\Runtime\Sim\Waves\WakeSpectralReference.cs' | Write-Host
if ($LASTEXITCODE -ne 0) { exit 1 }
$bin = Join-Path $out 'wakemath'
New-Item -ItemType Directory -Force $bin | Out-Null
Copy-Item (Join-Path $out 'FoilLab.Sim.dll') $bin -Force
$dotnet = Join-Path $Unity 'NetCoreRuntime\dotnet.exe'
$fw = (Get-ChildItem (Join-Path $Unity 'NetCoreRuntime\shared\Microsoft.NETCore.App') | Select -First 1).FullName
$refs = Get-ChildItem $fw -Filter *.dll | ?{ $_.Name -match '^(System|Microsoft|netstandard|mscorlib)' -and $_.Name -notmatch 'Native' } | %{ "-r:`"$($_.FullName)`"" }
$dll = Join-Path $bin 'WakeMathCheck.dll'
$rsp = @('-nologo','-nostdlib+','-target:exe','-optimize+','-langversion:9.0',"-out:`"$dll`"","-r:`"$(Join-Path $bin 'FoilLab.Sim.dll')`"") + $refs + "`"$(Join-Path $here 'WakeMathCheck.cs')`""
$rspFile = Join-Path $bin 'build.rsp'; Set-Content $rspFile $rsp -Encoding ASCII
& $dotnet (Join-Path $Unity 'DotNetSdkRoslyn\csc.dll') "@$rspFile" | Write-Host
if ($LASTEXITCODE -ne 0) { Write-Host 'WakeMathCheck build failed'; exit 2 }
$ver = Split-Path $fw -Leaf
Set-Content (Join-Path $bin 'WakeMathCheck.runtimeconfig.json') ('{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"' + $ver + '"}}}') -Encoding ASCII
$a = @($dll)
if ($Only) { $a += @('-only', $Only) }
if ($Quick) { $a += '-quick' }
if ($Nine) { $a += '-nine' }
& $dotnet @a
exit $LASTEXITCODE

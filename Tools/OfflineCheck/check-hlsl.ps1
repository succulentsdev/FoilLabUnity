<#
 Offline HLSL compile check via D3DCompiler_47 (no editor).
 Usage:
   check-hlsl.ps1 -File <path> [-Entry main] [-Target ps_5_0|vs_5_0|cs_5_0] [-Defines A=1,B] [-Prelude unity_stubs.hlsl] [-O0]
 .compute files: every '#pragma kernel X [DEFS]' is compiled as entry X, cs_5_0, with DEFS defined (all kernels unless -Entry given).
 #include "..." is inlined (relative to includer, project root, Shaders/Include, Shaders, Resources).
 #include "Packages/..." is dropped unless stubs\<basename> exists. Default prelude: unity_stubs.hlsl. Exit 1 on any error.
#>
param(
  [Parameter(Mandatory)][string]$File,
  [string]$Entry,
  [string]$Target,
  [string[]]$Defines = @(),
  [string]$Prelude,
  [switch]$O0,
  [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Data',
  [string]$Root,
  [switch]$Native,          # fxc's own preprocessor + Packages/ includes from Library\PackageCache (used by check-shader.ps1)
  [string]$PackageRoot,     # project whose Library\PackageCache supplies Packages/ includes (default -Root)
  [string[]]$IncludeDir = @()
)
$ErrorActionPreference = 'Stop'
$Defines = @($Defines | %{ $_ -split ',' } | ?{ $_ })
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Prelude) { $Prelude = Join-Path $here 'unity_stubs.hlsl' }
if (-not $Root) { $Root = (Resolve-Path (Join-Path $here '..\..')).Path }
$bin = Join-Path $env:TEMP ('offlinecheck\' + ([BitConverter]::ToString([Security.Cryptography.MD5]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($PSScriptRoot.ToLower()))) -replace '-','').Substring(0,8) + '\hlsl')
$dll = Join-Path $bin 'HlslCheck.dll'
$src = Join-Path $here 'HlslCheck.cs'
$dotnet = Join-Path $Unity 'NetCoreRuntime\dotnet.exe'
if (-not (Test-Path $dll) -or (Get-Item $dll).LastWriteTime -lt (Get-Item $src).LastWriteTime) {
  New-Item -ItemType Directory -Force $bin | Out-Null
  $fw = (Get-ChildItem (Join-Path $Unity 'NetCoreRuntime\shared\Microsoft.NETCore.App') | Select -First 1).FullName
  $refs = Get-ChildItem $fw -Filter *.dll | ?{ $_.Name -match '^(System|Microsoft|netstandard|mscorlib)' -and $_.Name -notmatch 'Native' } | %{ "-r:`"$($_.FullName)`"" }
  $rsp = @('-nologo','-nostdlib+','-target:exe','-unsafe+',"-out:`"$dll`"") + $refs + "`"$src`""
  $rspFile = Join-Path $bin 'build.rsp'; Set-Content $rspFile $rsp -Encoding ASCII
  & $dotnet (Join-Path $Unity 'DotNetSdkRoslyn\csc.dll') "@$rspFile" | Write-Host
  if (-not (Test-Path $dll)) { Write-Host 'HlslCheck build failed'; exit 2 }
  $ver = Split-Path $fw -Leaf
  Set-Content (Join-Path $bin 'HlslCheck.runtimeconfig.json') ('{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"' + $ver + '"}}}') -Encoding ASCII
}
$d3d = Join-Path $Unity 'Tools\D3DCompiler_47.dll'
$f = (Resolve-Path $File).Path
$jobs = @()   # each: entry, target, defines[]
if ($f -match '\.compute$') {
  foreach ($l in Get-Content $f) {
    if ($l -match '^\s*#pragma\s+kernel\s+(\w+)(.*)$') {
      $d = @($Matches[2].Trim() -split '\s+' | ?{ $_ -and $_ -ne '' })
      if ($Entry -and $Entry -ne $Matches[1]) { continue }
      $jobs += ,@($Matches[1], 'cs_5_0', $d)
    }
  }
  if (-not $jobs) { Write-Host 'no kernels found'; exit 1 }
} else {
  $t = if ($Target) { $Target } else { 'ps_5_0' }
  $jobs += ,@($(if ($Entry) { $Entry } else { 'main' }), $t, @())
}
$fail = 0
foreach ($j in $jobs) {
  $a = @((Join-Path $bin 'HlslCheck.dll'), $f, '-entry', $j[0], '-target', $(if ($Target) { $Target } else { $j[1] }), '-root', $Root, '-d3d', $d3d, '-stubs', (Join-Path $here 'stubs'))
  if (Test-Path $Prelude) { $a += @('-prelude', (Resolve-Path $Prelude).Path) }
  foreach ($d in @($Defines) + @($j[2])) { if ($d) { $a += @('-D', $d) } }
  if ($O0) { $a += '-O0' }
  if ($Native) { $a += '-native' }
  if ($PackageRoot) { $a += @('-pkgroot', $PackageRoot) }
  foreach ($i in $IncludeDir) { $a += @('-I', $i) }
  & $dotnet @a
  if ($LASTEXITCODE -ne 0) { $fail++ }
}
exit $(if ($fail) { 1 } else { 0 })

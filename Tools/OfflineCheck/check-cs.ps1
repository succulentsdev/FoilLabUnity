<#
 Offline C# compile check for a Unity-generated csproj (no editor needed).
 Usage: powershell -File check-cs.ps1 [-Project FoilLab.Runtime] [-ExtraFiles Name=path,Name=path] [-Unity <Editor\Data>] [-Root <project>]
 -ExtraFiles: .cs files Unity has not put in a csproj yet (new files), each as <Project>=<path relative to the root>,
   e.g. -ExtraFiles FoilLab.Sim=Assets\FoilLab\Runtime\Sim\Waves\New.cs,FoilLab.Runtime=Assets\FoilLab\Runtime\Presentation\New2.cs
   They are added to that project wherever it is built (as the target or as a dependency). Already-listed files are not doubled.
 Compiles ProjectReferences first (dependency order) to %TEMP%\offlinecheck\<per-checkout hash>, then the target.
 Prints errors, summarizes warnings as a count. Exit 1 on any error.
#>
param(
  [string]$Project = 'FoilLab.Runtime',
  [string[]]$ExtraFiles = @(),
  [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Data',
  [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
)
$ErrorActionPreference = 'Stop'
$dotnet = Join-Path $Unity 'NetCoreRuntime\dotnet.exe'
$csc    = Join-Path $Unity 'DotNetSdkRoslyn\csc.dll'
$out    = Join-Path $env:TEMP ('offlinecheck\' + ([BitConverter]::ToString([Security.Cryptography.MD5]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($PSScriptRoot.ToLower()))) -replace '-','').Substring(0,8))
New-Item -ItemType Directory -Force $out | Out-Null
$built = @{}   # project name -> dll path or $null on failure

function Build([string]$name) {
  if ($built.ContainsKey($name)) { return $built[$name] }
  $built[$name] = $null  # cycle guard
  $csproj = Join-Path $Root "$name.csproj"
  $x = [xml](Get-Content -Raw $csproj)
  $ig = $x.Project.ItemGroup
  $pg = $x.Project.PropertyGroup
  $asm = @($pg.AssemblyName | ?{$_})[0]
  $defines = (@($pg.DefineConstants | ?{$_})[0]) -replace ';',';'
  $lang = @($pg.LangVersion | ?{$_})[0]
  $unsafe = @($pg.AllowUnsafeBlocks | ?{$_})[0]
  $nowarn = @($pg.NoWarn | ?{$_})[0]
  $nostd = @($pg.NoStdLib | ?{$_})[0]
  $refs = New-Object System.Collections.Generic.List[string]
  foreach ($pr in @($ig.ProjectReference | ?{$_})) {
    $dep = [IO.Path]::GetFileNameWithoutExtension($pr.Include)
    $d = Build $dep
    if (-not $d) { Write-Host "[$name] dependency $dep failed to compile; aborting." ; return $null }
    $refs.Add($d)
  }
  foreach ($r in @($ig.Reference | ?{$_})) {
    foreach ($h in @($r.HintPath | ?{$_})) {
      $full = if ([IO.Path]::IsPathRooted($h)) { $h } else { Join-Path $Root $h }
      if (Test-Path $full) { $refs.Add($full) }
    }
  }
  $dll = Join-Path $out "$asm.dll"
  $rsp = New-Object System.Collections.Generic.List[string]
  $rsp.Add('-target:library'); $rsp.Add('-nologo'); $rsp.Add('-noconfig'); $rsp.Add("-out:`"$dll`"")
  if ($nostd -eq 'true') { $rsp.Add('-nostdlib+') }
  if ($lang) { $rsp.Add("-langversion:$lang") }
  if ($unsafe -eq 'True' -or $unsafe -eq 'true') { $rsp.Add('-unsafe+') }
  if ($defines) { $rsp.Add("-define:$defines") }
  # Unity's csproj NoWarn plus a few noisy ones; analyzers are not run.
  $rsp.Add('-nowarn:' + (($nowarn -replace ';',',') + ',1701,1702,CS0169,CS0414,CS0649,CS0219,CS8632'))
  $rsp.Add('-warn:2')
  foreach ($r in ($refs | Select -Unique)) { $rsp.Add("-r:`"$r`"") }
  $n = 0
  foreach ($c in @($ig.Compile | ?{$_})) {
    $f = if ([IO.Path]::IsPathRooted($c.Include)) { $c.Include } else { Join-Path $Root $c.Include }
    if (Test-Path $f) { $rsp.Add("`"$f`""); $n++ }
  }
  foreach ($e in @($ExtraFiles | %{ $_ -split ',' } | ?{$_})) {
    $kv = $e -split '=', 2
    if ($kv.Count -ne 2) { throw "ExtraFiles entry '$e' must be <Project>=<path>" }
    if ($kv[0] -ne $name) { continue }
    $f = if ([IO.Path]::IsPathRooted($kv[1])) { $kv[1] } else { Join-Path $Root $kv[1] }
    if (-not (Test-Path $f)) { throw "ExtraFiles: $f not found" }
    $q = "`"$f`""
    if (-not $rsp.Contains($q)) { $rsp.Add($q); $n++ }
  }
  $rspFile = Join-Path $out "$asm.rsp"
  Set-Content -Path $rspFile -Value $rsp -Encoding ASCII
  Write-Host "[$name] compiling $n files, $($refs.Count) refs..."
  $o = & $dotnet $csc "@$rspFile" 2>&1 | Out-String
  $lines = $o -split "`r?`n" | ?{$_ -match ' (error|warning) CS?\w+:|: error |: warning '}
  $errs = @($lines | ?{$_ -match ': error '})
  $warns = @($lines | ?{$_ -match ': warning '})
  $script:allErr += $errs.Count
  $script:allWarn += $warns.Count
  if ($errs.Count) {
    $errs | Select -Unique | %{ $_ -replace [regex]::Escape($Root + '\'), '' } | Write-Host
    Write-Host "[$name] FAILED: $($errs.Count) error(s), $($warns.Count) warning(s)"
    return $null
  }
  Write-Host "[$name] OK ($($warns.Count) warnings)"
  $built[$name] = $dll
  return $dll
}
$script:allErr = 0; $script:allWarn = 0
$r = Build $Project
if ($r) { Write-Host "PASS $Project -> $r"; exit 0 } else { Write-Host "FAIL $Project"; exit 1 }

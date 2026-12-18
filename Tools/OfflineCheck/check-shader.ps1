<#
 Offline compile check of the HLSLPROGRAM blocks in a ShaderLab .shader file (no editor).
 Usage: check-shader.ps1 -File <x.shader> [-Variants] [-Defines A=1,B] [-O0] [-Keep] [-PackageRoot <project with Library\PackageCache>]
 For every HLSLPROGRAM...ENDHLSL block (HLSLINCLUDE blocks are prepended to each program):
   - finds '#pragma vertex V' / '#pragma fragment F' (and 'target N'),
   - writes the block (with the Unity-only #pragma lines removed, #line pointing back into the .shader) to %TEMP%\offlinecheck\<per-checkout hash>\shader\,
   - compiles V as vs_5_0 and F as ps_5_0 with fxc's own preprocessor (so #if/#ifdef around includes behave), defining SHADER_API_D3D11,
     SHADER_TARGET, SHADER_STAGE_VERTEX/FRAGMENT. Errors report real .shader line numbers.
   - '#include "Packages/<pkg>/..."' resolves to <PackageRoot>\Packages\<pkg> or <PackageRoot>\Library\PackageCache\<pkg>@*, i.e. the real HDRP / SRP core sources.
     Other includes resolve from the .shader's folder, the project root and Assets\FoilLab\Shaders[\Include].
 multi_compile / shader_feature: by default only the first (usually off) keyword of each is defined; -Variants compiles every combination (capped at 16 per block).
 Exit 1 if any entry fails. This proves syntax/type/include correctness against the real HDRP headers, not look and not Unity's codegen (no instancing/SRP-batcher injection).
#>
param(
  [Parameter(Mandatory)][string]$File,
  [switch]$Variants,
  [string[]]$Defines = @(),
  [switch]$O0,
  [switch]$Keep,
  [string]$PackageRoot,
  [string]$Root
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Root) { $Root = (Resolve-Path (Join-Path $here '..\..')).Path }
if (-not $PackageRoot) {
  $PackageRoot = $Root
  if (-not (Test-Path (Join-Path $Root 'Library\PackageCache'))) {
    $PackageRoot = 'C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp'   # read-only: only Library\PackageCache is read
    Write-Host "no Library\PackageCache in $Root; reading HDRP sources from $PackageRoot"
  }
}
$f = (Resolve-Path $File).Path
$shDir = Split-Path -Parent $f
$out = Join-Path $env:TEMP ('offlinecheck\' + ([BitConverter]::ToString([Security.Cryptography.MD5]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($PSScriptRoot.ToLower()))) -replace '-','').Substring(0,8) + '\shader')
New-Item -ItemType Directory -Force $out | Out-Null
$lines = [IO.File]::ReadAllText($f).Replace("`r`n", "`n").Split("`n")

# collect blocks: kind, start line (1-based of first body line), text lines
$blocks = @(); $cur = $null; $passName = ''
for ($i = 0; $i -lt $lines.Count; $i++) {
  $l = $lines[$i]
  if (-not $cur) {
    if ($l -match '^\s*Name\s+"([^"]+)"') { $passName = $Matches[1] }
    if ($l -match '^\s*(HLSLPROGRAM|HLSLINCLUDE|CGPROGRAM|CGINCLUDE)\b') {
      $cur = @{ Kind = $Matches[1]; Start = $i + 2; Lines = New-Object System.Collections.ArrayList; Pass = $passName }
    }
  } elseif ($l -match '^\s*(ENDHLSL|ENDCG)\b') { $blocks += $cur; $cur = $null }
  else { [void]$cur.Lines.Add($l) }
}
$incl = @($blocks | ?{ $_.Kind -match 'INCLUDE$' })
$progs = @($blocks | ?{ $_.Kind -match 'PROGRAM$' })
if (-not $progs) { Write-Host "no HLSLPROGRAM block in $f"; exit 1 }
$fail = 0; $n = 0
foreach ($b in $progs) {
  $n++
  $vert = $null; $frag = $null; $tgt = '4.5'; $mc = @()
  foreach ($l in $b.Lines) {
    if ($l -match '^\s*#pragma\s+vertex\s+(\w+)') { $vert = $Matches[1] }
    elseif ($l -match '^\s*#pragma\s+fragment\s+(\w+)') { $frag = $Matches[1] }
    elseif ($l -match '^\s*#pragma\s+target\s+([\d.]+)') { $tgt = $Matches[1] }
    elseif ($l -match '^\s*#pragma\s+(multi_compile\w*|shader_feature\w*)\s+(.*)$') { $mc += ,@($Matches[2].Trim() -split '\s+' | ?{ $_ }) }
  }
  # keyword combinations
  $combos = @(,@())
  if ($mc.Count) {
    if ($Variants) {
      foreach ($set in $mc) { $new = @(); foreach ($c in $combos) { foreach ($k in $set) { $new += ,@($c + @($k)) } }; $combos = $new }
      if ($combos.Count -gt 16) { Write-Host "  (variants capped at 16 of $($combos.Count))"; $combos = $combos[0..15] }
    } else { $combos = @(,@($mc | %{ $_[0] })) }
  }
  $text = New-Object System.Text.StringBuilder
  foreach ($inc in $incl) { [void]$text.AppendLine("#line $($inc.Start) `"$($f.Replace('\','/'))`""); foreach ($l in $inc.Lines) { [void]$text.AppendLine($l) } }
  [void]$text.AppendLine("#line $($b.Start) `"$($f.Replace('\','/'))`"")
  foreach ($l in $b.Lines) {
    if ($l -match '^\s*#\s*pragma\s+') { [void]$text.AppendLine('') } else { [void]$text.AppendLine($l) }
  }
  $tmp = Join-Path $out ("{0}_{1}.hlsl" -f [IO.Path]::GetFileNameWithoutExtension($f), $n)
  [IO.File]::WriteAllText($tmp, $text.ToString())
  foreach ($c in $combos) {
    $kw = @($c | ?{ $_ -and $_ -ne '_' -and $_ -notmatch '^_+$' })
    $label = "$([IO.Path]::GetFileName($f)) pass#$n '$($b.Pass)'" + $(if ($kw) { " [" + ($kw -join ' ') + "]" } else { '' })
    foreach ($e in @(@($vert, 'vs_5_0', 'SHADER_STAGE_VERTEX'), @($frag, 'ps_5_0', 'SHADER_STAGE_FRAGMENT'))) {
      if (-not $e[0]) { continue }
      $d = @('SHADER_API_D3D11', ('SHADER_TARGET=' + ($tgt -replace '\.', '')), $e[2]) + $kw + $Defines
      $args2 = @('-NoProfile', '-File', (Join-Path $here 'check-hlsl.ps1'), '-File', $tmp, '-Entry', $e[0], '-Target', $e[1], '-Native', '-Root', $Root, '-PackageRoot', $PackageRoot, '-IncludeDir', $shDir, '-Defines', ($d -join ','))
      if ($O0) { $args2 += '-O0' }
      Write-Host "-- $label $($e[0]) ($($e[1]))"
      & powershell @args2 2>&1 | %{ "$_" } | ?{ $_.Trim() } | Select-Object -First 25 | Write-Host
      if ($LASTEXITCODE -ne 0) { $fail++ }
    }
  }
  if (-not $Keep) { Remove-Item $tmp -ErrorAction SilentlyContinue }
}
if ($fail) { Write-Host "FAIL $([IO.Path]::GetFileName($f)): $fail entry compile(s) failed"; exit 1 }
Write-Host "PASS $([IO.Path]::GetFileName($f))"
exit 0

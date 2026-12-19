# Runs D:\Blender\blender.exe with a machine-wide cap on concurrent instances
# (default 2, override with env BLENDER_SLOTS) at BelowNormal priority.
# Cross-process via named mutexes, which Windows frees if the holder crashes.
$slots = if ($env:BLENDER_SLOTS) { [int]$env:BLENDER_SLOTS } else { 2 }
$exe = if ($env:BLENDER_PATH) { $env:BLENDER_PATH } else { 'D:\Blender\blender.exe' }
$mutexes = 0..($slots - 1) | ForEach-Object { New-Object System.Threading.Mutex($false, "Global\FoilLabBlenderSlot$_") }
$held = $null
while (-not $held) {
  foreach ($m in $mutexes) {
    try { if ($m.WaitOne(0)) { $held = $m; break } }
    catch [System.Threading.AbandonedMutexException] { $held = $m; break }
  }
  if (-not $held) { Start-Sleep -Milliseconds 1000 }
}
try {
  (Get-Process -Id $PID).PriorityClass = 'BelowNormal'
  & $exe @args
  $code = $LASTEXITCODE
} finally { $held.ReleaseMutex() }
exit $code

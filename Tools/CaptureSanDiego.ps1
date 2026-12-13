param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Unity = "$env:ProgramFiles\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe",
    [ValidateRange(1,89)][int]$Sun = 7,
    [switch]$CheckShadows
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$folder = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$log = Join-Path $folder 'unity.log'
$start = New-Object System.Diagnostics.ProcessStartInfo
$start.FileName = $Unity
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.WindowStyle = 'Hidden'
$start.Arguments = '-batchmode -projectPath "{0}" -executeMethod FoilLab.EditorTools.ShotTool.Begin -logFile "{1}"' -f $project,$log
$start.EnvironmentVariables['FOILLAB_SHOT_DIR'] = $folder
$start.EnvironmentVariables['FOILLAB_SHOT_LAKE'] = 'sandiego'
$start.EnvironmentVariables['FOILLAB_SHOT_PROFILE'] = '1'
$start.EnvironmentVariables['FOILLAB_SHOT_SHADOW_CHECK'] = [int]$CheckShadows.IsPresent
$start.EnvironmentVariables['FOILLAB_SHOT_SIZE'] = '1920x1080'
$start.EnvironmentVariables['FOILLAB_SHOT_SUN'] = "$Sun"
$start.EnvironmentVariables['FOILLAB_SHOT_WARM'] = '24'
$start.EnvironmentVariables['FOILLAB_SHOT_TIMES'] = '12'
$start.EnvironmentVariables['FOILLAB_SHOT_LOOK'] = '32.704,-117.175,3,32.71,-117.164,32;32.706,-117.170,3,32.71,-117.165,38;32.7065,-117.166,6,32.712,-117.168,24'
$editor = [System.Diagnostics.Process]::Start($start)
$editor.WaitForExit()
if ($editor.ExitCode -ne 0 -or (Select-String -LiteralPath $log -Pattern 'Shader error|error CS|Exception:' -Quiet)) {
    throw "Check Unity capture log at $log"
}
foreach ($pattern in 'profile Coastal_SanDiego, lake sandiego, regime Bay', 'climate Bay, sun .*clarity 8, SSS 1.1', 'Coastal_SanDiego .*waves in sync: True') {
    if (!(Select-String -LiteralPath $log -Pattern $pattern -Quiet)) {
        throw "Missing profile confirmation in $log ($pattern)"
    }
}
foreach ($name in 'look0.png','look1.png','look2.png') {
    Get-Item -LiteralPath (Join-Path $folder $name)
}
Select-String -LiteralPath $log -Pattern 'ShotTool perf|ShotTool sea|ShotTool lighting|Water state|\[FoilLab\] Look' | Select-Object -ExpandProperty Line

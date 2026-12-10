param(
    [switch]$Build,
    [string]$UnityExe = "C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe",
    [string]$Branch = "gh-pages"
)

$ErrorActionPreference = "Stop"

$ProjectDir = Split-Path -Parent $PSScriptRoot
$WebGLDir = Join-Path $ProjectDir "Builds\WebGL"
$LogFile = Join-Path $ProjectDir "Logs\webgl-build.log"

if ($Build) {
    if (-not (Test-Path $UnityExe)) {
        Write-Error "Unity editor not found at: $UnityExe"
        exit 1
    }
    $editorDir = Split-Path -Parent $UnityExe
    $webglSupport = Join-Path $editorDir "Data\PlaybackEngines\WebGLSupport"
    if (-not (Test-Path $webglSupport)) {
        Write-Host ""
        Write-Host "ERROR: WebGL Build Support module is not installed for this Unity Editor." -ForegroundColor Red
        Write-Host "Expected folder: $webglSupport"
        Write-Host "Install it in Unity Hub -> Installs -> 6000.3.30f1 -> Add modules -> WebGL Build Support, then re-run:"
        Write-Host "  .\Tools\DeployWebGL.ps1 -Build" -ForegroundColor Yellow
        exit 1
    }

    Write-Host "Building WebGL player..." -ForegroundColor Cyan
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $LogFile) | Out-Null
    $proc = Start-Process -FilePath $UnityExe -ArgumentList @(
        "-batchmode", "-nographics", "-quit",
        "-projectPath", "`"$ProjectDir`"",
        "-buildTarget", "WebGL",
        "-executeMethod", "FoilLab.FoilLabBuild.BuildWebGLCI",
        "-logFile", "`"$LogFile`""
    ) -Wait -PassThru -NoNewWindow
    if ($proc.ExitCode -ne 0) {
        Write-Error "Unity WebGL build failed (exit code $($proc.ExitCode)). Check log: $LogFile"
        exit $proc.ExitCode
    }
}

$indexFile = Join-Path $WebGLDir "index.html"
$buildSubDir = Join-Path $WebGLDir "Build"
if (-not (Test-Path $indexFile) -or -not (Test-Path $buildSubDir)) {
    Write-Error "WebGL build output missing at $WebGLDir. Run with -Build (after installing WebGL Build Support) or build in Unity via FoilLab > Release > Build WebGL (GitHub Pages)."
    exit 1
}

$noJekyll = Join-Path $WebGLDir ".nojekyll"
if (-not (Test-Path $noJekyll)) {
    New-Item -ItemType File -Force -Path $noJekyll | Out-Null
}

Write-Host "`nWebGL Build artifacts:" -ForegroundColor Cyan
Get-ChildItem $buildSubDir -File | ForEach-Object {
    "{0,7:N2} MB  {1}" -f ($_.Length / 1MB), $_.Name
}

$oversized = Get-ChildItem $WebGLDir -Recurse -File | Where-Object { $_.Length -ge 100MB }
if ($oversized) {
    Write-Host "`nERROR: Files >= 100 MB cannot be pushed to GitHub Pages directly:" -ForegroundColor Red
    $oversized | ForEach-Object { Write-Host ("  {0:N2} MB  {1}" -f ($_.Length / 1MB), $_.FullName) }
    exit 1
}

$remoteUrl = (git -C $ProjectDir remote get-url origin).Trim()
if (-not $remoteUrl) {
    Write-Error "Could not determine git origin URL."
    exit 1
}

$tempRepo = Join-Path $env:TEMP ("foillab-gh-pages-" + [System.Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tempRepo | Out-Null

try {
    Write-Host "`nStaging WebGL build for $Branch..." -ForegroundColor Cyan
    Copy-Item -Path (Join-Path $WebGLDir "*") -Destination $tempRepo -Recurse -Force
    if (Test-Path $noJekyll) {
        Copy-Item -Path $noJekyll -Destination $tempRepo -Force
    }

    Push-Location $tempRepo
    try {
        git init -b $Branch | Out-Null
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        git add -A | Out-Null
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        $ts = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
        git commit -m "Deploy WebGL build ($ts)" | Out-Null
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        Write-Host "Force-pushing $Branch to $remoteUrl..." -ForegroundColor Cyan
        git push --force $remoteUrl "HEAD:$Branch"
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    } finally {
        Pop-Location
    }
} finally {
    Remove-Item -Path $tempRepo -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "`nDeployed! Live URL (once GitHub Pages builds): https://succulentsdev.github.io/FoilLabUnity/" -ForegroundColor Green
Write-Host "Ensure GitHub Repo Settings -> Pages -> Source = 'Deploy from a branch', Branch = '$Branch', Folder = '/ (root)'."

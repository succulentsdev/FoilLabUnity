# Headless boat captures for the agent sandbox. Needs the GPU and no other editor open on this project.
# Usage: ./Tools/AgentShots.ps1 -Out Shots/phase3/run1 [-Sun 25] [-Views "9,0.8,180,0,3;4,2.5,60,0,3"]
# Views are FOILLAB_SHOT_BOWCAM entries: dist,height,bearing(0 bow,+90 stbd),aimForward,aimHeight.
# FOILLAB_SHOT_LAKE is required: without it the world stays deferred for the menu and every frame is empty sky.
param([string]$Out = "Shots/phase3/run", [int]$Sun = 25,
      [string]$Views = "8,0.8,90,0,3;8,0.8,-90,0,3;9,0.8,180,0,3;9,0.8,0,0,3;10,3,45,0,1.5;4,2.5,60,0,3")
$root = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $root $Out; New-Item -ItemType Directory -Force $dir | Out-Null
$env:FOILLAB_SHOT_DIR = $dir; $env:FOILLAB_SHOT_LAKE = "cda"; $env:FOILLAB_SHOT_BOAT = "hobie"
$env:FOILLAB_SHOT_SUN = "$Sun"; $env:FOILLAB_SHOT_TIMES = "10"; $env:FOILLAB_SHOT_SIZE = "1600x900"
$env:FOILLAB_SHOT_PROFILE = "1"; $env:FOILLAB_SHOT_BOWCAM = $Views
$unity = "C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe"
& $unity -batchmode -projectPath $root -executeMethod FoilLab.EditorTools.ShotTool.Begin -logFile (Join-Path $dir "unity.log") | Out-Null
Get-ChildItem $dir -Filter *.png

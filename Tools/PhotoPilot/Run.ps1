param([Parameter(Mandatory)][string]$CopyRoot,[Parameter(Mandatory)][string]$OutputRoot)
$ErrorActionPreference='Stop'
$root=(Resolve-Path $CopyRoot).Path
if($root -eq (Resolve-Path "$PSScriptRoot/../..").Path){throw 'Use a disposable checkout'}
$env:FOILLAB_SHOT_PROFILE='1'
$env:FOILLAB_SHOT_WARM='8'
$env:FOILLAB_SHOT_SIZE='1920x1080'
$env:FOILLAB_SHOT_TIMES='10,20,30'
foreach($lake in 'sandiego','cda'){
 $env:FOILLAB_SHOT_LAKE=$lake
 $env:FOILLAB_SHOT_LOOK=if($lake -eq 'cda'){'47.667,-116.788,3,47.671,-116.7848,15;47.668,-116.785,3,47.671,-116.7848,15;47.669,-116.782,3,47.671,-116.7848,15'}else{'32.704,-117.175,3,32.71,-117.165,32;32.705,-117.172,3,32.71,-117.165,32;32.706,-117.169,3,32.71,-117.165,32'}


  $dir=(New-Item -ItemType Directory -Path "$OutputRoot/$lake").FullName
  $env:FOILLAB_SHOT_DIR=$dir
  $p=Start-Process "$env:ProgramFiles/Unity/Hub/Editor/6000.3.30f1/Editor/Unity.exe" -WorkingDirectory $root -WindowStyle Hidden -ArgumentList "-batchmode -projectPath `"$root`" -executeMethod FoilLab.EditorTools.ShotTool.Begin -logFile `"$dir/unity.log`"" -PassThru -Wait
  if($p.ExitCode -ne 0 -or !(Test-Path "$dir/4/photo2.png")){throw "Inspect $dir/unity.log"}
 }


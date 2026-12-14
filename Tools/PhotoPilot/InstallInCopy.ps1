param([Parameter(Mandatory)][string]$CopyRoot)
$ErrorActionPreference = 'Stop'
$d = (Resolve-Path $CopyRoot).Path
if ($d -eq (Resolve-Path "$PSScriptRoot/../..").Path -or (Test-Path "$d/.git")) { throw 'Use a disposable project copy' }
$file = "$d/Assets/FoilLab/Editor/ShotTool.cs"
$source = Get-Content -LiteralPath $file -Raw
if ($source.Contains('PhotoPilot.Compare')) { throw 'Already installed' }
$patched = $source.Replace('void RenderViews(bool check)','string prefix="look"; void RenderViews(bool check)').Replace('Shoot(cam, $"look{index}.png");','Shoot(cam, $"{prefix}{index}.png");').Replace('RenderViews(false);','RenderViews(false); prefix="photo"; PhotoPilot.Compare(() => RenderViews(false));')
if (!$patched.Contains('PhotoPilot.Compare') -or !$patched.Contains('{prefix}{index}') -or !$patched.Contains('string prefix="look"')) { throw 'ShotTool has changed' }
New-Item -ItemType Directory -Path "$d/Tools/PhotoPilot" -Force | Out-Null
Copy-Item "$PSScriptRoot/*.png" "$d/Tools/PhotoPilot/"
Copy-Item "$PSScriptRoot/PhotoPilot.cs" "$d/Assets/FoilLab/Editor/"
$patch=@'
            if (_next >= 3) { SessionState.SetBool(Key, false); EditorApplication.Exit(0); return; }
            var wd = UnityEngine.Object.FindFirstObjectByType<WeatherDriver>();
            var sky = UnityEngine.Object.FindFirstObjectByType<SkyWeatherController>();
            if (wd == null || wd.Weather == null || sky == null || Time.frameCount < 55) return;
            double angle = new double[]{38,3,4}[_next];
            if (!_sunLocked)
            {
                sky.useHdriSky=true;
                if(sky.Hdri==null || !sky.Hdri.Ready) return;
                sky.Hdri.SetPreset(new int[]{6,1,3}[_next],true);
                Debug.Log("PhotoPilot sky "+sky.Hdri.Current.name);
                VisualPresets.SetSunElevation(wd.Weather,angle,false);
                wd.Weather.Clock.Paused=true;
                _sunLocked=true;
                _t0=Time.frameCount;
                return;
            }
            if(Time.frameCount-_t0<30)return;
            _dir=Path.Combine(Environment.GetEnvironmentVariable("FOILLAB_SHOT_DIR"),angle.ToString());
            Directory.CreateDirectory(_dir);
'@
$patched=$patched.Substring(0,$patched.IndexOf('            // Startup presets'))+$patch+[Environment]::NewLine+$patched.Substring($patched.IndexOf('            var cam = Camera.main;', $patched.IndexOf('            // Startup presets')))
$patched=$patched.Replace('if (_next == _times.Length - 1 && !string.IsNullOrEmpty(look)','if (!string.IsNullOrEmpty(look)').Replace('            _next++;','            _sunLocked=false; _next++;')

Set-Content -LiteralPath $file -Value $patched -Encoding utf8



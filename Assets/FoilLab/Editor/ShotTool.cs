// ShotTool.cs — headless screenshots for look work: opens the scene, plays it, and writes PNGs of the main camera at fixed times.
//   Unity.exe -batchmode -projectPath <p> -executeMethod FoilLab.EditorTools.ShotTool.Begin   (no -nographics: it needs the GPU)
// Env: FOILLAB_SHOT_DIR (output folder), FOILLAB_SHOT_MAP / FOILLAB_SHOT_LAKE (fantasy map or lake id), FOILLAB_SHOT_TIMES ("8,14,20" seconds of play), FOILLAB_SHOT_SIZE ("1920x1080"), FOILLAB_SHOT_SUN (sun elevation deg), FOILLAB_SHOT_ORBIT=1 (after the last shot, look around from the boat), FOILLAB_SHOT_LOOK (fixed viewpoint, see below).
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FoilLab.EditorTools
{
    [InitializeOnLoad]
    public static class ShotTool
    {
        const string Key = "FoilLabShot";
        static bool _reloaded; static double _t0; static int _next; static float[] _times; static string _dir; static int _w = 1920, _h = 1080;

        static ShotTool() { if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick; }

        public static void Begin()
        {
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene("Assets/FoilLab/Scenes/FoilLab.unity");
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FOILLAB_SHOT_MAP")) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FOILLAB_SHOT_LAKE"))) FoilLabFillLists.FillAll();   // the committed scene has no lake / map lists: fill them as a build does
            EditorApplication.EnterPlaymode();
        }

        static void Shoot(Camera cam, string file)
        {
            var rt = RenderTexture.GetTemporary(_w, _h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(_w, _h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, _w, _h), 0, 0); tex.Apply();
            RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(_dir, file), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            var map = Environment.GetEnvironmentVariable("FOILLAB_SHOT_MAP");   // a fantasy map id or "dreaming-river": set the launch state the menu would, then reload the scene
            var lake = Environment.GetEnvironmentVariable("FOILLAB_SHOT_LAKE");   // a lake / venue id: the same, for the lake game
            if ((!string.IsNullOrEmpty(map) || !string.IsNullOrEmpty(lake)) && !_reloaded)
            {
                _reloaded = true; FoilLabLaunch.InGame = true;
                if (!string.IsNullOrEmpty(map)) { FoilLabLaunch.Game = "fantasy"; FoilLabLaunch.Map = map; } else { FoilLabLaunch.Game = "lake"; FoilLabLaunch.Lake = lake; FoilLabLaunch.Map = null; } FoilLabLaunch.Gfx = Environment.GetEnvironmentVariable("FOILLAB_SHOT_GFX") ?? "high";
                FoilLabBakedStream.LoadSceneWithVenue(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex, FoilLabLaunch.Lake, FoilLabLaunch.Map);
                _t0 = EditorApplication.timeSinceStartup; return;
            }
            if (_times == null)
            {
                _dir = Environment.GetEnvironmentVariable("FOILLAB_SHOT_DIR") ?? "Shots"; Directory.CreateDirectory(_dir);
                var t = (Environment.GetEnvironmentVariable("FOILLAB_SHOT_TIMES") ?? "8,14,20").Split(',');
                _times = Array.ConvertAll(t, s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
                var sz = (Environment.GetEnvironmentVariable("FOILLAB_SHOT_SIZE") ?? "1920x1080").Split('x'); _w = int.Parse(sz[0]); _h = int.Parse(sz[1]);
                var run = UnityEngine.Object.FindFirstObjectByType<SimRunner>(); if (run != null) run.Paused = false;   // the title menu pauses the sim
                var sun = Environment.GetEnvironmentVariable("FOILLAB_SHOT_SUN");   // sun elevation in degrees (afternoon side): 50 = midday, 5 = golden hour
                if (!string.IsNullOrEmpty(sun) && UnityEngine.Object.FindFirstObjectByType<WeatherDriver>() is WeatherDriver wd && wd.Weather != null)
                { VisualPresets.SetSunElevation(wd.Weather, double.Parse(sun, System.Globalization.CultureInfo.InvariantCulture), false); wd.Weather.Clock.Paused = true; }
                _t0 = EditorApplication.timeSinceStartup;
            }
            if (_next >= _times.Length) { SessionState.SetBool(Key, false); EditorApplication.Exit(0); return; }
            if (EditorApplication.timeSinceStartup - _t0 < _times[_next]) return;
            var cam = Camera.main;
            if (cam == null) { Debug.LogError("ShotTool: no main camera"); SessionState.SetBool(Key, false); EditorApplication.Exit(1); return; }
            Shoot(cam, $"shot_{_next}_{_times[_next]:0}s.png");
            if (_next == _times.Length - 1 && Environment.GetEnvironmentVariable("FOILLAB_SHOT_ORBIT") == "1")   // look around from the boat: low, then high, every 90 degrees
            {
                var (p0, r0) = (cam.transform.position, cam.transform.rotation);
                foreach (var (h, pitch) in new[] { (25f, 4f), (700f, 30f) })
                    for (int yaw = 0; yaw < 360; yaw += 90)
                    {
                        cam.transform.SetPositionAndRotation(new Vector3(p0.x, h, p0.z), Quaternion.Euler(pitch, yaw, 0));
                        Shoot(cam, $"orbit_{h:0}m_{yaw}.png");
                    }
                cam.transform.SetPositionAndRotation(p0, r0);
            }
            var look = Environment.GetEnvironmentVariable("FOILLAB_SHOT_LOOK");   // "fromLat,fromLon,fromH,toLat,toLon,toH[;...]" (world m heights): framed shots look0.png... from fixed viewpoints
            if (_next == _times.Length - 1 && !string.IsNullOrEmpty(look) && GeoFrame.For(FoilLabLaunch.Lake) is GeoFrame gf)
            {
                var (p0, r0) = (cam.transform.position, cam.transform.rotation); int li = 0;
                foreach (var view in look.Split(';'))
                {
                    var v = Array.ConvertAll(view.Split(','), x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture));
                    var (a0, a1) = (gf.ToWeb(v[0], v[1]), gf.ToWeb(v[3], v[4]));
                    cam.transform.position = SimToUnity.Point(a0.x, v[2], a0.y); cam.transform.LookAt(SimToUnity.Point(a1.x, v[5], a1.y));
                    Shoot(cam, $"look{li++}.png");
                }
                cam.transform.SetPositionAndRotation(p0, r0);
            }
            var r = UnityEngine.Object.FindFirstObjectByType<SimRunner>();
            Debug.Log($"ShotTool shot {_next}: frame {Time.frameCount} simT {(r != null && r.Sim != null ? r.Sim.Out.T : -1):0.0} speedKt {(r != null && r.Sim != null ? r.Sim.Out.SpeedKt : -1):0.0} ride {(r != null && r.Sim != null ? r.Sim.Out.Ride : -1):0.00}");
            _next++;
        }
    }
}

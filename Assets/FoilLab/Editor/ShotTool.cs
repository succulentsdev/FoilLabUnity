// ShotTool.cs — headless screenshots for look work: opens the scene, plays it, and writes PNGs of the main camera at fixed times.
//   Unity.exe -batchmode -projectPath <p> -executeMethod FoilLab.EditorTools.ShotTool.Begin   (no -nographics: it needs the GPU)
// Env: FOILLAB_SHOT_DIR (output folder), FOILLAB_SHOT_TIMES ("8,14,20" seconds of play), FOILLAB_SHOT_SIZE ("1920x1080").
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
        static double _t0; static int _next; static float[] _times; static string _dir; static int _w = 1920, _h = 1080;

        static ShotTool() { if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick; }

        public static void Begin()
        {
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene("Assets/FoilLab/Scenes/FoilLab.unity");
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            if (_times == null)
            {
                _dir = Environment.GetEnvironmentVariable("FOILLAB_SHOT_DIR") ?? "Shots"; Directory.CreateDirectory(_dir);
                var t = (Environment.GetEnvironmentVariable("FOILLAB_SHOT_TIMES") ?? "8,14,20").Split(',');
                _times = Array.ConvertAll(t, s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
                var sz = (Environment.GetEnvironmentVariable("FOILLAB_SHOT_SIZE") ?? "1920x1080").Split('x'); _w = int.Parse(sz[0]); _h = int.Parse(sz[1]);
                var run = UnityEngine.Object.FindFirstObjectByType<SimRunner>(); if (run != null) run.Paused = false;   // the title menu pauses the sim
                _t0 = EditorApplication.timeSinceStartup;
            }
            if (_next >= _times.Length) { SessionState.SetBool(Key, false); EditorApplication.Exit(0); return; }
            if (EditorApplication.timeSinceStartup - _t0 < _times[_next]) return;
            var cam = Camera.main;
            if (cam == null) { Debug.LogError("ShotTool: no main camera"); SessionState.SetBool(Key, false); EditorApplication.Exit(1); return; }
            var rt = RenderTexture.GetTemporary(_w, _h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(_w, _h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, _w, _h), 0, 0); tex.Apply();
            RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(_dir, $"shot_{_next}_{_times[_next]:0}s.png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            var r = UnityEngine.Object.FindFirstObjectByType<SimRunner>();
            Debug.Log($"ShotTool shot {_next}: frame {Time.frameCount} simT {(r != null && r.Sim != null ? r.Sim.Out.T : -1):0.0} speedKt {(r != null && r.Sim != null ? r.Sim.Out.SpeedKt : -1):0.0} ride {(r != null && r.Sim != null ? r.Sim.Out.Ride : -1):0.00}");
            _next++;
        }
    }
}

// BowTestCapture.cs - headless bow-wave captures in Test Mode (LookDevMode): boat held at an EXACT speed, fixed boat-local cameras,
// and MANY VARIANTS per Unity session (one compile, one play session, no restarts).
//   Unity.exe -batchmode -projectPath <p> -executeMethod FoilLab.EditorTools.BowTestCapture.Begin     (no -quit, no -nographics)
// Env: FOILLAB_BOW_BOAT (default hobie16), FOILLAB_BOW_SPEEDS "5,14" (kt, held by LookDevMode), FOILLAB_BOW_DIR, FOILLAB_BOW_SIZE "1600x900",
//      FOILLAB_BOW_HOUR (local hours, default 14), FOILLAB_BOW_WIND (sea slider 0..1, default 0.12), FOILLAB_BOW_SETTLE (s after a speed change, default 12),
//      FOILLAB_BOW_VARIANTS = path to a text file, one variant per line:  name|key=value,key=value   (keys are read at runtime via BowTune.Get(key, default);
//        a line with no '|' or no pairs is the unmodified baseline). Variants are applied in turn at each speed; BowTune is cleared between variants.
//      FOILLAB_BOW_QUICK=1 (screening: only quad0 + three_q, fewer warm renders), FOILLAB_BOW_VIEWS extra views "x,y,z,ax,ay,az,fov;..." : x,z,ax,az in hull lengths (+x bow, +z starboard), y / ay metres above the boat origin.
// Per variant and speed: quad0 (LookDevMode's BOW CONTACT view = the Test Mode bow POV) + side_low, three_q, head_on (+ custom). Files: <dir>/<variant>_<kt>kt_<view>.png
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using FoilLab.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoilLab.EditorTools
{
    [InitializeOnLoad]
    public static class BowTestCapture
    {
        const string Key = "FoilLabBowCap";
        static string _dir, _boat; static float[] _speeds; static int _w = 1600, _h = 900; static float _hour = 14f, _wind = 0.12f, _settle = 12f;
        static (string name, Vector3 eye, Vector3 aim, float fov)[] _extra;
        static List<(string name, List<(string k, float v)> kv)> _variants;
        static int _phase, _si, _vi; static double _t0; static bool _inited, _speedJustChanged;

        static BowTestCapture() { if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick; }

        public static void Begin()
        {
            _inited = false; SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene("Assets/FoilLab/Scenes/FoilLab.unity");
            EditorApplication.EnterPlaymode();
        }

        static float F(string v, float d) => float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) ? x : d;

        static void Env()
        {
            _boat = Environment.GetEnvironmentVariable("FOILLAB_BOW_BOAT") ?? "hobie16";
            _speeds = Array.ConvertAll((Environment.GetEnvironmentVariable("FOILLAB_BOW_SPEEDS") ?? "5").Split(','), s => F(s, 5f));
            _dir = Environment.GetEnvironmentVariable("FOILLAB_BOW_DIR") ?? "caps/bowtest"; Directory.CreateDirectory(_dir);
            var sz = (Environment.GetEnvironmentVariable("FOILLAB_BOW_SIZE") ?? "1600x900").Split('x'); _w = int.Parse(sz[0]); _h = int.Parse(sz[1]);
            _hour = F(Environment.GetEnvironmentVariable("FOILLAB_BOW_HOUR"), 14f); _wind = F(Environment.GetEnvironmentVariable("FOILLAB_BOW_WIND"), 0.12f);
            _settle = F(Environment.GetEnvironmentVariable("FOILLAB_BOW_SETTLE"), 12f);
            _variants = new List<(string, List<(string, float)>)>();
            var vf = Environment.GetEnvironmentVariable("FOILLAB_BOW_VARIANTS");
            if (!string.IsNullOrEmpty(vf) && File.Exists(vf))
                foreach (var line in File.ReadAllLines(vf))
                {
                    var t = line.Trim(); if (t.Length == 0 || t.StartsWith("#")) continue;
                    var parts = t.Split('|'); var kv = new List<(string, float)>();
                    if (parts.Length > 1) foreach (var pair in parts[1].Split(',')) { var e = pair.Split('='); if (e.Length == 2) kv.Add((e[0].Trim(), F(e[1], 0f))); }
                    _variants.Add((parts[0].Trim(), kv));
                }
            if (_variants.Count == 0) _variants.Add(("base", new List<(string, float)>()));
            var list = new List<(string, Vector3, Vector3, float)>
            {
                ("side_low",  new Vector3(0.62f, 0.30f, 0.45f), new Vector3(0.42f, 0.10f, 0.10f), 50f),
                ("three_q",   new Vector3(0.78f, 0.90f, 0.60f), new Vector3(0.40f, 0.00f, 0.10f), 55f),
                ("head_on",   new Vector3(1.05f, 0.45f, 0.12f), new Vector3(0.40f, 0.10f, 0.00f), 55f),
            };
            var custom = Environment.GetEnvironmentVariable("FOILLAB_BOW_VIEWS"); int n = 0;
            if (!string.IsNullOrEmpty(custom))
                foreach (var v in custom.Split(';')) { var p = Array.ConvertAll(v.Split(','), s => F(s, 0f)); list.Add(("custom" + n++, new Vector3(p[0], p[1], p[2]), new Vector3(p[3], p[4], p[5]), p.Length > 6 ? p[6] : 55f)); }
            _extra = list.ToArray();
        }

        static void SetSpeed(LookDevMode ld, float kt)
        {
            var f = typeof(LookDevMode).GetField("_speedKt", BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null) { Fail("LookDevMode._speedKt not found"); return; }
            f.SetValue(ld, kt);
        }

        static void ApplyVariant(int i)
        {
            BowTune.Clear(); foreach (var (k, v) in _variants[i].kv) BowTune.Set(k, v);
            Debug.Log($"BowTestCapture: variant '{_variants[i].name}' ({_variants[i].kv.Count} overrides)");
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            if (!_inited) { Env(); _inited = true; _phase = 0; _si = 0; _vi = 0; }
            var run = UnityEngine.Object.FindFirstObjectByType<SimRunner>();
            if (_phase == 0)
            {   // the SailTest hand-off: Test Mode, then a scene reload (statics survive an in-play scene load)
                FoilLabLaunch.InGame = true; FoilLabLaunch.TestMode = true; FoilLabLaunch.Game = "lake"; FoilLabLaunch.Boat = _boat;
                FoilLabLaunch.Lake = "cda"; FoilLabLaunch.Map = null; FoilLabLaunch.Gfx = "ultra"; FoilLabLaunch.Look = "default";
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                _phase = 1; _t0 = EditorApplication.timeSinceStartup; return;
            }
            var ld = LookDevMode.Instance;
            if (run == null || run.Sim == null || ld == null) { if (EditorApplication.timeSinceStartup - _t0 > 180) Fail("scene never reached Test Mode"); return; }
            if (_phase == 1)
            {
                run.Paused = false; run.SwapBoatClass(_boat); ld.OnBoatSwapped();
                ld.ExternalCamera = true; ld.CaptureSetup(_hour, _wind, false);
                SetSpeed(ld, _speeds[_si]); ApplyVariant(0); _speedJustChanged = true; _phase = 2; _t0 = EditorApplication.timeSinceStartup; return;
            }
            // wait: a long settle after the first load / a speed change, a short one after only a variant change (the wake and foam still need a few seconds)
            double wait = _speedJustChanged ? (_si == 0 && _vi == 0 ? _settle + 8 : _settle) : 5.0;
            if (EditorApplication.timeSinceStartup - _t0 < wait) return;
            Shoot(run, _speeds[_si], _variants[_vi].name);
            _speedJustChanged = false;
            _vi++;
            if (_vi >= _variants.Count)
            {
                _vi = 0; _si++;
                if (_si >= _speeds.Length) { BowTune.Clear(); SessionState.SetBool(Key, false); EditorApplication.Exit(0); return; }
                SetSpeed(ld, _speeds[_si]); _speedJustChanged = true;
            }
            ApplyVariant(_vi); _t0 = EditorApplication.timeSinceStartup;
        }

        static void Fail(string why) { Debug.LogError("BowTestCapture: " + why); SessionState.SetBool(Key, false); EditorApplication.Exit(1); }

        static void Shoot(SimRunner run, float kt, string variant)
        {
            var cam = Camera.main; if (cam == null) { Fail("no main camera"); return; }
            run.GetInterpolatedPose(out var bp, out var br);
            var yaw = Quaternion.Euler(0f, br.eulerAngles.y, 0f);
            float L = (float)run.Sim.Boat.Hull.Length;
            Debug.Log($"BowTestCapture: {variant} @ {kt} kt requested, sim speed {run.Sim.Out.SpeedKt:0.0} kt, hull L {L:0.00} m");
            var (p0, r0, f0, n0) = (cam.transform.position, cam.transform.rotation, cam.fieldOfView, cam.nearClipPlane);
            cam.nearClipPlane = 0.05f;
            var (qe, qa, qf) = LookDevMode.QuadView(0, L);   // same frame as LookDevMode.RenderQuad
            string pre = $"{variant}_{kt:0.#}kt_";
            One(cam, bp, yaw, qe, qa, qf, pre + "quad0.png");
            bool quick = Environment.GetEnvironmentVariable("FOILLAB_BOW_QUICK") == "1";   // screening pass: quad0 + three_q only
            foreach (var (name, e, a, fov) in _extra)
                if (!quick || name == "three_q" || name.StartsWith("custom")) One(cam, bp, yaw, new Vector3(e.x * L, e.y, e.z * L), new Vector3(a.x * L, a.y, a.z * L), fov, pre + name + ".png");
            cam.transform.SetPositionAndRotation(p0, r0); cam.fieldOfView = f0; cam.nearClipPlane = n0;
        }

        static void One(Camera cam, Vector3 bp, Quaternion yaw, Vector3 e, Vector3 a, float fov, string file)
        {
            var we = bp + yaw * new Vector3(e.x, e.y, -e.z); var wa = bp + yaw * new Vector3(a.x, a.y, -a.z);
            if (we.y < 0.12f) we.y = 0.12f;
            cam.transform.SetPositionAndRotation(we, Quaternion.LookRotation(wa - we, Vector3.up)); cam.fieldOfView = fov;
            var rt = RenderTexture.GetTemporary(_w, _h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture; cam.targetTexture = rt;
            int warm = Environment.GetEnvironmentVariable("FOILLAB_BOW_QUICK") == "1" ? 2 : 3; for (int k = 0; k < warm; k++) cam.Render();   // TAA / exposure history settles after the camera jump
            cam.targetTexture = prev;
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(_w, _h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, _w, _h), 0, 0); tex.Apply();
            RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(_dir, file), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}

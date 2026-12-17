// BoatRealismCapture.cs — deterministic first-person captures of a boat in Test Mode, for before / after realism reviews.
//   Unity.exe -batchmode -projectPath <p> -buildTarget Win64 -executeMethod FoilLab.EditorTools.BoatRealismCapture.Begin   (no -nographics)
// Env: FOILLAB_CAP_BOATS "imoca,ac40,ac75,ac72" (class ids), FOILLAB_CAP_TAG "before" | "after", FOILLAB_CAP_DIR (default Logs/BoatRealismCaptures; Temp is wiped on editor exit),
//      FOILLAB_CAP_SIZE "1600x900", FOILLAB_CAP_HOUR local hours (default 18.6: low golden-hour sun), FOILLAB_CAP_MASK=1 also writes deck_top.png (see below).
// Lighting is fixed (hour, glass-calm sea, boat frozen at the origin) and the five cameras are boat-local, derived only from the boat's own
// parameters (hull length, deck height, helm profile, mast), so a before and an after pass see exactly the same frames:
//   1 helm / captain's POV   2 cockpit + hardware close-up   3 foredeck looking aft   4 grazing light along the deck   5 rig and sails, looking up
// Camera frame: sim boat frame (+x bow, +y up, +z starboard) -> Unity local (x, y, -z) on the posed boat.
// FOILLAB_CAP_MASK=1 also writes <tag>_decktop.png: an orthographic plan view with the walk map (regions, blockers, stations) drawn over the render.
using System;
using System.Collections.Generic;
using System.IO;
using FoilLab.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoilLab.EditorTools
{
    [InitializeOnLoad]
    public static class BoatRealismCapture
    {
        const string Key = "FoilLabBoatCap", IdxKey = "FoilLabBoatCapIdx";
        static string[] _boats; static string _tag, _dir; static int _w = 1600, _h = 900; static float _hour = 18.6f;
        static int _idx; static double _t0; static int _phase;   // 0 launching, 1 waiting for scene, 2 settle, 3 shoot

        static BoatRealismCapture() { if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick; }

        public static void Begin()
        {
            SessionState.SetBool(Key, true); SessionState.SetInt(IdxKey, 0);
            EditorSceneManager.OpenScene("Assets/FoilLab/Scenes/FoilLab.unity");
            EditorApplication.EnterPlaymode();
        }

        /// <summary>For an editor that is already open (batchmode can't share the project): reads Temp/BoatRealismCaptures/request.txt, one line "tag boat,boat,..." (e.g. "before imoca,ac40"), and runs it.</summary>
        [MenuItem("FoilLab/Capture/Boat realism request")]
        public static void BeginFromRequest()
        {
            var f = "Temp/BoatRealismCaptures/request.txt";
            if (!File.Exists(f)) { Debug.LogError("BoatRealismCapture: " + f + " missing"); return; }
            var parts = File.ReadAllText(f).Trim().Split(' ');
            Environment.SetEnvironmentVariable("FOILLAB_CAP_TAG", parts[0]); Environment.SetEnvironmentVariable("FOILLAB_CAP_BOATS", parts[1]);
            Environment.SetEnvironmentVariable("FOILLAB_CAP_MASK", "1");
            _boats = null; _idx = 0; _phase = 0;
            SessionState.SetBool(Key, true); SessionState.SetInt(IdxKey, 0);
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void Env()
        {
            _boats = (Environment.GetEnvironmentVariable("FOILLAB_CAP_BOATS") ?? "imoca").Split(',');
            _tag = Environment.GetEnvironmentVariable("FOILLAB_CAP_TAG") ?? "before";
            _dir = Environment.GetEnvironmentVariable("FOILLAB_CAP_DIR") ?? "Logs/BoatRealismCaptures";   // not Temp: Unity wipes Temp when the editor exits, and the capture exits the editor when done
            var sz = (Environment.GetEnvironmentVariable("FOILLAB_CAP_SIZE") ?? "1600x900").Split('x'); _w = int.Parse(sz[0]); _h = int.Parse(sz[1]);
            float.TryParse(Environment.GetEnvironmentVariable("FOILLAB_CAP_HOUR") ?? "18.6", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _hour);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            if (_boats == null) { Env(); _idx = SessionState.GetInt(IdxKey, 0); _phase = 0; }
            if (_idx >= _boats.Length) { SessionState.SetBool(Key, false); CaptureExit.Done("BoatRealismCapture", 0); return; }
            var run = UnityEngine.Object.FindFirstObjectByType<SimRunner>();
            if (_phase == 0)
            {   // the SailTest hand-off: Test Mode, then a scene reload (statics survive an in-play scene load)
                FoilLabLaunch.InGame = true; FoilLabLaunch.TestMode = true; FoilLabLaunch.Game = "lake"; FoilLabLaunch.Boat = _boats[0];
                FoilLabLaunch.Lake = "cda"; FoilLabLaunch.Map = null; FoilLabLaunch.Gfx = "ultra"; FoilLabLaunch.Look = "default";
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                _phase = 1; _t0 = EditorApplication.timeSinceStartup; return;
            }
            if (run == null || run.Sim == null || LookDevMode.Instance == null) { if (EditorApplication.timeSinceStartup - _t0 > 120) Fail("scene never reached Test Mode"); return; }
            string id = _boats[_idx];
            if (_phase == 1)
            {
                run.Paused = false; run.SwapBoatClass(id); LookDevMode.Instance.OnBoatSwapped();
                LookDevMode.Instance.ExternalCamera = true; LookDevMode.Instance.CaptureSetup(_hour, 0f, false);
                _phase = 2; _t0 = EditorApplication.timeSinceStartup; return;
            }
            if (_phase == 2)
            {   // let the glb load, the sea and the sail settle, then freeze for the shots
                if (EditorApplication.timeSinceStartup - _t0 < 14) return;
                LookDevMode.Instance.CaptureSetup(_hour, 0f, true); _phase = 3; _t0 = EditorApplication.timeSinceStartup; return;
            }
            if (EditorApplication.timeSinceStartup - _t0 < 2) return;
            ShootBoat(run, id);
            _idx++; SessionState.SetInt(IdxKey, _idx); _phase = 1;
        }

        static void Fail(string why) { Debug.LogError("BoatRealismCapture: " + why); SessionState.SetBool(Key, false); CaptureExit.Done("BoatRealismCapture", 1); }

        /// <summary>The five boat-local eye points and aim points (sim frame), from the boat's parameters alone.</summary>
        public static (Vector3 eye, Vector3 aim, float fov)[] Views(BoatParams b)
        {
            var p = CameraModel.ProfileFor(b); var h = b.Hull;
            float L = (float)h.Length, deckY = (float)Math.Max(h.DeckY, h.TramY), mastX = (float)b.Rig.MastX, mastTop = (float)b.Rig.MastTopY;
            float hx = (float)p.HelmX, hy = (float)p.HelmDeckY, eye = (float)p.HelmEyeH, rz = (float)p.HelmRailZ;
            float beamHalf = Mathf.Max(0.4f, (float)p.BeamOverall * 0.5f);
            return new[]
            {
                (new Vector3(hx, hy + eye, rz), new Vector3(0.5f * L, deckY + 0.3f, 0), 80f),                                        // 1 helm
                (new Vector3(hx + 1.1f, hy + 1.25f, 0.2f * rz), new Vector3(hx - 0.1f, hy + 0.1f, 0.8f * rz), 75f),                 // 2 cockpit / hardware
                (new Vector3(0.36f * L, deckY + 1.5f, 0), new Vector3(-0.15f * L, deckY + 1.0f, 0), 75f),                           // 3 foredeck looking aft
                (new Vector3(-0.22f * L, deckY + 0.2f, 0.45f * beamHalf), new Vector3(0.3f * L, deckY + 0.02f, 0.3f * beamHalf), 65f), // 4 grazing deck
                (new Vector3(hx + 0.6f, hy + 1.0f, 0), new Vector3(mastX, 0.5f * (deckY + mastTop), 0), 85f),                       // 5 rig, looking up
                // extras (FOILLAB_CAP_EXTRA=1): 6 standing in the cockpit looking forward at the cockpit's forward bulkhead, 7 close on the helm hardware
                (new Vector3(hx - 0.4f, hy + 1.65f, 0), new Vector3(hx + 3.2f, hy + 0.75f, 0), 70f),
                (new Vector3(hx + 0.9f, hy + 0.9f, 0.35f * rz), new Vector3(hx - 0.3f, hy + 0.35f, rz), 60f),
                // 8 high over the foredeck looking aft at the mast and coachroof (the sunset foredeck reference)
                (new Vector3(0.44f * L, deckY + 2.8f, 0.8f), new Vector3(0.12f * L, deckY, 0.1f), 64f),
                // 9 player-height on the foredeck looking aft (the in-game foredeck reference)
                (new Vector3(0.40f * L, deckY + 1.7f, 0f), new Vector3(0f, deckY + 0.5f, 0f), 70f),
                // 10 the coachroof and its windows from the foredeck, slightly to starboard
                (new Vector3(0.06f * L, deckY + 1.5f, 1.7f), new Vector3(-0.17f * L, deckY + 0.8f, 0f), 62f),
                // 11 astern: the transom and the rudders from behind and above
                (new Vector3(-0.78f * L, deckY + 2.2f, 3.2f), new Vector3(-0.5f * L, deckY - 0.2f, 0f), 62f),
            };
        }

        // UV audit: texel density (uv area / surface area) over the mesh's triangles, as p5 / median / p95 relative to the median, plus the share of
        // triangles with collapsed UVs. A spread far from 1 means stretched or squashed texture across the part.
        static string UvStretch(Mesh mesh, Vector3 scale)
        {
            if (mesh == null || !mesh.isReadable) return "uv n/a";
            var v = mesh.vertices; var uv = mesh.uv; var t = mesh.triangles; if (uv == null || uv.Length != v.Length || t.Length == 0) return "uv none";
            var d = new List<float>(t.Length / 3); int dead = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = Vector3.Scale(v[t[i]], scale), b = Vector3.Scale(v[t[i + 1]], scale), c = Vector3.Scale(v[t[i + 2]], scale);
                float wa = Vector3.Cross(b - a, c - a).magnitude; if (wa < 1e-8f) continue;
                Vector2 p = uv[t[i]], q = uv[t[i + 1]], w = uv[t[i + 2]];
                float ua = Mathf.Abs((q.x - p.x) * (w.y - p.y) - (w.x - p.x) * (q.y - p.y));
                if (ua < 1e-10f) { dead++; continue; }
                d.Add(ua / wa);
            }
            if (d.Count == 0) return $"uv collapsed ({dead} tris)";
            d.Sort(); float med = d[d.Count / 2];
            return $"uv p5 {d[d.Count / 20] / med:0.00} p95 {d[d.Count * 19 / 20] / med:0.00} dead {100f * dead / (dead + d.Count):0}%";
        }

        static void ShootBoat(SimRunner run, string id)
        {
            var cam = Camera.main; if (cam == null) { Fail("no main camera"); return; }
            var dir = Path.Combine(_dir, id); Directory.CreateDirectory(dir);
            run.GetInterpolatedPose(out var pos, out var rot);
            var cbv = UnityEngine.Object.FindFirstObjectByType<ClassBoatView>(); var root = cbv != null ? cbv.ActiveRoot : null;
            if (root != null) { Debug.Log($"BoatRealismCapture: {id} pose {pos} {rot.eulerAngles} vs drawn root {root.position} {root.rotation.eulerAngles}"); pos = root.position; rot = root.rotation; }   // the drawn boat is the truth
            if (Environment.GetEnvironmentVariable("FOILLAB_CAP_DUMP") == "1" && root != null)
            {   // every part: renderer, material, colour / roughness / metal, size, and the kind BoatMaterialDetails gave it
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var m = r.sharedMaterial; if (m == null) continue;
                    var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                    Vector3 Lmin = Vector3.positiveInfinity, Lmax = Vector3.negativeInfinity; var bb = r.bounds;
                    for (int ci = 0; ci < 8; ci++) { var lp = Quaternion.Inverse(rot) * (new Vector3((ci & 1) == 0 ? bb.min.x : bb.max.x, (ci & 2) == 0 ? bb.min.y : bb.max.y, (ci & 4) == 0 ? bb.min.z : bb.max.z) - pos); Lmin = Vector3.Min(Lmin, lp); Lmax = Vector3.Max(Lmax, lp); }
                    var mf = r.GetComponent<MeshFilter>(); var uvs = UvStretch(mf != null ? mf.sharedMesh : null, r.transform.lossyScale);
                    if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable && Environment.GetEnvironmentVariable("FOILLAB_CAP_PROBE") == r.name)
                    {   // a profile of the part along the centreline band (|z| < 0.3): per 0.25 m of x, the lowest and highest point (sim frame)
                        var mv = mf.sharedMesh.vertices; var lo = new SortedDictionary<int, Vector2>();
                        foreach (var v0 in mv) { var lp = Quaternion.Inverse(rot) * (r.transform.TransformPoint(v0) - pos); if (Mathf.Abs(lp.z) > 0.3f) continue; int key = Mathf.FloorToInt(lp.x * 4); lo[key] = lo.TryGetValue(key, out var o) ? new Vector2(Mathf.Min(o.x, lp.y), Mathf.Max(o.y, lp.y)) : new Vector2(lp.y, lp.y); }
                        foreach (var kv in lo) Debug.Log($"PROBE {r.name} x {kv.Key / 4f:0.00} y {kv.Value.x:0.00}..{kv.Value.y:0.00}");
                    }
                    var chain = ""; for (var t = r.transform.parent; t != null && t != root; t = t.parent) chain += t.name + "<"; Debug.Log($"PART {id} | {r.name} [{chain}] | {m.name} | rgb {c.r:0.00},{c.g:0.00},{c.b:0.00} r{(m.HasProperty("_Roughness") ? m.GetFloat("_Roughness") : -1):0.00} m{(m.HasProperty("_Metalness") ? m.GetFloat("_Metalness") : -1):0.00} | size {r.bounds.size.x:0.0}x{r.bounds.size.y:0.0}x{r.bounds.size.z:0.0} | {BoatMaterialDetails.Classify(r.name, m)} | {uvs} | simX {Lmin.x:0.00}..{Lmax.x:0.00} y {Lmin.y:0.00}..{Lmax.y:0.00} z {-Lmax.z:0.00}..{-Lmin.z:0.00}");
                }
            }
            var views = Views(run.Sim.Boat);
            var (p0, r0, f0, n0) = (cam.transform.position, cam.transform.rotation, cam.fieldOfView, cam.nearClipPlane);
            cam.nearClipPlane = 0.03f;
            int nViews = Environment.GetEnvironmentVariable("FOILLAB_CAP_EXTRA") == "1" ? views.Length : 5;
            for (int i = 0; i < nViews; i++)
            {
                var (e, a, fov) = views[i];
                var we = pos + rot * new Vector3(e.x, e.y, -e.z); var wa = pos + rot * new Vector3(a.x, a.y, -a.z);
                cam.transform.SetPositionAndRotation(we, Quaternion.LookRotation(wa - we, rot * Vector3.up)); cam.fieldOfView = fov;
                Shoot(cam, Path.Combine(dir, $"{_tag}_{i + 1}.png"));
            }
            if (Environment.GetEnvironmentVariable("FOILLAB_CAP_MASK") == "1") DeckTopDown(cam, run, pos, rot, Path.Combine(dir, $"{_tag}_decktop.png"));
            cam.transform.SetPositionAndRotation(p0, r0); cam.fieldOfView = f0; cam.nearClipPlane = n0;
            Debug.Log($"BoatRealismCapture: {id} {_tag} {nViews} shots -> {dir}");
        }

        // Plan view straight down over the boat's own up axis, framed to the hull, with the walk map burned into the PNG: regions green, blockers red,
        // stations yellow crosses (helm seat cyan), step edges where neighbouring region floors differ by more than StepUp magenta. Pixels are drawn on the
        // CPU from camera projections, so it works the same on any render pipeline.
        static void DeckTopDown(Camera cam, SimRunner run, Vector3 pos, Quaternion rot, string file)
        {
            var layout = DeckLayouts.For(run.Sim.Boat); if (layout == null) return;
            float L = (float)run.Sim.Boat.Hull.Length;
            cam.orthographic = true; cam.orthographicSize = Mathf.Max(L * 0.56f, 2.5f); cam.aspect = (float)_w / _h;   // the whole hull, bow up the frame
            cam.transform.SetPositionAndRotation(pos + rot * new Vector3(0, 30, 0), Quaternion.LookRotation(-(rot * Vector3.up), rot * Vector3.right));
            Shoot(cam, file, tex =>
            {
                // viewport, not screen: the RT is not the game view
                Vector2 P(double x, double z, double y = 1.0) { var s = cam.WorldToViewportPoint(pos + rot * new Vector3((float)x, (float)y, -(float)z)); return new Vector2(s.x * _w, s.y * _h); }
                foreach (var r in layout.Regions)
                    for (int i = 0; i < r.X.Length; i++) { int j = (i + 1) % r.X.Length; Line(tex, P(r.X[i], r.Z[i], r.FloorY), P(r.X[j], r.Z[j], r.FloorY), Color.green); }
                foreach (var k in layout.Blockers)
                {
                    var c = new[] { P(k.X0, k.Z0), P(k.X1, k.Z0), P(k.X1, k.Z1), P(k.X0, k.Z1) };
                    for (int i = 0; i < 4; i++) Line(tex, c[i], c[(i + 1) % 4], Color.red);
                }
                foreach (var st in layout.Stations)
                {
                    var q = P(st.X, st.Z); Line(tex, q + Vector2.left * 8, q + Vector2.right * 8, Color.yellow); Line(tex, q + Vector2.down * 8, q + Vector2.up * 8, Color.yellow);
                    if (st.Kind == DeckStationKind.Helm) { var s2 = P(st.SeatX, st.SeatZ); Line(tex, s2 + Vector2.left * 8, s2 + Vector2.right * 8, Color.cyan); Line(tex, s2 + Vector2.down * 8, s2 + Vector2.up * 8, Color.cyan); }
                }
                for (int a = 0; a < layout.Regions.Count; a++)
                    for (int b2 = a + 1; b2 < layout.Regions.Count; b2++)
                    {
                        var A = layout.Regions[a]; var B = layout.Regions[b2];
                        if (Math.Abs(A.FloorY - B.FloorY) > layout.StepUp) Debug.LogWarning($"BoatRealismCapture: {layout.ClassId} regions '{A.Name}' ({A.FloorY:0.00}) and '{B.Name}' ({B.FloorY:0.00}) differ by more than StepUp {layout.StepUp:0.00}");
                    }
            });
            cam.orthographic = false;
        }

        static void Line(Texture2D t, Vector2 a, Vector2 b, Color c)
        {
            int n = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y))); if (n > 4000) return;
            for (int i = 0; i <= n; i++)
            {
                var p = n == 0 ? a : Vector2.Lerp(a, b, (float)i / n);
                for (int dx = 0; dx < 2; dx++) for (int dy = 0; dy < 2; dy++) { int x = (int)p.x + dx, y = (int)p.y + dy; if (x >= 0 && y >= 0 && x < t.width && y < t.height) t.SetPixel(x, y, c); }
            }
        }

        static void Shoot(Camera cam, string file, Action<Texture2D> draw = null)
        {
            var rt = RenderTexture.GetTemporary(_w, _h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(_w, _h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, _w, _h), 0, 0); if (draw != null) draw(tex); tex.Apply();
            RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(file, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}

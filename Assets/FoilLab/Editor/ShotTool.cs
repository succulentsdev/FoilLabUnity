// ShotTool.cs — headless screenshots for look work: opens the scene, plays it, and writes PNGs of the main camera at fixed times.
//   Unity.exe -batchmode -projectPath <p> -executeMethod FoilLab.EditorTools.ShotTool.Begin   (no -nographics: it needs the GPU)
// Env: FOILLAB_SHOT_DIR (output folder), FOILLAB_SHOT_MAP / FOILLAB_SHOT_LAKE (fantasy map or lake id), FOILLAB_SHOT_TIMES ("8,14,20" seconds of play), FOILLAB_SHOT_SIZE ("1920x1080"), FOILLAB_SHOT_SUN (sun elevation deg), FOILLAB_SHOT_GODRAYS (god rays density, 0 = off), FOILLAB_SHOT_DIAG (volfog / localfog / cloudlayer off), FOILLAB_SHOT_ORBIT=1 (after the last shot, look around from the boat), FOILLAB_SHOT_LOOK (fixed viewpoint, see below).
using System;
using System.IO;
using UnityEditor;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FoilLab.EditorTools
{
    [InitializeOnLoad]
    public static class ShotTool
    {
        const string Key = "FoilLabShot";
        static bool _reloaded; static double _t0; static int _next; static float[] _times; static string _dir; static int _w = 1920, _h = 1080;

        [Serializable]
        sealed class CaptureMetadata
        {
            public string image, venue, requestedSun, requestedTimes, skyPreset, profile, climate;
            public string requestedSky, skyShown, exposureMode;   // requested FOILLAB_SHOT_SKY, the HDRI HdriSkyManager.Shown reports, the exposure mode actually in force
            public int width, height, warmRenders;
            public float fieldOfView, actualSunElevation, waterClarity, waterSss;
            public float requestedFixedEv100 = float.NaN, presetEv100 = float.NaN;   // FOILLAB_SHOT_FIXED_EV100 (NaN = auto exposure), the shown preset's authored EV100
            public Vector3 cameraPosition;
            public Quaternion cameraRotation;
            public float[] worldToCamera, projection;
        }

        static float[] MatrixValues(Matrix4x4 m)
        {
            var v = new float[16]; int i = 0;
            for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) v[i++] = m[r, c];
            return v;
        }

        static ShotTool() { if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick; }

        public static void Begin()
        {
            // Also reset when launched from an already-open editor (the headless runner starts a fresh process).
            _reloaded = false; _t0 = 0; _next = 0; _times = null; _dir = null; _sunLocked = false; _skyOk = false; _skyT0 = 0;
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene("Assets/FoilLab/Scenes/FoilLab.unity");
            CleanupLeftovers();
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FOILLAB_SHOT_MAP")) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FOILLAB_SHOT_LAKE"))) FoilLabFillLists.FillAll();   // the committed scene has no lake / map lists: fill them as a build does
            EditorApplication.EnterPlaymode();
        }

        static void Finish(int exitCode)
        {
            SessionState.SetBool(Key, false);
            if (Environment.GetEnvironmentVariable("FOILLAB_SHOT_KEEP_EDITOR") == "1")
            {
                // Let a connected editor finish the capture and return to Edit mode instead of quitting.
                EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
                return;
            }
            CaptureExit.Done("ShotTool", exitCode);
        }

        static void CaptureWithoutCasters(Camera cam, int index)
        {
            // Fixed EV prevents the camera histogram compensating when shadows disappear.
            var host = new GameObject("Shadow verification");
            var volume = host.AddComponent<Volume>();
            volume.priority = 10000;
            volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = profile;
            var exposure = profile.Add<Exposure>();
            exposure.mode.Override(ExposureMode.Fixed);
            exposure.fixedExposure.Override(11.5f);
            var casters = new System.Collections.Generic.Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode>();
            try
            {
                Shoot(cam, $"casters{index}.png");
                foreach (var renderer in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    var mode = renderer.shadowCastingMode;
                    if (mode != UnityEngine.Rendering.ShadowCastingMode.On && mode != UnityEngine.Rendering.ShadowCastingMode.TwoSided) continue;
                    casters.Add(renderer, mode);
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                Debug.Log($"ShotTool shadow control: disabled {casters.Count} mesh casters");
                Shoot(cam, $"no-casters{index}.png");
            }
            finally
            {
                foreach (var pair in casters) pair.Key.shadowCastingMode = pair.Value;
            }
            Shoot(cam, $"restored{index}.png");
            volume.enabled = false;
            UnityEngine.Object.Destroy(profile);
            UnityEngine.Object.Destroy(host);
        }

        static bool _sunLocked, _skyOk; static double _skyT0;
        const double SkyTimeoutSeconds = 60;

        // Destroy fixed-exposure / shadow-check volumes and profiles left from an earlier run (or saved into the scene).
        static void CleanupLeftovers()
        {
            if (_fixedEv != null) UnityEngine.Object.DestroyImmediate(_fixedEv);
            if (_fixedEvProfile != null) UnityEngine.Object.DestroyImmediate(_fixedEvProfile);
            _fixedEv = null; _fixedEvProfile = null;
            foreach (var v in UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (v != null && (v.gameObject.name == "ShotTool fixed exposure" || v.gameObject.name == "Shadow verification"))
                {
                    var p = v.sharedProfile; var go = v.gameObject;
                    UnityEngine.Object.DestroyImmediate(go);
                    if (p != null && string.IsNullOrEmpty(AssetDatabase.GetAssetPath(p))) UnityEngine.Object.DestroyImmediate(p);
                }
        }

        // Selects the requested HDRI and returns true once HdriSkyManager exists, is Ready and Shown matches. Fails the run on timeout.
        static bool SkyReady(string requestedSky)
        {
            if (_skyOk) return true;
            if (_skyT0 == 0) _skyT0 = EditorApplication.timeSinceStartup;
            var m = UnityEngine.Object.FindFirstObjectByType<HdriSkyManager>();
            string why;
            if (m == null) why = "HdriSkyManager not in scene";
            else
            {
                m.Init();
                if (!m.Ready) why = "HdriSkyManager not Ready (library/cubemap not loaded)";
                else
                {
                    int idx = -1;
                    for (int i = 0; i < m.library.presets.Length; i++)
                        if (string.Equals(m.library.presets[i].name, requestedSky, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
                    if (idx < 0) { Debug.LogError($"ShotTool: requested HDRI preset not found in library: {requestedSky}"); Finish(1); return false; }
                    m.SetPreset(idx, true);
                    var shown = m.Shown;
                    if (shown != null && string.Equals(shown.name, requestedSky, StringComparison.OrdinalIgnoreCase))
                    { _skyOk = true; Debug.Log($"ShotTool: selected HDRI preset by name: {requestedSky}"); return true; }
                    why = $"Shown is {(shown != null ? shown.name : "null")}";
                }
            }
            if (EditorApplication.timeSinceStartup - _skyT0 > SkyTimeoutSeconds)
            { Debug.LogError($"ShotTool: timed out after {SkyTimeoutSeconds:0}s waiting for HDRI '{requestedSky}' ({why}); aborting instead of capturing the wrong sky"); Finish(1); }
            return false;
        }

        // FOILLAB_SHOT_FIXED_EV100=<ev>: a top-priority global volume pins HDRP exposure to Fixed at that EV100 for every capture, so A/A pairs
        // cannot drift with the auto-exposure histogram. Unset = the player's auto exposure.
        static UnityEngine.GameObject _fixedEv; static VolumeProfile _fixedEvProfile;
        static float? FixedEv100 => float.TryParse(Environment.GetEnvironmentVariable("FOILLAB_SHOT_FIXED_EV100"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ev) ? ev : (float?)null;
        static void ApplyFixedEv()
        {
            if (_fixedEv != null || FixedEv100 == null) return;
            _fixedEv = new GameObject("ShotTool fixed exposure");
            var volume = _fixedEv.AddComponent<Volume>(); volume.priority = 20000; volume.isGlobal = true;
            _fixedEvProfile = ScriptableObject.CreateInstance<VolumeProfile>(); volume.sharedProfile = _fixedEvProfile;
            var exposure = _fixedEvProfile.Add<Exposure>();
            exposure.mode.Override(ExposureMode.Fixed); exposure.fixedExposure.Override(FixedEv100.Value);
            Debug.Log($"ShotTool: fixed exposure EV100 {FixedEv100.Value:0.00}");
        }

        static void Shoot(Camera cam, string file)
        {
            var weather = UnityEngine.Object.FindFirstObjectByType<WeatherDriver>()?.Weather;
            var water = UnityEngine.Object.FindFirstObjectByType<EnvironmentView>()?.WaterMaterial;
            // FOILLAB_SHOT_WATERPROPS="_SpecularAA=0;_FoldSafe=0": per-run float overrides on the water material, for A/B toggles
            var wp = Environment.GetEnvironmentVariable("FOILLAB_SHOT_WATERPROPS");
            if (!string.IsNullOrEmpty(wp) && water != null)
                foreach (var kv in wp.Split(';'))
                {
                    var p = kv.Split('=');
                    if (p.Length == 2 && water.HasProperty(p[0]) && float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pv)) { water.SetFloat(p[0], pv); Debug.Log($"ShotTool water {p[0]} = {pv}"); }
                }
            if (weather != null && water != null)
                Debug.Log($"ShotTool lighting: climate {weather.Climate}, sun {weather.Sun.ElevationDeg:F2}, clarity {water.GetFloat("_Clarity")}, SSS {water.GetFloat("_SSSIntensity")}");
            var probe = UnityEngine.Object.FindFirstObjectByType<UnityEngine.Rendering.HighDefinition.HDAdditionalReflectionData>();
            if (probe != null) Debug.Log($"ShotTool probe: {probe.name} texture {probe.texture?.width}");
            var rt = RenderTexture.GetTemporary(_w, _h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture; cam.targetTexture = rt;
            // FOILLAB_SHOT_WARM=n: n extra renders first, so TAA / exposure history settles after the camera jumps to a look view
            // (one render after a jump ghosts bright history into soft white blobs)
            int warm = int.TryParse(Environment.GetEnvironmentVariable("FOILLAB_SHOT_WARM"), out var wn) ? wn : 0;
            var sw = new System.Diagnostics.Stopwatch(); int timed = 0;
            for (int k = 0; k < warm; k++) { if (k >= warm / 2) { sw.Start(); cam.Render(); sw.Stop(); timed++; } else cam.Render(); }
            cam.Render(); cam.targetTexture = prev;
            // perf line: CPU-side ms per camera render over the settled half of the warm renders (render thread + GPU sync in the editor:
            // a rough proxy, not a player frame time), the editor's stats for the last render, and the tree instances per LOD
            { var mc = MapEnvironmentController.Instance; var rr = UnityEngine.Object.FindFirstObjectByType<SimRunner>(); var oc = rr != null && rr.Waves != null ? rr.Waves.Ocean : null;
              Debug.Log($"ShotTool sea: profile {(mc != null && mc.Active != null ? mc.Active.name : "none")}, lake {FoilLabLaunch.Lake}, regime {(oc != null ? oc.Params.Regime.ToString() : "n/a")}, swell Hs {(oc != null ? oc.Params.SwellHs : 0):0.0}, tws {(rr != null && rr.Sim != null ? rr.Sim.Ctl.Tws : 0):0.0} kt"); }
            Debug.Log($"ShotTool perf {file}: render {(timed > 0 ? sw.Elapsed.TotalMilliseconds / timed : -1):0.0} ms, batches {UnityStats.batches}, draw calls {UnityStats.drawCalls}, setpass {UnityStats.setPassCalls}, " +
                      $"tris {UnityStats.triangles / 1e6:0.00} M, trees lod0 {TerrainView.TreesLod0} lod1 {TerrainView.TreesLod1} far {TerrainView.TreesFar}");
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(_w, _h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, _w, _h), 0, 0); tex.Apply();
            RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
            var imagePath = Path.Combine(_dir, file);
            File.WriteAllBytes(imagePath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            var sky = UnityEngine.Object.FindFirstObjectByType<HdriSkyManager>()?.Shown;
            var profile = MapEnvironmentController.Instance != null ? MapEnvironmentController.Instance.Active : null;
            var metadata = new CaptureMetadata {
                image = file, venue = FoilLabLaunch.Lake,
                requestedSun = Environment.GetEnvironmentVariable("FOILLAB_SHOT_SUN"),
                requestedTimes = Environment.GetEnvironmentVariable("FOILLAB_SHOT_TIMES"),
                width = _w, height = _h, warmRenders = warm,
                fieldOfView = cam.fieldOfView, cameraPosition = cam.transform.position, cameraRotation = cam.transform.rotation,
                worldToCamera = MatrixValues(cam.worldToCameraMatrix), projection = MatrixValues(cam.projectionMatrix),
                skyPreset = sky != null ? sky.name : "unknown", requestedSky = Environment.GetEnvironmentVariable("FOILLAB_SHOT_SKY"),
                skyShown = sky != null ? sky.name : "unknown", presetEv100 = sky != null ? sky.ev100 : float.NaN,
                requestedFixedEv100 = FixedEv100 ?? float.NaN, exposureMode = _fixedEv != null ? "Fixed" : "Auto",
                profile = profile != null ? profile.name : "unknown",
                climate = weather != null ? weather.Climate.ToString() : "unknown",
                actualSunElevation = weather != null ? (float)weather.Sun.ElevationDeg : float.NaN,
                waterClarity = water != null ? water.GetFloat("_Clarity") : float.NaN,
                waterSss = water != null ? water.GetFloat("_SSSIntensity") : float.NaN
            };
            File.WriteAllText(Path.ChangeExtension(imagePath, ".json"), JsonUtility.ToJson(metadata, true));
        }

        // FOILLAB_SHOT_DIAG=volfog | localfog | cloudlayer | bloom | fwclouds: switches one HDRP atmosphere layer off, to tell which one draws an artefact in the frame
        static void Diag(string what)
        {
            if (string.IsNullOrEmpty(what)) return;
            foreach (var vol in UnityEngine.Object.FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None))
            {
                var p = vol.profile; if (p == null) continue;
                if (what == "volfog" && p.TryGet(out UnityEngine.Rendering.HighDefinition.Fog f)) f.enableVolumetricFog.Override(false);
                if (what == "cloudlayer" && p.TryGet(out UnityEngine.Rendering.HighDefinition.CloudLayer c)) c.opacity.Override(0f);
                if (what == "bloom" && p.TryGet(out UnityEngine.Rendering.HighDefinition.Bloom b)) b.intensity.Override(0f);
            }
            if (what == "fwclouds") foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name.Contains("Cloud")) r.enabled = false;
            if (what == "localfog") foreach (var lf in UnityEngine.Object.FindObjectsByType<UnityEngine.Rendering.HighDefinition.LocalVolumetricFog>(FindObjectsSortMode.None)) lf.enabled = false;
            if (what.StartsWith("destroyfog=")) foreach (var lf in UnityEngine.Object.FindObjectsByType<UnityEngine.Rendering.HighDefinition.LocalVolumetricFog>(FindObjectsSortMode.None)) { Debug.Log($"LOCALFOG {lf.gameObject.name} active {lf.gameObject.activeInHierarchy} size {lf.parameters.size} mfp {lf.parameters.meanFreePath}"); if (lf.gameObject.name.Contains(what.Substring(11))) UnityEngine.Object.Destroy(lf.gameObject); }
            if (what == "destroylocalfog") foreach (var lf in UnityEngine.Object.FindObjectsByType<UnityEngine.Rendering.HighDefinition.LocalVolumetricFog>(FindObjectsSortMode.None)) UnityEngine.Object.Destroy(lf.gameObject);
            if (what == "novol" || what == "nofx")
            {
                var hd = Camera.main != null ? Camera.main.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>() : null;
                if (hd != null)
                {
                    hd.customRenderingSettings = true;
                    var F = UnityEngine.Rendering.HighDefinition.FrameSettingsField.Volumetrics;
                    hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)F] = true; hd.renderingPathCustomFrameSettings.SetEnabled(F, false);
                    if (what == "nofx")
                    {
                        foreach (var f2 in new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.CustomPass, UnityEngine.Rendering.HighDefinition.FrameSettingsField.ScreenSpaceShadows })
                        { hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f2] = true; hd.renderingPathCustomFrameSettings.SetEnabled(f2, false); }
                    }
                }
            }
            if (what == "list")
                foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                { var sh = r.sharedMaterial != null && r.sharedMaterial.shader != null ? r.sharedMaterial.shader.name : "?"; if (r.enabled && r.gameObject.activeInHierarchy && sh != "FoilLab/Terrain" && !sh.StartsWith("Universal") && !sh.StartsWith("HDRP/Lit")) Debug.Log($"LIST {r.gameObject.name} [{sh}] {r.GetType().Name} sz {r.bounds.size.x:0}x{r.bounds.size.y:0}x{r.bounds.size.z:0} at {r.bounds.center}"); }
            if (what.StartsWith("kill=")) { var key = what.Substring(5); foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.gameObject.name.Contains(key) || (r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name.Contains(key))) r.enabled = false; }
            Debug.Log($"ShotTool diag: {what} off");
        }

        // The water grid, sky and atmosphere dome snap to the camera in EnvironmentView.LateUpdate. A look view jumps the camera and renders in the same
        // frame, so they stayed at the boat (1+ km away) and the capture showed bare seabed: run that update for the new position first.
        static void FollowCamera(Camera cam)
        {
            var ev = UnityEngine.Object.FindFirstObjectByType<EnvironmentView>(); if (ev == null) return;
            var m = typeof(EnvironmentView).GetMethod("LateUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            for (int k = 0; k < 2; k++) m?.Invoke(ev, null);
        }

        // FOILLAB_SHOT_DIAG=ray: logs every renderer whose bounds a ray through the streak pixels crosses
        static void RayProbe(Camera cam)
        {
            foreach (var px in new[] { (920, 440), (1010, 440), (1140, 440), (1280, 440) })
            {
                var ray = cam.ViewportPointToRay(new Vector3(px.Item1 / 1920f, 1f - px.Item2 / 1080f, 0));
                var hits = new System.Collections.Generic.List<string>();
                foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    if (r.enabled && r.gameObject.activeInHierarchy && r.bounds.IntersectRay(ray, out float d) && d > 30f)
                        hits.Add($"{d:0}m {r.gameObject.name} [{(r.sharedMaterial != null && r.sharedMaterial.shader != null ? r.sharedMaterial.shader.name : "?")}] size {r.bounds.size.x:0}x{r.bounds.size.y:0}x{r.bounds.size.z:0}");
                hits.Sort(); Debug.Log($"RAY {px}: " + string.Join(" | ", hits.GetRange(0, Math.Min(hits.Count, 14))));
            }
        }

        // FOILLAB_SHOT_BOWCAM="dist,height,bearing[,aim];…": after each timed shot, a boat-relative view per entry, bowcamN_K.png. bearing in
        // degrees from the bow (0 dead ahead, +90 starboard beam), aim metres forward of the boat's centre the camera looks at (default 1).
        // Logs each hull / ama's emitter (wet, immersion, speed) so the bow-wave gating can be read next to the frame.
        static void BowCam(Camera cam)
        {
            var spec = Environment.GetEnvironmentVariable("FOILLAB_SHOT_BOWCAM");
            var r = UnityEngine.Object.FindFirstObjectByType<SimRunner>();
            if (string.IsNullOrEmpty(spec) || r == null || r.Sim == null) return;
            var o = r.Sim.Out;
            var sb = new System.Text.StringBuilder($"ShotTool hulls {o.BoatClass} {o.SpeedKt:0.0} kt roll {o.Roll * 57.3:0.0}° flight {o.Flight:0.00}:");
            for (int i = 0; i < o.HullCount; i++) { var h = o.Hulls[i]; sb.Append($" [{i}{(h.Ama ? " ama" : "")} z {h.CentreZ:0.00} wet {h.Wet} imm {h.Immersion:0.000} spd {h.Speed:0.0}/{h.HullSpeed:0.0}]"); }
            Debug.Log(sb.ToString());
            var (p0, r0) = (cam.transform.position, cam.transform.rotation);
            double ch = Math.Cos(o.Heading), sh = Math.Sin(o.Heading);
            var views = spec.Split(';');
            for (int k = 0; k < views.Length; k++)
            {
                var v = Array.ConvertAll(views[k].Split(','), x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture));
                double b = v[2] * Math.PI / 180, aim = v.Length > 3 ? v[3] : 1;
                // web frame: bow (cos ψ, −sin ψ), starboard (sin ψ, cos ψ)
                double fx = ch, fz = -sh, sx = sh, sz = ch;
                double px = o.Px + (fx * Math.Cos(b) + sx * Math.Sin(b)) * v[0], pz = o.Pz + (fz * Math.Cos(b) + sz * Math.Sin(b)) * v[0];
                cam.transform.position = SimToUnity.Point(px, v[1], pz);
                cam.transform.LookAt(SimToUnity.Point(o.Px + fx * aim, v.Length > 4 ? v[4] : 0.3, o.Pz + fz * aim));   // optional 5th value: aim height (m), e.g. 4 for the sail
                FollowCamera(cam);
                Shoot(cam, $"bowcam{_next}_{k}.png");
            }
            cam.transform.SetPositionAndRotation(p0, r0);
        }

        // FOILLAB_SHOT_SUNCAM=1: boat-POV views framed on the hull with the sun off to one side (50 deg off the view axis, so no sun disc in frame
        // but the glitter sheen and warm light cross the water): sunboat_0 sun on the left, sunboat_1 sun on the right. The camera stands 9 m off the
        // hull centre, 2.5 m up, looking at the hull.
        static void SunCam(Camera cam)
        {
            var r = UnityEngine.Object.FindFirstObjectByType<SimRunner>();
            if (Environment.GetEnvironmentVariable("FOILLAB_SHOT_SUNCAM") != "1" || r == null || r.Sim == null) return;
            Light sun = RenderSettings.sun;
            if (sun == null) foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional && (sun == null || l.intensity > sun.intensity)) sun = l;
            if (sun == null) { Debug.LogError("ShotTool: no sun light"); return; }
            var toSun = -sun.transform.forward; toSun.y = 0; toSun.Normalize();
            var o = r.Sim.Out;
            var hull = SimToUnity.Point(o.Px, 1.0, o.Pz);
            var (p0, r0) = (cam.transform.position, cam.transform.rotation);
            float[] yaws = { 50f, -50f };
            for (int k = 0; k < yaws.Length; k++)
            {
                var viewDir = Quaternion.Euler(0, yaws[k], 0) * toSun;   // horizontal view direction, rotated off the sun
                cam.transform.position = hull - viewDir * 9f + Vector3.up * 1.5f;
                cam.transform.LookAt(hull);
                FollowCamera(cam);
                Debug.Log($"ShotTool suncam {k}: sun az {Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg:0}, view az {Mathf.Atan2(viewDir.x, viewDir.z) * Mathf.Rad2Deg:0}, boat heading {o.Heading * 57.3:0}");
                Shoot(cam, $"sunboat_{k}.png");
            }
            cam.transform.SetPositionAndRotation(p0, r0);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            var map = Environment.GetEnvironmentVariable("FOILLAB_SHOT_MAP");   // a fantasy map id or "dreaming-river": set the launch state the menu would, then reload the scene
            if (Environment.GetEnvironmentVariable("FOILLAB_SHOT_HEAVY") == "1") MapEnvironmentProfile.HeavySwellOverride = true;   // Open-Ocean / Heavy Swell sea state
            var lake = Environment.GetEnvironmentVariable("FOILLAB_SHOT_LAKE");   // a lake / venue id: the same, for the lake game
            if ((!string.IsNullOrEmpty(map) || !string.IsNullOrEmpty(lake)) && !_reloaded)
            {
                _reloaded = true; FoilLabLaunch.InGame = true;
                if (!string.IsNullOrEmpty(map)) { FoilLabLaunch.Game = "fantasy"; FoilLabLaunch.Map = map; } else { FoilLabLaunch.Game = "lake"; FoilLabLaunch.Lake = lake; FoilLabLaunch.Map = null; } FoilLabLaunch.Gfx = Environment.GetEnvironmentVariable("FOILLAB_SHOT_GFX") ?? "high";
                FoilLabBakedStream.LoadSceneWithVenue(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex, FoilLabLaunch.Lake, FoilLabLaunch.Map);
                _t0 = EditorApplication.timeSinceStartup; return;
            }
            var skyWanted = Environment.GetEnvironmentVariable("FOILLAB_SHOT_SKY");
            if (!string.IsNullOrEmpty(skyWanted) && !SkyReady(skyWanted)) return;   // wait (bounded) for the sky manager; fails the run on timeout
            if (_times == null)
            {
                _dir =Environment.GetEnvironmentVariable("FOILLAB_SHOT_DIR") ?? "Shots"; Directory.CreateDirectory(_dir);
                var t = (Environment.GetEnvironmentVariable("FOILLAB_SHOT_TIMES") ?? "8,14,20").Split(',');
                _times = Array.ConvertAll(t, s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
                var sz = (Environment.GetEnvironmentVariable("FOILLAB_SHOT_SIZE") ?? "1920x1080").Split('x'); _w = int.Parse(sz[0]); _h = int.Parse(sz[1]);
                var run = UnityEngine.Object.FindFirstObjectByType<SimRunner>(); if (run != null) run.Paused = false;   // the title menu pauses the sim
                if (Environment.GetEnvironmentVariable("FOILLAB_SHOT_PROFILE") == "1" && MapEnvironmentController.Instance == null) new GameObject("MapEnvironmentController").AddComponent<MapEnvironmentController>();   // the map profile (sea regime, water look): the headless session does not install it
                if (float.TryParse(Environment.GetEnvironmentVariable("FOILLAB_SHOT_TWS"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tws) && run != null && run.Sim != null)
                { run.Sim.SetControls(new FoilLab.Sim.ControlPatch { Tws = tws }); if (run.Settings != null) run.Settings.controls.Tws = tws; }   // true wind (kt)
                var gr = Environment.GetEnvironmentVariable("FOILLAB_SHOT_GODRAYS");   // god rays density (the graphics panel's slider, default 0.02): 0 switches the shafts off, for telling them from sky / cloud artefacts
                if (!string.IsNullOrEmpty(gr) && UnityEngine.Object.FindFirstObjectByType<EnvironmentView>() is EnvironmentView ev) ev.Godrays.Density = float.Parse(gr, System.Globalization.CultureInfo.InvariantCulture);
                Diag(Environment.GetEnvironmentVariable("FOILLAB_SHOT_DIAG"));
            // FOILLAB_SHOT_VLOOK="Golden Hour" (or "off" = the map's own look): pins the F7 visual look; the saved PlayerPrefs pick otherwise decides it
            var vl = Environment.GetEnvironmentVariable("FOILLAB_SHOT_VLOOK");
            if (!string.IsNullOrEmpty(vl) && UnityEngine.Object.FindFirstObjectByType<VisualPresets>() is VisualPresets vp)
            {
                if (vl == "off") { if (vp.Current != -1) vp.Off(); }
                else for (int i = 0; i < VisualPresets.Looks.Length; i++) if (VisualPresets.Looks[i].Name == vl && vp.Current != i) { vp.Select(i); break; }
            }
                var boat = Environment.GetEnvironmentVariable("FOILLAB_SHOT_BOAT");   // a boat class id (hobie16, corsairF27, ac75…): swapped in where the boat is
                if (!string.IsNullOrEmpty(boat) && run != null) run.SwapBoatClass(boat);
                // the look views render in one tick, right after the camera jumps: pick tree LODs for them from the start
                var lk = Environment.GetEnvironmentVariable("FOILLAB_SHOT_LOOK");
                if (!string.IsNullOrEmpty(lk) && GeoFrame.For(FoilLabLaunch.Lake) is GeoFrame lf)
                    foreach (var view in lk.Split(';'))
                    {
                        var v = Array.ConvertAll(view.Split(','), x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)); var a = lf.ToWeb(v[0], v[1]);
                        TerrainView.LodFocus.Add(SimToUnity.Point(a.x, v[2], a.y));
                    }
                _t0 = EditorApplication.timeSinceStartup;
            }
            // Startup presets and the venue profile both set the clock after scene load.
            if (!_sunLocked && EditorApplication.timeSinceStartup - _t0 >= 1.0)
            {
                var sun = Environment.GetEnvironmentVariable("FOILLAB_SHOT_SUN");   // sun elevation in degrees (afternoon side): 50 = midday, 5 = golden hour
                if (!string.IsNullOrEmpty(sun) && UnityEngine.Object.FindFirstObjectByType<WeatherDriver>() is WeatherDriver wd && wd.Weather != null)
                { VisualPresets.SetSunElevation(wd.Weather, double.Parse(sun, System.Globalization.CultureInfo.InvariantCulture), false); wd.Weather.Clock.Paused = true; }
                _sunLocked = true;
                ApplyFixedEv();
                var shown = UnityEngine.Object.FindFirstObjectByType<HdriSkyManager>()?.Shown;
                Debug.Log($"ShotTool: HdriSkyManager.Shown = {(shown != null ? shown.name : "null")}, requested {Environment.GetEnvironmentVariable("FOILLAB_SHOT_SKY") ?? "(none)"}");
                if (!string.IsNullOrEmpty(skyWanted) && (shown == null || !string.Equals(shown.name, skyWanted, StringComparison.OrdinalIgnoreCase)))
                { Debug.LogError($"ShotTool: sky changed away from '{skyWanted}' before the first shot (Shown {(shown != null ? shown.name : "null")}); aborting"); Finish(1); return; }
            }
            if (_next >= _times.Length) { Finish(0); return; }
            if (EditorApplication.timeSinceStartup - _t0 < _times[_next]) return;
            var cam = Camera.main;
            if (cam == null) { Debug.LogError("ShotTool: no main camera"); Finish(1); return; }
            Shoot(cam, $"shot_{_next}_{_times[_next]:0}s.png");
            BowCam(cam);
            SunCam(cam);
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
                var (p0, r0) = (cam.transform.position, cam.transform.rotation);
                var views = look.Split(';');
                void RenderViews(bool check)
                {
                    for (int index = 0; index < views.Length; index++)
                    {
                        var v = Array.ConvertAll(views[index].Split(','), x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture));
                        var from = gf.ToWeb(v[0], v[1]);
                        var to = gf.ToWeb(v[3], v[4]);
                        cam.transform.position = SimToUnity.Point(from.x, v[2], from.y);
                        cam.transform.LookAt(SimToUnity.Point(to.x, v[5], to.y));
                        FollowCamera(cam);
                        if (check) CaptureWithoutCasters(cam, index);
                        else
                        {
                            if (Environment.GetEnvironmentVariable("FOILLAB_SHOT_DIAG") == "ray") RayProbe(cam);
                            Shoot(cam, $"look{index}.png");
                        }
                    }
                }
                RenderViews(false);
                if (Environment.GetEnvironmentVariable("FOILLAB_SHOT_SHADOW_CHECK") == "1") RenderViews(true);
                cam.transform.SetPositionAndRotation(p0, r0);
            }
            var r = UnityEngine.Object.FindFirstObjectByType<SimRunner>();
            Debug.Log($"ShotTool shot {_next}: frame {Time.frameCount} simT {(r != null && r.Sim != null ? r.Sim.Out.T : -1):0.0} speedKt {(r != null && r.Sim != null ? r.Sim.Out.SpeedKt : -1):0.0} ride {(r != null && r.Sim != null ? r.Sim.Out.Ride : -1):0.00}");
            _next++;
        }
    }
}

// LookDevSailingRig.cs — the deterministic look-dev rig of the LookDev_Sailing scene (FoilLab > LookDev > Capture sailing).
// On Play it hands the scene to Test Mode (the boat pinned at the origin on the live sea, LookDevMode), then for each wind preset
// freezes one repeatable state and renders four fixed, boat-relative views to lossless PNGs, plus <preset>.json with the state, the
// sun, the water driver's uniforms, the water material and every active HDRP Volume override.
//   State locked per capture: venue + date + local hour (so sun azimuth / elevation), true wind (6 / 12 / 20 kt and the sea that goes
//   with it), the sea's seed (WaveModel.SEA.Seed, fixed in code), sim / wave time (St.T set, then a fixed number of 120 Hz steps from a
//   reset at the origin), optionally a fixed exposure (EV100).
//   Not locked: cloud drift (WeatherDriver advances clouds on real time even with the clock paused); spectral-ocean FFT thread timing.
// Views (sim boat frame: +x bow, +y up, +z starboard; leeward from the apparent wind's side):
//   1 sky       wide, 30° vertical FOV, 4 m up behind the boat, looking toward the sun's azimuth just above the horizon (glint path, haze); the boat is hidden
//   2 bow       1.5 m off the leeward bow, 0.8 m + 0.6 x wave height above the water (stays dry in heavy), looking aft along the hull (crests, foam, hull/water contact)
//   3 helm      eye height on the windward rail, forward over the deck / trampoline to mast, telltales and leech
//   4 macro     close on the mast foot, gelcoat and hardware, narrow FOV under direct sun
//   5 water low ~0.9 m (3 ft) off the surface, 12 m out to windward, looking out to sea; the boat is hidden for this shot
//   6 orbit     ~6 m (20 ft) up on the windward aft quarter at the orbit camera's default distance, looking at the boat
//   7 wake overhead  the drone shot: portrait 3:4, straight down from ~4 boat lengths up (~20 m on a Hobie 16), bow up near the top edge,
//                    the wake filling the lower ~60% of the frame (wake views: 7 and 8 only shoot when FOILLAB_LOOKDEV_VIEWS names them,
//                    e.g. the "catamaran wake" menu)
//   8 wake helm aft  first person from the helm's eye on the windward rail, looking back over the transom at the wake
//   9 wake overhead close  the same drone angle 1.5x closer (frame 2.2 boat lengths tall, ~13 m up on a Hobie 16): the boat and the
//                    first boat length or so of wake, bow still ~8% from the top
//   (the crew is hidden in the wake views)
// Env (all optional): FOILLAB_LOOKDEV_BOAT (hobie16), FOILLAB_LOOKDEV_PRESETS ("calm,medium,heavy"),
//   FOILLAB_LOOKDEV_VIEWS (view names, comma separated; default views 1-6), FOILLAB_LOOKDEV_HOUR (15.5),
//   FOILLAB_LOOKDEV_DOY (172), FOILLAB_LOOKDEV_SEATIME (100 s), FOILLAB_LOOKDEV_SIZE (native game view, else 1920x1080),
//   FOILLAB_LOOKDEV_LOOK (the F7 look, "Cumulus Afternoon"), FOILLAB_LOOKDEV_EV100 ("auto" = the player's auto exposure; default 14), FOILLAB_LOOKDEV_DIR (Temp/LookDevSailing),
//   FOILLAB_LOOKDEV_CLOUDSHADOW_AB (1: every view again with the cloud shadow off, <view>_nocloudshadow.png).
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    public sealed class LookDevSailingRig : MonoBehaviour
    {
        // BoatKt: the forward speed held through the settle and the shots (the boat really travels, so the wake, bow wave and spray are in
        // frame; moored, none of them exist). FOILLAB_LOOKDEV_SPEED overrides it for every preset (0 = moored).
        // Amp: optional wave-height scale (WaveModel.SetAmpScale, 1 = 0.6 m); NaN keeps the one Test Mode's wind slider gives (WaveM / 0.6)
        public struct Preset
        {
            public string Name; public float Kt, BoatKt, Amp; public Func<WaterLook> Look;
            public Preset(string n, float k, float b, Func<WaterLook> l, float amp = float.NaN) { Name = n; Kt = k; BoatKt = b; Look = l; Amp = amp; }
        }
        public static readonly Preset[] Presets = { new Preset("calm", 6f, 5f, WaterLook.Calm), new Preset("medium", 12f, 9f, WaterLook.Medium), new Preset("heavy", 20f, 13f, WaterLook.Stormy),
            // the catamaran wake set (FoilLab > LookDev > Catamaran wake, one menu item each): each wind / sea with its own boat speed; named only on request
            new Preset("wake_slow", 5f, 3f, LightAirSea, 0.18f), new Preset("wake_medium", 12f, 9f, WaterLook.Medium), new Preset("wake_fast", 20f, 16f, WaterLook.Stormy),
            // the slow sweep (FoilLab > LookDev > Catamaran wake - Slow sweep): wake_slow's light-air sea at a drift, 1, 2 and 4 kt (3 kt is wake_slow)
            new Preset("wake_0p5kt", 5f, 0.5f, LightAirSea, 0.18f), new Preset("wake_1kt", 5f, 1f, LightAirSea, 0.18f),
            new Preset("wake_2kt", 5f, 2f, LightAirSea, 0.18f), new Preset("wake_4kt", 5f, 4f, LightAirSea, 0.18f) };

        /// <summary>wake_slow's sea, matched to a drone photo of a Hobie 16 in a light breeze on sheltered water: no swell, only short, low
        /// wind wavelets (a few cm) with soft rounded facets, faint gust patches, a glossy surface, deep teal, no whitecaps.</summary>
        public static WaterLook LightAirSea() => new WaterLook
        {
            WindKt = 5f, SwellHeightM = 0f, SwellWavelengthM = 20f, Choppiness = 0.45f, DirectionalSpreadDeg = 40f, PeakSpreadFrac = 0.6f,
            CrossSwellWeight = 0f, CrossSwellAngleDeg = 35f, SwellAngleFromWindDeg = 0f, WindSeaScale = 0.5f, GroupAmp = 0.05f,
            CapillaryStrength = 1.0f, CapillaryScale = 1.2f, CapillaryScroll = 0.5f, CapillaryFade = 110f, WindCouple = 0.1f,
            GustStrength = 0.7f, GustScale = 40f, SpecAA = 1f, RoughFloor = 0.0015f, MinSmooth = 0.88f, MaxSmooth = 0.96f,
            Turbidity = 2.2f, SSSIntensity = 0.8f, SSSPower = 3f, SSSColor = new Color(0.05f, 0.45f, 0.35f, 1f),
            OnsetKt = 20f, ThresholdSigma = 5f, Coverage = 0f, BreakScale = 35f, LaceContrast = 3f, StreakLength = 3f,
            FoamDecaySec = 1.5f, FoamSmoothness = 0.25f, TrailOpacity = 0f, DebugMask = 0,
        };

        public static readonly string[] ViewNames = { "1_sky", "2_bow", "3_helm", "4_macro", "5_water_low", "6_water_orbit", "7_wake_overhead", "8_wake_helm_aft", "9_wake_overhead_close" };
        const int DefaultViews = 6;   // 7 / 8 (the wake pair) only when FOILLAB_LOOKDEV_VIEWS asks for them

        public string Boat = "hobie16";
        public float LocalHour = 15.5f;
        public int DayOfYear = 172;
        public string LookName = "Cumulus Afternoon";   // the F7 look whose weather and grade the captures use
        public double SeaTime = 100.0;
        public int SettleSteps = 20 * FoilSim.Hz;   // 20 s of sim from the reset, so heave / pitch / roll and the sea's smoothing settle
        public double LiveSeconds = 14.0;           // moving boat: seconds sailed live before the shots (wake length = speed x this)
        public double ResetTwa = 100.0;             // true wind angle (deg) every preset resets on
        public double RippleClock = 18.7;           // the water's ripple clock at the shots: it runs on real time from Play, through the shader warm-up
        public int TaaFrames = 8;                   // renders per shot, so temporal AA / history converge on the new view

        /// <summary>Set by the capture once every preset is written (the editor driver exits on it).</summary>
        public static bool Done { get; private set; }
        public static string OutDir { get; private set; }

        readonly Transform[] _marks = new Transform[ViewNames.Length];
        readonly float[] _fov = new float[ViewNames.Length];
        GameObject _ev;

        static string Env(string k, string d) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        static bool Wanted(int v)
        {
            var e = Env("FOILLAB_LOOKDEV_VIEWS", ""); if (e.Length == 0) return v < DefaultViews;
            return Array.IndexOf(e.Split(','), ViewNames[v]) >= 0;
        }

        IEnumerator Start()
        {
            Done = false; _running = true;
#if UNITY_EDITOR
            // a shader edited since the last run would otherwise be shot as the editor's cyan placeholder while it compiles
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
            Boat = Env("FOILLAB_LOOKDEV_BOAT", Boat);
            LocalHour = F(Env("FOILLAB_LOOKDEV_HOUR", LocalHour.ToString(CultureInfo.InvariantCulture)));
            DayOfYear = int.Parse(Env("FOILLAB_LOOKDEV_DOY", DayOfYear.ToString()));
            SeaTime = F(Env("FOILLAB_LOOKDEV_SEATIME", SeaTime.ToString(CultureInfo.InvariantCulture)));
            if (!FoilLabLaunch.TestMode)
            {   // the SailTest hand-off (statics survive an in-play scene load); the reloaded scene's rig carries on
                FoilLabLaunch.InGame = true; FoilLabLaunch.TestMode = true; FoilLabLaunch.Game = "lake"; FoilLabLaunch.Boat = Boat;
                FoilLabLaunch.Lake = "cda"; FoilLabLaunch.Map = null; FoilLabLaunch.Gfx = "ultra"; FoilLabLaunch.Look = "default";
                SceneManager.LoadScene(SceneManager.GetActiveScene().path);
                yield break;
            }
            float t0 = Time.realtimeSinceStartup;
            SimRunner run = null;
            while ((run = FindFirstObjectByType<SimRunner>()) == null || run.Sim == null || LookDevMode.Instance == null || WeatherDriver.Instance == null)
            {
                if (Time.realtimeSinceStartup - t0 > 120) { Debug.LogError("LookDevSailingRig: scene never reached Test Mode"); yield break; }
                yield return null;
            }
            var look = LookDevMode.Instance; look.ExternalCamera = true;
            _run = run; run.Stepped -= HoldUpright; run.Stepped += HoldUpright;
            if (run.Sim.Boat == null || !string.Equals(FoilLabLaunch.Boat, Boat, StringComparison.OrdinalIgnoreCase)) { run.SwapBoatClass(Boat); look.OnBoatSwapped(); }
            ApplyFixedEv();
            // Test Mode pins the Golden Hour look (a 6° sun); Lock() then moves the clock, so the capture must name the look whose
            // weather it wants. The grade itself follows the sun's real height (VisualPresets.GradeWeight).
            LookName = Env("FOILLAB_LOOKDEV_LOOK", LookName);
            yield return null; yield return null;   // VisualPresets.Start pins Test Mode's default look on its first frame: pick after it
            var vp = FindFirstObjectByType<VisualPresets>();
            if (vp == null || !vp.SelectByName(LookName, false)) Debug.LogWarning("LookDevSailingRig: look '" + LookName + "' not applied");
            yield return new WaitForSecondsRealtime(12f);   // glb load, sail cloth, terrain / probes

            OutDir = Path.Combine(Env("FOILLAB_LOOKDEV_DIR", "Temp/LookDevSailing"), DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(OutDir);
            var want = Env("FOILLAB_LOOKDEV_PRESETS", "calm,medium,heavy").Split(',');
            foreach (var p in Presets)
            {
                if (Array.IndexOf(want, p.Name) < 0) continue;
                Lock(run, look, p);
                if (_boatKt > 0.05f)
                {   // the wake field, foam trails and spray advance per rendered frame, so a moving boat has to sail live for them to
                    // exist: run unfrozen up to the capture time, then freeze and land on the exact step (the sea stays repeatable)
                    look.Freeze = false;
                    float w0 = Time.realtimeSinceStartup;
                    while (run.Sim.St.T < SeaTime - 0.1 && Time.realtimeSinceStartup - w0 < 90f) yield return null;
                    look.Freeze = true; run.Paused = true;
                    int left = Mathf.RoundToInt((float)((SeaTime - run.Sim.St.T) * FoilSim.Hz));
                    if (left > 0) run.StepManual(left);
                }
                for (int i = 0; i < 3; i++) yield return null;   // EnvironmentView / boat views pick up the new state
                yield return new WaitForEndOfFrame();
                PlaceMarks(run);
                var cam = Camera.main;
#if UNITY_EDITOR
                // an edited shader's first frames are the editor's cyan placeholder: let every view ask for its variants, then wait them out
                for (int v = 0; v < ViewNames.Length; v++) if (Wanted(v)) Shoot(cam, v, null);
                float c0 = Time.realtimeSinceStartup;
                while (UnityEditor.ShaderUtil.anythingCompiling && Time.realtimeSinceStartup - c0 < 180f) yield return null;
#endif
                {   // the ripple clock has run for however long Play and the warm-up took: put it on a fixed value for the shots
                    var envV = FindFirstObjectByType<EnvironmentView>();
                    var drvV = envV != null ? typeof(EnvironmentView).GetField("_driver", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(envV) : null;
                    var rt = drvV?.GetType().GetField("_rippleT", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (rt != null) { rt.SetValue(drvV, RippleClock); yield return null; yield return new WaitForEndOfFrame(); }
                    else Debug.LogWarning("LookDevSailingRig: ripple clock not found, ambient ripples will differ between runs");
                }
                for (int v = 0; v < ViewNames.Length; v++) if (Wanted(v)) Shoot(cam, v, Path.Combine(OutDir, $"{p.Name}_{ViewNames[v]}.png"));
                File.WriteAllText(Path.Combine(OutDir, p.Name + ".json"), Dump(run, look, p));
                if (Env("FOILLAB_LOOKDEV_CLOUDSHADOW_AB", "") == "1")
                {   // the same views again with HDRP's volumetric cloud shadow off (the cloud shapes drift a little in between: real-time wind)
                    var sky = FindFirstObjectByType<SkyWeatherController>();
                    if (sky != null)
                    {
                        sky.cloudShadows = false;
                        for (int i = 0; i < 4; i++) yield return null;
                        yield return new WaitForEndOfFrame();
                        for (int v = 0; v < ViewNames.Length; v++) if (Wanted(v)) Shoot(cam, v, Path.Combine(OutDir, $"{p.Name}_{ViewNames[v]}_nocloudshadow.png"));
                        sky.cloudShadows = true;
                        for (int i = 0; i < 4; i++) yield return null;
                    }
                }
                Debug.Log($"LookDevSailingRig: {p.Name} ({p.Kt} kt) -> {OutDir}");
            }
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = true;
#endif
            _running = false; Done = true;
        }

        /// <summary>LightAirSea's water tints (WaterStyleControls.deepTint / shallowTint): dark teal from overhead, green-teal toward the horizon.</summary>
        public static readonly Color LightAirDeep = new Color(0.07f, 0.30f, 0.31f), LightAirShallow = new Color(0.14f, 0.62f, 0.50f);
        Color _deep0, _shallow0; bool _tint0;

        /// <summary>The repeatable state: clock, wind and sea, then the boat reset at the origin and stepped a fixed count from a fixed sim time.</summary>
        void Lock(SimRunner run, LookDevMode look, Preset p)
        {
            look.CaptureSetupKt(LocalHour, p.Kt, true);
            if (!float.IsNaN(p.Amp) && run.Waves != null) run.Waves.SetAmpScale(p.Amp);   // before the tuner rebuilds the sea
            var tuner = FindFirstObjectByType<WaterVisualTuner>();
            if (tuner != null) { tuner.Preset = WaterPresetKind.Custom; tuner.Look = p.Look(); tuner.OverrideSea = true; tuner.Apply(); }
            else Debug.LogWarning("LookDevSailingRig: no WaterVisualTuner, preset water look not applied");
            // the light-air sea is sheltered green-teal water (the drone and helm references), not the default style's blue
            var wsc = FindFirstObjectByType<WaterStyleControls>();
            if (wsc != null)
            {
                if (!_tint0) { _deep0 = wsc.deepTint; _shallow0 = wsc.shallowTint; _tint0 = true; }
                bool lightAir = p.Look == (Func<WaterLook>)LightAirSea;
                wsc.deepTint = lightAir ? LightAirDeep : _deep0; wsc.shallowTint = lightAir ? LightAirShallow : _shallow0;
            }
            // the clouds drift on real-time wind, so their shadow on the water differs run to run: one wake capture sat in shade
            // (no sun glints at all), the next in sun. The wake set is shot in open sun.
            var skyCtl = FindFirstObjectByType<SkyWeatherController>();
            if (skyCtl != null) skyCtl.cloudShadows = !p.Name.StartsWith("wake_");
            var clk = WeatherDriver.Instance.Weather.Clock; clk.Paused = true; clk.DayOfYear = DayOfYear; clk.SetLocalHours(LocalHour);
            // wind shifts off (as HelmSequenceCapture does): the reset takes its heading from the shift of the moment, left over from
            // however long play ran before this, and the helm then follows the shifting wind
            // and the wind angle set outright: on the tiller the sim keeps writing the angle it is sailing into the controls, so
            // the reset would start from wherever she happened to be pointing
            run.Sim.SetControls(new ControlPatch { Shift = 0, Twa = ResetTwa }); run.StepManual(1);
            run.Sim.St.T = SeaTime - SettleSteps / (double)FoilSim.Hz;
            var sp = Env("FOILLAB_LOOKDEV_SPEED", ""); _boatKt = sp.Length > 0 ? F(sp) : p.BoatKt;
            look.SpeedKt = _boatKt;
            run.ResetInPlace(new ResetOptions { Controls = new ControlPatch { Twa = ResetTwa }, U0 = _boatKt * 0.514444, Px = 0.0, Pz = 0.0 });   // the step above let the tiller write the sailed TWA back into Ctl.Twa: the reset applies it just before PsiForTwa
            // a moving boat holds its reset heading (FOILLAB_LOOKDEV_FREE_HEADING=1 lets it yaw, e.g. to shoot a turn): left free, three
            // identical runs ended 13 degrees apart, and the sun's angle on the water and the wake's track with them
            // (less the weather's veer of the moment, which the reset folds into the heading and which runs on real time)
            double veer = run.Sim.Ctl.Yaw == YawMode.Classic || double.IsNaN(run.Sim.St.ShiftNow) ? 0.0 : run.Sim.St.ShiftNow;
            look.HoldPsi = _boatKt > 0.05f && Env("FOILLAB_LOOKDEV_FREE_HEADING", "") != "1" ? run.Sim.St.Psi + veer : (double?)null;
            if (_boatKt > 0.05f) { run.Sim.St.T = SeaTime - LiveSeconds; run.StepManual(1); }   // sailed live from here (Start)
            else run.StepManual(SettleSteps);
        }

        public float MaxHeelDeg = 10f;   // the boat is pinned in place, so in heavy air the sails would capsize it: heel is clamped to this
        SimRunner _run; float _boatKt; bool _running;
        void OnDestroy() { if (_run != null) _run.Stepped -= HoldUpright; }
#if UNITY_EDITOR
        // a script reload ends the play session, so a running capture cannot finish: stop it here and say so, rather than leave the driver waiting
        void OnEnable() => UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += StopForReload;
        void OnDisable() => UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= StopForReload;
        void StopForReload()
        {
            if (_running) Debug.LogWarning("LookDevSailingRig: assembly reload, capture stopped before it finished (no JSON for the preset in progress; run the capture again)");
            _running = false; StopAllCoroutines();
            UnityEditor.ShaderUtil.allowAsyncCompilation = true;
            if (_run != null) _run.Stepped -= HoldUpright;
        }
#endif
        void HoldUpright(SimOutput o)
        {
            var st = _run.Sim.St; double max = MaxHeelDeg * Mathf.Deg2Rad;
            if (st.Ph > max) { st.Ph = max; if (st.P > 0) st.P = 0; }
            else if (st.Ph < -max) { st.Ph = -max; if (st.P < 0) st.P = 0; }
        }

        static int Lee(SimRunner run)
        {   // FOILLAB_LOOKDEV_LEE port|starboard overrides; else assumes Awa > 0 = wind over starboard, so leeward is port (-z). Check 2_bow once.
            var o = Env("FOILLAB_LOOKDEV_LEE", ""); if (o == "port") return -1; if (o == "starboard") return 1;
            return run.Sim.Out.Awa >= 0 ? -1 : 1;
        }

        /// <summary>The four boat-local views from the boat's own parameters (sim frame), placed as child transforms of the rig.</summary>
        void PlaceMarks(SimRunner run)
        {
            var b = run.Sim.Boat; var h = b.Hull; var pr = CameraModel.ProfileFor(b);
            float L = (float)h.Length, deckY = (float)Math.Max(h.DeckY, h.TramY), mastX = (float)b.Rig.MastX, mastTop = (float)b.Rig.MastTopY;
            float half = Mathf.Max(0.4f, (float)pr.BeamOverall * 0.5f), lee = Lee(run);
            float hx = (float)pr.HelmX, hy = (float)pr.HelmDeckY, eye = (float)pr.HelmEyeH, rail = Mathf.Abs((float)pr.HelmRailZ);
            var views = new (Vector3 e, Vector3 a, float fov)[]
            {
                (Vector3.zero, Vector3.zero, 30f),                                                                                            // 1 sky: placed in world below
                (new Vector3(0.48f * L, 0.8f + 0.6f * (LookDevMode.Instance != null ? LookDevMode.Instance.WaveMetres : 0.5f), lee * (half + 1.5f)), new Vector3(0.1f * L, 0.05f, lee * half * 0.85f), 55f),                    // 2 bow
                (new Vector3(hx, hy + eye, -lee * rail), new Vector3(mastX + 0.4f * L, deckY + 0.35f * (mastTop - deckY), 0f), 75f),         // 3 helm
                (new Vector3(mastX - 1.1f, deckY + 1.0f, lee * 0.9f), new Vector3(mastX, deckY + 0.45f, 0f), 32f),                           // 4 macro
                (Vector3.zero, Vector3.zero, 60f),                                                                                            // 5 water low: placed in world below
                (Vector3.zero, Vector3.zero, 45f),                                                                                            // 6 water orbit: placed in world below
                (Vector3.zero, Vector3.zero, 45f),                                                                                            // 7 wake overhead: placed in world below
                (new Vector3(hx, hy + eye, -lee * rail), new Vector3(hx - L - 25f, -0.5f, lee * 3f), 75f),                                  // 8 helm aft: astern over the transom, toward the wake
                (Vector3.zero, Vector3.zero, 45f),                                                                                            // 9 wake overhead close: placed in world below
            };
            run.GetInterpolatedPose(out var pos, out var rot);
            var cbv = FindFirstObjectByType<ClassBoatView>(); if (cbv != null && cbv.ActiveRoot != null) { pos = cbv.ActiveRoot.position; rot = cbv.ActiveRoot.rotation; }
            for (int i = 0; i < ViewNames.Length; i++)
            {
                if (_marks[i] == null) { _marks[i] = new GameObject("Cam" + ViewNames[i]).transform; _marks[i].SetParent(transform, false); }
                _fov[i] = views[i].fov;
                if (i == 0)
                {   // toward the sun's azimuth, horizon a third up the frame
                    var sun = SunLight(); var toSun = sun != null ? -sun.transform.forward : Vector3.forward; toSun.y = 0; if (toSun.sqrMagnitude < 1e-4f) toSun = Vector3.forward;
                    toSun.Normalize(); var e0 = pos - toSun * (0.6f * L + 6f) + Vector3.up * 4f;
                    _marks[i].SetPositionAndRotation(e0, Quaternion.LookRotation(Quaternion.AngleAxis(-5f, Vector3.Cross(Vector3.up, toSun)) * toSun, Vector3.up));
                    continue;
                }
                if (i == 6 || i == 8)
                {   // matched to a drone reference of a Hobie 16 (portrait 3:4): straight down, bow up, the frame ~3.3 boat lengths tall at the
                    // water, its centre (the nadir) 0.38 L astern of the transoms, so the bow sits ~8% from the top and the transoms ~38% down.
                    // With the 45° vertical FOV that puts the camera ~4 L up (~20 m on the Hobie 16; the mast head just leaves the top edge).
                    var fwd = rot * Vector3.right; fwd.y = 0; fwd = fwd.sqrMagnitude < 1e-4f ? Vector3.forward : fwd.normalized;
                    // 9_wake_overhead_close is the same shot 1.5x closer: the frame 2.2 L tall, the bow kept ~8% from the top.
                    float frame = i == 6 ? 3.3f : 2.2f;
                    float height = 0.5f * frame * L / Mathf.Tan(0.5f * views[i].fov * Mathf.Deg2Rad);
                    var centre = new Vector3(pos.x, 0f, pos.z) + fwd * (0.5f - 0.42f * frame) * L;   // the sim origin is mid-length (bow at +L/2)
                    _marks[i].SetPositionAndRotation(centre + Vector3.up * height, Quaternion.LookRotation(Vector3.down, fwd));
                    continue;
                }
                if (i >= 4 && i <= 5)
                {   // level frames on the boat's heading (no heel / pitch), heights above the mean sea surface (world y 0)
                    var fwd = rot * Vector3.right; fwd.y = 0; fwd = fwd.sqrMagnitude < 1e-4f ? Vector3.forward : fwd.normalized;
                    var side = Vector3.Cross(Vector3.up, fwd) * -lee;   // windward
                    var flat = new Vector3(pos.x, 0f, pos.z);
                    if (i == 4)
                    {   // ~3 ft off the water, 12 m out on the windward beam, looking out to sea away from the boat (the boat is hidden too)
                        var e4 = flat + side * (half + 12f) + Vector3.up * 0.9f; var d4 = (side + 0.35f * fwd).normalized;
                        _marks[i].SetPositionAndRotation(e4, Quaternion.LookRotation(Quaternion.AngleAxis(6f, Vector3.Cross(Vector3.up, d4)) * d4, Vector3.up));
                    }
                    else
                    {   // ~20 ft up on the windward aft quarter, at the orbit camera's default distance, looking at the boat
                        float dist = Mathf.Clamp(L * 1.7f + 3f, 4f, 60f);
                        var e5 = flat + (-fwd * 0.7f + side * 0.7f).normalized * dist + Vector3.up * 6.1f;
                        _marks[i].SetPositionAndRotation(e5, Quaternion.LookRotation(flat + Vector3.up * 0.5f - e5, Vector3.up));
                    }
                    continue;
                }
                Vector3 we = pos + rot * new Vector3(views[i].e.x, views[i].e.y, -views[i].e.z), wa = pos + rot * new Vector3(views[i].a.x, views[i].a.y, -views[i].a.z);
                _marks[i].SetPositionAndRotation(we, Quaternion.LookRotation(wa - we, rot * Vector3.up));
            }
        }

        /// <summary>Turns off every renderer on or around the boat (hull, rig, sails, cloth, crew, spray), whatever view built it: anything whose
        /// bounds sit within the boat's reach and are not sea / sky / terrain sized. Returns them to turn back on.</summary>
        static System.Collections.Generic.List<Renderer> HideBoat()
        {
            var list = new System.Collections.Generic.List<Renderer>();
            var run = FindFirstObjectByType<SimRunner>(); if (run == null || run.Sim == null) return list;
            run.GetInterpolatedPose(out var pos, out _);
            var b = run.Sim.Boat; float reach = (float)Math.Max(b.Hull.Length, b.Rig.MastTopY) + 4f;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var bb = r.bounds; if (bb.size.magnitude > 3f * reach) continue;   // the sea patch, sky dome, terrain
                var m = r.sharedMaterial; if (m != null && m.shader != null && m.shader.name.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if ((bb.ClosestPoint(pos) - pos).magnitude > reach) continue;
                r.enabled = false; list.Add(r);
            }
            return list;
        }

        /// <summary>Turns off the crew wherever it is drawn: the class glb's baked sailor (ClassBoatView's local crew), the catamaran crew
        /// figure, and BoatCrewDraw's primitive parts (anything near the boat under a crew / sailor node or with a "crew ..." material).
        /// Returns the renderers it turned off; the glb crew comes back through SetLocalCrewReplacement(false).</summary>
        static System.Collections.Generic.List<Renderer> HideCrew()
        {
            var list = new System.Collections.Generic.List<Renderer>();
            var cbv = FindFirstObjectByType<ClassBoatView>(); if (cbv != null) cbv.SetLocalCrewReplacement(true);
            var run = FindFirstObjectByType<SimRunner>(); if (run == null || run.Sim == null) return list;
            run.GetInterpolatedPose(out var pos, out _);
            var b = run.Sim.Boat; float reach = (float)Math.Max(b.Hull.Length, b.Rig.MastTopY) + 4f;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                if ((r.bounds.ClosestPoint(pos) - pos).magnitude > reach) continue;
                var m = r.sharedMaterial; bool crew = m != null && m.name.StartsWith("crew ", StringComparison.Ordinal);
                for (var t = r.transform; !crew && t != null; t = t.parent)
                    crew = t.name.IndexOf("crew", StringComparison.OrdinalIgnoreCase) >= 0 || t.name.IndexOf("sailor", StringComparison.OrdinalIgnoreCase) >= 0;
                if (crew) { r.enabled = false; list.Add(r); }
            }
            return list;
        }

        static Light SunLight()
        {
            if (RenderSettings.sun != null) return RenderSettings.sun;
            Light best = null; foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional && (best == null || l.intensity > best.intensity)) best = l;
            return best;
        }

        void ApplyFixedEv()
        {
            var s = Env("FOILLAB_LOOKDEV_EV100", "14"); if (s == "auto" || _ev != null) return;
            _ev = new GameObject("LookDev fixed exposure"); _ev.transform.SetParent(transform, false);
            var vol = _ev.AddComponent<Volume>(); vol.isGlobal = true; vol.priority = 20000;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>(); vol.sharedProfile = prof;
            var ex = prof.Add<Exposure>(); ex.mode.Override(ExposureMode.Fixed); ex.fixedExposure.Override(F(s));
        }

        (int w, int h) Size()
        {
            var s = Env("FOILLAB_LOOKDEV_SIZE", ""); if (s.Contains("x")) { var p = s.Split('x'); return (int.Parse(p[0]), int.Parse(p[1])); }
            return Screen.width >= 640 ? (Screen.width, Screen.height) : (1920, 1080);
        }

        /// <summary>The render size of view v: 7_wake_overhead and 9_wake_overhead_close are portrait 3:4 at the capture height (the drone reference's frame).</summary>
        (int w, int h) Size(int v)
        {
            var (w, h) = Size(); return v == 6 || v == 8 ? (Mathf.RoundToInt(h * 0.75f), h) : (w, h);
        }

        /// <summary>Renders the main (HDRP) camera from mark v into an 8-bit sRGB target and writes it as PNG (lossless).</summary>
        void Shoot(Camera cam, int v, string file)
        {
            if (cam == null) { Debug.LogError("LookDevSailingRig: no main camera"); return; }
            var (w, h) = Size(v);
            var (p0, r0, f0, n0) = (cam.transform.position, cam.transform.rotation, cam.fieldOfView, cam.nearClipPlane);
            cam.transform.SetPositionAndRotation(_marks[v].position, _marks[v].rotation); cam.fieldOfView = _fov[v]; cam.nearClipPlane = 0.03f;
            var hidden = v == 0 || v == 4 ? HideBoat() : v >= 6 ? HideCrew() : null;   // 1_sky and 5_water_low: no boat; the wake views: no crew
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = cam.targetTexture; cam.targetTexture = rt; cam.ResetAspect();   // the target's aspect (7_wake_overhead is portrait)
            for (int i = 0; i < Mathf.Max(1, TaaFrames); i++) cam.Render();
            cam.targetTexture = prev; cam.ResetAspect();
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
            if (file != null) File.WriteAllBytes(file, tex.EncodeToPNG());
            Destroy(tex);
            if (hidden != null) foreach (var r in hidden) if (r != null) r.enabled = true;
            if (v >= 6) { var cbv = FindFirstObjectByType<ClassBoatView>(); if (cbv != null) cbv.SetLocalCrewReplacement(false); }
            cam.transform.SetPositionAndRotation(p0, r0); cam.fieldOfView = f0; cam.nearClipPlane = n0;
        }

        // ------------------------------------------------------------------ JSON dump (hand-rolled: JsonUtility can't do reflection / dictionaries)
        string Dump(SimRunner run, LookDevMode look, Preset p)
        {
            var j = new Json(); var (w, h) = Size();
            j.Open();
            j.Kv("preset", p.Name); j.Kv("look", LookName); j.Kv("wind_kt", p.Kt); j.Kv("boat_kt", _boatKt); j.Kv("boat", Boat); j.Kv("venue", FoilLabLaunch.Lake);
            j.Kv("resolution", $"{w}x{h}"); j.Kv("sea_time_s", run.Sim.Out.T); j.Kv("sea_seed", (double)WaveModel.SEA.Seed);
            j.Kv("lookdev_wind_kt", look.WindKnots); j.Kv("lookdev_wave_m", look.WaveMetres); j.Kv("wave_amp_scale", run.Waves != null ? run.Waves.AmpScale : double.NaN); j.Kv("water_look", p.Look().ToCode()); j.Kv("awa_deg", run.Sim.Out.Awa * Mathf.Rad2Deg); j.Kv("leeward", Lee(run) < 0 ? "port" : "starboard");
            var ws = WeatherDriver.Instance.Weather;
            j.Key("sun"); j.Open(); j.Kv("day_of_year", ws.Clock.DayOfYear); j.Kv("local_hours", ws.Clock.LocalHours); j.Kv("azimuth_deg", ws.Sun.AzimuthDeg); j.Kv("elevation_deg", ws.Sun.ElevationDeg); j.Close();
            j.Key("cameras"); j.Open();
            for (int i = 0; i < ViewNames.Length; i++) { j.Key(ViewNames[i]); j.Open(); j.Kv("pos", _marks[i].position.ToString("F3")); j.Kv("euler", _marks[i].eulerAngles.ToString("F2")); j.Kv("fov_v", _fov[i]); j.Close(); }
            j.Close();
            var env = FindFirstObjectByType<EnvironmentView>();
            var drv = env != null ? typeof(EnvironmentView).GetField("_driver", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(env) : null;
            j.Key("water_driver"); j.Open(); if (drv != null) foreach (var f in drv.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public)) j.Any(f.Name, f.GetValue(drv)); j.Close();
            {   // the spectral ocean's uploaded state (what FL_FftDisp / FL_FftShade read): two captures that differ here drew different seas
                var up = env != null ? typeof(EnvironmentView).GetField("_fftUpload", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(env) : null;
                var cfg = up?.GetType().GetField("_cfg", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(up) as float[];
                j.Kv("fft_cfg", cfg != null ? string.Join(" ", Array.ConvertAll(cfg, x => x.ToString("G6", CultureInfo.InvariantCulture))) : "none");
                j.Kv("frame", Time.frameCount); j.Kv("unity_time", Time.time); j.Kv("heading_deg", run.Sim.St.Psi * Mathf.Rad2Deg); j.Kv("veer_deg", run.Sim.St.ShiftNow * Mathf.Rad2Deg);
            }
            j.Key("materials"); j.Open();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial; if (m == null || m.shader == null) continue;
                string sn = m.shader.name; if (sn.IndexOf("Water", StringComparison.OrdinalIgnoreCase) < 0 && sn.IndexOf("BoatLit", StringComparison.Ordinal) < 0 && sn.IndexOf("BoatSail", StringComparison.Ordinal) < 0) continue;
                if (j.Has(m.name)) continue;
                j.Key(m.name); j.Open(); j.Kv("shader", sn);
                var sh = m.shader;
                for (int i = 0; i < sh.GetPropertyCount(); i++)
                {
                    string n = sh.GetPropertyName(i);
                    switch (sh.GetPropertyType(i))
                    {
                        case ShaderPropertyType.Float: case ShaderPropertyType.Range: j.Kv(n, m.GetFloat(n)); break;
                        case ShaderPropertyType.Int: j.Kv(n, m.GetInteger(n)); break;
                        case ShaderPropertyType.Color: j.Kv(n, m.GetColor(n).ToString("F4")); break;
                        case ShaderPropertyType.Vector: j.Kv(n, m.GetVector(n).ToString("F4")); break;
                        case ShaderPropertyType.Texture: var t = m.GetTexture(n); j.Kv(n, t != null ? t.name : "null"); break;
                    }
                }
                j.Close();
            }
            j.Close();
            j.Key("volumes"); j.Open();
            foreach (var vol in FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                var prof = vol.HasInstantiatedProfile() ? vol.profile : vol.sharedProfile; if (prof == null) continue;
                j.Key(vol.name + "#" + vol.GetInstanceID()); j.Open(); j.Kv("enabled", vol.isActiveAndEnabled); j.Kv("global", vol.isGlobal); j.Kv("priority", vol.priority); j.Kv("weight", vol.weight); j.Kv("profile", prof.name);
                foreach (var c in prof.components)
                {
                    if (c == null) continue;
                    j.Key(c.GetType().Name); j.Open(); j.Kv("active", c.active);
                    foreach (var f in c.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
                    {
                        if (!(f.GetValue(c) is VolumeParameter vp) || !vp.overrideState) continue;
                        j.Any(f.Name, vp.GetType().GetProperty("value")?.GetValue(vp));
                    }
                    j.Close();
                }
                j.Close();
            }
            j.Close();
            j.Close();
            return j.ToString();
        }

        sealed class Json
        {
            readonly StringBuilder _s = new StringBuilder(); bool _first = true; int _d;
            readonly System.Collections.Generic.HashSet<string> _seen = new System.Collections.Generic.HashSet<string>();
            void Sep() { if (!_first) _s.Append(','); _s.Append('\n').Append(' ', _d * 2); _first = false; }
            public void Open() { _s.Append('{'); _d++; _first = true; }
            public void Close() { _d--; _s.Append('\n').Append(' ', _d * 2).Append('}'); _first = false; }
            public bool Has(string k) => !_seen.Add(k);
            public void Key(string k) { Sep(); Str(k); _s.Append(": "); }
            void Str(string v) { _s.Append('"'); foreach (var c in v ?? "") { if (c == '"' || c == '\\') _s.Append('\\').Append(c); else if (c < ' ') _s.Append(' '); else _s.Append(c); } _s.Append('"'); }
            static string N(double d) => double.IsNaN(d) || double.IsInfinity(d) ? "null" : d.ToString("R", CultureInfo.InvariantCulture);
            public void Kv(string k, string v) { Key(k); Str(v); }
            public void Kv(string k, double v) { Key(k); _s.Append(N(v)); }
            public void Kv(string k, bool v) { Key(k); _s.Append(v ? "true" : "false"); }
            public void Any(string k, object v)
            {
                switch (v)
                {
                    case null: Key(k); _s.Append("null"); break;
                    case bool b: Kv(k, b); break;
                    case double d: Kv(k, d); break;
                    case float f: Kv(k, f); break;
                    case int i: Kv(k, i); break;
                    case uint u: Kv(k, u); break;
                    case Enum e: Kv(k, e.ToString()); break;
                    case Color c: Kv(k, c.ToString("F4")); break;
                    case Vector2 v2: Kv(k, v2.ToString("F4")); break;
                    case Vector3 v3: Kv(k, v3.ToString("F4")); break;
                    case Vector4 v4: Kv(k, v4.ToString("F4")); break;
                    case UnityEngine.Object o: Kv(k, o != null ? o.name : "null"); break;
                    case float[] fa: Kv(k, $"float[{fa.Length}]"); break;
                    case double[] da: Kv(k, $"double[{da.Length}]"); break;
                    default: Kv(k, v.ToString()); break;
                }
            }
            public override string ToString() => _s.ToString() + "\n";
        }
    }
}

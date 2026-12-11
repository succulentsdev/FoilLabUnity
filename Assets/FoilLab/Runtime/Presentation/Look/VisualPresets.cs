// VisualPresets.cs — five whole-scene looks for the HDRP build, switched with F7 in play mode:
//   1 Firewatch Golden          stylized: the palette's "golden" sky, firewatch water, the legacy (three.js) pipeline
//   2 Firewatch Morning         stylized: the palette's "morning" sky (soft blue sky, cream horizon), firewatch water
//   3 Realistic Clear Midday    physical sky, clear air, sun about 58° up
//   4 Realistic Cumulus Afternoon  physical sky, fair-weather cumulus and cloud shadows, sun about 36° up in the afternoon
//   5 Realistic Golden Hour     physical sky, a few cumulus, sun about 6° up in the evening
// F7 next look, Shift+F7 previous, Ctrl+F7 back to the map's own look. The pick is kept between runs (PlayerPrefs).
//
// Each look sets every piece of state that decides the picture, so nothing left over from the map, the F2 / F3 panels or
// HDRP's default volume profile leaks in:
//   * SkyWeatherController.physical (physical sky on / off) and its exposure compensation
//   * the weather sim: weather kind, cloud cover, date and time of day (solved for the sun elevation), clock at real time
//   * FirewatchView palette preset and water mode, EnvironmentView day, WaterStyleControls style
//   * a runtime HDRP Volume at priority 200. Stylized looks pin Exposure (Fixed EV 0), Tonemapping (None), Fog (off) and
//     the Visual Environment (no HDRP sky), matching FoilLabHDRPVolume, so HDRP's default profile (Automatic exposure,
//     ACES) can't tone-map the self-tonemapped legacy shaders a second time. Realistic looks leave exposure, tonemapping,
//     fog and sky to SkyWeatherController (priority 100) and add a light grade: contrast, saturation, white balance and
//     vignette. Film grain is pinned to 0 in every look.
// A look is applied once when picked, and again whenever the venue or map profile is reconfigured (WeatherDriver resets
// the clock and SkyWeatherController resets `physical` then). Between those, F2 / F3 / F8 changes are left alone.
// Installed beside WeatherDriver (any map with a SimRunner, not the fantasy maps), into every loaded scene.
using FoilLab.Sim.Weather;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    [DefaultExecutionOrder(410)]   // LateUpdate after SkyWeatherController (400) and MapEnvironmentController (300)
    public sealed class VisualPresets : MonoBehaviour
    {
        public sealed class Look
        {
            public string Name, Blurb;
            public bool Stylized;
            // stylized
            public string Palette;
            // realistic
            public WeatherKind Weather;
            public double Coverage = -1;          // -1 = the weather preset's own cover
            public double SunElevationDeg;
            public bool Morning;                  // solve the time on the morning side of solar noon (else the afternoon)
            public float ExposureComp;            // SkyWeatherController.exposureCompensation (EV; higher = brighter)
            public float Contrast, Saturation, Temperature, Vignette;
        }

        public static readonly Look[] Looks =
        {
            new Look { Name = "Firewatch Golden", Stylized = true, Palette = "golden",
                Blurb = "Stylized: burnt-orange sky glowing amber at the horizon, orange-gold water, hills as deep rust silhouettes." },
            new Look { Name = "Firewatch Morning", Stylized = true, Palette = "morning",
                Blurb = "Stylized: soft blue sky fading to cream at the horizon, teal water, olive-green trees, cool blue shadows." },
            new Look { Name = "Realistic Clear Midday", Weather = WeatherKind.Clear, SunElevationDeg = 58, ExposureComp = 0.5f,
                Contrast = 8, Saturation = 6, Temperature = -3, Vignette = 0.15f,
                Blurb = "Realistic: high sun, deep blue sky, crisp far shore, bright sparkle on the water." },
            new Look { Name = "Realistic Cumulus Afternoon", Weather = WeatherKind.FairCumulus, SunElevationDeg = 36, ExposureComp = 0.6f,
                Contrast = 10, Saturation = 4, Temperature = 2, Vignette = 0.18f,
                Blurb = "Realistic: fair-weather cumulus, cloud shadows on the water and hills, afternoon sun." },
            new Look { Name = "Realistic Golden Hour", Weather = WeatherKind.FairCumulus, Coverage = 0.22, SunElevationDeg = 6, ExposureComp = 0.3f,
                Contrast = 12, Saturation = 10, Temperature = 10, Vignette = 0.25f,
                Blurb = "Realistic: low evening sun, orange light on the shore, long shadows, a gold path on the water." },
        };

        const string PrefKey = "FoilLab.VisualPreset";

        /// <summary>The look in force (index into <see cref="Looks"/>), or -1 for the map's own look.</summary>
        public int Current { get; private set; } = -1;

        WeatherDriver _driver; SkyWeatherController _sky; MapEnvironmentController _maps;
        FirewatchView _fw; EnvironmentView _env; WaterStyleControls _water;
        int _nextBind, _seenConfig = int.MinValue;
        MapEnvironmentProfile _seenProfile;
        bool _pending;

        Volume _volume; VolumeProfile _profile;
        Exposure _exp; Tonemapping _tm; Fog _fog; VisualEnvironment _ve;
        ColorAdjustments _ca; WhiteBalance _wb; Vignette _vig; FilmGrain _grain;

        // what the scene had before the first pick, for Ctrl+F7
        bool _saved; string _fwPreset; bool _fwWater, _envDay = true; WaterStyleControls.Style _waterStyle; float _expComp = 0.5f; double _timeScale = 1.0;

        string _toast; float _toastUntil; GUIStyle _guiStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => Build();

        // the menu -> race and restart paths load the scene again: install into every loaded scene, as WeatherDriver does
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void HookSceneLoads() { SceneManager.sceneLoaded -= SceneLoaded; SceneManager.sceneLoaded += SceneLoaded; }

        static void SceneLoaded(Scene s, LoadSceneMode m)
        {
            var go = Build();
            if (go != null && go.scene != s) SceneManager.MoveGameObjectToScene(go, s);
        }

        static GameObject Build()
        {
            if (FindFirstObjectByType<VisualPresets>() != null || FindFirstObjectByType<SimRunner>() == null) return null;
            if (FoilLabLaunch.InGame && FoilLabLaunch.Game == "fantasy") return null;   // fantasy maps keep their baked palettes
            var go = new GameObject("FoilLab Visual Presets");
            go.AddComponent<VisualPresets>();
            go.AddComponent<ShoreCameraBookmarks>();
            return go;
        }

        void Start()
        {
            int i = PlayerPrefs.GetInt(PrefKey, -1);
            if (i >= 0 && i < Looks.Length) Select(i);
        }

        void OnDestroy()
        {
            if (_volume != null) Destroy(_volume.gameObject);
            if (_profile != null) Destroy(_profile);
        }

        /// <summary>Switch to look <paramref name="i"/> (0-based) and keep it between runs.</summary>
        public void Select(int i)
        {
            if (i < 0 || i >= Looks.Length) return;
            Bind(true);
            SaveScene();
            Current = i;
            PlayerPrefs.SetInt(PrefKey, i); PlayerPrefs.Save();
            _pending = true;
            Toast($"Look {i + 1}/{Looks.Length}: {Looks[i].Name}\n{Looks[i].Blurb}");
        }

        /// <summary>Back to the map's own look: the saved palette, water style, the day script and the profile's sky.</summary>
        public void Off()
        {
            Current = -1;
            PlayerPrefs.DeleteKey(PrefKey); PlayerPrefs.Save();
            if (_volume != null) _volume.gameObject.SetActive(false);
            Bind(true);
            if (_saved)
            {
                if (_fw != null && _fw.P != null) { _fw.SetSky(_fwPreset ?? "morning"); _fw.SetWaterMode(_fwWater); }
                if (_water != null) _water.style = _waterStyle;
                if (_env != null && _env.Day != _envDay) _env.Day = _envDay;
                if (_sky != null) _sky.exposureCompensation = _expComp;
            }
            if (_driver != null)
            {   // Configure(true) resets the clock to the profile's start hour; SkyWeatherController then takes the profile's physical
                var w = _driver.Weather;
                w.SetKind(WeatherKind.Auto); w.CoverageOverride = -1; w.DensityOverride = -1; w.Clock.Paused = false;
                if (_saved) w.Clock.TimeScale = _timeScale;
                _driver.Configure(true);
            }
            Toast("Look: the map's own (F7 for the presets)");
        }

        void SaveScene()
        {
            if (_saved) return;
            _saved = true;
            if (_fw != null && _fw.P != null) { _fwPreset = _fw.P.Preset; _fwWater = _fw.P.FwWater; }
            if (_water != null) _waterStyle = _water.style;
            if (_env != null) _envDay = _env.Day;
            if (_sky != null) _expComp = _sky.exposureCompensation;
            if (_driver != null) _timeScale = _driver.Weather.Clock.TimeScale;
        }

        void LateUpdate()
        {
            Keys();
            if (Current < 0) return;
            Bind(false);
            // WeatherDriver.Configure (a new venue or profile) resets the clock, and SkyWeatherController then resets `physical`
            int cv = _driver != null ? _driver.ConfigVersion : 0;
            var prof = _maps != null ? _maps.Active : null;
            if (cv != _seenConfig || !ReferenceEquals(prof, _seenProfile)) { _seenConfig = cv; _seenProfile = prof; _pending = true; }
            if (!_pending) return;
            _pending = false;
            var look = Looks[Current];
            if (look.Stylized) ApplyStylized(look); else ApplyRealistic(look);
        }

        void Keys()
        {
#if FOILLAB_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || !kb.f7Key.wasPressedThisFrame) return;
            if (kb.ctrlKey.isPressed) { Off(); return; }
            int n = Looks.Length;
            Select(kb.shiftKey.isPressed ? (Current <= 0 ? n - 1 : Current - 1) : (Current + 1) % n);
#endif
        }

        void Bind(bool now)
        {
            if (!now && Time.frameCount < _nextBind) return;
            _nextBind = Time.frameCount + 30;
            if (_driver == null) _driver = FindFirstObjectByType<WeatherDriver>();
            if (_sky == null) _sky = FindFirstObjectByType<SkyWeatherController>();
            if (_maps == null) _maps = FindFirstObjectByType<MapEnvironmentController>();
            if (_fw == null) _fw = FindFirstObjectByType<FirewatchView>();
            if (_env == null) _env = FindFirstObjectByType<EnvironmentView>();
            if (_water == null) _water = FindFirstObjectByType<WaterStyleControls>();
        }

        // ---- stylized: the legacy pipeline with the Firewatch palette ------------------------------------------------------
        void ApplyStylized(Look look)
        {
            if (_sky != null) _sky.physical = false;           // SkyWeatherController.Restore on its next LateUpdate
            if (_env != null && !_env.Day) _env.Day = true;
            if (_fw != null && _fw.P != null) { _fw.SetSky(look.Palette); _fw.SetWaterMode(true); }
            else Toast($"{look.Name}: this scene has no Firewatch layer, so only the HDRP settings changed.");
            if (_water != null) _water.style = WaterStyleControls.Style.OriginalFoilLab;   // the pass that reads uFwWater

            BuildVolume();
            _exp.active = true; _tm.active = true; _fog.active = true; _ve.active = true;
            _ca.active = false; _wb.active = false; _vig.active = false;
            _grain.active = true;
            _volume.gameObject.SetActive(true);
        }

        // ---- realistic: SkyWeatherController's physical sky, a held time and weather, a light grade ------------------------
        void ApplyRealistic(Look look)
        {
            if (_sky == null || _driver == null)
            {
                Toast($"{look.Name}: this map has no physical sky (WeatherDriver), so this look can't be shown here.");
                return;
            }
            _sky.physical = true;
            _sky.exposureCompensation = look.ExposureComp;

            var w = _driver.Weather;
            w.SetKind(look.Weather);
            w.CoverageOverride = look.Coverage;
            w.DensityOverride = -1;
            SetSunElevation(w, look.SunElevationDeg, look.Morning);
            w.Clock.Paused = false; w.Clock.TimeScale = 1.0;   // real time: the light holds for minutes and the clouds still drift

            if (_water != null && _water.style == WaterStyleControls.Style.OriginalFoilLab)
                _water.style = WaterStyleControls.Style.Realistic_Tropical;   // the physically lit pass (F8 still cycles)

            BuildVolume();
            _exp.active = false; _tm.active = false; _fog.active = false; _ve.active = false;   // SkyWeatherController's
            _ca.active = true; _wb.active = true; _vig.active = true; _grain.active = true;
            _ca.contrast.Override(look.Contrast);
            _ca.saturation.Override(look.Saturation);
            _wb.temperature.Override(look.Temperature);
            _vig.intensity.Override(look.Vignette);
            _volume.gameObject.SetActive(true);
        }

        /// <summary>Set the sim clock so the sun stands at <paramref name="targetDeg"/>: the first time on the chosen side of
        /// solar noon where it is at or below that. A date whose noon sun is too low moves to midsummer.</summary>
        public static void SetSunElevation(WeatherSim w, double targetDeg, bool morning)
        {
            var c = w.Clock;
            double noon = NoonLocal(w);
            if (Elevation(w, noon) < targetDeg + 2.0)
            {
                c.DayOfYear = System.Math.Min(w.LatitudeDeg >= 0 ? 172 : 355, Astro.DaysInYear(c.Year));
                noon = NoonLocal(w);
            }
            double h = noon, step = morning ? -0.02 : 0.02;
            for (int i = 0; i < 600 && Elevation(w, h) > targetDeg; i++) h += step;   // 600 × 0.02 h = 12 h
            c.SetLocalHours(h);
        }

        static double NoonLocal(WeatherSim w) =>
            SolarPosition.SolarNoonUtcHours(w.Clock.Year, w.Clock.DayOfYear, w.LongitudeDeg) + w.Clock.UtcOffsetHours;

        static double Elevation(WeatherSim w, double localHours)
        {
            var c = w.Clock;
            SolarPosition.Compute(Astro.JulianDayFromDoy(c.Year, c.DayOfYear, localHours - c.UtcOffsetHours), w.LatitudeDeg, w.LongitudeDeg, out SunState s);
            return s.ElevationDeg;
        }

        // ---- the look volume ---------------------------------------------------------------------------------------------
        void BuildVolume()
        {
            if (_volume != null) return;
            var go = new GameObject("FoilLab Look Volume");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true; _volume.priority = 200;   // above the scene volume (0) and SkyWeatherController's (100)
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "FoilLab Look (runtime)";
            // overrides = false: only the parameters set below override; the rest fall through to the volumes underneath
            _exp = _profile.Add<Exposure>(false);
            _tm = _profile.Add<Tonemapping>(false);
            _fog = _profile.Add<Fog>(false);
            _ve = _profile.Add<VisualEnvironment>(false);
            _ca = _profile.Add<ColorAdjustments>(false);
            _wb = _profile.Add<WhiteBalance>(false);
            _vig = _profile.Add<Vignette>(false);
            _grain = _profile.Add<FilmGrain>(false);
            _volume.sharedProfile = _profile;

            // the legacy look, as FoilLabHDRPVolume has it (the FoilLab shaders apply their own exposure and tone curve)
            _exp.mode.Override(ExposureMode.Fixed);
            _exp.fixedExposure.Override(0f);
            _tm.mode.Override(TonemappingMode.None);
            _fog.enabled.Override(false);
            _ve.skyType.Override(0);     // no HDRP sky: the FwSky dome draws it
            _ve.cloudType.Override(0);
            _grain.intensity.Override(0f);
            _vig.smoothness.Override(0.45f);
        }

        // ---- on-screen note ------------------------------------------------------------------------------------------------
        void Toast(string s) { _toast = s; _toastUntil = Time.unscaledTime + 4f; Debug.Log("[FoilLab] " + s.Replace('\n', ' ')); }

        void OnGUI()
        {
            if (string.IsNullOrEmpty(_toast) || Time.unscaledTime > _toastUntil) return;
            if (_guiStyle == null) _guiStyle = new GUIStyle(GUI.skin.box) { fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            GUI.Box(new Rect(Screen.width * 0.5f - 280f, 16f, 560f, 58f), _toast, _guiStyle);
        }
    }
}

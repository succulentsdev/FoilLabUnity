// GraphicsTuningPanel.cs — the F4 Graphics Tuning Panel: live sliders for the look (time of day, exposure, sun, bloom, colour,
// water optics, clouds, fog) on whatever scene is running, plus Reset to Baseline and Copy Values (JSON + C# initializer) so a
// look dialled in Play mode can be pasted back and saved per map. Self-installs (DontDestroyOnLoad); hidden until F4.
//
// It owns one GraphicsLook. Each LateUpdate (after MapEnvironmentController 300 and SkyWeatherController 400) it hands the look
// to the SkyWeatherController (exposure, sun, colour, erosion, fog), writes the water material from the active map profile's
// numbers × the sliders (never read-modify-write, so nothing compounds), and drives the scene Bloom. Time of day, pause and the
// cloud overrides go straight to the weather sim's clock. Nothing allocates per frame: value strings are rebuilt only for the
// slider that moved, the number buffer is reused, and the window is not drawn while hidden.
using System.Globalization;
using FoilLab.Sim.Weather;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
#if FOILLAB_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FoilLab
{
    [DefaultExecutionOrder(500)]
    public sealed class GraphicsTuningPanel : MonoBehaviour
    {
        public bool visible;
        public GraphicsLook look = GraphicsLook.Baseline;

        const float W = 380, RowH = 22;
        static readonly int Refl = Shader.PropertyToID("_ReflStrength"), GlintI = Shader.PropertyToID("_GlintIntensity"),
            SubRough = Shader.PropertyToID("_SubPixelRough"), DistRough = Shader.PropertyToID("_DistRough"), Graze = Shader.PropertyToID("_GrazeReflect"),
            DetailStr = Shader.PropertyToID("_DetailStrength"), DetailFade = Shader.PropertyToID("_DetailFadeDist"),
            Deep = Shader.PropertyToID("_DeepColor"), Clarity = Shader.PropertyToID("_Clarity");

        SkyWeatherController _sky; EnvironmentView _env; MapEnvironmentController _maps; VisualPresets _presets; Bloom _bloom;
        Material _seededMat;
        GraphicsLook _prevLook = GraphicsLook.Baseline;
        bool _bloomTouched, _waterTouched, _detailFadeTouched, _colorOrFogTouched, _skyLookDirty;
        bool _openLight = true, _openWater, _openAtmos;
        int _tries; float _nextFind;
        const string HLightO = "▾ Lighting & Post", HLightC = "▸ Lighting & Post", HWaterO = "▾ Water", HWaterC = "▸ Water", HAtmO = "▾ Clouds & Atmosphere", HAtmC = "▸ Clouds & Atmosphere";
        Vector2 _scroll;
        GUIStyle _label, _head;
        // cached value strings: slot -> last value shown
        readonly float[] _last = new float[32]; readonly string[] _str = new string[32];
        string _timeStr = "", _status = "";
        int _lastMinute = -1; float _statusUntil;
        float _prevCov = -2f, _prevDens = -2f;
       

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD   // look-dev panel: not installed in release players (its Baseline matches the shader defaults)
            if (FindFirstObjectByType<GraphicsTuningPanel>() != null) return;
            var go = new GameObject("GraphicsTuningPanel");
            DontDestroyOnLoad(go);
            go.AddComponent<GraphicsTuningPanel>();
#endif
        }

        void OnEnable() => SceneManager.activeSceneChanged += OnScene;
        void OnDisable() => SceneManager.activeSceneChanged -= OnScene;

        void OnScene(Scene a, Scene b)
        {   // a new map is a new look: drop the old scene's references and its tweaks
            _sky = null; _env = null; _maps = null; _presets = null; _bloom = null; _seededMat = null;
            look = _prevLook = GraphicsLook.Baseline;
            _bloomTouched = _waterTouched = _detailFadeTouched = _colorOrFogTouched = _skyLookDirty = false;
            _prevCov = _prevDens = -2f; _tries = 0;
        }

        void Find()
        {
            if (_sky == null) _sky = FindFirstObjectByType<SkyWeatherController>();
            if (_env == null) _env = FindFirstObjectByType<EnvironmentView>();
            if (_maps == null) _maps = FindFirstObjectByType<MapEnvironmentController>();
            if (_presets == null) _presets = FindFirstObjectByType<VisualPresets>();
            if (_bloom == null)
                foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
                {
                    if (v.GetComponentInParent<SkyWeatherController>() != null) continue;   // the runtime sky volume has no Bloom, and reading .profile would clone it
                    if (v.sharedProfile != null && v.sharedProfile.TryGet(out Bloom b)) { _bloom = b; break; }
                }
        }

        void DetectSliderChanges()
        {
            if (look.bloomIntensity != _prevLook.bloomIntensity || look.bloomThreshold != _prevLook.bloomThreshold)
                _bloomTouched = true;
            if (look.detailFade != _prevLook.detailFade)
                _detailFadeTouched = true;
            if (look.reflMul != _prevLook.reflMul || look.glintMul != _prevLook.glintMul ||
                look.roughMul != _prevLook.roughMul || look.distRough != _prevLook.distRough ||
                look.grazeReflect != _prevLook.grazeReflect || look.detailMul != _prevLook.detailMul ||
                look.deepBright != _prevLook.deepBright || look.absorbMul != _prevLook.absorbMul)
                _waterTouched = true;
            if (look.exposureBias != _prevLook.exposureBias || look.sunMul != _prevLook.sunMul ||
                look.contrast != _prevLook.contrast || look.saturation != _prevLook.saturation ||
                look.erosionMul != _prevLook.erosionMul || look.fogMul != _prevLook.fogMul)
                _skyLookDirty = true;
            if (look.contrast != _prevLook.contrast || look.saturation != _prevLook.saturation || look.fogMul != _prevLook.fogMul)
                _colorOrFogTouched = true;
            _prevLook = look;
        }

        /// <summary>Left edge (px) the other top-left UI (GFX button / Graphics settings panel) must start at so it clears this panel while it is open.</summary>
        public static float LeftInset => _open ? 12f + W + 12f : 16f;
        static bool _open;

        void Update()
        {
#if FOILLAB_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.f4Key.wasPressedThisFrame && !Keyboard.current.leftShiftKey.isPressed && !Keyboard.current.rightShiftKey.isPressed) visible = !visible; // Shift+F4 = wake particles A/B
#endif
            _open = visible;
            // look for the scene's pieces once a second, at most 20 times a scene (a scene without a Bloom volume must not search forever)
            if ((_sky == null || _env == null || _maps == null || _presets == null || _bloom == null) && _tries < 20 && Time.unscaledTime >= _nextFind)
            { _nextFind = Time.unscaledTime + 1f; _tries++; Find(); }
            DetectSliderChanges();
            if (_skyLookDirty && _sky != null) { _sky.look = look; _skyLookDirty = false; }
            if (_colorOrFogTouched && _presets != null) { _presets.ApplyLookBias(look.contrast, look.saturation, look.fogMul); _colorOrFogTouched = false; }
        }

        void LateUpdate()
        {
            DetectSliderChanges();
            if (_skyLookDirty && _sky != null) { _sky.look = look; _skyLookDirty = false; }
            if (_colorOrFogTouched && _presets != null) { _presets.ApplyLookBias(look.contrast, look.saturation, look.fogMul); _colorOrFogTouched = false; }
            var w = _sky != null ? _sky.Weather : null;
            if (w != null)
            {   // cloud overrides only on change, so the F3 panel's own Auto / forced values are not stomped every frame
                if (look.cloudCoverage != _prevCov) { w.CoverageOverride = look.cloudCoverage; _prevCov = look.cloudCoverage; }
                if (look.cloudDensity != _prevDens) { w.DensityOverride = look.cloudDensity; _prevDens = look.cloudDensity; }
            }
            if (_bloomTouched && _bloom != null) { _bloom.intensity.Override(look.bloomIntensity); _bloom.threshold.Override(look.bloomThreshold); }
            var m = _env != null ? _env.WaterMaterial : null;
            if (m == null) return;
            if (!ReferenceEquals(m, _seededMat))
            {
                m.SetFloat(SubRough, look.roughMul);
                m.SetFloat(DistRough, look.distRough);
                m.SetFloat(Graze, look.grazeReflect);
                _seededMat = m;
            }
            if (_waterTouched)
            {
                var p = _maps != null ? _maps.Look : null;
                if (p != null)
                {
                    m.SetFloat(Refl, p.reflStrength * look.reflMul);
                    m.SetFloat(GlintI, p.glintIntensity * look.glintMul);
                    m.SetFloat(DetailStr, p.detailStrength * look.detailMul);
                    m.SetFloat(Clarity, p.clarity / Mathf.Max(look.absorbMul, 0.05f));
                    var d = p.deepTint; float k = look.deepBright;
                    m.SetColor(Deep, new Color(d.r * k, d.g * k, d.b * k, d.a));
                }
                m.SetFloat(SubRough, look.roughMul);
                m.SetFloat(DistRough, look.distRough);
                m.SetFloat(Graze, look.grazeReflect);
            }
            if (_detailFadeTouched) m.SetFloat(DetailFade, look.detailFade);
        }

        // ---- GUI -------------------------------------------------------------------------------------------------------
        void OnGUI()
        {
            if (!visible) return;
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { fontSize = 12 };
                _head = new GUIStyle(GUI.skin.button) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            }
            var w = _sky != null ? _sky.Weather : null;
            float contentH = ContentHeight(w != null);
            float panelH = Mathf.Min(contentH + 10f, Screen.height - 24f);
            float x = 12, y = 12;
            GUI.Box(new Rect(x, y, W, panelH), GUIContent.none);
            _scroll = GUI.BeginScrollView(new Rect(x, y, W, panelH), _scroll, new Rect(0, 0, W - 18, contentH + 10f));
            float iw = W - 26;
            float cy = 4;
            int s = 0;
            GUI.Label(new Rect(8, cy, iw, 20), "GRAPHICS TUNING  (F4)", _label); cy += RowH;
            if (GUI.Button(new Rect(8, cy, iw / 2 - 3, 22), "Reset to Baseline"))
            {
                look = _prevLook = GraphicsLook.Baseline;
                _bloomTouched = _waterTouched = _detailFadeTouched = _colorOrFogTouched = _skyLookDirty = false;
                if (_sky != null) _sky.look = look;
                if (_presets != null) _presets.ApplyLookBias(0f, 0f, 1f);
                _seededMat = null;
                _maps?.ReapplyActive();
                Status("Reset to baseline");
            }
            if (GUI.Button(new Rect(8 + iw / 2 + 3, cy, iw / 2 - 3, 22), "Copy Values")) Copy(w);
            cy += 26;
            if (Time.unscaledTime < _statusUntil) { GUI.Label(new Rect(8, cy, iw, 20), _status, _label); }
            cy += RowH;

            if (GUI.Button(new Rect(8, cy, iw, 22), _openLight ? HLightO : HLightC, _head)) _openLight = !_openLight;
            cy += 24;
            if (_openLight)
            {
                if (w != null)
                {
                    float h = (float)w.Clock.LocalHours;
                    int minute = Mathf.RoundToInt(h * 60f);
                    if (minute != _lastMinute) { _lastMinute = minute; _timeStr = Clock(h); }
                    GUI.Label(new Rect(8, cy, 118, 20), "Time of day", _label);
                    float nh = GUI.HorizontalSlider(new Rect(128, cy + 6, iw - 128 - 52, 16), h, 0f, 24f);
                    GUI.Label(new Rect(8 + iw - 48, cy, 48, 20), _timeStr, _label);
                    if (Mathf.Abs(nh - h) > 0.004f) w.Clock.SetLocalHours(nh);
                    cy += RowH;
                    w.Clock.Paused = GUI.Toggle(new Rect(8, cy, iw, 20), w.Clock.Paused, w.Clock.Paused ? " Time paused (click to resume)" : " Pause time");
                    cy += RowH;
                }
                look.exposureBias = Row(ref cy, iw, s++, "Exposure bias (EV)", look.exposureBias, -3f, 3f, "+0.00;-0.00;0.00");
                look.sunMul = Row(ref cy, iw, s++, "Sun intensity ×", look.sunMul, 0f, 2f, "0.00");
                look.bloomIntensity = Row(ref cy, iw, s++, "Bloom intensity", look.bloomIntensity, 0f, 1f, "0.00");
                look.bloomThreshold = Row(ref cy, iw, s++, "Bloom threshold", look.bloomThreshold, 0.5f, 4f, "0.00");
                look.contrast = Row(ref cy, iw, s++, "Contrast", look.contrast, -50f, 50f, "0");
                look.saturation = Row(ref cy, iw, s++, "Saturation", look.saturation, -50f, 50f, "0");
            }
            else s += 6;

            if (GUI.Button(new Rect(8, cy, iw, 22), _openWater ? HWaterO : HWaterC, _head)) _openWater = !_openWater;
            cy += 24;
            if (_openWater)
            {
                look.reflMul = Row(ref cy, iw, s++, "Reflection ×", look.reflMul, 0f, 1.5f, "0.00");
                look.grazeReflect = Row(ref cy, iw, s++, "Grazing Fresnel", look.grazeReflect, 0.2f, 1f, "0.00");
                look.glintMul = Row(ref cy, iw, s++, "Sun glint ×", look.glintMul, 0f, 3f, "0.00");
                look.roughMul = Row(ref cy, iw, s++, "Roughness (sub-pixel)", look.roughMul, 0f, 2f, "0.00");
                look.distRough = Row(ref cy, iw, s++, "Distance roughness", look.distRough, 0f, 2f, "0.00");
                look.detailMul = Row(ref cy, iw, s++, "Detail normals ×", look.detailMul, 0f, 2f, "0.00");
                look.detailFade = Row(ref cy, iw, s++, "Detail fade (m)", look.detailFade, 40f, 400f, "0");
                look.deepBright = Row(ref cy, iw, s++, "Deep brightness ×", look.deepBright, 0.2f, 3f, "0.00");
                look.absorbMul = Row(ref cy, iw, s++, "Absorption ×", look.absorbMul, 0.25f, 4f, "0.00");
            }
            else s += 9;

            if (GUI.Button(new Rect(8, cy, iw, 22), _openAtmos ? HAtmO : HAtmC, _head)) _openAtmos = !_openAtmos;
            cy += 24;
            if (_openAtmos)
            {
                look.cloudCoverage = AutoRow(ref cy, iw, s++, "Cloud coverage", look.cloudCoverage, w != null ? (float)w.Clouds.Cumulus.Coverage : 0.5f);
                look.cloudDensity = AutoRow(ref cy, iw, s++, "Cloud density", look.cloudDensity, w != null ? (float)w.Clouds.Cumulus.Density : 0.5f);
                look.erosionMul = Row(ref cy, iw, s++, "Cloud erosion ×", look.erosionMul, 0.3f, 1.1f, "0.00");
                look.fogMul = Row(ref cy, iw, s++, "Fog / haze ×", look.fogMul, 0f, 4f, "0.00");
            }
            GUI.EndScrollView();
        }

        float ContentHeight(bool hasSky)
        {
            float h = 4 + RowH + 26 + RowH + 24 + 24 + 24;
            if (_openLight) h += 6 * RowH + (hasSky ? 2 * RowH : 0);
            if (_openWater) h += 9 * RowH;
            if (_openAtmos) h += 4 * RowH;
            return h;
        }

        float Row(ref float y, float iw, int slot, string label, float v, float min, float max, string fmt)
        {
            if (v != _last[slot] || _str[slot] == null) { _last[slot] = v; _str[slot] = v.ToString(fmt, CultureInfo.InvariantCulture); }
            GUI.Label(new Rect(8, y, 118, 20), label, _label);
            float nv = GUI.HorizontalSlider(new Rect(128, y + 6, iw - 128 - 52, 16), v, min, max);
            GUI.Label(new Rect(8 + iw - 48, y, 48, 20), _str[slot], _label);
            y += RowH;
            return nv;
        }

        // a 0..1 weather override with an Auto checkbox: -1 = the weather's own value
        float AutoRow(ref float y, float iw, int slot, string label, float v, float autoValue)
        {
            bool auto = v < 0f;
            GUI.Label(new Rect(8, y, 118, 20), label, _label);
            bool na = GUI.Toggle(new Rect(128, y, 52, 20), auto, " auto");
            if (na != auto) v = na ? -1f : Mathf.Clamp01(autoValue);
            if (v >= 0f)
            {
                float nv = GUI.HorizontalSlider(new Rect(184, y + 6, iw - 184 - 52, 16), v, 0f, 1f);
                v = Mathf.Round(nv * 100f) / 100f;
                if (v != _last[slot] || _str[slot] == null) { _last[slot] = v; _str[slot] = v.ToString("0.00", CultureInfo.InvariantCulture); }
                GUI.Label(new Rect(8 + iw - 48, y, 48, 20), _str[slot], _label);
            }
            y += RowH;
            return v;
        }

        static string Clock(float h)
        {
            int m = Mathf.RoundToInt(h * 60f) % 1440; if (m < 0) m += 1440;
            return (m / 60).ToString("00") + ":" + (m % 60).ToString("00");
        }

        void Copy(WeatherSim w)
        {
            string map = _maps != null && _maps.Look != null ? _maps.Look.name : SceneManager.GetActiveScene().name;
            GUIUtility.systemCopyBuffer = look.Format(w != null ? w.Clock.LocalHours : -1.0, map);
            Status("Copied to clipboard");
        }

        void Status(string t) { _status = t; _statusUntil = Time.unscaledTime + 2.5f; }
    }
}

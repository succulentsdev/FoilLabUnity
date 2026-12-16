// WaterVisualTuner.cs: live water look tuning. One WaterLook (waves, surface and buffeting, whitecaps) is pushed to the ocean
// renderers through a MaterialPropertyBlock (the material asset is never modified), to the WaveModel (sea state + wind override)
// and to FftOceanUpload's foam settings. Attach next to EnvironmentView (it adds itself there).
// Play Mode: F4 toggles the panel. Preset hotkeys (work with the panel open or closed): Ctrl+Alt+C = Calm, Ctrl+Alt+M = Medium,
// Ctrl+Alt+S = Stormy. (F5..F10 and 1/2/3 are all taken elsewhere in the project, hence the chords.)
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using FoilLab.Sim;

namespace FoilLab
{
    [DisallowMultipleComponent]
    public sealed class WaterVisualTuner : MonoBehaviour
    {
        public WaterPresetKind Preset = WaterPresetKind.Medium;
        [Tooltip("Optional saved look; used when Preset = Custom at start and by Reset to Preset.")]
        public WaterPreset CustomAsset;
        public WaterLook Look = WaterLook.Medium();
        [Tooltip("Off (default): the venue's own sea follows the sailing wind; only the shader look applies. On: the preset's waves "
                 + "(sea-building wind, swell, spread, chop) replace the venue's sea. Picking a preset by hotkey or panel button turns it on.")]
        public bool OverrideSea;

        public KeyCode ToggleKeyHint => KeyCode.F4;
        bool _overlay;
        Vector2 _scroll;
        readonly List<Renderer> _renderers = new List<Renderer>();
        MaterialPropertyBlock _mpb;
        float _nextScan;
        WaterPresetKind _lastPreset;
        bool _started;

        // wave push bookkeeping: SetSeaState relays out the sea, so it only runs when the wave fields changed (debounced while dragging)
        SimRunner _runner;
        EnvironmentView _env;
        Material _scannedWater;
        WaveModel _wavesApplied;
        float[] _waveKeyApplied;
        bool _wavesDirty;
        float _wavesAt;
        SeaStateParams _venueParams;   // the venue's sea (MapEnvironmentProfile.SeaState(): heavy swell, swell overrides) before the preset took over
        bool _haveVenue;

        static readonly int Cs = Shader.PropertyToID("_WVCapStrength"), Ct = Shader.PropertyToID("_WVCapTiling"),
            Csc = Shader.PropertyToID("_WVCapScroll"), Cf = Shader.PropertyToID("_WVCapFade"),
            Ps = Shader.PropertyToID("_WVPawStrength"), Pc = Shader.PropertyToID("_WVPawScale"),
            Smin = Shader.PropertyToID("_WVMinSmooth"), Smax = Shader.PropertyToID("_WVMaxSmooth"),
            Si = Shader.PropertyToID("_WVSSSInt"), Sp = Shader.PropertyToID("_WVSSSPow"), Sc = Shader.PropertyToID("_WVSSSColor"),
            Wt = Shader.PropertyToID("_WVCapThr"), Wb = Shader.PropertyToID("_WVBreakScale"),
            Wl = Shader.PropertyToID("_WVLaceContrast"), Wsm = Shader.PropertyToID("_WVCapSmooth"),
            Wo = Shader.PropertyToID("_WVTrailOpacity"), Won = Shader.PropertyToID("_WhitecapOnsetKt"),
            Wcov = Shader.PropertyToID("_WVCapCoverage"), Wsl = Shader.PropertyToID("_WVStreakLen"), Wdbg = Shader.PropertyToID("_WVCapDebug"),
            Saa = Shader.PropertyToID("_WVSpecAA"), Rf = Shader.PropertyToID("_WVRoughFloor"), Tu = Shader.PropertyToID("_WVTurbidity"),
            Wc = Shader.PropertyToID("_WVWindCouple");

        void OnEnable() { if (!_started) { LoadPreset(Preset, false); _started = true; } _lastPreset = Preset; Apply(); }
        void OnDisable() { FftOceanUpload.FoamTauOverride = 0; FftOceanUpload.CapThresholdSigma = 1.8f; FftOceanUpload.CapCoverage = 0.55f; FftOceanUpload.CapOnsetKt = 10f; FftOceanUpload.CapBreakScale = 35f; Clear(); if (_wavesApplied != null) { _wavesApplied.WindOverrideMs = double.NaN; } _wavesApplied = null; _waveKeyApplied = null; }

        void OnValidate()
        {
            if (Look == null) Look = WaterLook.Medium();
            if (Preset != _lastPreset) { if (Preset != WaterPresetKind.Custom) LoadPreset(Preset, false); _lastPreset = Preset; }
            else if (Preset != WaterPresetKind.Custom && Look.ToCode() != WaterLook.For(Preset).ToCode()) { Preset = WaterPresetKind.Custom; _lastPreset = Preset; }
            if (isActiveAndEnabled) { ApplyShader(); if (Application.isPlaying) { _wavesDirty = true; _wavesAt = Time.unscaledTime + 0.25f; } }
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f4Key.wasPressedThisFrame) _overlay = !_overlay;
                bool chord = (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed) && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
                if (chord)
                {
                    if (kb.cKey.wasPressedThisFrame) LoadPreset(WaterPresetKind.Calm, true);
                    else if (kb.mKey.wasPressedThisFrame) LoadPreset(WaterPresetKind.Medium, true);
                    else if (kb.sKey.wasPressedThisFrame) LoadPreset(WaterPresetKind.Stormy, true);
                }
            }
            _overlayOpen = _overlay;
            if (Time.unscaledTime >= _nextScan) { _nextScan = Time.unscaledTime + 2f; ApplyShader(true); if (WavesChanged()) _wavesDirty = true; }
            if (_wavesDirty && Time.unscaledTime >= _wavesAt) ApplyWaves();
            PollCaptureRequest();
        }

        // dev capture: a file Temp/fl_capture.req (from a tool outside Unity) asks for a game-view screenshot at Temp/fl_capture.png,
        // logged with the water look's debug and whitecap state, so the look can be checked without someone at the keyboard
        float _captureAt;
        void PollCaptureRequest()
        {
            if (!Application.isEditor || Time.unscaledTime < _captureAt) return;
            _captureAt = Time.unscaledTime + 0.5f;
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Temp"));
            string req = System.IO.Path.Combine(dir, "fl_capture.req");
            if (!System.IO.File.Exists(req)) return;
            try { System.IO.File.Delete(req); } catch (System.Exception) { return; }
            string png = System.IO.Path.Combine(dir, "fl_capture.png");
            ScreenCapture.CaptureScreenshot(png);
            Debug.Log($"[FoilLab] capture -> {png}: preset {Preset}, debug {Look?.DebugMask}, thr {Look?.ThresholdSigma}, cov {Look?.Coverage}, " +
                      $"wind {Look?.WindKt} kt, overrideSea {OverrideSea}");
        }

        // ---- presets -------------------------------------------------------------------------------------------------------------

        [ContextMenu("Reset to Preset")]
        public void ResetToPreset() { LoadPreset(Preset, true); }

        void LoadPreset(WaterPresetKind k, bool apply)
        {
            if (k == WaterPresetKind.Custom)
            {
                if (CustomAsset != null && CustomAsset.Look != null) Look = CustomAsset.Look.Clone();
                else if (Look == null) Look = WaterLook.Medium();
            }
            else Look = WaterLook.For(k);
            Preset = k; _lastPreset = k;
            if (apply) { OverrideSea = true; Apply(); }
        }

        [ContextMenu("Print Values")]
        public void PrintValues() { Debug.Log(Dump()); }

        [ContextMenu("Copy Values")]
        public void CopyValues() { GUIUtility.systemCopyBuffer = Look.ToCode(); Debug.Log("[FoilLab] Water look copied to clipboard"); }

        // ---- apply ---------------------------------------------------------------------------------------------------------------

        /// <summary>Pushes the current look everywhere: shader props, wind override, foam settings, and (debounced) the sea state. Also callable from editor tools.</summary>
        public void Apply()
        {
            ApplyShader();
            _wavesDirty = true; _wavesAt = Time.unscaledTime + (Application.isPlaying ? 0.25f : 0f);
        }

        void ApplyShader() => ApplyShader(false);

        void ApplyShader(bool rescan)
        {
            if (Look == null) return;
            FftOceanUpload.FoamTauOverride = Look.FoamDecaySec;
            FftOceanUpload.CapThresholdSigma = Look.ThresholdSigma;
            FftOceanUpload.CapCoverage = Look.Coverage; FftOceanUpload.CapOnsetKt = Look.OnsetKt; FftOceanUpload.CapBreakScale = Look.BreakScale;
            if (_env == null) _env = GetComponent<EnvironmentView>();
            if (_env == null) _env = FindFirstObjectByType<EnvironmentView>();
            var water = _env != null ? _env.WaterMaterial : null;
            if (water == null) return;
            var shader = water.shader;
            if (rescan || _renderers.Count == 0 || water != _scannedWater)
            {
            _scannedWater = water;
            _renderers.Clear();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial;
                if (m != null && (m == water || m.shader == shader || (shader != null && m.shader != null && m.shader.name == shader.name))) _renderers.Add(r);
            }
            }
            _mpb ??= new MaterialPropertyBlock();
            var L = Look;
            foreach (var r in _renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetFloat(Cs, L.CapillaryStrength); _mpb.SetFloat(Ct, L.CapillaryScale);
                _mpb.SetFloat(Csc, L.CapillaryScroll); _mpb.SetFloat(Cf, L.CapillaryFade);
                _mpb.SetFloat(Ps, L.GustStrength); _mpb.SetFloat(Pc, L.GustScale);
                _mpb.SetFloat(Smin, L.MinSmooth); _mpb.SetFloat(Smax, Mathf.Max(L.MaxSmooth, L.MinSmooth));
                _mpb.SetFloat(Si, L.SSSIntensity); _mpb.SetFloat(Sp, L.SSSPower); _mpb.SetColor(Sc, L.SSSColor);
                _mpb.SetFloat(Wt, L.ThresholdSigma); _mpb.SetFloat(Wb, L.BreakScale);
                _mpb.SetFloat(Wl, L.LaceContrast); _mpb.SetFloat(Wsm, L.FoamSmoothness);
                _mpb.SetFloat(Wo, L.TrailOpacity); _mpb.SetFloat(Won, L.OnsetKt);
                _mpb.SetFloat(Wcov, L.Coverage); _mpb.SetFloat(Wsl, L.StreakLength); _mpb.SetFloat(Wdbg, L.DebugMask);
                _mpb.SetFloat(Saa, L.SpecAA); _mpb.SetFloat(Rf, L.RoughFloor); _mpb.SetFloat(Tu, L.Turbidity);
                _mpb.SetFloat(Wc, L.WindCouple);
                r.SetPropertyBlock(_mpb);
            }
        }

        WaveModel CurrentWaves()
        {
            if (_runner == null) _runner = FindFirstObjectByType<SimRunner>();
            return _runner != null ? _runner.Waves : null;
        }

        bool WavesChanged() { var w = CurrentWaves(); return w != null && w != _wavesApplied; }

        void ApplyWaves()
        {
            _wavesDirty = false;
            if (Look == null || !Application.isPlaying) return;
            var waves = CurrentWaves();
            if (waves == null) return;
            if (waves != _wavesApplied) _haveVenue = false;   // a new sea (map load): its params are the venue's
            if (!OverrideSea)
            {   // hand the sea back to the venue: its wind and its own layout
                if (_wavesApplied != null)
                {
                    _wavesApplied.WindOverrideMs = double.NaN;
                    if (_haveVenue && _wavesApplied == waves) waves.SetSeaState(_venueParams);
                }
                _wavesApplied = null; _waveKeyApplied = null; _haveVenue = false;
                return;
            }
            if (!_haveVenue)
            {
                if (waves.Sea != null) { _venueParams = waves.Sea.Params; _haveVenue = true; }
                else if (waves.Ocean != null) { _venueParams = waves.Ocean.Params; _haveVenue = true; }
            }
            waves.WindOverrideMs = Look.WindKt > 0f ? Look.WindKt * 0.514444 : double.NaN;
            var key = Look.WaveKey();
            bool same = waves == _wavesApplied && _waveKeyApplied != null && _waveKeyApplied.Length == key.Length;
            if (same) for (int i = 0; i < key.Length; i++) if (key[i] != _waveKeyApplied[i]) { same = false; break; }
            if (same) return;
            _wavesApplied = waves; _waveKeyApplied = key;
            if (!_haveVenue) return;   // not a Sea spectrum: only the wind override applies
            waves.SetSeaState(Look.ApplyTo(_venueParams));
        }

        void Clear()
        {
            foreach (var r in _renderers) if (r != null) r.SetPropertyBlock(null);
            _renderers.Clear();
        }

        public string Dump()
        {
            var sb = new StringBuilder("WaterVisualTuner values (preset " + Preset + ")\n");
            sb.Append(Look.ToCode());
            return sb.ToString();
        }

        // ---- panel ---------------------------------------------------------------------------------------------------------------

        static bool _overlayOpen;
        const float PanelW = 420f;
        /// <summary>Width (px, incl. gap) this panel takes beside the F4 Graphics Tuning panel while open.</summary>
        public static float OpenWidth => _overlayOpen ? PanelW + 12f : 0f;

        float Slider(string label, float v, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(150));
            v = GUILayout.HorizontalSlider(v, min, max, GUILayout.Width(150));
            GUILayout.Label(v.ToString("0.###"), GUILayout.Width(50));
            GUILayout.EndHorizontal();
            return v;
        }

        void OnGUI()
        {
            if (!_overlay || Look == null) return;
            GUILayout.BeginArea(new Rect(GraphicsTuningPanel.LeftInset - 4f, 12, PanelW, Mathf.Min(Screen.height - 24, 700)), "Water look (F4)  Ctrl+Alt+C/M/S", GUI.skin.window);
            GUILayout.Space(14);
            _scroll = GUILayout.BeginScrollView(_scroll);

            GUILayout.BeginHorizontal();
            string[] names = { "Calm", "Medium", "Stormy" };
            for (int i = 0; i < 3; i++)
            {
                var k = (WaterPresetKind)i;
                bool on = Preset == k;
                var prev = GUI.backgroundColor;
                if (on) GUI.backgroundColor = new Color(0.4f, 0.8f, 1f);
                if (GUILayout.Button(names[i], GUILayout.Height(24))) LoadPreset(k, true);
                GUI.backgroundColor = prev;
            }
            GUILayout.EndHorizontal();
            GUILayout.Label(Preset == WaterPresetKind.Custom ? "Preset: Custom (edited)" : "Preset: " + Preset);
            bool ov = GUILayout.Toggle(OverrideSea, " Panel drives the waves (off = venue sea, sailing wind; a wave slider turns it on)");
            if (ov != OverrideSea) { OverrideSea = ov; _wavesDirty = true; _wavesAt = Time.unscaledTime; }

            var w = CurrentWaves();
            if (w != null)
            {
                double wo = w.WindOverrideMs;
                string wos = double.IsNaN(wo) ? "off (sailing wind)" : (wo / 0.514444).ToString("0.0") + " kt";
                GUILayout.Label("WindOverride " + wos + "   Hs " + w.Hs().ToString("0.00") + " m   FoldRms " + w.FoldRms.ToString("0.000"));
            }

            GUI.changed = false;
            var L = Look;
            Head("Waves");
            L.WindKt = Slider("WindKt (0 = sailing)", L.WindKt, 0f, 40f);
            L.SwellHeightM = Slider("SwellHeightM", L.SwellHeightM, 0f, 4f);
            L.SwellWavelengthM = Slider("SwellWavelengthM", L.SwellWavelengthM, 20f, 250f);
            L.Choppiness = Slider("Choppiness", L.Choppiness, 0f, 1.5f);
            L.DirectionalSpreadDeg = Slider("DirectionalSpreadDeg", L.DirectionalSpreadDeg, 5f, 90f);
            L.PeakSpreadFrac = Slider("PeakSpreadFrac", L.PeakSpreadFrac, 0.2f, 1f);
            L.CrossSwellWeight = Slider("CrossSwellWeight", L.CrossSwellWeight, 0f, 1f);
            L.CrossSwellAngleDeg = Slider("CrossSwellAngleDeg", L.CrossSwellAngleDeg, -90f, 90f);
            L.SwellAngleFromWindDeg = Slider("SwellAngleFromWindDeg", L.SwellAngleFromWindDeg, -90f, 90f);
            L.WindSeaScale = Slider("WindSeaScale", L.WindSeaScale, 0.1f, 3f);
            L.GroupAmp = Slider("GroupAmp", L.GroupAmp, 0f, 0.3f);

            if (GUI.changed && !OverrideSea) { OverrideSea = true; }   // editing a wave slider hands the waves to the panel
            Head("Surface & Buffeting");
            L.CapillaryStrength = Slider("CapillaryStrength", L.CapillaryStrength, 0f, 3f);
            L.CapillaryScale = Slider("CapillaryScale", L.CapillaryScale, 0.3f, 3f);
            L.CapillaryScroll = Slider("CapillaryScroll", L.CapillaryScroll, 0f, 3f);
            L.CapillaryFade = Slider("CapillaryFade", L.CapillaryFade, 40f, 300f);
            L.WindCouple = Slider("WindCouple", L.WindCouple, 0f, 1f);
            L.GustStrength = Slider("GustStrength", L.GustStrength, 0f, 2f);
            L.GustScale = Slider("GustScale", L.GustScale, 15f, 80f);
            L.SpecAA = Slider("SpecAA", L.SpecAA, 0f, 2f);
            L.RoughFloor = Slider("RoughFloor", L.RoughFloor, 0f, 0.01f);
            L.MinSmooth = Slider("MinSmooth", L.MinSmooth, 0.5f, 1f);
            L.MaxSmooth = Slider("MaxSmooth", L.MaxSmooth, 0.5f, 1f);
            L.Turbidity = Slider("Turbidity", L.Turbidity, 0.2f, 3f);
            L.SSSIntensity = Slider("SSSIntensity", L.SSSIntensity, 0f, 6f);
            L.SSSPower = Slider("SSSPower", L.SSSPower, 1f, 8f);
            var c = L.SSSColor;
            c.r = Slider("SSSColor R", c.r, 0f, 1f); c.g = Slider("SSSColor G", c.g, 0f, 1f); c.b = Slider("SSSColor B", c.b, 0f, 1f);
            L.SSSColor = c;

            Head("Whitecaps");
            L.OnsetKt = Slider("OnsetKt", L.OnsetKt, 0f, 20f);
            L.ThresholdSigma = Slider("ThresholdSigma", L.ThresholdSigma, 0.5f, 5f);
            L.Coverage = Slider("Coverage", L.Coverage, 0f, 1f);
            L.BreakScale = Slider("BreakScale", L.BreakScale, 10f, 120f);
            L.LaceContrast = Slider("LaceContrast", L.LaceContrast, 1f, 8f);
            L.StreakLength = Slider("StreakLength", L.StreakLength, 1f, 12f);
            L.FoamDecaySec = Slider("FoamDecaySec", L.FoamDecaySec, 0.3f, 10f);
            L.FoamSmoothness = Slider("FoamSmoothness", L.FoamSmoothness, 0.1f, 0.4f);
            L.TrailOpacity = Slider("TrailOpacity", L.TrailOpacity, 0f, 0.6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Debug mask", GUILayout.Width(150));
            L.DebugMask = GUILayout.Toolbar(Mathf.Clamp(L.DebugMask, 0, 2), new[] { "Off", "Raw sigma", "Final" });
            GUILayout.EndHorizontal();

            bool edited = GUI.changed;
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reset to Preset")) { LoadPreset(Preset, true); edited = false; }
            if (GUILayout.Button("Print Values")) Debug.Log(Dump());
            if (GUILayout.Button("Copy Values")) CopyValues();
            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            if (edited) { Preset = WaterPresetKind.Custom; _lastPreset = Preset; Apply(); }
        }

        static void Head(string t) { GUILayout.Space(4); GUILayout.Label("<b>" + t + "</b>", new GUIStyle(GUI.skin.label) { richText = true }); }
    }
}

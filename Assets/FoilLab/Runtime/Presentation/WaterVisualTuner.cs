// WaterVisualTuner.cs: live sliders for WaterRealistic's sailing texture and whitecap layers (capillary ripples, cat's paws, backlit
// crest SSS, lace whitecaps). Values go to the ocean renderers through a MaterialPropertyBlock, so the material asset is never modified.
// Attach next to EnvironmentView (or anywhere; it finds the water material through it). F4 toggles a Play Mode overlay.
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FoilLab
{
    [DisallowMultipleComponent]
    public sealed class WaterVisualTuner : MonoBehaviour
    {
        [Header("Capillary ripples")]
        [Range(0f, 3f)] public float CapillaryStrength = 1f;
        [Range(0.3f, 3f)] public float CapillaryTiling = 1.2f;
        [Range(0f, 3f)] public float CapillaryScrollSpeed = 0.6f;
        [Range(40f, 300f)] public float CapillaryFadeDistance = 110f;

        [Header("Cat's paws")]
        [Range(0f, 2f)] public float CatsPawStrength = 1f;
        [Range(15f, 80f)] public float CatsPawScale = 40f;
        [Range(0.5f, 1f)] public float MinSmoothness = 0.78f;
        [Range(0.5f, 1f)] public float MaxSmoothness = 0.92f;

        [Header("Subsurface (backlit crests)")]
        [Range(0f, 6f)] public float CrestSSSIntensity = 1.5f;
        [Range(1f, 8f)] public float CrestSSSPower = 3f;

        [Header("Whitecaps (threshold 1 = none)")]
        [Range(0f, 1f)] public float WhitecapThreshold = 0.38f;
        [Range(10f, 120f)] public float WhitecapBreakupScale = 35f;
        [Range(1f, 8f)] public float WhitecapLaceContrast = 3f;
        [Range(0.1f, 0.4f)] public float WhitecapSmoothness = 0.22f;
        [Range(0f, 0.6f)] public float TrailingFoamOpacity = 0.35f;

        public KeyCode ToggleKeyHint => KeyCode.F4;
        bool _overlay;
        Vector2 _scroll;
        readonly List<Renderer> _renderers = new List<Renderer>();
        MaterialPropertyBlock _mpb;
        float _nextScan;

        static readonly int Cs = Shader.PropertyToID("_WVCapStrength"), Ct = Shader.PropertyToID("_WVCapTiling"),
            Csc = Shader.PropertyToID("_WVCapScroll"), Cf = Shader.PropertyToID("_WVCapFade"),
            Ps = Shader.PropertyToID("_WVPawStrength"), Pc = Shader.PropertyToID("_WVPawScale"),
            Smin = Shader.PropertyToID("_WVMinSmooth"), Smax = Shader.PropertyToID("_WVMaxSmooth"),
            Si = Shader.PropertyToID("_WVSSSInt"), Sp = Shader.PropertyToID("_WVSSSPow"),
            Wt = Shader.PropertyToID("_WVCapThr"), Wb = Shader.PropertyToID("_WVBreakScale"),
            Wl = Shader.PropertyToID("_WVLaceContrast"), Wsm = Shader.PropertyToID("_WVCapSmooth"),
            Wo = Shader.PropertyToID("_WVTrailOpacity");

        void OnEnable() { Apply(); }
        void OnDisable() { Clear(); }
        void OnValidate() { if (isActiveAndEnabled) Apply(); }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f4Key.wasPressedThisFrame) _overlay = !_overlay;
            _overlayOpen = _overlay;
            if (Time.unscaledTime >= _nextScan) { _nextScan = Time.unscaledTime + 2f; Apply(); }
        }

        /// <summary>Collects the renderers drawing the water material and pushes the current values. Also callable from editor tools.</summary>
        public void Apply()
        {
            var env = GetComponent<EnvironmentView>();
            if (env == null) env = FindFirstObjectByType<EnvironmentView>();
            var water = env != null ? env.WaterMaterial : null;
            if (water == null) return;
            _renderers.Clear();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (r.sharedMaterial == water) _renderers.Add(r);
            _mpb ??= new MaterialPropertyBlock();
            foreach (var r in _renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetFloat(Cs, CapillaryStrength); _mpb.SetFloat(Ct, CapillaryTiling);
                _mpb.SetFloat(Csc, CapillaryScrollSpeed); _mpb.SetFloat(Cf, CapillaryFadeDistance);
                _mpb.SetFloat(Ps, CatsPawStrength); _mpb.SetFloat(Pc, CatsPawScale);
                _mpb.SetFloat(Smin, MinSmoothness); _mpb.SetFloat(Smax, Mathf.Max(MaxSmoothness, MinSmoothness));
                _mpb.SetFloat(Si, CrestSSSIntensity); _mpb.SetFloat(Sp, CrestSSSPower);
                _mpb.SetFloat(Wt, WhitecapThreshold); _mpb.SetFloat(Wb, WhitecapBreakupScale);
                _mpb.SetFloat(Wl, WhitecapLaceContrast); _mpb.SetFloat(Wsm, WhitecapSmoothness);
                _mpb.SetFloat(Wo, TrailingFoamOpacity);
                r.SetPropertyBlock(_mpb);
            }
        }

        void Clear()
        {
            foreach (var r in _renderers) if (r != null) r.SetPropertyBlock(null);
            _renderers.Clear();
        }

        public string Dump()
        {
            var sb = new StringBuilder("WaterVisualTuner values\n");
            void L(string n, float v) => sb.Append(n).Append(" = ").Append(v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
            L("CapillaryStrength", CapillaryStrength); L("CapillaryTiling", CapillaryTiling);
            L("CapillaryScrollSpeed", CapillaryScrollSpeed); L("CapillaryFadeDistance", CapillaryFadeDistance);
            L("CatsPawStrength", CatsPawStrength); L("CatsPawScale", CatsPawScale);
            L("MinSmoothness", MinSmoothness); L("MaxSmoothness", MaxSmoothness);
            L("CrestSSSIntensity", CrestSSSIntensity); L("CrestSSSPower", CrestSSSPower);
            L("WhitecapThreshold", WhitecapThreshold); L("WhitecapBreakupScale", WhitecapBreakupScale);
            L("WhitecapLaceContrast", WhitecapLaceContrast); L("WhitecapSmoothness", WhitecapSmoothness);
            L("TrailingFoamOpacity", TrailingFoamOpacity);
            sb.Append("Material props: _WVCapStrength _WVCapTiling _WVCapScroll _WVCapFade _WVPawStrength _WVPawScale _WVMinSmooth _WVMaxSmooth _WVSSSInt _WVSSSPow _WVCapThr _WVBreakScale _WVLaceContrast _WVCapSmooth _WVTrailOpacity");
            return sb.ToString();
        }

        float Slider(string label, float v, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(150));
            v = GUILayout.HorizontalSlider(v, min, max, GUILayout.Width(150));
            GUILayout.Label(v.ToString("0.00"), GUILayout.Width(44));
            GUILayout.EndHorizontal();
            return v;
        }

        static bool _overlayOpen;
        const float PanelW = 420f;
        /// <summary>Width (px, incl. gap) this panel takes beside the F4 Graphics Tuning panel while open.</summary>
        public static float OpenWidth => _overlayOpen ? PanelW + 12f : 0f;

        void OnGUI()
        {
            if (!_overlay) return;
            // sits to the right of the F4 Graphics Tuning panel (both open on F4), never on top of it
            GUILayout.BeginArea(new Rect(GraphicsTuningPanel.LeftInset - 4f, 12, PanelW, Mathf.Min(Screen.height - 24, 620)), "Water look (F4)", GUI.skin.window);
            _scroll = GUILayout.BeginScrollView(_scroll);
            EditorHeader("Capillary ripples");
            CapillaryStrength = Slider("CapillaryStrength", CapillaryStrength, 0f, 3f);
            CapillaryTiling = Slider("CapillaryTiling", CapillaryTiling, 0.3f, 3f);
            CapillaryScrollSpeed = Slider("CapillaryScrollSpeed", CapillaryScrollSpeed, 0f, 3f);
            CapillaryFadeDistance = Slider("CapillaryFadeDistance", CapillaryFadeDistance, 40f, 300f);
            EditorHeader("Cat's paws");
            CatsPawStrength = Slider("CatsPawStrength", CatsPawStrength, 0f, 2f);
            CatsPawScale = Slider("CatsPawScale", CatsPawScale, 15f, 80f);
            MinSmoothness = Slider("MinSmoothness", MinSmoothness, 0.5f, 1f);
            MaxSmoothness = Slider("MaxSmoothness", MaxSmoothness, 0.5f, 1f);
            EditorHeader("Subsurface");
            CrestSSSIntensity = Slider("CrestSSSIntensity", CrestSSSIntensity, 0f, 6f);
            CrestSSSPower = Slider("CrestSSSPower", CrestSSSPower, 1f, 8f);
            EditorHeader("Whitecaps");
            WhitecapThreshold = Slider("WhitecapThreshold", WhitecapThreshold, 0f, 1f);
            WhitecapBreakupScale = Slider("WhitecapBreakupScale", WhitecapBreakupScale, 10f, 120f);
            WhitecapLaceContrast = Slider("WhitecapLaceContrast", WhitecapLaceContrast, 1f, 8f);
            WhitecapSmoothness = Slider("WhitecapSmoothness", WhitecapSmoothness, 0.1f, 0.4f);
            TrailingFoamOpacity = Slider("TrailingFoamOpacity", TrailingFoamOpacity, 0f, 0.6f);
            if (GUILayout.Button("Print Values to Console")) Debug.Log(Dump());
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            if (GUI.changed) Apply();
        }

        static void EditorHeader(string t) { GUILayout.Space(4); GUILayout.Label("<b>" + t + "</b>", new GUIStyle(GUI.skin.label) { richText = true }); }
    }
}

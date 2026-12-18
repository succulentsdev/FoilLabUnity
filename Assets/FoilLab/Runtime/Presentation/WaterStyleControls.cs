// WaterStyleControls.cs — live artist controls for the water, editable in the Inspector in Play Mode.
//  * Style: the shipping FoilLab/Water, or the FoilLab/WaterRealistic rewrite with three presets. Both read the same wave
//    uniforms (WaveModel), so buoyancy / foil physics are identical whichever look is shown.
//  * Tuning (applies to either style): deep / shallow tint, clarity, glint sharpness, foam, SSS, and wave chop (which scales
//    WaveModel amplitude, so the physics follows the drawn waves).
// Runs after EnvironmentView (order 100) so its values win over the per-frame look; baselines are re-read whenever the look
// rewrites a value, so the multipliers stay relative to the shipped look.
// The per-frame work runs from WaterStyleDriver (added in Awake), not from this component's own LateUpdate: the in-game UI
// (SailingSimUIHost.HideOldUi) disables this component outside F2 dev mode to hide the IMGUI style bar, and that used to stop
// the water setup with it. Then neither pass was ever picked (both drew) and the realistic pass ran on unset properties
// (brightness 0), which drew the water as a flat grey plane: black, plus fog. Disabling this component now hides the bar only.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    [DefaultExecutionOrder(200)]
    public sealed class WaterStyleControls : MonoBehaviour
    {
        public enum Style { OriginalFoilLab, Realistic_Tropical, Realistic_OpenOcean, Realistic_Overcast }

        [SerializeField] EnvironmentView environment;
        [SerializeField] SimRunner runner;

        [Header("Style")]
        public Style style = Style.OriginalFoilLab;

        [Header("Tuning (1 = shipped look)")]
        public bool applyTuning = true;
        [Tooltip("OriginalFoilLab only: replace the shipped shallow / deep tints with the pickers below (the Realistic styles always use them).")]
        public bool overrideTint;
        public Color shallowTint = new Color(0.12f, 0.62f, 0.58f);
        public Color deepTint = new Color(0.008f, 0.07f, 0.115f);
        [Range(0.2f, 4f)] public float clarity = 1f;
        [Range(0f, 1f)] public float sunGlintSharpness = 0.8f;
        [Range(0f, 4f)] public float sunGlintGain = 1f;
        [Range(0f, 4f)] public float sssGain = 1f;
        [Range(0f, 3f)] public float foamAmount = 1f;
        [Header("Realistic styles only")]
        [Range(0f, 0.25f)] public float refractStrength = 0.07f;
        [Range(0f, 1.5f)] public float reflStrength = 1f;
        [Range(0f, 2f)] public float detailStrength = 0.7f;
        [Range(0.2f, 4f)] public float detailScale = 1f;
        [Range(40f, 2000f)] public float detailFadeDist = 380f;
        [Range(0.02f, 0.5f)] public float foamSoftness = 0.2f;
        [Range(0.05f, 2f)] public float foamDepth = 0.45f;
        [Range(0.3f, 2f)] public float brightness = 1f;
        [Range(0f, 1f)] public float foamThreshold = 0.38f;
        [Tooltip("Scales the wave amplitude in WaveModel — physics and visuals together.")]
        public bool overrideChop;
        [Range(0f, 3f)] public float waveChop = 1f;
        [Header("Diagnostics: untick to find what draws the big wave around the boat")]
        [Tooltip("The GPU wake field (displaces the surface around the hull, follows the boat).")]
        public bool wakeField = true;
        [Tooltip("Scales only the wake's VERTICAL displacement of the surface (the sim clamps it at +-0.35 m, enough to bury a low hull). Foam and ripples are unaffected. 1 = shipped.")]
        [Range(0f, 1f)] public float wakeHeight = 0.2f;
        [Tooltip("The half-res planar mirror (depends on where the camera looks).")]
        public bool planarReflection = true;
        [Tooltip("Screen-space refraction / depth water (samples the opaque texture, depends on where the camera looks).")]
        public bool refraction = true;
        [Header("Physics")]
        [Tooltip("How closely the hull follows the DRAWN waves. 0 = shipped boat-length filter (short waves are partly ignored, so the hull can sit under them); 1 = unfiltered.")]
        [Range(0f, 1f)] public float physicsWaveFollow = 0.6f;

        Style _applied = (Style)(-1), _profileSetStyle = (Style)(-1);   // forces the first SwapStyle, which picks the pass
        MapEnvironmentController _maps;
        public bool UserStyleOverride { get; private set; }
        readonly Dictionary<string, (float baseV, float written)> _f = new();
        readonly HashSet<string> _missing = new();
        float _logAt = 3f;   // one state log a few seconds in (editor / development builds), once the map profile has run

        internal void SetStyleFromProfile(Style s) { _profileSetStyle = s; style = s; UserStyleOverride = false; }
        public void ClearUserOverride() { UserStyleOverride = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            if (FindFirstObjectByType<EnvironmentView>() == null || FindFirstObjectByType<WaterStyleControls>() != null) return;
            new GameObject("FoilLab Water Style").AddComponent<WaterStyleControls>();
        }

        /// <summary>The live controls (set in Awake, which runs even while the component is disabled), or null.</summary>
        public static WaterStyleControls Instance { get; private set; }
        void OnDestroy() { if (ReferenceEquals(Instance, this)) Instance = null; }

        void Awake()
        {
            Instance = this;
            if (GetComponent<WaterStyleDriver>() == null) gameObject.AddComponent<WaterStyleDriver>();   // Awake runs even while disabled
            if (environment == null) environment = GetComponent<EnvironmentView>();
            if (environment == null) environment = FindFirstObjectByType<EnvironmentView>();
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
            _maps = FindFirstObjectByType<MapEnvironmentController>();
        }

        // Writes base * mult, but re-bases whenever somebody else (the look, the graphics panel) changed the value.
        // Only for properties the shader declares (FoilLab/Water's Properties block): GetFloat answers 0 for an undeclared
        // name, so the old read-modify-write zeroed the uniform every frame (no SSS, whitecaps or glint). A missing one is
        // left alone and reported once.
        void Mul(Material m, string name, float mult)
        {
            if (!m.HasFloat(name))
            {
                if (_missing.Add(name)) Debug.LogWarning($"[FoilLab] Water: '{m.shader.name}' doesn't declare {name}; WaterStyleControls leaves it as the look set it.");
                return;
            }
            float cur = m.GetFloat(name);
            if (!_f.TryGetValue(name, out var e) || Mathf.Abs(cur - e.written) > 1e-6f) e = (cur, cur);
            float v = e.baseV * mult;
            m.SetFloat(name, v);
            _f[name] = (e.baseV, v);
        }

        static readonly string[] Labels = { "Original", "Tropical", "Ocean", "Overcast" };

        // On-screen switcher (Game view), since editor shortcuts can swallow hotkeys.
#if UNITY_EDITOR || DEVELOPMENT_BUILD   // debug switcher: no IMGUI cost in release builds (F8 still cycles)
        GUIContent[] _labelContent;

        void OnGUI()
        {
            var r = new Rect(Screen.width * 0.5f - 200f, Screen.height - 34f, 400f, 28f);
            _labelContent ??= System.Array.ConvertAll(Labels, l => new GUIContent(l));   // the string[] overload builds a GUIContent[] on every OnGUI event
            var next = (Style)GUI.Toolbar(r, (int)style, _labelContent);
            if (next != style) { style = next; UserStyleOverride = true; }
        }
#endif

        /// <summary>One frame of the water setup; WaterStyleDriver calls it whether or not this component is enabled.</summary>
        internal void Tick()
        {
#if FOILLAB_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;   // F8 (the editor often eats it): cycle Original -> Tropical -> OpenOcean -> Overcast
            if (kb != null && kb.f8Key.wasPressedThisFrame) { style = (Style)(((int)style + 1) % 4); UserStyleOverride = true; Debug.Log($"[FoilLab] Water style: {style}"); }
#endif
            var m = environment != null ? environment.WaterMaterial : null;
            if (m == null) return;

            if (style != _applied)
            {
                if (_applied != (Style)(-1) && style != _profileSetStyle) UserStyleOverride = true;
                SwapStyle(m);
                _applied = style;
                _profileSetStyle = (Style)(-1);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_logAt > 0f && Time.timeSinceLevelLoad >= _logAt) { _logAt = -1f; LogState(); }
#endif

            if (!_kwInit) { _planar0 = m.IsKeywordEnabled("_FL_PLANAR"); _refr0 = m.IsKeywordEnabled("_FL_REFR"); _kwInit = true; }
            SetKw(m, "_FL_PLANAR", _planar0 && planarReflection);
            SetKw(m, "_FL_REFR", _refr0 && refraction);
            if (!wakeField) m.SetFloat("uWakeOn", 0f);
            m.SetFloat("uWakeHeight", wakeHeight);

            if (_maps == null) _maps = FindFirstObjectByType<MapEnvironmentController>();
            bool profileOwnsWater = _maps != null && _maps.Look != null && !UserStyleOverride;
            bool realistic = style != Style.OriginalFoilLab;
            if (applyTuning)
            {
                if (realistic)
                {
                    if (!profileOwnsWater)
                    {
                        m.SetColor("_ShallowColor", shallowTint); m.SetColor("_DeepColor", deepTint);
                        m.SetFloat("_Clarity", preset.clarity * clarity);
                        m.SetFloat("_GlintSharpness", sunGlintSharpness);
                        m.SetFloat("_GlintIntensity", preset.glint * sunGlintGain);
                        m.SetFloat("_SSSIntensity", preset.sss * sssGain);
                        m.SetFloat("_FoamAmount", foamAmount); m.SetFloat("_FoamThreshold", foamThreshold);
                        m.SetFloat("_RefractStrength", refractStrength); m.SetFloat("_ReflStrength", reflStrength);
                        m.SetFloat("_DetailStrength", detailStrength); m.SetFloat("_DetailScale", detailScale); m.SetFloat("_DetailFadeDist", detailFadeDist);
                        m.SetFloat("_FoamSoftness", foamSoftness); m.SetFloat("_FoamDepth", foamDepth); m.SetFloat("_Brightness", brightness);
                        m.SetFloat("_FresnelF0", 0.02f); m.SetFloat("_FresnelPower", 5f); m.SetFloat("_SSSPower", 4f);   // shader defaults; a MapEnvironmentProfile overrides them after this runs
                        m.SetFloat("_ToneMap", 1f); m.SetVector("_AbsorbRGB", new Vector4(1.6f, 0.32f, 0.2f, 0f));
                        m.SetColor("_SSSColor", new Color(0.02f, 0.62f, 0.45f)); m.SetColor("_FoamColor", new Color(0.93f, 0.96f, 0.97f));
                    }
                }
                else
                {
                    // original shader: scale the existing look uniforms (absorption falls as clarity rises)
                    Mul(m, "uSSSIntensity", sssGain);
                    Mul(m, "uWhitecap", foamAmount);
                    Mul(m, "uGlintGain", sunGlintGain);
                    if (overrideTint) { TintVec(m, "uShallowTint", shallowTint); TintVec(m, "uDeepEdgeColor", deepTint); }
                }
            }
            if (overrideChop && runner != null && runner.Waves != null) runner.Waves.SetAmpScale(waveChop);
            if (runner != null && runner.Waves != null) runner.Waves.SetPhysFilterScale(1.0 - physicsWaveFollow);
        }

        /// <summary>One line on what draws the water and with what: for a water that looks wrong (Inspector ⋮ menu, or
        /// automatically a few seconds into Play in the editor and development builds).</summary>
        [ContextMenu("Log water state")]
        public void LogState()
        {
            var m = environment != null ? environment.WaterMaterial : null;
            if (m == null) { Debug.Log("[FoilLab] Water state: no water material (EnvironmentView missing or not started)."); return; }
            int total = 0, drawn = 0;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.sharedMaterial == m) { total++; if (r.enabled && r.gameObject.activeInHierarchy) drawn++; }
            var sb = new System.Text.StringBuilder(512);
            sb.Append("[FoilLab] Water state: shader ").Append(m.shader != null ? m.shader.name : "none")
              .Append(m.shader != null && !m.shader.isSupported ? " (NOT SUPPORTED)" : "")
              .Append(", style ").Append(style)
              .Append(", passes ForwardOnly=").Append(m.GetShaderPassEnabled("ForwardOnly"))
              .Append(" SRPDefaultUnlit=").Append(m.GetShaderPassEnabled("SRPDefaultUnlit"))
              .Append(", keywords [").Append(string.Join(" ", m.shaderKeywords)).Append(']')
              .Append(", meshes drawn ").Append(drawn).Append('/').Append(total)
              .Append(", queue ").Append(m.renderQueue)
              .Append(", physical sky ").Append(Shader.GetGlobalFloat("_FlPhysical") > 0.5f);
            if (m.HasColor("_ShallowColor")) sb.Append(", shallow ").Append(m.GetColor("_ShallowColor"));
            if (m.HasFloat("_Brightness")) sb.Append(", brightness ").Append(m.GetFloat("_Brightness").ToString("0.##"));
            if (m.HasFloat("uSSSIntensity")) sb.Append(", uSSSIntensity ").Append(m.GetFloat("uSSSIntensity").ToString("0.###"));
            if (m.HasVector("uMoonDir")) sb.Append(", uMoonDir ").Append(m.GetVector("uMoonDir"));
            if (_missing.Count > 0) sb.Append(", undeclared: ").Append(string.Join(" ", _missing));
            Debug.Log(sb.ToString());
        }

        bool _kwInit, _planar0, _refr0;
        static void SetKw(Material m, string k, bool on) { if (on) m.EnableKeyword(k); else m.DisableKeyword(k); }

        void TintVec(Material m, string name, Color c) { m.SetVector(name, new Vector4(c.r, c.g, c.b, 1f)); }

        struct Preset { public Color shallow, deep; public float clarity, glint, sss; }
        Preset preset;

        void SwapStyle(Material m)
        {
            // One material, two passes: no shader swap, so the look uniforms the drivers set are never discarded.
            bool real = style != Style.OriginalFoilLab;
            m.SetShaderPassEnabled("ForwardOnly", !real);
            m.SetShaderPassEnabled("SRPDefaultUnlit", real);
            m.SetShaderPassEnabled("FoilLabWaterPrepass", real);   // the depth + motion-vector prepass belongs to the realistic pass
            if (real)
            {
                switch (style)
                {
                    case Style.Realistic_Tropical: preset = new Preset { shallow = new Color(0.12f, 0.70f, 0.64f), deep = new Color(0.006f, 0.12f, 0.17f), clarity = 11f, glint = 2.6f, sss = 1.6f }; break;
                    case Style.Realistic_OpenOcean: preset = new Preset { shallow = new Color(0.04f, 0.30f, 0.38f), deep = new Color(0.004f, 0.035f, 0.07f), clarity = 5f, glint = 2.4f, sss = 1.0f }; break;
                    default: preset = new Preset { shallow = new Color(0.10f, 0.30f, 0.30f), deep = new Color(0.02f, 0.07f, 0.09f), clarity = 4f, glint = 0.6f, sss = 0.4f }; break;
                }
                shallowTint = preset.shallow; deepTint = preset.deep;   // preset seeds the tint pickers; edit them live afterwards
            }
            _f.Clear();
        }
    }
}

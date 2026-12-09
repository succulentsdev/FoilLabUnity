// WaterStyleControls.cs — live artist controls for the water, editable in the Inspector in Play Mode.
//  * Style: the shipping FoilLab/Water, or the FoilLab/WaterRealistic rewrite with three presets. Both read the same wave
//    uniforms (WaveModel), so buoyancy / foil physics are identical whichever look is shown.
//  * Tuning (applies to either style): deep / shallow tint, clarity, glint sharpness, foam, SSS, and wave chop (which scales
//    WaveModel amplitude, so the physics follows the drawn waves).
// Runs after EnvironmentView (order 100) so its values win over the per-frame look; baselines are re-read whenever the look
// rewrites a value, so the multipliers stay relative to the shipped look.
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

        Style _applied = (Style)(-1);   // forces the first SwapStyle, which picks the pass
        readonly Dictionary<string, (float baseV, float written)> _f = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            if (FindFirstObjectByType<EnvironmentView>() == null || FindFirstObjectByType<WaterStyleControls>() != null) return;
            new GameObject("FoilLab Water Style").AddComponent<WaterStyleControls>();
        }

        void Awake()
        {
            if (environment == null) environment = GetComponent<EnvironmentView>();
            if (environment == null) environment = FindFirstObjectByType<EnvironmentView>();
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
        }

        // Writes base * mult, but re-bases whenever somebody else (the look, the graphics panel) changed the value.
        void Mul(Material m, string name, float mult)
        {
            float cur = m.GetFloat(name);
            if (!_f.TryGetValue(name, out var e) || Mathf.Abs(cur - e.written) > 1e-6f) e = (cur, cur);
            float v = e.baseV * mult;
            m.SetFloat(name, v);
            _f[name] = (e.baseV, v);
        }

        static readonly string[] Labels = { "Original", "Tropical", "Ocean", "Overcast" };

        // On-screen switcher (Game view), since editor shortcuts can swallow hotkeys.
#if UNITY_EDITOR || DEVELOPMENT_BUILD   // debug switcher: no IMGUI cost in release builds (F8 still cycles)
        void OnGUI()
        {
            var r = new Rect(Screen.width * 0.5f - 200f, Screen.height - 34f, 400f, 28f);
            style = (Style)GUI.Toolbar(r, (int)style, Labels);
        }
#endif

        void LateUpdate()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;   // F8 (the editor often eats it): cycle Original -> Tropical -> OpenOcean -> Overcast
            if (kb != null && kb.f8Key.wasPressedThisFrame) { style = (Style)(((int)style + 1) % 4); Debug.Log($"[FoilLab] Water style: {style}"); }
            var m = environment != null ? environment.WaterMaterial : null;
            if (m == null) return;

            if (style != _applied) { SwapStyle(m); _applied = style; }

            if (!_kwInit) { _planar0 = m.IsKeywordEnabled("_FL_PLANAR"); _refr0 = m.IsKeywordEnabled("_FL_REFR"); _kwInit = true; }
            SetKw(m, "_FL_PLANAR", _planar0 && planarReflection);
            SetKw(m, "_FL_REFR", _refr0 && refraction);
            if (!wakeField) m.SetFloat("uWakeOn", 0f);
            m.SetFloat("uWakeHeight", wakeHeight);

            bool realistic = style != Style.OriginalFoilLab;
            if (applyTuning)
            {
                if (realistic)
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

        bool _kwInit, _planar0, _refr0;
        static void SetKw(Material m, string k, bool on) { if (on) m.EnableKeyword(k); else m.DisableKeyword(k); }

        void TintVec(Material m, string name, Color c) { m.SetVector(name, new Vector4(c.r, c.g, c.b, 1f)); }

        struct Preset { public Color shallow, deep; public float clarity, glint, sss; }
        Preset preset;

        void SwapStyle(Material m)
        {
            // One material, two passes: no shader swap, so the look uniforms the drivers set are never discarded.
            bool real = style != Style.OriginalFoilLab;
            m.SetShaderPassEnabled("UniversalForward", !real);
            m.SetShaderPassEnabled("SRPDefaultUnlit", real);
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

// MapEnvironmentController.cs — applies the active MapEnvironmentProfile on map load.
// Self-installs (no scene edit). Order 300 runs after EnvironmentView (100) and WaterStyleControls (200), so the profile's
// water values win; fog is applied relative to whatever the environment sets, so it never compounds.
//
// CPU/GPU wave sync: SimRunner owns ONE WaveModel. FoilSim samples it for buoyancy and foils, and EnvironmentView feeds the very
// same instance to the water shader through WaterUniformDriver.FillUniforms every frame. The profile's amplitude, wavelength
// scale and mode are written to that instance, so both sides change together. SimRunner.Build creates a new WaveModel
// (boat class change, reset), so the sea settings are re-applied on every Rebuilt.
// The water material is a "FoilLab/Water" material whose realistic pass is "UsePass"-ed, so its properties are not declared on
// the host shader (Material.HasProperty is false for them). They are set unconditionally; the original pass ignores them.
// Fantasy maps (FoilLabLaunch.Game == "fantasy") are skipped.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    [DefaultExecutionOrder(300)]
    public sealed class MapEnvironmentController : MonoBehaviour
    {
        public const string ResourcesPath = "MapProfiles";

        [SerializeField] SimRunner runner;
        [SerializeField] EnvironmentView environment;
        [Tooltip("Leave empty to pick by FoilLabLaunch.Lake from Resources/MapProfiles.")]
        public MapEnvironmentProfile profileOverride;

        public MapEnvironmentProfile Active { get; private set; }
        /// <summary>True when the water the shader draws and the waves the boat rides are the same WaveModel instance.</summary>
        public bool WavesInSync { get; private set; }

        MapEnvironmentProfile[] _all;
        string _loadedFor;
        float _baseDensity, _lastDensity = -1f; Color _baseFog, _lastFog;
        WaterStyleControls _style;

        static readonly int Shallow = Shader.PropertyToID("_ShallowColor"), Deep = Shader.PropertyToID("_DeepColor"), Clarity = Shader.PropertyToID("_Clarity"),
            Absorb = Shader.PropertyToID("_AbsorbRGB"), SssCol = Shader.PropertyToID("_SSSColor"), SssInt = Shader.PropertyToID("_SSSIntensity"),
            SssPow = Shader.PropertyToID("_SSSPower"), F0 = Shader.PropertyToID("_FresnelF0"), FPow = Shader.PropertyToID("_FresnelPower"),
            GlintI = Shader.PropertyToID("_GlintIntensity"), GlintS = Shader.PropertyToID("_GlintSharpness"),
            FoamAmt = Shader.PropertyToID("_FoamAmount"), FoamCol = Shader.PropertyToID("_FoamColor"), FoamThr = Shader.PropertyToID("_FoamThreshold"), FoamDepth = Shader.PropertyToID("_FoamDepth"),
            Refract = Shader.PropertyToID("_RefractStrength"), Refl = Shader.PropertyToID("_ReflStrength"),
            DetailStr = Shader.PropertyToID("_DetailStrength"), DetailFade = Shader.PropertyToID("_DetailFadeDist");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (FindFirstObjectByType<MapEnvironmentController>() != null || FindFirstObjectByType<SimRunner>() == null) return;
            new GameObject("MapEnvironmentController").AddComponent<MapEnvironmentController>();
        }

        void Start()
        {
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
            if (environment == null) environment = FindFirstObjectByType<EnvironmentView>();
            _style = FindFirstObjectByType<WaterStyleControls>();
            _all = Resources.LoadAll<MapEnvironmentProfile>(ResourcesPath);
            if (runner != null) runner.Rebuilt += OnRebuilt;
            Select();
        }

        void OnDestroy() { if (runner != null) runner.Rebuilt -= OnRebuilt; }

        // a new boat class / reset builds a new WaveModel and FoilSim: put the sea back
        void OnRebuilt() { if (Active != null) ApplySea(Active); }

        string Key() => FoilLabLaunch.Lake + "|" + FoilLabLaunch.Game + "|" + (profileOverride != null ? profileOverride.name : "");

        MapEnvironmentProfile Pick()
        {
            if (profileOverride != null) return profileOverride;
            if (FoilLabLaunch.InGame && FoilLabLaunch.Game == "fantasy") return null;
            if (_all != null) foreach (var p in _all) if (p != null && p.Serves(FoilLabLaunch.Lake)) return p;
            return null;
        }

        void Select()
        {
            Active = Pick();
            _loadedFor = Key();
            _lastDensity = -1f;
            if (Active == null) return;
            ApplySea(Active);
            ApplyOnce(Active);
            Debug.Log($"[FoilLab] Map profile: {Active.name} ({Active.archetype}), waves in sync: {WavesInSync}");
        }

        void ApplySea(MapEnvironmentProfile p)
        {
            var w = runner != null ? runner.Waves : null;
            if (w == null) { WavesInSync = false; return; }
            w.SetAmpScale(p.waveAmplitude);
            w.SetLengthScale(p.wavelengthScale);
            var sea = w.Conditions; sea.FetchM = p.fetchKm * 1000.0; sea.DepthM = p.waterDepthM;
            w.SetSea(sea);
            w.SetMode(p.waveMode);
            // the boat's sampler and the shader's uniforms must be the same object
            WavesInSync = ReferenceEquals(runner.Sim != null ? runner.Sim.Waves : null, w);
            if (!WavesInSync) Debug.LogWarning("[FoilLab] FoilSim is not sampling SimRunner.Waves: hull and drawn water would desync.");
        }

        void ApplyOnce(MapEnvironmentProfile p)
        {
            // the realistic pass holds the Beer-Lambert / Schlick / SSS / ripple / foam shading; the profile drives it
            if (p.useRealisticWater && _style != null && _style.style == WaterStyleControls.Style.OriginalFoilLab)
                _style.style = WaterStyleControls.Style.Realistic_Tropical;   // F8 still cycles styles afterwards

            var sun = RenderSettings.sun;
            if (sun != null)
            {
                sun.shadowBias = p.shadowBias; sun.shadowNormalBias = p.shadowNormalBias;
                if (p.overrideSun)
                {
                    sun.transform.rotation = Quaternion.Euler(p.sunElevationDeg, p.sunAzimuthDeg, 0f);
                    sun.color = Mathf.CorrelatedColorTemperatureToRGB(p.sunColorTemperatureK);
                    sun.intensity = p.sunIntensity;
                }
            }
            if (p.overrideBloom)
                foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
                    if (v.profile != null && v.profile.TryGet(out Bloom b)) { b.threshold.Override(p.bloomThreshold); b.intensity.Override(p.bloomIntensity); break; }
        }

        void LateUpdate()
        {
            if (_all == null) return;
            if (_loadedFor != Key()) Select();
            var p = Active;
            if (p == null) return;

            var m = environment != null ? environment.WaterMaterial : null;
            if (m != null)
            {
                m.SetColor(Shallow, p.shallowTint); m.SetColor(Deep, p.deepTint); m.SetColor(SssCol, p.sssColor); m.SetColor(FoamCol, p.foamColor);
                m.SetFloat(Clarity, p.clarity); m.SetFloat(SssInt, p.sssIntensity); m.SetFloat(SssPow, p.sssPower);
                m.SetFloat(F0, p.fresnelF0); m.SetFloat(FPow, p.fresnelPower);
                m.SetFloat(GlintI, p.glintIntensity); m.SetFloat(GlintS, p.glintSharpness);
                m.SetFloat(FoamAmt, p.foamAmount); m.SetFloat(FoamThr, p.foamThreshold); m.SetFloat(FoamDepth, p.foamDepth);
                m.SetFloat(Refract, p.refractStrength); m.SetFloat(Refl, p.reflStrength);
                m.SetFloat(DetailStr, p.detailStrength); m.SetFloat(DetailFade, p.detailFadeDist);
                m.SetVector(Absorb, new Vector4(p.absorbRGB.x, p.absorbRGB.y, p.absorbRGB.z, 0));
            }

            if (p.overrideFog && RenderSettings.fog)
            {
                // detect the environment rewriting fog; keep our scaled values relative to its latest base
                if (!Mathf.Approximately(RenderSettings.fogDensity, _lastDensity)) _baseDensity = RenderSettings.fogDensity;
                if (RenderSettings.fogColor != _lastFog) _baseFog = RenderSettings.fogColor;
                _lastDensity = RenderSettings.fogDensity = _baseDensity * p.fogDensityScale;
                _lastFog = RenderSettings.fogColor = Color.Lerp(_baseFog, p.fogTint, p.fogTintAmount);
            }
        }
    }
}

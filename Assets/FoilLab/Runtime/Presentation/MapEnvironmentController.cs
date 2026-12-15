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
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.InputSystem;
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
        /// <summary>The older, clearer tropical look (F6): no turbidity, long crisp-ripple range, the earlier foam. Overrides the profile's water optics.</summary>
        [Tooltip("Classic clear water (F6): turbidity 0, detail fade 450 m, foam 0.8 / 0.4 m, as the earlier port drew it.")]
        public bool classicClearWater;
        bool _classicApplied;

        public MapEnvironmentProfile Active { get; private set; }
        /// <summary>The profile whose sea state and water look are applied: Active, or under the F3 regime switch the first profile
        /// of that regime (its optics, fetch and depth), on the current venue's shore.</summary>
        public MapEnvironmentProfile Look { get; private set; }
        /// <summary>F3's sea-state switch: null = the map's own regime.</summary>
        public SeaRegime? RegimeOverride { get; private set; }
        /// <summary>True when the water the shader draws and the waves the boat rides are the same WaveModel instance.</summary>
        public bool WavesInSync { get; private set; }

        MapEnvironmentProfile[] _all;
        string _loadedFor;
        float _baseDensity, _lastDensity = -1f; Color _baseFog, _lastFog;
        WaterStyleControls _style;
        bool _waterDirty;
        Material _appliedWaterMat;

        static readonly int Shallow = Shader.PropertyToID("_ShallowColor"), Deep = Shader.PropertyToID("_DeepColor"), Clarity = Shader.PropertyToID("_Clarity"),
            Absorb = Shader.PropertyToID("_AbsorbRGB"), SssCol = Shader.PropertyToID("_SSSColor"), SssInt = Shader.PropertyToID("_SSSIntensity"),
            SssPow = Shader.PropertyToID("_SSSPower"), F0 = Shader.PropertyToID("_FresnelF0"), FPow = Shader.PropertyToID("_FresnelPower"),
            GlintI = Shader.PropertyToID("_GlintIntensity"), GlintS = Shader.PropertyToID("_GlintSharpness"),
            FoamAmt = Shader.PropertyToID("_FoamAmount"), FoamCol = Shader.PropertyToID("_FoamColor"), FoamThr = Shader.PropertyToID("_FoamThreshold"), FoamDepth = Shader.PropertyToID("_FoamDepth"),
            Refract = Shader.PropertyToID("_RefractStrength"), Refl = Shader.PropertyToID("_ReflStrength"),
            DetailStr = Shader.PropertyToID("_DetailStrength"), DetailFade = Shader.PropertyToID("_DetailFadeDist"),
            CapOnset = Shader.PropertyToID("_WhitecapOnsetKt"), ShoreFoam = Shader.PropertyToID("_ShoreFoam"), Streaks = Shader.PropertyToID("_StreakAmount"),
            CatsPaws = Shader.PropertyToID("_CatsPaws"), SeaDetail = Shader.PropertyToID("_SeaDetail"),
            Turbidity = Shader.PropertyToID("_Turbidity");

        /// <summary>The regime's surface character in WaterRealistic: whitecap onset (kt), shore-break foam, open-ocean wind streaks,
        /// cat's-paws / gust patches and the capillary detail band.</summary>
        public static void RegimeLook(SeaRegime r, out float capOnsetKt, out float shoreFoam, out float streaks, out float catsPaws, out float detail)
        {
            switch (r)
            {
                case SeaRegime.Ocean: capOnsetKt = 8f; shoreFoam = 1.3f; streaks = 1f; catsPaws = 0.3f; detail = 0.8f; break;
                case SeaRegime.Bay: capOnsetKt = 9f; shoreFoam = 1f; streaks = 0.3f; catsPaws = 0.7f; detail = 1f; break;
                default: capOnsetKt = 11f; shoreFoam = 0.6f; streaks = 0f; catsPaws = 1.2f; detail = 1.1f; break;
            }
        }

        /// <summary>F3: hot-swap the sea state (and its water look) on the current venue; null goes back to the map's own.</summary>
        public void SetRegimeOverride(SeaRegime? r)
        {
            RegimeOverride = r;
            if (Active == null) return;
            Look = LookFor(Active);
            ApplySea(Look);
            _style?.ClearUserOverride();
            _waterDirty = true;
        }

        public void ReapplyActive()
        {
            _waterDirty = true;
            if (Active != null) ApplyBloom(Active);
        }

        MapEnvironmentProfile LookFor(MapEnvironmentProfile a)
        {
            if (!RegimeOverride.HasValue || a.seaRegime == RegimeOverride.Value || _all == null) return a;
            var want = RegimeOverride.Value;
            var arch = want == SeaRegime.Ocean ? MapArchetype.OpenOcean : want == SeaRegime.Bay ? MapArchetype.CoastalBay : MapArchetype.AlpineLake;
            MapEnvironmentProfile any = null;
            foreach (var p in _all)
            {
                if (p == null || p.seaRegime != want) continue;
                if (p.archetype == arch) return p;
                if (any == null) any = p;
            }
            return any ?? a;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= InstallForScene;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += InstallForScene;
            EnsureController();
        }

        static void InstallForScene(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (FoilLabLaunch.Lake == "sandiego" && FoilLabLaunch.InGame && !FoilLabLaunch.TestMode)
                EnsureController();
        }

        static void EnsureController()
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

        /// <summary>The live controller, or null.</summary>
        public static MapEnvironmentController Instance { get; private set; }
        void Awake() => Instance = this;
        void OnDestroy() { if (ReferenceEquals(Instance, this)) Instance = null; if (runner != null) runner.Rebuilt -= OnRebuilt; }

        // a new boat class / reset builds a new WaveModel and FoilSim: put the sea back
        void OnRebuilt() { if (Look != null) ApplySea(Look); }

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
            if (Active == null) { Look = null; return; }
            Look = LookFor(Active);
            _style?.ClearUserOverride();
            _waterDirty = true;
            ApplySea(Look);
            ApplyOnce(Active);
            Debug.Log($"[FoilLab] Map profile: {Active.name} ({Active.archetype}), waves in sync: {WavesInSync}");
        }

        void ApplySea(MapEnvironmentProfile p)
        {
            var w = runner != null ? runner.Waves : null;
            if (w == null) { WavesInSync = false; return; }
            bool seaSpec = w.Spectrum == WaveSpectrum.Sea;
            if (seaSpec) w.SetSeaState(p.SeaState());
            w.SetAmpScale(!seaSpec || p.seaDebugScales ? p.waveAmplitude : 1f);     // the Sea spectrum sizes itself from wind / fetch / depth
            w.SetLengthScale(!seaSpec || p.seaDebugScales ? p.wavelengthScale : 1f);
            var sea = w.Conditions; sea.FetchM = p.fetchKm * 1000.0; sea.DepthM = p.waterDepthM;
            p.Current(out sea.CurrentX, out sea.CurrentZ);
            w.SetSea(sea);
            w.SetMode(p.waveMode);
            // the boat's sampler and the shader's uniforms must be the same object
            WavesInSync = ReferenceEquals(runner.Sim != null ? runner.Sim.Waves : null, w);
            if (!WavesInSync) Debug.LogWarning("[FoilLab] FoilSim is not sampling SimRunner.Waves: hull and drawn water would desync.");
        }

        void ApplyOnce(MapEnvironmentProfile p)
        {
            // the realistic pass holds the Beer-Lambert / Schlick / SSS / ripple / foam shading; the profile drives it
            if (p.useRealisticWater && _style != null && !_style.UserStyleOverride && _style.style == WaterStyleControls.Style.OriginalFoilLab)
                _style.SetStyleFromProfile(WaterStyleControls.Style.Realistic_Tropical);   // F8 still cycles styles afterwards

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
            ApplyBloom(p);
        }

        static void ApplyBloom(MapEnvironmentProfile p)
        {
            if (!p.overrideBloom) return;
            foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                if (v.GetComponentInParent<SkyWeatherController>() != null) continue;
                if (v.sharedProfile != null && v.sharedProfile.TryGet(out Bloom b)) { b.threshold.Override(p.bloomThreshold); b.intensity.Override(p.bloomIntensity); break; }
            }
        }

        void LateUpdate()
        {
            if (_all == null) return;
            if (_style == null) _style = WaterStyleControls.Instance;
            if (_loadedFor != Key()) Select();
            var p = Look;
            if (p == null) return;
            if (runner != null && runner.Sim != null) { p.Current(out double cx, out double cz); runner.Sim.CurrentX = cx; runner.Sim.CurrentZ = cz; }   // the sim is rebuilt on a boat change

            var m = environment != null ? environment.WaterMaterial : null;
            var kb = Keyboard.current;
            if (kb != null && kb.f6Key.wasPressedThisFrame) { classicClearWater = !classicClearWater; Debug.Log($"[FoilLab] Classic clear water: {classicClearWater}"); }
            if (classicClearWater != _classicApplied) { _classicApplied = classicClearWater; _waterDirty = true; }
            if (m != null && (_style == null || !_style.UserStyleOverride) && (_waterDirty || !ReferenceEquals(m, _appliedWaterMat)))
            {
                _waterDirty = false;
                _appliedWaterMat = m;
                m.SetColor(Shallow, p.shallowTint); m.SetColor(Deep, p.deepTint); m.SetColor(SssCol, p.sssColor); m.SetColor(FoamCol, p.foamColor);
                m.SetFloat(Clarity, p.clarity); m.SetFloat(SssInt, p.sssIntensity); m.SetFloat(SssPow, p.sssPower);
                m.SetFloat(F0, p.fresnelF0); m.SetFloat(FPow, p.fresnelPower);
                m.SetFloat(GlintI, p.glintIntensity); m.SetFloat(GlintS, p.glintSharpness);
                m.SetFloat(FoamAmt, classicClearWater ? 0.8f : p.foamAmount); m.SetFloat(FoamThr, p.foamThreshold); m.SetFloat(FoamDepth, classicClearWater ? 0.4f : p.foamDepth);
                m.SetFloat(Refract, p.refractStrength); m.SetFloat(Refl, p.reflStrength);
                m.SetFloat(DetailStr, p.detailStrength); m.SetFloat(DetailFade, classicClearWater ? Mathf.Max(p.detailFadeDist, 450f) : p.detailFadeDist);
                m.SetVector(Absorb, new Vector4(p.absorbRGB.x, p.absorbRGB.y, p.absorbRGB.z, 0));
                m.SetFloat(Turbidity, classicClearWater ? 0f : p.turbidity);
                RegimeLook(p.seaRegime, out float capOn, out float shore, out float streak, out float paws, out float det);
                m.SetFloat(CapOnset, capOn); m.SetFloat(ShoreFoam, shore); m.SetFloat(Streaks, streak); m.SetFloat(CatsPaws, paws); m.SetFloat(SeaDetail, det);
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

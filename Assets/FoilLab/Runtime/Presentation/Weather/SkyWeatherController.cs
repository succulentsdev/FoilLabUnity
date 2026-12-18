// SkyWeatherController.cs — drives HDRP's physically based sky, volumetric clouds, fog, sun, moon and exposure from the pure C#
// weather sim (WeatherDriver.Weather), and switches the FoilLab shaders into physical mode (FoilLabHDRP.hlsl: lux lighting,
// HDRP's ambient probe and sky texture, HDRP fog, ACES and EV100 exposure from HDRP instead of the three.js tonemap).
//
// One runtime global Volume (priority 100, above the legacy FoilLabHDRPVolume) holds:
//   VisualEnvironment     Physically Based sky + Cloud Layer, global wind = the cumulus deck's drift
//   PhysicallyBasedSky    air density from the venue's elevation, aerosol optical depth / scale height / phase from the air mass
//   VolumetricClouds      Manual: a cloud map baked from the sim's cumulus / stratus / squall field (R cover, G rain, B type,
//                         A top) and a type × height LUT. The map never scrolls by itself (cloudMapSpeedMultiplier 0): its
//                         tiling and offset place one period of the sim's own field, so the clouds overhead are the ones
//                         that shade the water and gust the boat. The shape and erosion noise scroll at the deck's speed.
//   CloudLayer            altocumulus (R) and cirrus (G) as upper-hemisphere lat-long maps seen from the camera
//   Fog                   height fog + volumetric fog from the sim's visibility, haze scale height and mist
//   Exposure / Tonemapping   Fixed EV100 (the sim's metered target, eased like an eye) and ACES
//   IndirectLightingController   ambient / reflection multipliers
// plus LocalVolumetricFog slabs for morning mist and the marine layer, the scene's sun (top-of-atmosphere lux, so HDRP's
// atmosphere reddens and dims it) and a moon light (illuminated fraction, phase angle).
//
// Nothing allocates per frame: the bakes write preallocated float arrays a few rows per frame and upload with SetPixelData.
// Turning `physical` off (F5) restores the legacy look: the scene light, the camera clear mode and the three.js shaders.
using FoilLab.Sim;
using FoilLab.Sim.Weather;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    public enum SkyQualityTier { HighPC = 0, MidPCSteamDeck = 1 }

    /// <summary>Where the volumetric clouds come from: HDRP's own tuned presets (Sparse / Cloudy / Overcast / Stormy, picked
    /// from the weather), or the weather sim's own cloud map and LUT (wind-coupled, matches the FoilLab cloud shadows).</summary>
    public enum CloudSource { HdrpPresets = 0, WeatherSimMap = 1 }

    [DefaultExecutionOrder(-50)]   // after WeatherDriver (-110), before FoilLabPipelineRunner (0) and EnvironmentView (100) so ExternalSky & PhysicalOverride engage on Frame 1
    public sealed class SkyWeatherController : MonoBehaviour
    {
        [Tooltip("HDRP physical sky, clouds, fog and lux lighting. Off = the legacy three.js look.")]
        public bool physical = true;
        [Tooltip("Cloud shadows: HDRP's own volumetric cloud shadows (they also cut the light shafts); with the weather-sim map, also on the water, boat and terrain shaders.")]
        public bool cloudShadows = true;
        [Tooltip("HDRP VolumetricClouds raymarching over the physical sky (the planar mirror still skips them, see HdrpCameraSetup.StripForCapture).")]
        public bool enableVolumetricClouds = true;
        [Tooltip("HDRP presets: Unity's tuned cloud shapes, chosen from the weather (the default, the prettiest). Weather sim map: the sim's own wind-coupled cloud field and the matching cloud shadows on the water.")]
        public CloudSource cloudSource = CloudSource.HdrpPresets;
        [Tooltip("Sky from the HDRI library (Resources/FoilLabHdriSky) instead of the physical sky + volumetric clouds. F2 cycles volumetric -> each HDRI -> volumetric. Falls back to the physical sky when the library is missing.")]
        public bool useHdriSky = false;
        [Tooltip("Volumetric lighting: a thin sunlit haze through the volumetric fog, so the sun throws light shafts past cloud edges, masts and the shore.")]
        public bool volumetricLighting = true;
        [Tooltip("Light shafts: the haze is at least this dense (mean free path, m). Lower = stronger shafts and a hazier horizon.")]
        public float lightShaftMeanFreePathM = 16000f;
        [Tooltip("Light shafts: the haze reaches at least this high (m), up to the cloud base, so shafts fall from the clouds.")]
        public float lightShaftTopM = 1200f;
        [Tooltip("Light shafts: forward scattering of the haze (0 = even, 0.9 = a tight glow around the sun).")]
        [Range(0f, 0.9f)] public float lightShaftAnisotropy = 0.7f;
        [Tooltip("Light shafts under a high sun (full by 35°): the haze floor relaxes to this mean free path (m), so the daytime horizon stays a crisp line with a thin pale band instead of a milky wall.")]
        public float lightShaftMeanFreePathHighSunM = 36000f;
        [Tooltip("Seconds between re-renders of HDRP's sky cube (what the water and the gelcoat reflect, drifting clouds included).")]
        public float skyReflectionPeriodS = 1f;
        public SkyQualityTier quality = SkyQualityTier.HighPC;
        [Tooltip("Added to the metered exposure, EV (positive brightens). Was +0.5, which with the low sun's bright sky and a glittering water sheet read as blown out; 0 keeps ACES' shoulder room.")]
        public float exposureCompensation = 0f;
        [Tooltip("Extra EV pulled off when the sun is low (golden hour): the metered scene is mostly shaded water and sky, so it over-exposes the sun's side. Full below 8°, gone by 30°, none at night.")]
        public float lowSunRelief = 0.6f;
        /// <summary>The live look-dev knobs (F4 panel). Baseline = no change.</summary>
        [System.NonSerialized] public GraphicsLook look = GraphicsLook.Baseline;
        public float minEV100 = -2.5f, maxEV100 = 16f;
        [Tooltip("Automatic (histogram) exposure bounds by day, EV100: the floor lets heavy overcast brighten up, the ceiling keeps full sun from blowing out. Night / twilight opens the floor to minEV100.")]
        public float dayLimitMinEV100 = 10f, dayLimitMaxEV100 = 15.5f;
        [Tooltip("Adaptation speeds of the histogram exposure (HDRP units; higher is quicker).")]
        public float adaptDarkToLight = 2.5f, adaptLightToDark = 1.5f;
        [Tooltip("High sun (full by ~35°, none below 15°): EV added on top of the compensation so white hulls and sails read white, the day-lit counterpart of lowSunRelief.")]
        public float middayLift = 0.4f;
        [Tooltip("High sun: colour-grade punch added to the Colour Adjustments (contrast, saturation; -100..100) so ACES doesn't leave midday flat.")]
        public float middayContrast = 10f, middaySaturation = 10f;
        [Tooltip("High sun: share of the aerosol (haze) density removed so the midday sky reads clean blue, not grey-blue.")]
        [Range(0f, 0.6f)] public float middayAerosolCut = 0.3f;
        /// <summary>Set by the F7 look (VisualPresets): a scale on the sky's aerosol density and a ceiling on the haze's forward
        /// scattering (sky aerosol and volumetric fog). The defaults change nothing.</summary>
        [System.NonSerialized] public float presetAerosolMul = 1f, presetAnisotropyCap = 0.95f;
        [Tooltip("Strength of the cloud shadow on the FoilLab shaders (water, boat): 1 blocks the sun fully, lower lets the sky fill show.")]
        [Range(0f, 1f)] public float cloudShadowStrength = 0.7f;
        [Tooltip("Cloud shadow strength under a full deck (the Overcast and Stormy presets): the sun's beam is all but gone, the sky lights the scene.")]
        [Range(0f, 1f)] public float overcastShadowStrength = 0.93f;
        [Tooltip("Seconds for the exposure to settle (the eye's adaptation).")]
        public float exposureAdaptSeconds = 1.5f;
        [Range(0f, 2f)] public float indirectDiffuseMultiplier = 1.4f, reflectionMultiplier = 1f;

        WeatherDriver _driver;
        Volume _volume;
        VolumeProfile _profile;
        VisualEnvironment _ve; PhysicallyBasedSky _pb; VolumetricClouds _vc; UnityEngine.Rendering.HighDefinition.CloudLayer _cl;
        Fog _fog; Exposure _exp; Tonemapping _tm; IndirectLightingController _ilc; ColorAdjustments _ca;
        LocalVolumetricFog _mist, _marine;
        HDRISky _hs; HdriSkyManager _hdriMgr;

        Light _sun, _moon; HDAdditionalLightData _sunHd, _moonHd;
        bool _sunSaved; Color _sunColor; float _sunIntensity, _sunTemp, _sunAngDia; bool _sunUseTemp; Quaternion _sunRot; LightShadows _sunShadows;
        Camera _cam; HDAdditionalCameraData _camHd; bool _camSaved; HDAdditionalCameraData.ClearColorMode _camClear;

        bool _applied;              // physical mode is currently applied
        int _seenConfig = -1;
        float _ev = float.NaN;
        SkyQualityTier _builtTier = (SkyQualityTier)(-1);

        // ---- bakes -----------------------------------------------------------------------------------------------------
        const int LutW = 32, LutH = 64;
        int _mapRes, _shadowRes, _skyW, _skyH, _rowsPerFrame, _mapRowsPerFrame;
        float _shadowExtent;
        float[] _mapBuf, _lutBuf, _shadowBuf, _skyBuf;
        Texture2D _mapTex, _lutTex, _shadowTex; readonly Texture2D[] _skyTex = new Texture2D[2]; int _skyFlip;
        int _mapRow = -1, _shadowRow = -1, _skyRow = -1;
        // the state each bake was started from (applied with its upload, so map, LUT and slab always match)
        double _bakeSlabBottom, _bakeSlabTop, _slabBottom = 900, _slabTop = 3200;
        double _shadowCx, _shadowCz, _shadowOx, _shadowOz, _appliedShadowCx, _appliedShadowCz, _appliedShadowOx, _appliedShadowOz;
        bool _haveShadow, _haveMap, _haveSky;
        bool _lastShadowActive;
        float _lastVcWindKmh = float.NaN, _lastVcWindOri = float.NaN;
        double _lastMapKey = double.NaN, _lastSkyKey = double.NaN, _lastShadowKey = double.NaN;

        static readonly int PhysicalId = Shader.PropertyToID("_FlPhysical");
        static readonly int CloudShadowId = Shader.PropertyToID("_FlCloudShadow"), CloudShadowParamsId = Shader.PropertyToID("_FlCloudShadowParams");

        /// <summary>Drives the controller from this sim when no WeatherDriver is present (edit-mode tests, tools).</summary>
        public WeatherSim WeatherOverride;
        public WeatherSim Weather => _driver != null ? _driver.Weather : WeatherOverride;
        public float CurrentEV100 => _ev;
        public bool PhysicalApplied => _applied;

        void Awake()
        {
            _driver = GetComponent<WeatherDriver>();
            if (_driver == null) _driver = FindFirstObjectByType<WeatherDriver>();
            quality = DetectTier();
        }

        static SkyQualityTier DetectTier()
        {
            // Steam Deck (AMD "Custom GPU" APU) and other low-end GPUs get the mid tier
            string gpu = SystemInfo.graphicsDeviceName ?? "";
            if (gpu.Contains("Custom GPU") || gpu.Contains("Van Gogh") || SystemInfo.graphicsMemorySize < 3000) return SkyQualityTier.MidPCSteamDeck;
            return SkyQualityTier.HighPC;
        }

        void OnDisable() { if (_applied) Restore(); }

        void OnDestroy() => Release();

        /// <summary>Hand the scene back (lights, camera, shader globals) and free the runtime profile and bake textures.
        /// Called on destroy; edit-mode callers call it themselves, since Unity sends no OnDisable / OnDestroy there.</summary>
        public void Release()
        {
            if (_applied) Restore();
            if (_volume != null) Free(_volume.gameObject);
            if (_mist != null) Free(_mist.gameObject);
            if (_marine != null) Free(_marine.gameObject);
            _volume = null; _mist = _marine = null;
            Free(_profile); Free(_mapTex); Free(_lutTex); Free(_shadowTex);
            for (int i = 0; i < 2; i++) Free(_skyTex[i]);
            _profile = null; _mapTex = _lutTex = _shadowTex = null; _skyTex[0] = _skyTex[1] = null;
            _builtTier = (SkyQualityTier)(-1);
        }

        static void Free(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // ---- build -----------------------------------------------------------------------------------------------------
        void BuildVolume()
        {
            var go = new GameObject("FoilLab Sky Volume") { layer = 0 };
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true; _volume.priority = 100;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "FoilLab Sky (runtime)";
            _ve = _profile.Add<VisualEnvironment>(true);
            _hs = _profile.Add<HDRISky>(true);
            _pb = _profile.Add<PhysicallyBasedSky>(true);
            _vc = _profile.Add<VolumetricClouds>(true);
            _cl = _profile.Add<UnityEngine.Rendering.HighDefinition.CloudLayer>(true);
            _fog = _profile.Add<Fog>(true);
            if (FoilLabLaunch.Lake == "sandiego")
            {
                var shadows = _profile.Add<HDShadowSettings>();
                // 2.2 km: the harbour, the waterfront and the bay's near shore. The first three cascades end at 55 / 264 / 1200 m, near the
                // old 55 / 264 / 924 m. Past it (Point Loma at 5-6 km, the inland hills) the terrain shades by its normals, slope and
                // fog, no longer by a cast shadow: it was 6500 m, which put the 281k-tri mid ring into the shadow cascades every frame.
                const float range = 2200f;
                shadows.maxShadowDistance.Override(range);
                shadows.cascadeShadowSplitCount.Override(4);
                shadows.cascadeShadowSplit0.Override(55f / range);
                shadows.cascadeShadowSplit1.Override(264f / range);
                shadows.cascadeShadowSplit2.Override(1200f / range);
            }
            _exp = _profile.Add<Exposure>(true);
            _tm = _profile.Add<Tonemapping>(true);
            _ilc = _profile.Add<IndirectLightingController>(true);
            _ca = _profile.Add<ColorAdjustments>(true);
            var cs = _profile.Add<ContactShadows>(true);   // the boats' micro-shadows (BoatLit reads HDRP's contact-shadow buffer): boat-sized reach
            cs.enable.Override(true); cs.length.Override(0.15f); cs.opacity.Override(0.9f); cs.maxDistance.Override(35f); cs.fadeDistance.Override(6f);
            _volume.profile = _profile;

            _ve.skyType.Override((int)SkyType.PhysicallyBased);
            _ve.cloudType.Override((int)CloudType.CloudLayer);
            _ve.skyAmbientMode.Override(SkyAmbientMode.Dynamic);

            _pb.type.Override(PhysicallyBasedSkyModel.EarthAdvanced);
            _pb.atmosphericScattering.Override(true);
            // the water and the boats reflect HDRP's sky cube (clouds included). OnChanged only re-renders it when a sky parameter or the
            // sun moves, so with the clock held the clouds drifted on screen while the gelcoat kept reflecting where they had been
            _pb.updateMode.Override(EnvironmentUpdateMode.Realtime); _pb.updatePeriod.Override(skyReflectionPeriodS);
            _pb.groundTint.Override(new Color(0.03f, 0.075f, 0.10f));   // the sky cube's lower hemisphere (what the boats reflect below the horizon) is dark sea, not HDRP's default tan ground: curved white hulls pick up a blue band

            _vc.enable.Override(false);
            _vc.shadows.Override(false);
            _lastVcWindKmh = float.NaN; _lastVcWindOri = float.NaN;
            _vc.cloudControl.Override(VolumetricClouds.CloudControl.Manual);
            _vc.cloudMapSpeedMultiplier.Override(0f);   // the map is placed by tiling / offset, never scrolled by HDRP
            _vc.shapeSpeedMultiplier.Override(1f); _vc.erosionSpeedMultiplier.Override(1f);
            // Retain more low-density edges in sunset light.
            _vc.shapeFactor.Override(0.94f); _vc.shapeScale.Override(32f);
            _vc.erosionFactor.Override(0.76f); _vc.erosionScale.Override(172f);
            _vc.multiScattering.Override(0.8f); _vc.powderEffectIntensity.Override(0.25f);
            _vc.scatteringTint.Override(new Color(0f, 0f, 0f));
            _vc.altitudeDistortion.Override(0.25f);
            _vc.shadowDistance.Override(8000f);
            _vc.shadowOpacity.Override(0.45f);   // was 0.8: heavy cloud cover dropped near-black patches over the boat

            _cl.upperHemisphereOnly.Override(true);
            _cl.layers.Override(CloudMapMode.Double);
            InitLayer(_cl.layerA, true);
            InitLayer(_cl.layerB, false);

            _fog.enabled.Override(true);
            _fog.colorMode.Override(FogColorMode.SkyColor);
            _fog.maxFogDistance.Override(20000f);
            _fog.mipFogNear.Override(0f); _fog.mipFogFar.Override(4000f); _fog.mipFogMaxMip.Override(0.5f);
            _fog.baseHeight.Override(0f);
            _fog.albedo.Override(Color.white);
            _fog.multipleScatteringIntensity.Override(0.5f);
            _fog.denoisingMode.Override(FogDenoisingMode.Gaussian);

            _exp.mode.Override(ExposureMode.AutomaticHistogram);
            _exp.meteringMode.Override(MeteringMode.CenterWeighted);
            _exp.adaptationMode.Override(AdaptationMode.Progressive);
            _exp.histogramPercentages.Override(new Vector2(45f, 94f));
            _tm.mode.Override(TonemappingMode.ACES);
            var bloom = _profile.Add<Bloom>();
            bloom.intensity.Override(0.085f);
            bloom.threshold.Override(1.15f);
            bloom.scatter.Override(0.54f);

            _mist = NewLocalFog("FoilLab Mist");
            _marine = NewLocalFog("FoilLab Marine Layer");
        }

        static void InitLayer(UnityEngine.Rendering.HighDefinition.CloudLayer.CloudMap m, bool red)
        {
            m.opacityR.Override(red ? 1f : 0f); m.opacityG.Override(red ? 0f : 1f); m.opacityB.Override(0f); m.opacityA.Override(0f);
            m.distortionMode.Override(CloudDistortionMode.None);   // the bake moves the pattern with the deck
            m.lighting.Override(true);
            m.thickness.Override(red ? 0.45f : 0.15f);
            m.castShadows.Override(false);
            m.rotation.Override(0f);
        }

        LocalVolumetricFog NewLocalFog(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var f = go.AddComponent<LocalVolumetricFog>();
            var p = f.parameters;
            p.albedo = Color.white; p.meanFreePath = 1000f; p.size = new Vector3(2000, 30, 2000);
            p.positiveFade = new Vector3(0.25f, 0.6f, 0.25f); p.negativeFade = new Vector3(0.25f, 0.05f, 0.25f);
            p.distanceFadeStart = 1500f; p.distanceFadeEnd = 4000f;
            p.falloffMode = LocalVolumetricFogFalloffMode.Exponential;
            f.parameters = p;
            go.SetActive(false);
            return f;
        }

        void BuildBakes(SkyQualityTier tier)
        {
            bool hi = tier == SkyQualityTier.HighPC;
            // cloud map: one 40.96 km cumulus period. The map is the sim's thresholded fbm sampled at texel centres with no
            // prefilter, so its finest octaves alias into texel-sized steps that HDRP's bilinear lookup draws as crosses and
            // diamonds. 768 texels (53 m) on High and 384 (107 m) on Mid keep a fair-weather cumulus 20-30 / 10-15 texels
            // wide. A full rebake takes about 3 s on High (192 frames of 4 rows) and 2 s on Mid.
            int mapRes = hi ? 768 : 384, shadowRes = hi ? 128 : 96, skyW = hi ? 256 : 128, skyH = hi ? 64 : 32;
            _rowsPerFrame = hi ? 8 : 6;
            _mapRowsPerFrame = hi ? 4 : 3;
            _shadowExtent = hi ? 4000f : 3000f;
            if (SimMapClouds)
            {
                if (mapRes != _mapRes || _mapTex == null)
                {
                    _mapRes = mapRes; _mapBuf = new float[4 * mapRes * mapRes];
                    if (_mapTex != null) Free(_mapTex);
                    _mapTex = NewTex(mapRes, mapRes, TextureFormat.RGBAFloat, TextureWrapMode.Repeat, "FoilLab Cloud Map");
                    _haveMap = false; _mapRow = -1; _lastMapKey = double.NaN;
                }
                if (_lutTex == null) { _lutBuf = new float[4 * LutW * LutH]; _lutTex = NewTex(LutW, LutH, TextureFormat.RGBAFloat, TextureWrapMode.Clamp, "FoilLab Cloud LUT"); }
                if (shadowRes != _shadowRes || _shadowTex == null)
                {
                    _shadowRes = shadowRes; _shadowBuf = new float[shadowRes * shadowRes];
                    if (_shadowTex != null) Free(_shadowTex);
                    _shadowTex = NewTex(shadowRes, shadowRes, TextureFormat.RFloat, TextureWrapMode.Clamp, "FoilLab Cloud Shadow");
                    _haveShadow = false; _shadowRow = -1; _lastShadowKey = double.NaN;
                }
            }
            if (skyW != _skyW || _skyTex[0] == null || _skyTex[1] == null)
            {
                _skyW = skyW; _skyH = skyH; _skyBuf = new float[4 * skyW * skyH];
                for (int i = 0; i < 2; i++)
                {
                    if (_skyTex[i] != null) Free(_skyTex[i]);
                    _skyTex[i] = NewTex(skyW, skyH, TextureFormat.RGBAFloat, TextureWrapMode.Clamp, "FoilLab Sky Layer");
                    _skyTex[i].wrapModeU = TextureWrapMode.Repeat;
                }
                _haveSky = false; _skyRow = -1; _lastSkyKey = double.NaN;
            }
            // HDRP-side quality
            // HDRP minimum is 32. High takes a few more primary steps and HDRP's default light steps (the self-shadowed
            // cores and lit edges are what make the clouds read as volumes); Mid stays at the floor.
            _vc.numPrimarySteps.Override(hi ? 48 : 32);
            _vc.numLightSteps.Override(hi ? 6 : 3);
            // micro erosion: the high-frequency wisps on the edges, on both tiers (lighter on Mid)
            _vc.microErosion.Override(true);
            _vc.microErosionScale.Override(hi ? 600f : 450f); _vc.microErosionFactor.Override(hi ? 0.46f : 0.32f);
            // less history than HDRP's 0.95: the follow camera moves with the boat, and long history smeared the clouds
            _vc.temporalAccumulationFactor.Override(0.9f);   // fewer steps lean on the history to hide banding
            _vc.ghostingReduction.Override(true);
            _vc.shadowResolution.Override(hi ? VolumetricClouds.CloudShadowResolution.Medium256 : VolumetricClouds.CloudShadowResolution.Low128);
            _vc.fadeInMode.Override(VolumetricClouds.CloudFadeInMode.Automatic);
            _cl.resolution.Override(hi ? CloudResolution.CloudResolution1024 : CloudResolution.CloudResolution512);
            _cl.layerA.steps.Override(hi ? 8 : 4); _cl.layerB.steps.Override(hi ? 4 : 2);
            _fog.enableVolumetricFog.Override(true);
            // the froxel grid's reach: light shafts under the clouds are kilometres long, so the grid reaches 1.5 km on High
            // (800 m on Mid). HDRP's slice count is fixed by the quality settings, so this spreads the same cost further.
            _fog.depthExtent.Override(volumetricLighting ? (hi ? 1500f : 800f) : (hi ? 512f : 160f));
            _builtTier = tier;
            _vcSource = -1; _vcPreset = -1;   // re-apply the cloud preset over the tier's settings
        }

        bool _warnedLost;
        bool BakesLost() => (_skyTex[0] == null || _skyTex[1] == null) || (SimMapClouds && (_mapTex == null || _lutTex == null || _shadowTex == null));
        bool SimMapClouds => enableVolumetricClouds && cloudSource == CloudSource.WeatherSimMap;

        static Texture2D NewTex(int w, int h, TextureFormat f, TextureWrapMode wrap, string name)
        {
            var t = new Texture2D(w, h, f, false, true) { name = name, wrapMode = wrap, filterMode = FilterMode.Bilinear, anisoLevel = 0 };
            t.hideFlags = HideFlags.DontSave;
            return t;
        }

        // ---- frame -----------------------------------------------------------------------------------------------------
        void Update()
        {
            // F2: next sky in the HDRI library (wraps); the preset name shows for two seconds
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.f5Key.wasPressedThisFrame) { physical = !physical; Debug.Log($"[FoilLab] Physical sky: {physical}"); }   // F5: physical sky <-> legacy look
            if (kb == null || !kb.f2Key.wasPressedThisFrame) return;
            CycleSky();
            _skyLabelUntil = Time.unscaledTime + 2f;
        }

        /// <summary>F2: volumetric clouds -> each HDRI sky in turn -> back to volumetric clouds.</summary>
        public void CycleSky()
        {
            if (!HdriReady()) { useHdriSky = false; return; }
            if (!useHdriSky) { useHdriSky = true; _hdriMgr.SetPreset(0); }
            else if (_hdriMgr.Index >= _hdriMgr.Count - 1) useHdriSky = false;
            else _hdriMgr.Next();
        }

        /// <summary>Show HDRI sky <paramref name="index"/> (0-based) instead of the volumetric clouds; false when the library is missing.</summary>
        public bool SetHdriSky(int index)
        {
            if (!HdriReady()) return false;
            useHdriSky = true; _hdriMgr.SetPreset(index, true);
            return true;
        }

        float _skyLabelUntil; GUIStyle _skyLabelStyle;
        void OnGUI()
        {
            if (SailingSim.UI.UiVisibility.Hidden) return;
            if (Time.unscaledTime > _skyLabelUntil) return;
            if (_skyLabelStyle == null) _skyLabelStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold };
            var preset = useHdriSky && _hdriMgr != null ? _hdriMgr.Current : null;
            string label = preset != null ? $"Sky {_hdriMgr.Index + 1}/{_hdriMgr.Count}: {preset.name}  (F2)" : "Sky: volumetric clouds  (F2)";
            GUI.Label(new Rect(0, 40, Screen.width, 36), label, _skyLabelStyle);
        }

        void LateUpdate() => Step();

        /// <summary>One frame of the sky: lights, exposure, sky, fog, clouds and cloud shadows from the sim's snapshot.
        /// LateUpdate calls it; edit-mode tests call it directly. Allocates nothing once built.</summary>
        public void Step()
        {
            var w = Weather;
            if (_driver != null && _driver.ConfigVersion != _seenConfig)
            {   // a new venue: its profile says whether it starts in the physical sky
                _seenConfig = _driver.ConfigVersion;
                physical = _driver.Profile == null || _driver.Profile.useSkyWeather;
            }
            bool want = physical && w != null && isActiveAndEnabled;
            if (!want) { if (_applied) Restore(); return; }
            if (_volume == null) BuildVolume();
            bool hdri = useHdriSky && HdriReady();
            if (hdri) { if (_builtTier != (SkyQualityTier)(-1)) FreeBakes(); }
            else if (_builtTier != quality) BuildBakes(quality);
            else if (BakesLost())
            {   // something destroyed a bake texture under us (it showed as a NullReferenceException in UpdateClouds every
                // frame): build the missing ones again rather than write into a dead texture
                if (!_warnedLost) { Debug.LogWarning("FoilLab sky: a cloud bake texture was destroyed; rebuilding it."); _warnedLost = true; }
                BuildBakes(quality);
            }
            if (!_applied) Engage();
            if (_cam == null || !_cam.isActiveAndEnabled) FindCamera();

            ref readonly var s = ref w.Snapshot;
            Vector3 camPos = _cam != null ? _cam.transform.position : Vector3.zero;

            if (hdri)
            {
                UpdateHdri();
                UpdateFog(w, in s, camPos);
                SetOverride(_fog.enableVolumetricFog, w.Atmosphere.Mist > 0.03 || w.Atmosphere.MarineLayer > 0.03);   // only the mist / marine slabs need the froxel pass
                return;
            }
            if (_hdriWas) LeaveHdri();
            UpdateLights(w, in s);
            UpdateExposure(w, in s);
            UpdateSky(w, in s);
            UpdateMainLight(w, in s, camPos);
            UpdateFog(w, in s, camPos);
            UpdateClouds(w, camPos);
            UpdateCloudShadow(w, in s, camPos);
        }

        // ---- HDRI sky (replaces the physical sky and every cloud pass) ---------------------------------------------------
        bool _hdriWas;

        /// <summary>Back from an HDRI to the physical sky: its sky / cloud types, metered exposure and cloud settings.</summary>
        void LeaveHdri()
        {
            _hdriWas = false;
            _ve.skyType.Override((int)SkyType.PhysicallyBased);
            _ve.cloudType.Override((int)CloudType.CloudLayer);
            _ev = float.NaN;
            _vcSource = -1; _vcPreset = -1;
            FoilLabLookSetup.RequestProbeRefresh();
        }
        public HdriSkyManager Hdri => _hdriMgr;

        bool HdriReady()
        {
            if (_hdriMgr == null && !TryGetComponent(out _hdriMgr)) _hdriMgr = gameObject.AddComponent<HdriSkyManager>();
            if (_hdriMgr.library == null) _hdriMgr.Init();
            return _hdriMgr.Ready;
        }

        /// <summary>Frees the cloud map / LUT / shadow / cloud-layer bakes: the raymarch and its textures are unused under the HDRI.</summary>
        void FreeBakes()
        {
            Free(_mapTex); Free(_lutTex); Free(_shadowTex);
            for (int i = 0; i < 2; i++) Free(_skyTex[i]);
            _mapTex = _lutTex = _shadowTex = null; _skyTex[0] = _skyTex[1] = null;
            _mapBuf = _lutBuf = _shadowBuf = _skyBuf = null;
            _haveMap = _haveShadow = _haveSky = false; _mapRow = _shadowRow = _skyRow = -1; _skyW = _skyH = 0;
            _builtTier = (SkyQualityTier)(-1);
            Shader.SetGlobalVector(CloudShadowParamsId, Vector4.zero);
            _lastShadowActive = false;
        }

        void UpdateHdri()
        {
            _hdriMgr.Tick(Time.unscaledDeltaTime);
            var p = _hdriMgr.Shown;
            if (p == null || p.cubemap == null) return;
            if (_hdriMgr.RefreshProbes) { FoilLabLookSetup.RequestProbeRefresh(); _hdriMgr.AckProbes(); }

            // volume: HDRI sky and ambient, every cloud override off
            if (!_hdriWas)
            {
                _ve.skyType.Override((int)SkyType.HDRI);
                _ve.cloudType.Override(0);
                _ve.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
                _vc.enable.Override(false); _vc.shadows.Override(false);
                _hs.rotation.Override(0f);
                _hs.skyIntensityMode.Override(SkyIntensityMode.Lux);
                _hs.updateMode.Override(EnvironmentUpdateMode.OnChanged);
                _hs.distortionMode.Override(HDRISky.DistortionMode.None);
                _hs.upperHemisphereOnly.Override(false);
                _hs.includeSunInBaking.Override(false);
                Shader.SetGlobalVector(CloudShadowParamsId, Vector4.zero);
                _ev = float.NaN; _hdriWas = true;
            }
            SetOverride(_hs.hdriSky, p.cubemap);
            SetOverride(_hs.upperHemisphereLuxValue, Mathf.Max(p.upperHemisphereIrradiance, 1e-4f), 1e-6f);
            SetOverride(_hs.desiredLuxValue, p.skyLux * _hdriMgr.Fade, 1f);

            // sun: on the disc in the picture (direction measured from the HDRI), warm temperature, lux from the preset
            if (_sun == null) FindSun();
            Vector3 d = _hdriMgr.SunDirection;
            float lux = _hdriMgr.CurrentSunLux;
            _sun.transform.rotation = Quaternion.LookRotation(-d, Vector3.up);
            _sun.useColorTemperature = true; _sun.colorTemperature = _hdriMgr.CurrentKelvin;
            _sun.intensity = lux * look.sunMul;
            _sun.shadows = d.y > -0.02f ? LightShadows.Soft : LightShadows.None;
            if (_sunHd != null) { _sunHd.angularDiameter = 0.53f; _sunHd.interactsWithSky = false; }   // the HDRI already paints the disc
            if (_moon != null) { _moon.intensity = 0f; _moon.shadows = LightShadows.None; }
            Color k = Mathf.CorrelatedColorTemperatureToRGB(_hdriMgr.CurrentKelvin);
            float f = lux / Mathf.PI * look.sunMul;
            FoilLabPipelineGlobals.OverrideSunDir = new Vector4(d.x, d.y, d.z, 0f);
            FoilLabPipelineGlobals.OverrideSunColor = new Vector4(k.r * f, k.g * f, k.b * f, 0f);
            EnvironmentView.ExternalSunWeb = new Vector3(d.x, d.y, -d.z);
            Shader.SetGlobalVector(CityNightId, Vector4.zero);   // HDRI: the main light is the picture's sun, so its height decides

            // exposure: auto histogram centred on the preset's EV100
            float comp = exposureCompensation + look.exposureBias;
            _ev = _hdriMgr.CurrentEV100;
            SetOverride(_exp.limitMin, _ev - 3f); SetOverride(_exp.limitMax, _ev + 2f);
            SetOverride(_exp.adaptationSpeedDarkToLight, adaptDarkToLight); SetOverride(_exp.adaptationSpeedLightToDark, adaptLightToDark);
            SetOverride(_exp.compensation, comp);
            _ca.contrast.Override(Mathf.Clamp(look.contrast, -100f, 100f)); _ca.saturation.Override(Mathf.Clamp(look.saturation, -100f, 100f));
            FoilLabPipelineGlobals.CaptureExposure = 1f / (1.2f * Mathf.Pow(2f, _ev - comp));
            SetOverride(_ilc.indirectDiffuseLightingMultiplier, indirectDiffuseMultiplier);
            SetOverride(_ilc.reflectionLightingMultiplier, reflectionMultiplier);
        }

        void Engage()
        {
            _volume.gameObject.SetActive(true);
            FindSun(); FindCamera();
            if (_camHd != null && !_camSaved) { _camClear = _camHd.clearColorMode; _camSaved = true; }
            if (_camHd != null) _camHd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
            EnvironmentView.ExternalSky = true;
            FoilLabPipelineGlobals.PhysicalOverride = true;
            FoilLabPipelineGlobals.CaptureVolumeMask = 1 << _volume.gameObject.layer;
            Shader.SetGlobalFloat(PhysicalId, 1f);
            _ev = float.NaN;
            _lastShadowActive = true;
            _applied = true;
        }

        void Restore()
        {
            _applied = false;
            if (_volume != null) _volume.gameObject.SetActive(false);
            if (_mist != null) _mist.gameObject.SetActive(false);
            if (_marine != null) _marine.gameObject.SetActive(false);
            if (_moon != null) _moon.enabled = false;
            if (_sun != null && _sunSaved)
            {
                _sun.color = _sunColor; _sun.intensity = _sunIntensity; _sun.useColorTemperature = _sunUseTemp; _sun.colorTemperature = _sunTemp;
                _sun.transform.rotation = _sunRot; _sun.shadows = _sunShadows;
                if (_sunHd != null) _sunHd.angularDiameter = _sunAngDia;
            }
            if (_camHd != null && _camSaved) _camHd.clearColorMode = _camClear;
            EnvironmentView.ExternalSky = false;
            FoilLabPipelineGlobals.PhysicalOverride = false;
            FoilLabPipelineGlobals.CaptureVolumeMask = 0;
            FoilLabPipelineGlobals.CaptureExposure = 0f;
            Shader.SetGlobalFloat(PhysicalId, 0f);
            Shader.SetGlobalVector(CloudShadowParamsId, Vector4.zero);
            Shader.SetGlobalVector(CityNightId, Vector4.zero);
        }

        void FindCamera()
        {
            _cam = Camera.main;
            _camHd = null;
            if (_cam != null) _cam.TryGetComponent(out _camHd);
            // main-camera AA comes from the Graphics panel's saved choice (default SMAA until TAA is verified over water)
            HdrpCameraSetup.ApplyAntialiasing(_camHd, HdrpCameraSetup.SavedAa); HdrpCameraSetup.ApplyUpscaling(_camHd, HdrpCameraSetup.SavedUpscale);
            if (_camHd != null && _applied)
            {
                if (!_camSaved) { _camClear = _camHd.clearColorMode; _camSaved = true; }
                _camHd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
            }
        }

        void FindSun()
        {
            if (_sun == null)
            {
                _sun = RenderSettings.sun;
                if (_sun == null)
                    foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                        if (l.type == LightType.Directional && l != _moon) { _sun = l; break; }
                if (_sun == null)
                {
                    var go = new GameObject("FoilLab Sun");
                    go.transform.SetParent(transform, false);
                    _sun = go.AddComponent<Light>(); _sun.type = LightType.Directional;
                }
                if (!_sun.TryGetComponent(out _sunHd)) _sunHd = _sun.gameObject.AddComponent<HDAdditionalLightData>();
                _sunHd.useContactShadow.useOverride = true; _sunHd.useContactShadow.@override = true;   // the sun casts the contact shadows BoatLit reads
            }
            if (!_sunSaved && _sun != null)
            {
                _sunColor = _sun.color; _sunIntensity = _sun.intensity; _sunUseTemp = _sun.useColorTemperature; _sunTemp = _sun.colorTemperature;
                _sunRot = _sun.transform.rotation; _sunShadows = _sun.shadows; _sunAngDia = _sunHd != null ? _sunHd.angularDiameter : 0.53f;
                _sunSaved = true;
            }
            if (_moon == null)
            {
                var go = new GameObject("FoilLab Moon");
                go.transform.SetParent(transform, false);
                _moon = go.AddComponent<Light>(); _moon.type = LightType.Directional; _moon.shadows = LightShadows.None;
                if (!go.TryGetComponent(out _moonHd)) _moonHd = go.AddComponent<HDAdditionalLightData>();
                _moonHd.celestialBodyShadingSource = HDAdditionalLightData.CelestialBodyShadingSource.Manual;
                _moonHd.earthshine = 1f; _moonHd.flareSize = 0.6f;
                _moonHd.interactsWithSky = true;
            }
            _moon.enabled = true;
        }

        static Vector3 ToUnity(double x, double y, double z) => new Vector3((float)x, (float)y, (float)-z);

        void UpdateLights(WeatherSim w, in WeatherSnapshot s)
        {
            if (_sun == null) FindSun();
            var L = s.Light;
            // HDRP's sun is the top-of-atmosphere beam: the PB sky's own transmittance reddens and dims it, and keeps
            // lighting the upper sky through twilight (down to -20°, where nautical / astronomical twilight ends)
            Vector3 sunDir = ToUnity(s.SunX, s.SunY, s.SunZ), moonDir = ToUnity(s.MoonX, s.MoonY, s.MoonZ);
            double au = w.Sun.DistanceAu > 0.5 ? w.Sun.DistanceAu : 1.0;
            float e0 = (float)(Illuminance.SolarConstantLux / (au * au));
            bool sunUp = w.Sun.TrueElevationDeg > -20.0, sunLit = w.Sun.ElevationDeg > -2.0;
            _sun.transform.rotation = Quaternion.LookRotation(-sunDir, Vector3.up);
            _sun.useColorTemperature = false; _sun.color = Color.white;
            _sun.intensity = sunUp ? e0 * look.sunMul : 0f;
            _sun.shadows = sunLit ? LightShadows.Soft : LightShadows.None;
            if (_sunHd != null) { _sunHd.angularDiameter = 0.53f; _sunHd.interactsWithSky = true; }

            _moon.transform.rotation = Quaternion.LookRotation(-moonDir, Vector3.up);
            _moon.useColorTemperature = false; _moon.color = Color.white;
            _moon.intensity = (float)L.MoonTopOfAtmosphereLux;
            _moon.shadows = !sunLit && w.Moon.ElevationDeg > 2.0 && L.MoonNormalLux > 0.02 ? LightShadows.Soft : LightShadows.None;
            if (_moonHd != null)
            {
                _moonHd.angularDiameter = (float)(w.Moon.AngularDiameterDeg > 0.1 ? w.Moon.AngularDiameterDeg : 0.52);
                _moonHd.moonPhase = (float)w.Moon.IlluminatedFraction;
                // HDRP rotates the terminator in the disc's own frame; the bright-limb position angle is measured from celestial
                // north, so this is right up to the parallactic angle (checked by eye in the editor, see the docs)
                float rot = (float)w.Moon.BrightLimbAngleDeg; rot -= 360f * Mathf.Floor(rot / 360f);
                _moonHd.moonPhaseRotation = rot;
            }

        }

        // ---- the FoilLab shaders' main light ---------------------------------------------------------------------------
        /// <summary>Clear-sky beam illuminance (lux, normal to the beam) the FoilLab shaders got last frame, and what the weather
        /// sim's own clear-sky model (ESRA) gives for the same light: the two used to light the scene side by side.</summary>
        [System.NonSerialized] public float MainLightLux, MainLightLuxSim;
        [System.NonSerialized] public bool MainLightIsMoon, MainLightFromSky;

        // HDRP's own sun transmittance through the physically based sky (PhysicallyBasedSky.EvaluateAtmosphericAttenuation,
        // what it applies to its directional lights): internal, so bound once as an open delegate (no per-call allocation)
        static System.Func<PhysicallyBasedSky, Vector3, Vector3, Vector3> _skyTransmittance;
        static bool _skyTransmittanceBound;

        /// <summary>RGB transmittance of the beam along <paramref name="toLight"/> from <paramref name="position"/> through
        /// <paramref name="sky"/>'s atmosphere, as HDRP lights its own materials; false when this HDRP has no such method.</summary>
        public static bool TrySkyTransmittance(PhysicallyBasedSky sky, Vector3 toLight, Vector3 position, out Vector3 transmittance)
        {
            transmittance = Vector3.one;
            if (!_skyTransmittanceBound)
            {
                _skyTransmittanceBound = true;
                var m = typeof(PhysicallyBasedSky).GetMethod("EvaluateAtmosphericAttenuation",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
                    null, new[] { typeof(Vector3), typeof(Vector3) }, null);
                if (m != null && m.ReturnType == typeof(Vector3))
                    _skyTransmittance = (System.Func<PhysicallyBasedSky, Vector3, Vector3, Vector3>)System.Delegate.CreateDelegate(
                        typeof(System.Func<PhysicallyBasedSky, Vector3, Vector3, Vector3>), m, false);
                if (_skyTransmittance == null) Debug.LogWarning("FoilLab sky: HDRP's PhysicallyBasedSky.EvaluateAtmosphericAttenuation was not found; the FoilLab shaders fall back to the weather sim's clear-sky sun.");
            }
            if (_skyTransmittance == null || sky == null) return false;
            transmittance = _skyTransmittance(sky, toLight, position);
            return true;
        }

        /// <summary>The FoilLab shaders take one main light, whichever of sun or moon is brighter at the surface (clear sky;
        /// clouds come from HDRP's cloud shadow), as colour × illuminance / π, not pre-exposed. Its beam is the same
        /// top-of-atmosphere light HDRP is given, through the same sky transmittance HDRP applies to its Lit materials and
        /// draws the sky with: so the water, hulls and sails agree with the sky behind them in brightness and colour at
        /// every sun height (the weather sim's separate clear-sky model read ≈12 % off at 40° and far more near the horizon).</summary>
        void UpdateMainLight(WeatherSim w, in WeatherSnapshot s, Vector3 camPos)
        {
            var L = s.Light;
            Vector3 sunDir = ToUnity(s.SunX, s.SunY, s.SunZ), moonDir = ToUnity(s.MoonX, s.MoonY, s.MoonZ);
            double au = w.Sun.DistanceAu > 0.5 ? w.Sun.DistanceAu : 1.0;
            float sunToa = w.Sun.TrueElevationDeg > -20.0 ? (float)(Illuminance.SolarConstantLux / (au * au)) : 0f;
            float moonToa = (float)L.MoonTopOfAtmosphereLux;
            Color sunCol, moonCol;
            MainLightFromSky = TrySkyTransmittance(_pb, sunDir, camPos, out var ts) & TrySkyTransmittance(_pb, moonDir, camPos, out var tm);
            if (MainLightFromSky)
            {
                sunCol = new Color(ts.x, ts.y, ts.z) * sunToa;
                moonCol = new Color(tm.x, tm.y, tm.z) * moonToa;
            }
            else
            {   // fallback: the weather sim's clear-sky model
                sunCol = Mathf.CorrelatedColorTemperatureToRGB((float)L.SunKelvin) * (float)L.SunNormalLux;
                moonCol = Mathf.CorrelatedColorTemperatureToRGB((float)L.MoonKelvin) * (float)L.MoonNormalLux;
            }
            float sunLux = Luma(sunCol), moonLux = Luma(moonCol);
            MainLightIsMoon = moonLux > sunLux;
            MainLightLux = MainLightIsMoon ? moonLux : sunLux;
            MainLightLuxSim = (float)(MainLightIsMoon ? L.MoonNormalLux : L.SunNormalLux);
            Vector3 d = MainLightIsMoon ? moonDir : sunDir;
            Color k = (MainLightIsMoon ? moonCol : sunCol) * (look.sunMul / Mathf.PI);
            FoilLabPipelineGlobals.OverrideSunDir = new Vector4(d.x, d.y, d.z, 0f);
            FoilLabPipelineGlobals.OverrideSunColor = new Vector4(k.r, k.g, k.b, 0f);
            EnvironmentView.ExternalSunWeb = new Vector3(d.x, d.y, -d.z);
            Shader.SetGlobalVector(CityNightId, CityNight(w.Sun.TrueElevationDeg));
        }

        static readonly int CityNightId = Shader.PropertyToID("_FlCityNight");

        /// <summary>The city's lights from the sun's true elevation (deg): x dusk (0 above 12 deg, 1 under ~5.7 deg, the facade's old main-light ramp),
        /// y deep night (0 above -1 deg, 1 under -8 deg: most of the towers' windows lit), z 1 = set. Unset (z 0), the shaders fall back to the
        /// main light's height, which by night is the moon's.</summary>
        public static Vector4 CityNight(double sunElevDeg)
        {
            float e = (float)sunElevDeg;
            float dusk = 1f - Smooth((Mathf.Sin(e * Mathf.Deg2Rad) - 0.10f) / 0.108f);
            float deep = Smooth((-1f - e) / 7f);
            return new Vector4(dusk, deep, 1f, 0f);
        }

        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        static float Luma(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        void UpdateExposure(WeatherSim w, in WeatherSnapshot s)
        {
            float target = Mathf.Clamp((float)s.Light.TargetEV100, minEV100, maxEV100);
            if (float.IsNaN(_ev)) _ev = target;
            else
            {
                float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime / Mathf.Max(exposureAdaptSeconds, 0.01f));
                _ev += (target - _ev) * k;
            }
            // low sun: relief ramps in below 30° and out again below -3° (night is metered on its own)
            double el = w.Sun.ElevationDeg;
            // At low sun the bright bay dominates the histogram and silhouettes the shore.
            float relief = FoilLabLaunch.Lake == "sandiego" ? lowSunRelief - 1.15f : lowSunRelief;
            float low = relief * (1f - Smooth01(8f, 30f, (float)el)) * Smooth01(-3f, 3f, (float)el);
            float hi = Smooth01(15f, 35f, (float)el);   // 0 at golden hour and below, 1 by 35° of sun: sunrise / sunset stay as they were
            float lift = VenueAtmosphere.For(FoilLabLaunch.Lake).MiddayLift ?? middayLift;   // San Diego: sunlit sandstone and glass stay mid-tone
            float ev = _ev - (exposureCompensation + look.exposureBias - low + lift * hi);
            _ca.contrast.Override(Mathf.Clamp(look.contrast + middayContrast * hi, -100f, 100f));
            _ca.saturation.Override(Mathf.Clamp(look.saturation + middaySaturation * hi, -100f, 100f));
            // bounded automatic exposure: the floor rises by day so overcast brightens, the ceiling stops sun blowing out; the
            // sim's metered target (ev) only feeds the planar-mirror capture cameras, which have no exposure of their own
            float dayK = Smooth01(-6f, 6f, (float)el);
            float lo = Mathf.Lerp(minEV100, dayLimitMinEV100, dayK), up = Mathf.Lerp(Mathf.Max(minEV100 + 6f, 4f), dayLimitMaxEV100, dayK);
            // high sun: keep the histogram inside the sim's metered window (2 EV brighter .. 0.5 EV darker), so a big dark water
            // sheet or bright sky can't drag the day off the physical exposure (it read 1-2 stops dim and muddy)
            lo = Mathf.Lerp(lo, Mathf.Max(lo, _ev - 2f), hi);
            up = Mathf.Lerp(up, Mathf.Max(Mathf.Min(up, _ev + 0.5f), lo + 0.5f), hi);
            // Limit metering swings while orbiting from dark sails toward the sun.
            float sunsetMeter = dayK * (1f-hi);
            lo = Mathf.Lerp(lo, Mathf.Clamp(_ev-1.5f,lo,up-0.5f),sunsetMeter);
            up = Mathf.Lerp(up, Mathf.Clamp(_ev+1f,lo+0.5f,up),sunsetMeter);
            SetOverride(_exp.limitMin, lo);
            SetOverride(_exp.limitMax, up);
            SetOverride(_exp.adaptationSpeedDarkToLight, adaptDarkToLight);
            SetOverride(_exp.adaptationSpeedLightToDark, adaptLightToDark);
            SetOverride(_exp.compensation, exposureCompensation + look.exposureBias - low + lift * hi);   // the F4 Exposure Bias slider
            // capture cameras (the planar mirror) have no exposure of their own: give the FoilLab shaders the main one
            FoilLabPipelineGlobals.CaptureExposure = 1f / (1.2f * Mathf.Pow(2f, ev));
            SetOverride(_ilc.indirectDiffuseLightingMultiplier, indirectDiffuseMultiplier);
            SetOverride(_ilc.reflectionLightingMultiplier, reflectionMultiplier);
        }

        static void SetOverride(VolumeParameter<float> p, float v, float eps = 1e-4f) { if (!p.overrideState || Mathf.Abs(p.value - v) > eps) p.Override(v); }
        static void SetOverride(VolumeParameter<bool> p, bool v) { if (!p.overrideState || p.value != v) p.Override(v); }
        static void SetOverride(VolumeParameter<Color> p, Color v) { if (!p.overrideState || p.value != v) p.Override(v); }
        static void SetOverride(VolumeParameter<Vector2> p, Vector2 v) { if (!p.overrideState || (p.value - v).sqrMagnitude > 1e-8f) p.Override(v); }
        static void SetOverride(VolumeParameter<Texture> p, Texture v) { if (!p.overrideState || !ReferenceEquals(p.value, v)) p.Override(v); }

        static float Smooth01(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }

        void UpdateSky(WeatherSim w, in WeatherSnapshot s)
        {
            var a = w.Atmosphere;
            // air: Earth's Rayleigh extinction at sea level × the venue's density (elevation), 8 km scale height
            double air = a.RayleighScale * 8000.0;
            SetOverride(_pb.airDensityR, (float)(1.0 - System.Math.Exp(-5.8e-6 * air)));
            SetOverride(_pb.airDensityG, (float)(1.0 - System.Math.Exp(-13.5e-6 * air)));
            SetOverride(_pb.airDensityB, (float)(1.0 - System.Math.Exp(-33.1e-6 * air)));
            // aerosol: zenith opacity from the optical depth, layer depth from the haze scale height (HDRP's 0.144765 factor)
            SetOverride(_pb.aerosolDensity, Mathf.Clamp01((float)(1.0 - System.Math.Exp(-a.AerosolOpticalDepth)) * look.fogMul * presetAerosolMul * (1f - middayAerosolCut * Smooth01(15f, 35f, (float)w.Sun.ElevationDeg))));
            SetOverride(_pb.aerosolMaximumAltitude, (float)(System.Math.Max(a.HazeScaleHeightM, 200.0) / 0.144765), 0.1f);
            SetOverride(_pb.aerosolAnisotropy, Mathf.Clamp((float)a.AerosolAnisotropy, 0f, Mathf.Min(0.95f, presetAnisotropyCap)));
            SetOverride(_pb.aerosolTint, AerosolTint(a.Aerosol));

            // global wind = the cumulus deck's drift (HDRP: orientation from +x toward +z, km/h of real time)
            var cu = w.Clouds.Cumulus;
            float vx = (float)cu.DriftX, vz = (float)-cu.DriftZ;
            float ts = w.Clock.Paused ? 0f : (float)w.Clock.TimeScale;
            float ori = Mathf.Atan2(vz, vx) * Mathf.Rad2Deg; ori -= 360f * Mathf.Floor(ori / 360f);
            float kmh = Mathf.Sqrt(vx * vx + vz * vz) * ts * 3.6f;
            SetOverride(_ve.windOrientation, ori, 0.05f);
            SetOverride(_ve.windSpeed, kmh, 0.01f);
        }

        static Color AerosolTint(AerosolType t)
        {
            switch (t)
            {
                case AerosolType.Maritime: return new Color(0.95f, 0.95f, 0.95f);
                case AerosolType.Urban: return new Color(0.82f, 0.8f, 0.76f);
                case AerosolType.Desert: return new Color(0.95f, 0.86f, 0.72f);
                default: return new Color(0.9f, 0.9f, 0.88f);
            }
        }

        void UpdateFog(WeatherSim w, in WeatherSnapshot s, Vector3 cam)
        {
            var a = w.Atmosphere;
            // surface extinction minus what the PB sky already applies (aerosol near the ground + air), so haze isn't doubled
            double skyExt = a.AerosolOpticalDepth / System.Math.Max(a.HazeScaleHeightM, 100.0) + 13.5e-6 * a.RayleighScale;
            double ext = System.Math.Max(1.0 / System.Math.Max(s.MeanFreePathM, 1.0) - skyExt, 1.0 / 400000.0);
            var va = VenueAtmosphere.For(FoilLabLaunch.Lake);   // coastal venues: a cooler, denser marine haze (aerial perspective across the bay)
            bool shafts = volumetricLighting && !_hdriWas;
            float mfp = (float)System.Math.Min(1.0 / ext, 400000.0);
            if (shafts) mfp = Mathf.Min(mfp, Mathf.Lerp(lightShaftMeanFreePathM, Mathf.Max(lightShaftMeanFreePathHighSunM, lightShaftMeanFreePathM), Smooth01(15f, 35f, (float)w.Sun.ElevationDeg)));   // enough haze for the sun to show its shafts
            if (va.TargetMfpM > 0f && a.Mist < 0.05 && a.MarineLayer < 0.05 && a.Rain < 0.05) mfp = va.TargetMfpM;   // far-range venue (Garda): the stated haze, not the sim's / shaft cap
            SetOverride(_fog.meanFreePath, mfp / Mathf.Max(look.fogMul * va.HazeMul, 0.01f), 0.1f);
            SetOverride(_fog.maxFogDistance, va.MaxFogDistM > 0f ? va.MaxFogDistM : 20000f);
            SetOverride(_fog.tint, va.FogTint);
            double baseH = a.Mist > 0.05 ? a.MistTopM * 0.5 : 0.0;
            double top = baseH + System.Math.Max(System.Math.Max(a.HazeScaleHeightM, 150.0), va.MinHazeTop);
            if (a.MarineLayer > 0.05) top = System.Math.Max(top, a.MarineLayerTopM);
            if (a.Rain > 0.05) top = System.Math.Max(top, 1200.0 * a.Rain);
            if (shafts) top = System.Math.Max(top, lightShaftTopM);
            SetOverride(_fog.baseHeight, (float)baseH, 0.05f);
            SetOverride(_fog.maximumHeight, (float)top, 0.1f);
            SetOverride(_fog.anisotropy, Mathf.Clamp(shafts ? Mathf.Max((float)a.AerosolAnisotropy, lightShaftAnisotropy) : (float)a.AerosolAnisotropy, 0f, Mathf.Min(0.9f, presetAnisotropyCap)));
            SetOverride(_fog.albedo, a.Rain > 0.05 ? new Color(0.85f, 0.87f, 0.9f) : va.Albedo);
            SetOverride(_fog.globalLightProbeDimmer, 1f);

            // morning mist: a thin slab on the water around the camera
            bool mist = a.Mist > 0.03;
            if (_mist.gameObject.activeSelf != mist) _mist.gameObject.SetActive(mist);
            if (mist)
            {
                float topM = (float)System.Math.Max(a.MistTopM, 6.0);
                var p = _mist.parameters;
                p.size = new Vector3(quality == SkyQualityTier.HighPC ? 2400f : 1600f, topM, quality == SkyQualityTier.HighPC ? 2400f : 1600f);
                p.meanFreePath = Mathf.Lerp(2500f, 120f, Mathf.Clamp01((float)a.Mist)) / Mathf.Max(look.fogMul, 0.01f);
                p.albedo = Color.white;
                _mist.parameters = p;
                _mist.transform.position = new Vector3(cam.x, topM * 0.5f, cam.z);
            }
            // marine layer: a stratus slab, the sea fog of the bay mornings
            bool marine = a.MarineLayer > 0.03;
            if (_marine.gameObject.activeSelf != marine) _marine.gameObject.SetActive(marine);
            if (marine)
            {
                float b = (float)System.Math.Max(a.MarineLayerBaseM, 0.0), t = (float)System.Math.Max(a.MarineLayerTopM, b + 30.0);
                var p = _marine.parameters;
                float span = quality == SkyQualityTier.HighPC ? 8000f : 5000f;
                p.size = new Vector3(span, t - b, span);
                p.meanFreePath = Mathf.Lerp(900f, 45f, Mathf.Clamp01((float)a.MarineLayer)) / Mathf.Max(look.fogMul, 0.01f);
                p.albedo = new Color(0.96f, 0.97f, 0.98f);
                p.positiveFade = new Vector3(0.3f, 0.35f, 0.3f); p.negativeFade = new Vector3(0.3f, b < 5f ? 0f : 0.25f, 0.3f);
                p.distanceFadeStart = span * 0.35f; p.distanceFadeEnd = span * 0.5f;
                _marine.parameters = p;
                _marine.transform.position = new Vector3(cam.x, 0.5f * (b + t), cam.z);
            }
        }

        // ---- volumetric clouds + cloud layer ---------------------------------------------------------------------------
        void UpdateClouds(WeatherSim w, Vector3 cam)
        {
            var cl = w.Clouds; var cu = cl.Cumulus; var st = cl.Stratus;
            if (!enableVolumetricClouds)
            {
                SetOverride(_vc.enable, false);
                SetOverride(_vc.shadows, false);
            }
            else if (cloudSource == CloudSource.HdrpPresets) UpdatePresetClouds(w);
            else
            {
                if (_vcSource != 1) UseSimMapClouds();
                double mapKey = (int)w.Kind * 1000.0 + cu.Coverage * 101.0 + cu.Density * 37.0 + cu.OffsetX * 0.013 + cu.OffsetZ * 0.017
                    + st.Coverage * 53.0 + st.Density * 19.0 + cl.Squall.Intensity * 71.0;
                // cloud map: start a bake from the current slab when unbaked, running, or paused settings changed
                if (_mapRow < 0 && (!_haveMap || !w.Clock.Paused || System.Math.Abs(mapKey - _lastMapKey) > 1e-5))
                {
                    Slab(cl, out _bakeSlabBottom, out _bakeSlabTop);
                    _lastMapKey = mapKey;
                    _mapRow = 0;
                }
                if (_mapRow >= 0)
                {
                    cl.FillCloudMapRows(_mapBuf, _mapRes, _mapRow, _mapRowsPerFrame, _bakeSlabBottom, _bakeSlabTop);
                    _mapRow += _mapRowsPerFrame;
                    if (_mapRow >= _mapRes)
                    {
                        FillLut(cl, _bakeSlabBottom, _bakeSlabTop);
                        _mapTex.SetPixelData(_mapBuf, 0); _mapTex.Apply(false, false);
                        _lutTex.SetPixelData(_lutBuf, 0); _lutTex.Apply(false, false);
                        _slabBottom = _bakeSlabBottom; _slabTop = _bakeSlabTop;
                        _haveMap = true; _mapRow = -1;
                    }
                }

                double cover = System.Math.Max(System.Math.Max(cu.Coverage, st.Coverage), cl.Squall.Intensity);
                SetOverride(_vc.enable, _haveMap && cover > 0.01);
                SetOverride(_vc.cloudMap, _mapTex);
                SetOverride(_vc.cloudLut, _lutTex);
                SetOverride(_vc.bottomAltitude, (float)_slabBottom, 0.1f);
                SetOverride(_vc.altitudeRange, (float)(_slabTop - _slabBottom), 0.1f);
                double dens = System.Math.Max(cu.Density * (cu.Coverage > 0.01 ? 1 : 0), st.Density * (st.Coverage > 0.01 ? 1 : 0));
                // denser than before (0.2 + 0.45 d): a thin deck let the sky through every cloud, which read as airbrushed
                SetOverride(_vc.densityMultiplier, Mathf.Clamp((float)(0.22 + 0.47 * dens), 0.05f, 1f));
                // one period of the sim's field per uv unit, placed under the drifted deck (see CloudSystemState.HdrpCloudMapPlacement)
                cl.HdrpCloudMapPlacement(CloudSystemState.HdrpNormalization(_slabBottom, _slabTop), out double tx, out double ty, out double ox, out double oy);
                SetOverride(_vc.cloudTiling, new Vector2((float)tx, (float)ty));
                SetOverride(_vc.cloudOffset, new Vector2((float)ox, (float)oy));
                // the shape / erosion noise drifts with the deck (km/h of real time, orientation from +x toward +z)
                float vx = (float)cu.DriftX, vz = (float)-cu.DriftZ;
                float ts = w.Clock.Paused ? 0f : (float)w.Clock.TimeScale;
                float ori = Mathf.Atan2(vz, vx) * Mathf.Rad2Deg; ori -= 360f * Mathf.Floor(ori / 360f);
                float kmh = Mathf.Sqrt(vx * vx + vz * vz) * ts * 3.6f;
                if (float.IsNaN(_lastVcWindKmh) || Mathf.Abs(kmh - _lastVcWindKmh) > 0.01f)
                {
                    _vc.globalWindSpeed.Override(new WindParameter.WindParamaterValue { mode = WindParameter.WindOverrideMode.Custom, customValue = kmh, multiplyValue = 1f });
                    _lastVcWindKmh = kmh;
                }
                if (float.IsNaN(_lastVcWindOri) || Mathf.Abs(ori - _lastVcWindOri) > 0.05f)
                {
                    _vc.orientation.Override(new WindParameter.WindParamaterValue { mode = WindParameter.WindOverrideMode.Custom, customValue = ori, multiplyValue = 1f });
                    _lastVcWindOri = ori;
                }
                SetOverride(_vc.shadows, cloudShadows);
                SetOverride(_vc.erosionFactor, Mathf.Clamp01(0.76f * look.erosionMul));
            }

            // high decks: altocumulus (R) and cirrus (G) on an upper-hemisphere lat-long around the camera, ping-ponged so
            // HDRP's cloud-layer bake sees a new texture
            var ac = cl.Altocumulus; var ci = cl.Cirrus;
            double skyKey = (int)w.Kind * 1000.0 + ac.Coverage * 101.0 + ac.Density * 37.0 + ac.OffsetX * 0.013 + ac.OffsetZ * 0.017
                + ci.Coverage * 53.0 + ci.Density * 19.0 + ci.OffsetX * 0.023 + ci.OffsetZ * 0.029
                + System.Math.Round(cam.x / 32.0) * 0.11 + System.Math.Round(cam.z / 32.0) * 0.13;
            if (_skyRow < 0 && (!_haveSky || !w.Clock.Paused || System.Math.Abs(skyKey - _lastSkyKey) > 1e-5))
            {
                _lastSkyKey = skyKey;
                _skyRow = 0;
            }
            if (_skyRow >= 0)
            {
                double cx = cam.x, cz = -cam.z;
                cl.FillSkyLayerRows(_skyBuf, _skyW, _skyH, _skyRow, _rowsPerFrame, CloudGenus.Altocumulus, 0, cx, cz);
                cl.FillSkyLayerRows(_skyBuf, _skyW, _skyH, _skyRow, _rowsPerFrame, CloudGenus.Cirrus, 1, cx, cz);
                // CloudSystemState.FillSkyLayerRows clamps the ray to the deck at 60 km, so below ~4 deg every row samples the same point and
                // the horizon rows repeat vertically: pillars of cloud rising above a low skyline. Fade the horizon band out (gone below ~7 deg, full by ~21 deg).
                for (int j = _skyRow; j < System.Math.Min(_skyH, _skyRow + _rowsPerFrame); j++)
                {
                    double el = (j + 0.5) / _skyH * 0.5 * System.Math.PI, u = System.Math.Min(1.0, System.Math.Max(0.0, (el - 0.12) / 0.24));
                    float horizonK = (float)(u * u * (3.0 - 2.0 * u)); if (horizonK >= 1f) break;
                    for (int i = 0; i < _skyW; i++) { int k = 4 * (j * _skyW + i); _skyBuf[k] *= horizonK; _skyBuf[k + 1] *= horizonK; }
                }
                _skyRow += _rowsPerFrame;
                if (_skyRow >= _skyH)
                {
                    _skyFlip ^= 1;
                    var tex = _skyTex[_skyFlip];
                    tex.SetPixelData(_skyBuf, 0); tex.Apply(false, false);
                    _cl.layerA.cloudMap.Override(tex); _cl.layerB.cloudMap.Override(tex);
                    _haveSky = true; _skyRow = -1;
                }
            }
            // the flat lat-long deck is hidden while the raymarched clouds are drawing (it was the airbrush-dot look), and returns
            // when volumetrics are off or have nothing to draw (no map baked yet, or no cover)
            bool volumetricLive = enableVolumetricClouds && _vc.enable.overrideState && _vc.enable.value;
            SetOverride(_cl.opacity, _haveSky && !volumetricLive ? 1f : 0f);
            SetOverride(_cl.layerA.altitude, (float)ac.MidHeightM, 0.5f);
            SetOverride(_cl.layerB.altitude, (float)ci.MidHeightM, 0.5f);
            SetOverride(_cl.layerA.opacityR, Mathf.Clamp01((float)(ac.MaxOpacity * ac.Density * 1.6)));
            SetOverride(_cl.layerB.opacityG, Mathf.Clamp01((float)(ci.MaxOpacity * ci.Density * 3.0)));
        }

        // ---- HDRP preset clouds -----------------------------------------------------------------------------------------
        int _vcSource = -1, _vcPreset = -1, _vcCandidate = -1; float _vcCandidateSince;

        /// <summary>The weather's sky as one of HDRP's presets: squall -> Stormy, a stratus deck -> Overcast, a cumulus field
        /// -> Cloudy, fair weather -> Sparse.</summary>
        public static VolumetricClouds.CloudPresets PresetFor(WeatherSim w)
        {
            var cl = w.Clouds;
            if (w.Kind == WeatherKind.Squall || cl.Squall.Intensity > 0.3) return VolumetricClouds.CloudPresets.Stormy;
            if (w.Kind == WeatherKind.Overcast || w.Kind == WeatherKind.MarineFog || cl.Stratus.Coverage > 0.6) return VolumetricClouds.CloudPresets.Overcast;
            if (cl.Cumulus.Coverage > 0.45) return VolumetricClouds.CloudPresets.Cloudy;
            return VolumetricClouds.CloudPresets.Sparse;
        }

        /// <summary>PresetFor's name (tests and readouts; allocates).</summary>
        public static string PresetNameFor(WeatherSim w) => PresetFor(w).ToString();

        void UpdatePresetClouds(WeatherSim w)
        {
            bool hi = quality == SkyQualityTier.HighPC;
            if (_vcSource != 0)
            {
                _vc.cloudControl.Override(VolumetricClouds.CloudControl.Simple);
                _vc.cloudTiling.Override(Vector2.one); _vc.cloudOffset.Override(Vector2.zero);
                _vc.cloudMapSpeedMultiplier.Override(0.5f);   // HDRP's preset map drifts slowly with the cloud wind
                _vc.shapeSpeedMultiplier.Override(1f); _vc.erosionSpeedMultiplier.Override(0.25f);
                _vcSource = 0; _vcPreset = -1;
            }
            // a new preset only after the weather has asked for it for 8 s (no flicker at a threshold); a preset swap
            // rewrites HDRP's shape settings and curves, so it allocates, but only then
            var want = (int)PresetFor(w);
            if (want != _vcCandidate) { _vcCandidate = want; _vcCandidateSince = Time.unscaledTime; }
            if (_vcPreset < 0 || (want != _vcPreset && Time.unscaledTime - _vcCandidateSince > 8f))
            {
                _vc.cloudSimpleMode.Override(hi ? VolumetricClouds.CloudSimpleMode.Quality : VolumetricClouds.CloudSimpleMode.Performance);
                _vc.cloudPreset = (VolumetricClouds.CloudPresets)want;   // sets the shape, erosion, curves and the deck's altitudes
                _vcPreset = want;
            }
            SetOverride(_vc.enable, true);
            SetOverride(_vc.shadows, cloudShadows);
            // a full deck (Overcast / Stormy) takes nearly all of the beam; a cumulus field keeps the softer fair-weather strength
            SetOverride(_vc.shadowOpacity, want >= (int)VolumetricClouds.CloudPresets.Overcast ? overcastShadowStrength : cloudShadowStrength);

            // a gentle, real-time drift along the wind aloft (not sped up with the clock), at most 40 km/h
            var cu = w.Clouds.Cumulus;
            float vx = (float)cu.DriftX, vz = (float)-cu.DriftZ;
            float ori = Mathf.Atan2(vz, vx) * Mathf.Rad2Deg; ori -= 360f * Mathf.Floor(ori / 360f);
            float kmh = Mathf.Min(Mathf.Sqrt(vx * vx + vz * vz) * 3.6f, 40f);
            if (float.IsNaN(_lastVcWindKmh) || Mathf.Abs(kmh - _lastVcWindKmh) > 0.5f)
            {
                _vc.globalWindSpeed.Override(new WindParameter.WindParamaterValue { mode = WindParameter.WindOverrideMode.Custom, customValue = kmh, multiplyValue = 1f });
                _lastVcWindKmh = kmh;
            }
            if (float.IsNaN(_lastVcWindOri) || Mathf.Abs(ori - _lastVcWindOri) > 1f)
            {
                _vc.orientation.Override(new WindParameter.WindParamaterValue { mode = WindParameter.WindOverrideMode.Custom, customValue = ori, multiplyValue = 1f });
                _lastVcWindOri = ori;
            }
        }

        /// <summary>Back to the sim's own cloud map: Manual control and the shape settings tuned for it.</summary>
        void UseSimMapClouds()
        {
            _vc.cloudControl.Override(VolumetricClouds.CloudControl.Manual);
            _vc.cloudMapSpeedMultiplier.Override(0f);   // the map is placed by tiling / offset, never scrolled by HDRP
            _vc.shapeSpeedMultiplier.Override(1f); _vc.erosionSpeedMultiplier.Override(1f);
            _vc.shapeFactor.Override(0.94f); _vc.shapeScale.Override(32f);
            _vc.erosionFactor.Override(0.76f); _vc.erosionScale.Override(172f);
            bool hi = quality == SkyQualityTier.HighPC;
            _vc.microErosion.Override(true);
            _vc.microErosionScale.Override(hi ? 600f : 450f); _vc.microErosionFactor.Override(hi ? 0.46f : 0.32f);
            _lastVcWindKmh = float.NaN; _lastVcWindOri = float.NaN;
            if (_mapTex == null) BuildBakes(quality);
            _vcSource = 1; _vcPreset = -1;
        }

        void Slab(CloudSystemState cl, out double bottom, out double top)
        {
            var cu = cl.Cumulus; var st = cl.Stratus;
            bool hasSt = st.Coverage > 0.01, hasCu = cu.Coverage > 0.01 || !hasSt;
            bottom = double.MaxValue; top = 0;
            if (hasCu) { bottom = System.Math.Min(bottom, cu.BaseM); top = System.Math.Max(top, cu.TopM); }
            if (hasSt) { bottom = System.Math.Min(bottom, st.BaseM); top = System.Math.Max(top, st.TopM); }
            if (cl.Squall.Intensity > 0.01) top = System.Math.Max(top, cu.BaseM + 7000.0);   // cumulonimbus towers
            bottom = System.Math.Max(bottom - 30.0, 30.0);
            top = System.Math.Max(top + 100.0, bottom + 300.0);
        }

        /// <summary>Cloud type (u: 0 stratus, 0.5 cumulus, 1 cumulonimbus) × height in the slab (v) → R density profile,
        /// G erosion, B ambient occlusion: HDRP's Manual cloud LUT. The map's A channel already clips each column's top.</summary>
        void FillLut(CloudSystemState cl, double bottom, double top)
        {
            double span = System.Math.Max(top - bottom, 1.0);
            double stB = Clamp01((cl.Stratus.BaseM - bottom) / span), cuB = Clamp01((cl.Cumulus.BaseM - bottom) / span);
            for (int j = 0; j < LutH; j++)
            {
                double h = (j + 0.5) / LutH;
                for (int i = 0; i < LutW; i++)
                {
                    double u = i / (double)(LutW - 1);
                    double wSt = u < 0.5 ? 1.0 - 2.0 * u : 0.0, wCb = u > 0.5 ? 2.0 * u - 1.0 : 0.0, wCu = 1.0 - wSt - wCb;
                    double b = wSt * stB + (1.0 - wSt) * cuB;
                    double rel = Clamp01((h - b) / System.Math.Max(1.0 - b, 0.05));
                    // HDRP keeps a point where its shape noise n passes (2·sf − 1)/sf at full cover and density, with
                    // sf = 0.946·erosion. Erosion 0.5 put that below 0: every column of full cover was solid, straight down
                    // to one flat floor (the blocks with hard-cut undersides). Erosion ≈ 0.77 asks for n > ~0.55, so the
                    // noise carves turrets and gaps; density fading in over the lowest 18 % (HDRP's Cumulus curve reaches
                    // 1 at 15 %) raises that bar near the base, which rounds and varies the undersides, and the taper
                    // toward the top domes them. Stratus stay a flat sheet.
                    double rampSt = Smooth(b, b + 0.05, h), rampCu = h > b ? Smooth(0.0, 0.18, rel) : 0.0, rampCb = h > b ? Smooth(0.0, 0.1, rel) : 0.0;
                    double dens = wSt * rampSt + wCu * rampCu * (1.0 - 0.6 * rel * System.Math.Sqrt(rel)) + wCb * rampCb * (1.0 - 0.15 * rel);
                    // Fade cumulus before the cloud-map height cutoff. Keep stratus and storm columns intact.
                    dens *= 1.0 - wCu * Smooth(0.58, 0.98, rel);
                    double ero = wSt * 0.3 + wCu * (0.78 - 0.07 * System.Math.Sin(System.Math.PI * rel)) + wCb * 0.7;
                    double ao = wSt * 0.85 + (1.0 - wSt) * (0.64 + 0.36 * rel);
                    int k = 4 * (j * LutW + i);
                    _lutBuf[k] = (float)dens; _lutBuf[k + 1] = (float)ero; _lutBuf[k + 2] = (float)ao; _lutBuf[k + 3] = 1f;
                }
            }
        }

        // ---- FoilLab shaders' cloud shadow -----------------------------------------------------------------------------
        void UpdateCloudShadow(WeatherSim w, in WeatherSnapshot s, Vector3 cam)
        {
            var cu = w.Clouds.Cumulus;
            if (!SimMapClouds || !cloudShadows || s.SunY < -0.02)
            {
                if (_lastShadowActive)
                {
                    Shader.SetGlobalVector(CloudShadowParamsId, Vector4.zero);
                    _lastShadowActive = false;
                }
                return;
            }
            double shadowKey = (int)w.Kind * 1000.0 + cu.Coverage * 101.0 + cu.Density * 37.0 + cu.OffsetX * 0.013 + cu.OffsetZ * 0.017
                + System.Math.Round(cam.x / 16.0) * 0.11 + System.Math.Round(cam.z / 16.0) * 0.13 + s.SunX * 7.0 + s.SunY * 11.0 + s.SunZ * 13.0;
            if (_shadowRow < 0 && (!_haveShadow || !w.Clock.Paused || System.Math.Abs(shadowKey - _lastShadowKey) > 1e-5))
            {   // start a bake centred on the camera (web frame), noting the deck's offset so the result can drift with it
                _shadowCx = cam.x; _shadowCz = -cam.z; _shadowOx = cu.OffsetX; _shadowOz = cu.OffsetZ;
                _lastShadowKey = shadowKey;
                _shadowRow = 0;
            }
            if (_shadowRow >= 0)
            {
                w.Clouds.FillShadowRows(_shadowBuf, _shadowRes, _shadowRow, _rowsPerFrame, _shadowCx, _shadowCz, _shadowExtent, s.SunX, s.SunY, s.SunZ);
                _shadowRow += _rowsPerFrame;
                if (_shadowRow >= _shadowRes)
                {
                    _shadowTex.SetPixelData(_shadowBuf, 0); _shadowTex.Apply(false, false);
                    _appliedShadowCx = _shadowCx; _appliedShadowCz = _shadowCz; _appliedShadowOx = _shadowOx; _appliedShadowOz = _shadowOz;
                    _haveShadow = true; _shadowRow = -1;
                    Shader.SetGlobalTexture(CloudShadowId, _shadowTex);
                }
            }
            if (!_haveShadow)
            {
                if (_lastShadowActive) { Shader.SetGlobalVector(CloudShadowParamsId, Vector4.zero); _lastShadowActive = false; }
                return;
            }
            // drift since the bake (wrapped deltas: the offset wraps every period)
            double P = cu.PeriodM;
            double dx = Wrap(cu.OffsetX - _appliedShadowOx, P), dz = Wrap(cu.OffsetZ - _appliedShadowOz, P);
            double cxw = _appliedShadowCx + dx, czw = _appliedShadowCz + dz;
            Shader.SetGlobalVector(CloudShadowParamsId, new Vector4((float)cxw, (float)-czw, 1f / _shadowExtent, cloudShadowStrength));
            _lastShadowActive = true;
        }

        static double Wrap(double d, double p) => d - p * System.Math.Round(d / p);
        static double Clamp01(double x) => x < 0 ? 0 : x > 1 ? 1 : x;
        static double Smooth(double e0, double e1, double x) { double t = Clamp01((x - e0) / (e1 - e0)); return t * t * (3 - 2 * t); }
    }
}

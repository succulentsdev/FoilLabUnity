// EnvironmentView.cs — the lake surface and sky dome of env.js in the Unity scene.
//  - builds the web build's water grid (383² high / 181² low, 0.25 m cells near the camera growing to 20 km) and the
//    100 m sky dome that follows the camera
//  - starts both materials from the web build's own uniform values (EnvLookData, generated from env.js) for night or day
//  - every frame feeds them from the simulation through WaterUniformDriver (waves, wind, contacts, camera, boat)
//  - binds terrain.js's baked shore field (CdA) and env.js's far field to the water: shoreline swash, the beach
//    shallows, the teal -> navy depth fall-off (assign Data/Baked/shore-field.png.bytes and shore-sdf.bin.bytes)
//  - runs wakefield.js's GPU wake field (WakeFieldView) where half-float targets exist, as the web build does: the
//    water then takes the wake's height, slope and foam, and the shader contacts give way to the field's sources
//  - points the scene's main directional light along env's moon / sun direction, so URP lighting and the water's
//    sun shadow agree with the shaders
//  - by day shows atmosphere.js's sky (three's Preetham Sky patched with clouds and the stylised gradient) on its own dome,
//    and its environment-bake variant as RenderSettings.skybox, so Unity's environment reflection (unity_SpecCube0, what
//    the water samples) holds the sky the web build bakes into its PMREM; sets the sun / fog from atmosphere's rig
// The shaders run in the web build's right-handed frame; positions cross over through SimToUnity / FL_ToWeb.
using FoilLab.Sim;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public enum WaterQuality { High, Low, Lite }

    /// <summary>Density of the HDRP water mesh past its fixed 28 m fine core (see WaterUniformDriver.GrowthFor). Auto picks
    /// SteamDeck on the Deck / under 3 GB of VRAM, Medium under 6 GB, High under 10 GB, else Ultra.</summary>
    public enum WaterMeshTier { Auto = -1, Ultra = 0, High = 1, Medium = 2, SteamDeck = 3 }

    [DefaultExecutionOrder(100)]   // after SimRunner (-100) and the boat view
    public sealed class EnvironmentView : MonoBehaviour
    {
        [SerializeField] SimRunner runner;
        [SerializeField] Camera viewCamera;
        [Tooltip("The scene's directional light: aimed along env's moon (night) or sun (day) direction every frame")]
        [SerializeField] Light mainLight;
        [SerializeField] bool day = true;
        [SerializeField] WaterQuality quality = WaterQuality.High;
        [Tooltip("Water mesh vertex budget (High water quality only). Every tier keeps the 0.25 m core under the boat.")]
        [SerializeField] WaterMeshTier meshTier = WaterMeshTier.Auto;
        [Tooltip("firewatchAtmosphere.js: the palette sky, light and water flatten by day (optional; off = atmosphere.js only).")]
        [SerializeField] FirewatchView firewatch;
        [Tooltip("Water extent from the camera, m (env.js waterExtent)")]
        [SerializeField] float waterExtent = 20000f;
        /// <summary>Test / Look-Dev: the water is one 3 km x 3 km patch (was 150 m: a boat that really sails left it after ~40 s) (same material, same live waves) with no horizon rings.</summary>
        public const float TestPatchHalfExtent = 1500f;
        [SerializeField] Shader waterShader, skyShader, atmosphereShader, wakeShader, foamTrailShader, fineSprayShader, bowSheetShader;
        [Tooltip("Wake particle A/B spike (Shift+F4): foam/splash draw shaders, found by name when empty. Computes load from Resources.")]
        [SerializeField] Shader wakeFoamShader, bowSplashShader;
        [Tooltip("FoilLab/Underwater: fog and waterline when the camera dips under the surface (found by name when empty).")]
        [SerializeField] Shader underwaterShader;
        UnderwaterPass _under;
        [Tooltip("Data/Baked/shore-field.png.bytes (terrain.js bake, CdA)")] [SerializeField] TextAsset shoreFieldPng;
        [Tooltip("Data/Baked/shore-sdf.bin.bytes")] [SerializeField] TextAsset shoreSdf;
        [Tooltip("Data/Baked/terrain-ground.bytes (unity/tools/bake_terrain.mjs)")] [SerializeField] TextAsset terrainGround;
        [SerializeField] Shader terrainShader;
        [Tooltip("Data/Baked/cda-near-albedo.jpg.bytes and cda-mid-albedo.jpg.bytes (terrain.js loadBakedOrtho)")]
        [SerializeField] TextAsset orthoNear, orthoMid;
        [Tooltip("Other lakes' ground bakes (same list as Terrain View); FoilLabLaunch.Lake picks. They have no shore field or ortho.")]
        [SerializeField] LakeAssets[] lakes;
        [HideInInspector] [SerializeField] string terrainGroundPath, shoreFieldPngPath, shoreSdfPath, orthoNearPath, orthoMidPath;
        [Tooltip("env.js refraction / depth water (URP asset: Opaque Texture, no downsampling, and Depth Texture on)")]
        [SerializeField] bool refraction = true;
        [Tooltip("env.js pass 4: the half-res planar mirror")] [SerializeField] bool planarReflection = true;
        [Tooltip("Layer left out of the mirror: water, skies, foam, spray, under-water meshes (4 = Unity's built-in 'Water')")]
        [SerializeField] int noReflectLayer = 4;
        PlanarAndRefraction _optics;
        public int NoReflectLayer => noReflectLayer;

        Material _water, _sky, _atm, _atmBake;
        Mesh _waterMesh;
        WaterStyleControls _waterStyle;
        Transform _skyT, _atmT;
        Renderer _skyR, _atmR;
        float _t0;
        WaterUniformDriver _driver;
        WakeFieldView _wake;
        FoamSprayView _fx;
        WakeMaskView _wakeMask;
        KelvinWakeView _kelvin;      // the slow hull's wake: track coordinates for the water's analytic Kelvin wavelets
        float _waveOffLog;
        [Tooltip("Resolve the local hull disturbance on a 24 m grid on desktop hardware.")]
        [SerializeField] bool localHullWater = true;
        [Tooltip("The white edge along each hull side: skin-layer foam and the foam where the side spray falls back (0 = none).")]
        [Range(0f, 2f)] public float waterlineFoam = 1f;
        [Tooltip("Fine bubble froth drawn from the near-hull foam: dense at the waterline, opening into streaks astern (0 = lace only).")]
        [Range(0f, 2f)] public float hullFroth = 1f;
        [Tooltip("Droplets torn off the edge of the side spray sheets (0 = none).")]
        [Range(0f, 2f)] public float sheetDroplets = 1f;
        [Tooltip("Display sampled GPU volume and energy, bow flow and fixed-step pressure in Play mode.")]
        [SerializeField] bool showHullFluidBudget;
        [Tooltip("Hull wake diagnostics: per-source gains (1 = no change) and Logs/wake.log. Docs/HDRP_WAKE.md.")]
        [SerializeField] WakeDiagnostics wakeDiagnostics = new WakeDiagnostics();
        readonly WakeDiagnosticsLog _wakeLog = new WakeDiagnosticsLog();
        static readonly int LocalComposeDeltaId = Shader.PropertyToID("_FLLocalComposeDelta");
        static readonly int LocalOverlapId = Shader.PropertyToID("_FLLocalOverlap");
        LocalHullFluid _localFluid;
        WakeWaveSimulator _waveSim;  // the 120 m wave-equation wake the realistic water uses (the 64 m field serves the web look)
        bool _waveWasOn;
        BowSheetView _sheets;
        ChineSprayView _chine;
        WakeParticleView _particles;
        bool _particlesWereOn;
        static readonly ProfilerMarker HullWetnessMarker = new ProfilerMarker("FoilLab.HullWetness");
        readonly Vector4[] _wetStations = new Vector4[9];
        double _lastWetTime = double.NaN;
        FoilSim _wetSim;
        WaveModel _wetWaves;

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            if (!isActiveAndEnabled || double.IsNaN(_lastWetTime) || _wetSim == null || runner == null ||
                _wetSim != runner.Sim || _wetSim.Boat.Id != "hobie16") return;
            var hull = HullWaterlines.Find(_wetSim.Boat.Id, false);
            if (hull == null) return;
            runner.GetInterpolatedPose(out var origin, out var rotation);
            float centre = (float)_wetSim.Boat.Hull.CentreZ;
            var oldColor = Gizmos.color;
            Gizmos.color = Color.cyan;
            // From the stern through the forward shoulder to the stem.
            for (int section = 0; section < 3; section++)
            {
                int i = section == 0 ? 0 : _wetStations.Length - 1 - 2 * (2 - section);
                float x = Mathf.Lerp((float)hull.X0, (float)hull.X1, (float)i / (_wetStations.Length - 1));
                for (int lane = 0; lane < 4; lane += 2)
                {
                    float z = lane == 0 ? -centre : centre;
                    float y0 = _wetStations[i][lane], y1 = _wetStations[i][lane + 1];
                    var a = origin + rotation * new Vector3(x, y0, z - (float)hull.HalfBreadth(x, y0));
                    var b = origin + rotation * new Vector3(x, y1, z + (float)hull.HalfBreadth(x, y1));
                    Gizmos.DrawLine(a, b);
                    Gizmos.DrawWireSphere(a, 0.014f);
                    Gizmos.DrawWireSphere(b, 0.014f);
                }
            }
            Gizmos.color = oldColor;
        }
#endif

        void UpdateHullWetness(WaterUniformDriver d)
        {
            var sim = runner.Sim;
            var waves = runner.Waves;
            var hull = sim.Boat.Id == "hobie16" && waves != null ? HullWaterlines.Find(sim.Boat.Id, false) : null;
            if (hull == null)
            {
                _lastWetTime = double.NaN;
                Shader.SetGlobalVector("_FLWetFrame", Vector4.zero);
                return;
            }

            using var measure = HullWetnessMarker.Auto();
            runner.GetInterpolatedPose(out var origin, out var rotation);
            var up = rotation * Vector3.up;
            var acrossHull = rotation * Vector3.forward;
            float dt = (float)(d.SeaTime - _lastWetTime);
            bool reset = d.Reset || !(dt >= 0 && dt < 0.3f) || _wetSim != sim || _wetWaves != waves;
            _wetSim = sim;
            _wetWaves = waves;
            _lastWetTime = d.SeaTime;
            float spacing = (float)(hull.X1 - hull.X0) / (_wetStations.Length - 1);
            float centre = (float)sim.Boat.Hull.CentreZ;
            float ridgeGain = wakeDiagnostics != null ? wakeDiagnostics.attachedRidge : 1f;
            for (int i = 0; i < _wetStations.Length; i++)
            {
                float x = (float)hull.X0 + i * spacing;
                float bottom = (float)hull.BottomY(x);
                var levels = _wetStations[i];
                for (int lane = 0; lane < 4; lane++)
                {
                    float side = lane < 2 ? -1 : 1;
                    float edge = lane % 2 == 0 ? -1 : 1;
                    float sampleY = reset ? bottom + 0.10f : Mathf.Clamp(levels[lane], bottom, (float)hull.TopY);
                    float width = (float)hull.HalfBreadth(x, sampleY);
                    var p = origin + rotation * new Vector3(x, sampleY, side * centre + edge * width);
                    double surface = waves.HeightAt(p.x, -p.z, d.SeaTime);
                    for (int h = 0; h < d.HullFxCount; h++)
                    {
                        var entry = d.Hulls[h];
                        var offset = new V3(p.x - entry.Bow.x, 0, -p.z - entry.Bow.z);
                        double aft = -(offset.x * entry.Fwd.x + offset.z * entry.Fwd.z);
                        double across = offset.x * entry.Right.x + offset.z * entry.Right.z;
                        surface += ridgeGain * entry.Entry.RidgeElevation(aft, across);
                    }
                    float contact = sampleY + ((float)surface - p.y) / Mathf.Max(0.44f, up.y);

                    // A receding waterline leaves a thin film in hull space.
                    // Drain it quickly and retain only a short band above the live surface.
                    float drained = reset ? contact : Mathf.Clamp(levels[lane] - 0.20f * dt, contact, contact + 0.13f);
                    levels[lane] = Mathf.Max(bottom - 0.16f, drained);
                }
                _wetStations[i] = levels;
            }
            Shader.SetGlobalVectorArray("_FLWetStations", _wetStations);
            Shader.SetGlobalVector("_FLWetFrame", new Vector4(origin.x, origin.y, origin.z, 1));
            Shader.SetGlobalVector("_FLWetForward", rotation * Vector3.right);
            Shader.SetGlobalVector("_FLWetUp", up);
            Shader.SetGlobalVector("_FLWetAcross", acrossHull);
            Shader.SetGlobalVector("_FLWetRange", new Vector4((float)hull.X0, 1 / (spacing * (_wetStations.Length - 1)), centre, 0));
        }
        readonly Vector4[] _bowData = new Vector4[3 * FoilSim.MaxHullEmitters];
        readonly Vector4[] _hullSpan = new Vector4[FoilSim.MaxHullEmitters];   // wet length, local-to-wide handover (LocalWideHandover)
        ShoreField _shore;
        Texture2D _shoreTex, _shoreFarTex;
        System.Threading.Tasks.Task<FoilLab.Sim.ShelterGrid> _shelterTask;
        FoilLab.Sim.ShelterGrid _shelter;
        bool _terrainShelterStarted;
        readonly WaveFieldUpload _waveUpload = new WaveFieldUpload();
        FftOceanUpload _fftUpload;
        WaterMeshTier _tier = WaterMeshTier.Auto;   // resolved once (ResolveMeshTier reads SystemInfo)   // the spectral ocean's grids (made on first use: 10 textures)
        TerrainGroundView _ground;
        public ShoreField Shore => _shore;
        bool _appliedDay, _appliedExternal;

        /// <summary>Set by SkyWeatherController: HDRP's physically based sky, volumetric clouds, fog and sun replace the
        /// atmosphere / night domes, the Firewatch layer, the hemisphere fill, the legacy fog and this view's light rig.</summary>
        public static bool ExternalSky;
        /// <summary>Toward the main light (sun or moon), web frame, while ExternalSky is on.</summary>
        public static Vector3 ExternalSunWeb = Vector3.up;
        readonly Vector4[] _waveA = new Vector4[WaterUniformDriver.NW], _waveB = new Vector4[WaterUniformDriver.NW];
        readonly Vector4[] _seaA = new Vector4[WaterUniformDriver.NS], _seaB = new Vector4[WaterUniformDriver.NS];
        readonly Vector4[] _seaEnv = new Vector4[SeaField.EnvTerms];
        readonly Vector4[] _microA = new Vector4[WaterUniformDriver.NM], _microB = new Vector4[WaterUniformDriver.NM];
        readonly Vector4[] _contacts = new Vector4[WaterUniformDriver.NC];

        public bool Day { get => day; set { day = value; ApplyLook(); } }
        /// <summary>Day for the lamps, glows and window emissives: under the physical sky (ExternalSky) the sun owns it, and
        /// EnvironmentView.Day can sit at night by full sun, so every night light (white bloom orbs) is off unless the sun is
        /// below -4 deg (civil dusk); otherwise the env's own Day.</summary>
        public static bool LightsDay(EnvironmentView env, bool fallback)
        {
            if (ExternalSky && WeatherDriver.Instance != null && WeatherDriver.Instance.Weather != null)
                return WeatherDriver.Instance.Weather.Sun.ElevationDeg > -4.0;
            return env != null ? env.Day : fallback;
        }
        /// <summary>post.js's godrays control (the graphics panel's God rays slider sets Density).</summary>
        public Godrays Godrays { get; } = new Godrays();
        /// <summary>The Firewatch layer, if any (terrain fog, the matte sweep).</summary>
        public FirewatchView Firewatch => firewatch;
        public Material WaterMaterial => _water;
        /// <summary>This frame's significant wave height (m) of the drawn sea (uSeaCfg2.z).</summary>
        public float SeaHs { get; private set; }
        public Material SkyMaterial => _sky;

        internal void CollectStreamPaths(string lakeId, System.Collections.Generic.List<string> paths)
        {
            if (string.IsNullOrEmpty(lakeId) || lakeId == "cda")
            {
                if (!string.IsNullOrEmpty(terrainGroundPath)) paths.Add(terrainGroundPath);
                if (!string.IsNullOrEmpty(shoreFieldPngPath)) paths.Add(shoreFieldPngPath);
                if (!string.IsNullOrEmpty(shoreSdfPath)) paths.Add(shoreSdfPath);
                if (!string.IsNullOrEmpty(orthoNearPath)) paths.Add(orthoNearPath);
                if (!string.IsNullOrEmpty(orthoMidPath)) paths.Add(orthoMidPath);
                return;
            }
            var lk = LakeAssets.Find(lakes, lakeId) ?? TerrainView.FindLakeInScene(lakeId);
            if (lk != null && !string.IsNullOrEmpty(lk.groundPath)) paths.Add(lk.groundPath);
        }

        static byte[] BytesOf(TextAsset ta, string streamPath) => ta != null ? ta.bytes : (FoilLabBakedStream.TryGet(streamPath, out var d) ? d : null);

        void Awake()
        {
            if (FoilLabLaunch.DeferWorldForMenu) { enabled = false; return; }
            _waterStyle = GetComponent<WaterStyleControls>();
            if (_waterStyle == null) _waterStyle = gameObject.AddComponent<WaterStyleControls>();
            if (GetComponent<WaterVisualTuner>() == null) gameObject.AddComponent<WaterVisualTuner>();   // F4: sailing-texture and whitecap sliders
            if (viewCamera == null) viewCamera = Camera.main;
            if (FoilLabLaunch.Gfx != null) quality = FoilLabLaunch.Gfx == "mobile" ? WaterQuality.Lite : WaterQuality.High;   // menu.js: graphics is baked in at start
            if (mainLight == null) mainLight = RenderSettings.sun;
            var ws = waterShader != null ? waterShader : Shader.Find("FoilLab/Water");
            var ss = skyShader != null ? skyShader : Shader.Find("FoilLab/Sky");
            _water = new Material(ws) { name = "FoilLab Water (runtime)" };
            if (quality == WaterQuality.Lite) _water.EnableKeyword("_FL_WATER_LITE");
            _sky = new Material(ss) { name = "FoilLab Sky (runtime)" };
            _driver = new WaterUniformDriver(quality != WaterQuality.High);
            _tier = ResolveMeshTier(meshTier);
            _driver.RefineHullGrid = quality == WaterQuality.High && _tier != WaterMeshTier.SteamDeck;
            // wakefield.js 'small': a short screen side under 700 px or at most 4 cores
            bool smallDevice = Mathf.Min(Screen.width, Screen.height) < 700 || SystemInfo.processorCount <= 4;
            _wake = new WakeFieldView(smallDevice, wakeShader != null ? wakeShader : Shader.Find("Hidden/FoilLab/WakeSim"));
            _waveSim = GetComponent<WakeWaveSimulator>();
            if (_waveSim == null) _waveSim = gameObject.AddComponent<WakeWaveSimulator>();
            if (!smallDevice) _localFluid = new LocalHullFluid();
            _waveSim.Init(smallDevice, Resources.Load<ComputeShader>("FoilLabWakeWave"));
            _driver.WakeOn = _wake.Supported || _waveSim.Supported;
            _driver.WakeW = _wake.Stepper.W;
            if (_wake.Supported || _waveSim.Supported) _water.EnableKeyword("_FL_WAKE");
            // wake.js foam trails and fine foil spray (fed by the driver, drawn here)
            // A small docked Game view can still render high resolution HDRP
            // cameras. Use the selected quality tier for the spray budget.
            bool smallSpray = quality != WaterQuality.High || _tier == WaterMeshTier.SteamDeck;
            _fx = new FoamSprayView(transform, smallDevice,
                foamTrailShader != null ? foamTrailShader : Shader.Find("FoilLab/FoamTrails"),
                fineSprayShader != null ? fineSprayShader : Shader.Find("FoilLab/FineSpray"), 0x2F6E2B1, smallSpray);
            _driver.Foam = _fx.Trails;
            _driver.Spray = _fx.Spray;
            // the trails as a world-space wake mask: WaterRealistic draws lace foam and the bubble trail from it
            _wakeMask = new WakeMaskView(smallDevice, Shader.Find("Hidden/FoilLab/WakeMask"), _fx);
            _kelvin = new KelvinWakeView(smallDevice, Shader.Find("Hidden/FoilLab/KelvinTrack"));
            var sheet = bowSheetShader != null ? bowSheetShader : Shader.Find("FoilLab/BowSheet");
            if (sheet != null) _sheets = new BowSheetView(transform, sheet, noReflectLayer);
            var chine = Shader.Find("FoilLab/ChineSpray");
            if (chine != null && !smallDevice) _chine = new ChineSprayView(transform, chine, noReflectLayer);
            _particles = new WakeParticleView(noReflectLayer, Resources.Load<ComputeShader>("WakeFoamParticles"), Resources.Load<ComputeShader>("BowSplashParticles"), wakeFoamShader, bowSplashShader);
            foreach (Transform ch in transform) if (ch.name == "FoamTrails" || ch.name == "FineSpray") ch.gameObject.layer = noReflectLayer;
            string activeGroundPath = terrainGroundPath, activeShorePngPath = shoreFieldPngPath, activeShoreSdfPath = shoreSdfPath, activeOrthoNearPath = orthoNearPath, activeOrthoMidPath = orthoMidPath;
            var lk = FoilLabLaunch.TestMode ? null : LakeAssets.Find(lakes, FoilLabLaunch.Lake) ?? TerrainView.FindLakeInScene(FoilLabLaunch.Lake);
            if (FoilLabLaunch.TestMode)
            {   // Test / Look-Dev: open water only, no baked ground, shore field or ortho (nothing to stream)
                shoreFieldPng = null; shoreSdf = null; orthoNear = null; orthoMid = null; terrainGround = null;
                activeGroundPath = activeShorePngPath = activeShoreSdfPath = activeOrthoNearPath = activeOrthoMidPath = null;
            }
            if (lk != null) { shoreFieldPng = null; shoreSdf = null; orthoNear = null; orthoMid = null; activeShorePngPath = activeShoreSdfPath = activeOrthoNearPath = activeOrthoMidPath = null; if (lk.HasGround) { terrainGround = lk.ground; activeGroundPath = lk.groundPath; } }
            byte[] shorePngBytes = BytesOf(shoreFieldPng, activeShorePngPath), shoreSdfBytes = BytesOf(shoreSdf, activeShoreSdfPath);
            if (shorePngBytes != null && shoreSdfBytes != null)
            {
                _shore = new ShoreField(DecodeShorePng(shorePngBytes), ShoreField.ReadSdf(shoreSdfBytes));
                _shoreTex = MakeData(ShoreField.Res, TextureFormat.RGBA32, _shore.Rgba, "FoilLab Shore Field");
                _shelterTask = ShelterGridBuilder.BuildAsync(_shore, -System.Math.PI / 2);   // the physics' and shader's shore attenuation
                _shoreFarTex = MakeData(_shore.FarRes, TextureFormat.R8, _shore.Far, "FoilLab Shore Far Field");
            }
            byte[] groundBytes = BytesOf(terrainGround, activeGroundPath);
            if (groundBytes != null)
            {
                _ground = new TerrainGroundView(transform, groundBytes, terrainShader != null ? terrainShader : Shader.Find("FoilLab/TerrainGround"));
                // terrain.js's far ring reaches 28 km (40 km geo x 0.7); the web draws it in a second, far camera pass
                if (viewCamera != null && viewCamera.farClipPlane < 42000f) viewCamera.farClipPlane = 42000f;
                _ground.SetOrtho(BytesOf(orthoNear, activeOrthoNearPath), BytesOf(orthoMid, activeOrthoMidPath));
            }
            else if (!string.IsNullOrEmpty(activeGroundPath))
            {
                LoadGroundAsync(activeGroundPath);
            }
            var at = atmosphereShader != null ? atmosphereShader : Shader.Find("FoilLab/Atmosphere");
            _atm = new Material(at) { name = "FoilLab Atmosphere Sky (runtime)" };
            _atmBake = new Material(at) { name = "FoilLab Atmosphere Bake (runtime skybox)" };
            _atmBake.EnableKeyword("_FL_ATM_BAKE");
            if (quality != WaterQuality.High) { _atm.EnableKeyword("_FL_ATM_LOW"); _atmBake.EnableKeyword("_FL_ATM_LOW"); }   // atmosphere.js 'low'
            Apply(_atm, EnvLookData.AtmSky);
            Apply(_atmBake, EnvLookData.AtmBake);
            _atm.SetFloat(EnvironmentViewIds.FL_ToneMapKind, EnvLookData.AtmToneMapAgX ? 2 : 1);   // three tone-maps the visible dome ...
            _atm.SetFloat(EnvironmentViewIds.toneMappingExposure, EnvLookData.AtmExposure);
            _atmBake.SetFloat(EnvironmentViewIds.FL_ToneMapKind, 0);                                // ... and bakes raw radiance
            _t0 = Time.time;

            var water = new GameObject("Water");
            water.transform.SetParent(transform, false);
            _waterMesh = BuildWaterGrid(quality != WaterQuality.High, FoilLabLaunch.TestMode ? TestPatchHalfExtent : waterExtent, _tier);
            water.AddComponent<MeshFilter>().sharedMesh = _waterMesh;
            var wr = water.AddComponent<MeshRenderer>();
            wr.sharedMaterial = _water;
            wr.shadowCastingMode = ShadowCastingMode.Off;   // look 27: the water never casts
            wr.receiveShadows = true;

            var sky = GameObject.CreatePrimitive(PrimitiveType.Sphere);   // unit sphere: radius 0.5
            sky.name = "SkyDome";
            Destroy(sky.GetComponent<Collider>());
            sky.transform.SetParent(transform, false);
            sky.transform.localScale = Vector3.one * 200f;                // env.js: SphereGeometry(100)
            var sr = sky.GetComponent<MeshRenderer>();
            sr.sharedMaterial = _sky;
            sr.shadowCastingMode = ShadowCastingMode.Off;
            sr.receiveShadows = false;
            _skyT = sky.transform; _skyR = sr;

            var atm = GameObject.CreatePrimitive(PrimitiveType.Sphere);   // atmosphere.js dome (any size: the shader works
            atm.name = "AtmosphereDome";                                  // from the view direction, at the far plane)
            Destroy(atm.GetComponent<Collider>());
            atm.transform.SetParent(transform, false);
            atm.transform.localScale = Vector3.one * 200f;
            _atmR = atm.GetComponent<MeshRenderer>();
            _atmR.sharedMaterial = _atm;
            _atmR.shadowCastingMode = ShadowCastingMode.Off;
            _atmR.receiveShadows = false;
            _atmT = atm.transform;

            water.layer = sky.layer = atm.layer = noReflectLayer;   // env.js PLANAR_HIDE
            if (viewCamera != null && viewCamera.farClipPlane < 6000f) viewCamera.farClipPlane = 6000f;   // env uCamNF
            ApplyLook();
            if (viewCamera != null) _optics = new PlanarAndRefraction(viewCamera, _water, refraction, planarReflection, noReflectLayer);
            var uws = underwaterShader != null ? underwaterShader : Shader.Find("FoilLab/Underwater");
            if (viewCamera != null && uws != null && _under == null) _under = new UnderwaterPass(viewCamera, uws, noReflectLayer);
        }

        async void LoadGroundAsync(string path)
        {
            var bytes = await FoilLabBakedStream.LoadAsync(path);
            if (this == null || bytes == null || _ground != null) return;
            _ground = new TerrainGroundView(transform, bytes, terrainShader != null ? terrainShader : Shader.Find("FoilLab/TerrainGround"));
            if (viewCamera != null && viewCamera.farClipPlane < 42000f) viewCamera.farClipPlane = 42000f;
            _ground.SetOrtho(orthoNear != null ? orthoNear.bytes : null, orthoMid != null ? orthoMid.bytes : null);
            ApplyLook();
        }

        /// <summary>The web build's water grid: positions (x, 0, z) and the local grid spacing in uv.x (env.js aSpacing).</summary>
        public static WaterMeshTier ResolveMeshTier(WaterMeshTier t)
        {
            if (t != WaterMeshTier.Auto) return t;
            string gpu = SystemInfo.graphicsDeviceName ?? "";
            int vram = SystemInfo.graphicsMemorySize;
            if (gpu.Contains("Custom GPU") || gpu.Contains("Van Gogh") || vram < 3000) return WaterMeshTier.SteamDeck;
            return vram < 6000 ? WaterMeshTier.Medium : vram < 10000 ? WaterMeshTier.High : WaterMeshTier.Ultra;
        }

        public static Mesh BuildWaterGrid(bool low, float extent) => BuildWaterGrid(low, extent, WaterMeshTier.Ultra);

        public static Mesh BuildWaterGrid(bool low, float extent, WaterMeshTier tier)
        {
            double[] coord, spacing;
            if (low) WaterUniformDriver.GridAxis(true, extent, out coord, out spacing);
            else WaterUniformDriver.GridAxisDense(extent, WaterUniformDriver.GrowthFor((int)tier), out coord, out spacing);   // fine mesh under the boat (wave sync)
            int n = coord.Length;
            // A 25 cm grid aliases narrow pressure crests. Subdivide the central
            // 16 m square only. Keep the original wave filtering at the seam.
            int split = low || tier == WaterMeshTier.SteamDeck ? 1 : tier == WaterMeshTier.Medium ? 2 : 4;
            int radius = split == 1 ? 0 : System.Math.Min(32, n / 2 - 2);
            int lo = n / 2 - radius, hi = n / 2 + radius;
            int cells = hi - lo, fine = cells * split, stride = fine + 1;
            int extra = cells > 0 ? stride * stride : 0;
            var pos = new Vector3[n * n + extra];
            var uv = new Vector2[pos.Length];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int k = j * n + i;
                    pos[k] = SimToUnity.Point(coord[i], 0, coord[j]);
                    uv[k] = new Vector2((float)System.Math.Max(spacing[i], spacing[j]), 0);
                }
            int triangles = 2 * ((n - 1) * (n - 1) - cells * cells + fine * fine) + 4 * cells * (split - 1);
            var idx = new int[3 * triangles];
            int q = 0;
            void Tri(int a, int b, int c) { idx[q++] = a; idx[q++] = b; idx[q++] = c; }
            int Fine(int x, int z) => n * n + z * stride + x;
            // Subdivide just the edge shared with the fine patch. The other
            // three edges retain the original endpoints, avoiding T junctions.
            void Stitch(int outerA, int outerB, int start, int step)
            {
                for (int k = 0; k < split; k++) Tri(outerA, start + k * step, start + (k + 1) * step);
                Tri(outerA, start + split * step, outerB);
            }
            if (cells > 0)
            {
                double dx = (coord[hi] - coord[lo]) / fine;
                for (int z = 0; z <= fine; z++)
                    for (int x = 0; x <= fine; x++)
                    {
                        int v = Fine(x, z);
                        pos[v] = SimToUnity.Point(coord[lo] + dx * x, 0, coord[lo] + dx * z);
                        uv[v] = uv[lo * n + lo];
                        if (x == fine || z == fine) continue;
                        Tri(v, v + stride, v + 1);
                        Tri(v + stride, v + stride + 1, v + 1);
                    }
            }
            for (int j = 0; j < n - 1; j++)
                for (int i = 0; i < n - 1; i++)
                {
                    int a = j * n + i, b = (j + 1) * n + i, c = j * n + i + 1, d = (j + 1) * n + i + 1;
                    if (i >= lo && i < hi)
                    {
                        if (j >= lo && j < hi) continue;
                        if (j == lo - 1) { Stitch(a, c, Fine((i - lo) * split, 0), 1); continue; }
                        if (j == hi) { Stitch(d, b, Fine((i - lo + 1) * split, fine), -1); continue; }
                    }
                    if (j >= lo && j < hi)
                    {
                        if (i == lo - 1) { Stitch(b, a, Fine(0, (j - lo + 1) * split), -stride); continue; }
                        if (i == hi) { Stitch(c, d, Fine(fine, (j - lo) * split), stride); continue; }
                    }
                    Tri(a, b, c);
                    Tri(b, d, c);
                }
            SimToUnity.FlipWinding(idx);                         // ... reversed for Unity (the pass draws both faces anyway)
            var m = new Mesh { name = low ? "FoilLab Water Grid (low)" : "FoilLab Water Grid", indexFormat = IndexFormat.UInt32 };
            m.vertices = pos;
            m.uv = uv;
            m.triangles = idx;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * (extent * 3f));   // the vertex shader moves it with the camera: never cull
            m.UploadMeshData(true);
            return m;
        }

        static void Apply(Material m, EnvLookData.E[] entries)
        {
            foreach (var e in entries)
            {
                var v = e.V;
                switch (e.Kind)
                {
                    case EnvLookData.K.Float: m.SetFloat(e.Name, v[0]); break;
                    case EnvLookData.K.Vector: m.SetVector(e.Name, new Vector4(v[0], v[1], v[2], v[3])); break;
                    case EnvLookData.K.VectorArray:
                        {
                            var arr = new Vector4[v.Length / 4];
                            for (int i = 0; i < arr.Length; i++) arr[i] = new Vector4(v[i * 4], v[i * 4 + 1], v[i * 4 + 2], v[i * 4 + 3]);
                            m.SetVectorArray(e.Name, arr);
                            break;
                        }
                    case EnvLookData.K.Matrix:
                        {
                            var mm = new Matrix4x4();
                            for (int c = 0; c < 4; c++) for (int r = 0; r < 4; r++) mm[r, c] = v[c * 4 + r];   // three: column-major
                            m.SetMatrix(e.Name, mm);
                            break;
                        }
                }
            }
        }

        void ApplyLook()
        {
            if (_water == null) return;
            bool ext = ExternalSky;
            _appliedExternal = ext;
            // by day the web build runs with atmosphere.js (env.setAtmosphere): WaterDayAtm, not env's own day look.
            // Under the physical sky the day palette stays on: the light itself makes the night dark.
            bool day = this.day || ext;
            Apply(_water, day ? EnvLookData.WaterDayAtm : EnvLookData.WaterNight);
            Apply(_sky, day ? EnvLookData.SkyDay : EnvLookData.SkyNight);
            Apply(_fx.TrailMaterial, day ? EnvLookData.FoamDayAtm : EnvLookData.FoamNight);
            Apply(_fx.SprayMaterial, day ? EnvLookData.SprayDayAtm : EnvLookData.SprayNight);
            BindShore();
            _ground?.ApplyLook(day, _shoreTex, quality != WaterQuality.High, ext ? null : firewatch);   // terrain.js 'low' = GROUND_LITE
            if (ext)
            {   // physical mode: no per-material tone mapping, no hemisphere fill, no legacy fog (HDRP does all three)
                Shader.SetGlobalFloat("FL_ToneMapKind", 0f);
                Shader.SetGlobalFloat("toneMappingExposure", 1f);
                Shader.SetGlobalVector("_FlHemiSky", Vector4.zero);
                Shader.SetGlobalVector("_FlHemiGround", Vector4.zero);
                RenderSettings.fog = false;
                if (RenderSettings.skybox == _atmBake) RenderSettings.skybox = null;
                _appliedDay = this.day;
                return;
            }
            // three tone-maps lit materials per material: AgX at the day exposure, ACES at night (LOOK)
            Shader.SetGlobalFloat("FL_ToneMapKind", day ? (EnvLookData.AtmToneMapAgX ? 2 : 1) : 1);
            Shader.SetGlobalFloat("toneMappingExposure", day ? EnvLookData.AtmExposure : 1f);
            // env.js HemisphereLight fill for the lit materials (BoatLit): atmosphere.js's rig by day, LOOKS.night at night
            if (day)
            {
                float hi = EnvLookData.AtmHemiIntensity; var hs = EnvLookData.AtmHemiSky; var hg = EnvLookData.AtmHemiGround;
                Shader.SetGlobalVector("_FlHemiSky", new Vector4(hs[0] * hi, hs[1] * hi, hs[2] * hi, 0));
                Shader.SetGlobalVector("_FlHemiGround", new Vector4(hg[0] * hi, hg[1] * hi, hg[2] * hi, 0));
            }
            else
            {
                const float hi = 0.5f;   // env.js LOOKS.night: hemiSky #232a5c, hemiGround #05070e, hemiI 0.5 (sRGB hex -> linear)
                var hs = new Color32(0x23, 0x2a, 0x5c, 255); var hg = new Color32(0x05, 0x07, 0x0e, 255);
                Color ls = ((Color)hs).linear, lg = ((Color)hg).linear;
                Shader.SetGlobalVector("_FlHemiSky", new Vector4(ls.r * hi, ls.g * hi, ls.b * hi, 0));
                Shader.SetGlobalVector("_FlHemiGround", new Vector4(lg.r * hi, lg.g * hi, lg.b * hi, 0));
            }
            _appliedDay = this.day;
            if (day)
            {
                RenderSettings.skybox = _atmBake;                      // three: pmrem.fromScene(bakeScene) -> scene.environment
                RenderSettings.ambientMode = AmbientMode.Skybox;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
                RenderSettings.fog = true;                             // FogExp2: same law as URP's ExponentialSquared
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                var fc = EnvLookData.AtmFogColor;
                RenderSettings.fogColor = new Color(fc[0], fc[1], fc[2]).gamma;   // Unity colours are sRGB-authored
                RenderSettings.fogDensity = EnvLookData.AtmFogDensity;
                if (mainLight != null)
                {
                    var sc = EnvLookData.AtmSunColor;
                    mainLight.color = new Color(sc[0], sc[1], sc[2]).gamma;
                    mainLight.intensity = EnvLookData.AtmSunIntensity / Mathf.PI;   // three's BRDF_Lambert has the 1/pi, URP's doesn't
                }
                FoilLabPipelineGlobals.RequestEnvironmentBake();        // re-render the skybox into the environment cube (HDRP: FoilLabPipelineGlobals)
            }
            else
            {
                RenderSettings.fog = false;
                if (RenderSettings.skybox == _atmBake) RenderSettings.skybox = null;
            }
        }

        // env.js setShoreField / updateShore (terrain shift 0: the field stays in the CdA frame)
        void BindShore()
        {
            if (_shore == null) { _water.SetFloat(EnvironmentViewIds.uShoreOn, 0); _water.SetFloat(EnvironmentViewIds.uShoreFarOn, 0); return; }
            _water.SetTexture(EnvironmentViewIds.uShore, _shoreTex);
            _water.SetVector(EnvironmentViewIds.uShoreXf, new Vector4((float)ShoreField.CentreX, (float)ShoreField.CentreZ, (float)ShoreField.Size, 255));
            _water.SetFloat(EnvironmentViewIds.uShoreOn, 1);
            _water.SetTexture(EnvironmentViewIds.uShoreFar, _shoreFarTex);
            _water.SetFloat(EnvironmentViewIds.uShoreFarOn, (float)(255 * ShoreField.FarScale));
        }

        /// <summary>The PNG's bytes in the web's row order (row j along +z = the file's j-th row from the top). Exact:
        /// Unity decodes without premultiplying, unlike the web build's canvas (see ShoreField).</summary>
        public static byte[] DecodeShorePng(byte[] png)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            if (!ImageConversion.LoadImage(t, png, false)) { DestroyImmediateSafe(t); throw new System.ArgumentException("shore field PNG did not decode"); }
            int w = t.width, h = t.height;
            var px = t.GetPixels32();   // row 0 = the image's bottom row
            DestroyImmediateSafe(t);
            var o = new byte[w * h * 4];
            for (int j = 0; j < h; j++)
            {
                int src = (h - 1 - j) * w;
                for (int i = 0; i < w; i++)
                {
                    var c = px[src + i];
                    int k = (j * w + i) * 4;
                    o[k] = c.r; o[k + 1] = c.g; o[k + 2] = c.b; o[k + 3] = c.a;
                }
            }
            return o;
        }

        static void DestroyImmediateSafe(Object o) { if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }

        // row-major data with row 0 at v = 0, as three's DataTexture with flipY = false
        static Texture2D MakeData(int n, TextureFormat fmt, byte[] data, string name)
        {
            var t = new Texture2D(n, n, fmt, false, true) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            t.LoadRawTextureData(data);
            t.Apply(false, true);
            return t;
        }

        // per-section markers (FoilLab.Env.*) so the Profiler shows where this frame's water / sky work goes
        static readonly string[] SegNames = { "Setup", "WaveUploadPush", "DriverUpdate", "WaveSimStep", "LocalFluidStep", "WakeLog",
            "Uniforms", "FftUpload", "FxPush", "WakeMaskKelvin", "HullWetnessBow", "Underwater", "SheetsChine", "SkyLight" };
        static ProfilerMarker[] _segMarkers;
        int _seg = -1;
        void Seg(int k)
        {
            if (_segMarkers == null) { _segMarkers = new ProfilerMarker[SegNames.Length]; for (int i = 0; i < SegNames.Length; i++) _segMarkers[i] = new ProfilerMarker("FoilLab.Env." + SegNames[i]); }
            if (_seg >= 0) _segMarkers[_seg].End();
            _seg = k; _segMarkers[k].Begin();
        }
        void SegEnd() { if (_seg >= 0) { _segMarkers[_seg].End(); _seg = -1; } }

        void LateUpdate()
        {
            try { LateUpdateBody(); }
            finally { SegEnd(); }
        }

        void LateUpdateBody()
        {
            if (runner == null || runner.Sim == null || viewCamera == null) return;
            Seg(0);
            if (_appliedDay != day || _appliedExternal != ExternalSky) ApplyLook();
            var camWeb = SimToUnity.ToSim(viewCamera.transform.position);
            if (_driver.IsWater == null && (Time.frameCount & 31) == 0)   // the terrain builds its DEM queries after this view starts
            {
                var tv = TerrainView.WithQueries;
                if (tv != null) _driver.IsWater = tv.Queries.IsWater;
            }
            _optics?.Update();
            if (_shore == null && _shelter == null && _shelterTask == null && !_terrainShelterStarted && (Time.frameCount & 31) == 0)
            {   // venues with DEMs but no baked shore field: the shore and fetch damping from the terrain queries, round the start
                var tv = TerrainView.WithQueries;
                if (tv != null)
                {
                    var st = GeoFrame.StartFor(FoilLabLaunch.Lake);
                    double cx = st.HasValue ? st.Value.x : 0, cz = st.HasValue ? st.Value.y : 0;
                    double toward = runner.Waves != null ? runner.Waves.Base : -System.Math.PI / 2;
                    _shelterTask = ShelterGridBuilder.BuildAsync(tv.Queries, cx, cz, toward);
                    _terrainShelterStarted = true;
                }
            }
            if (_shelterTask != null && _shelterTask.IsCompleted)
            {
                if (_shelterTask.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) _shelter = _shelterTask.Result;
                else Debug.LogException(_shelterTask.Exception);
                _shelterTask = null;
            }
            if (_shelter != null && runner.Waves != null && !ReferenceEquals(runner.Waves.Shelter, _shelter)) runner.Waves.SetShelter(_shelter);
            if (runner.Sim != null && !ReferenceEquals(runner.Sim.Seabed, _shelter)) runner.Sim.Seabed = _shelter;   // grounding (Realism)
            Seg(1);
            _waveUpload.Push(runner.Waves != null ? runner.Waves.Shelter : null);
            // realistic water: the wave-equation wake (120 m, displaces and bends the surface); web look: the web build's field
            bool waveOn = _waveSim != null && _waveSim.Supported && _water.GetShaderPassEnabled("SRPDefaultUnlit");
            if (!waveOn && Time.unscaledTime > _waveOffLog) { _waveOffLog = Time.unscaledTime + 5f; Debug.Log($"[FoilLab] Wave wake OFF: sim={(_waveSim != null)} supported={(_waveSim != null && _waveSim.Supported)} unlitPass={_water.GetShaderPassEnabled("SRPDefaultUnlit")} (the web 64 m field runs instead)"); }
            _driver.WakeW = waveOn ? _waveSim.W : _wake.Stepper.W;   // the wake sources' window sits a quarter of it behind the boat
            _driver.GpuBowLanding = waveOn && localHullWater && _localFluid != null && _localFluid.CanLand;
            // Foam and splash are separate modes: either pool can be supported / carry its look alone. Decide before
            // driver.Update so the legacy gains it reads this frame are already the particle-mode ones; CamUnder is
            // last frame's here (the driver recomputes it in Update) and the modes are re-applied below with the
            // fresh value before anything is drawn.
            WakeParticleView.TickToggle();
            bool foamMode = ParticleMode(_particles?.SupportedFoam ?? false, waveOn, _driver.CamUnder);
            bool splashMode = ParticleMode(_particles?.SupportedSplash ?? false, waveOn, _driver.CamUnder);
            ApplyParticleModes(foamMode, splashMode);
            // The film partition runs only while a consumer reads FilmFlow: the visible sheet ribbon, or a
            // live particle pool (foam and splash bow emitters both read it, so hiding the ribbon must not
            // starve them). With no consumer the film's water stays in the retained crest, as legacy.
            _driver.BowFilmEnabled = (_sheets != null && BowSheetView.Enabled && BowSheetView.Gain > 0f)
                || foamMode || splashMode;
            _driver.WhiteWater = waveOn ? _waveSim.whiteWater : 0;   // stern trails follow breaking power (the web look keeps speed)
            var diag = wakeDiagnostics ?? (wakeDiagnostics = new WakeDiagnostics());
            if (_localFluid != null) { _localFluid.Measure = showHullFluidBudget || diag.log; _localFluid.SourceGain = diag.localSource; }
            if (_waveSim != null) _waveSim.Diagnostics = diag;
            Shader.SetGlobalFloat(LocalComposeDeltaId, diag.localComposite - 1f);
            Shader.SetGlobalFloat(LocalOverlapId, diag.oldLocalOverlap ? 1f : 0f);   // unset reads 0: the partition
            Seg(2);
            runner.GetInterpolatedPose(out var hullPosition, out var hullRotation);
            _driver.Update(runner.Sim, runner.Waves, camWeb, runner.RenderTime, RenderWaterPose.FromUnity(hullPosition, hullRotation));
            var d = _driver;
            if (waveOn)
            {
                Seg(3);
                if (d.Reset || !_waveWasOn) _waveSim.Clear();
                _waveSim.BindWaves(runner.Waves);
                _waveSim.Step(d, runner.Sim);
                if (localHullWater && _localFluid != null)
                {
                    Seg(4);
                    _localFluid.FoamGain = (float)WhiteWater.LocalFoamGain(d.Hulls, d.HullFxCount, _waveSim.whiteWater);
                    _localFluid.WhiteWaterAmount = _waveSim.whiteWater;
                    _localFluid.SkinGain = waterlineFoam;
                    _localFluid.SplashGain = _chine != null ? waterlineFoam * Mathf.Clamp01(_chine.Gain) : 0f;
                    _localFluid.Froth = hullFroth;
                    _localFluid.Step(runner.Sim, d);
                }
                else _localFluid?.Hide();
                _water.SetFloat(WakeFieldViewIds.uWakeOn, 0);
            }
            else
            {
                _localFluid?.Hide();
                _waveSim?.Unpublish();
                if (d.Reset || _waveWasOn) _wake.Clear();
                _wake.Step(d);
                _wake.Publish(_water);
            }
            Seg(5);
            _waveWasOn = waveOn;
            if (d.Reset) _wakeLog.Reset();
            _wakeLog.Update(diag, runner.Sim, d, waveOn ? _waveSim : null, waveOn && localHullWater ? _localFluid : null);
            for (int i = 0; i < WaterUniformDriver.NW; i++)
            {
                _waveA[i] = new Vector4(d.WaveA[i * 4], d.WaveA[i * 4 + 1], d.WaveA[i * 4 + 2], d.WaveA[i * 4 + 3]);
                _waveB[i] = new Vector4(d.WaveB[i * 4], d.WaveB[i * 4 + 1], d.WaveB[i * 4 + 2], d.WaveB[i * 4 + 3]);
            }
            for (int i = 0; i < WaterUniformDriver.NS; i++)
            {
                _seaA[i] = new Vector4(d.SeaA[i * 4], d.SeaA[i * 4 + 1], d.SeaA[i * 4 + 2], d.SeaA[i * 4 + 3]);
                _seaB[i] = new Vector4(d.SeaB[i * 4], d.SeaB[i * 4 + 1], d.SeaB[i * 4 + 2], d.SeaB[i * 4 + 3]);
            }
            for (int i = 0; i < WaterUniformDriver.NM; i++)
            {
                _microA[i] = new Vector4(d.MicroA[i * 4], d.MicroA[i * 4 + 1], d.MicroA[i * 4 + 2], d.MicroA[i * 4 + 3]);
                _microB[i] = new Vector4(d.MicroB[i * 4], d.MicroB[i * 4 + 1], d.MicroB[i * 4 + 2], d.MicroB[i * 4 + 3]);
            }
            for (int i = 0; i < WaterUniformDriver.NC; i++)
                _contacts[i] = new Vector4(d.Contacts[i * 4], d.Contacts[i * 4 + 1], d.Contacts[i * 4 + 2], d.Contacts[i * 4 + 3]);

            Seg(6);
            var w = _water;
            var optical = runner.Sim.Out;
            float ch = Mathf.Cos((float)optical.Heading), sh = Mathf.Sin((float)optical.Heading);
            float forwardMS = (float)optical.U, lateralMS = (float)optical.W;
            w.SetVector("_FLHullTrack", new Vector4((float)optical.Px, (float)optical.Pz,
                forwardMS * ch + lateralMS * sh, lateralMS * ch - forwardMS * sh));
            w.SetFloat(EnvironmentViewIds.uTime, (float)d.Time);
            w.SetVectorArray(EnvironmentViewIds.uWaveA, _waveA); w.SetVectorArray(EnvironmentViewIds.uWaveB, _waveB);
            w.SetVectorArray(EnvironmentViewIds.uSeaA, _seaA); w.SetVectorArray(EnvironmentViewIds.uSeaB, _seaB);
            var sc = d.SeaCfg;
            var seaCfg0 = new Vector4(sc[0], sc[1], sc[2], sc[3]);
            var seaCfg1 = new Vector4(sc[4], sc[5], sc[6], sc[7]);
            var seaCfg2 = new Vector4(sc[8], sc[9], sc[10], sc[11]);
            w.SetVector(EnvironmentViewIds.uSeaCfg0, seaCfg0);
            w.SetVector(EnvironmentViewIds.uSeaCfg1, seaCfg1);
            w.SetVector(EnvironmentViewIds.uSeaCfg2, seaCfg2);
            SeaHs = seaCfg2.z;
            for (int e = 0; e < SeaField.EnvTerms; e++) { int o = 12 + 4 * e; _seaEnv[e] = new Vector4(sc[o], sc[o + 1], sc[o + 2], sc[o + 3]); }
            w.SetVectorArray(EnvironmentViewIds.uSeaEnv, _seaEnv);
            var ocean = runner.Waves != null ? runner.Waves.Ocean : null;
            if (ocean != null)
            {
                // quality tier hook: the 64² detail cascade on Ultra / High; Medium and Steam Deck keep the procedural ripples
                if (_tier == WaterMeshTier.Auto) _tier = ResolveMeshTier(meshTier);
                var tier = _tier;
                ocean.DetailEnabled = tier == WaterMeshTier.Ultra || tier == WaterMeshTier.High;
                if (_fftUpload == null) _fftUpload = new FftOceanUpload();
            }
            Seg(7);
            _fftUpload?.Update(ocean, d.SeaTime, d.GridOffX, d.GridOffZ, w);
            Seg(8);
            _fx.Push(d, _waveA, _waveB, viewCamera);
            Seg(9);
            _wakeMask?.Render(d, w, w.GetShaderPassEnabled("SRPDefaultUnlit"), !waveOn);   // realistic pass on: the water draws the wake (the ribbon mask only without the wave wake)
            _kelvin?.Render(d, w.GetShaderPassEnabled("SRPDefaultUnlit"));
            Seg(10);
            // Re-apply with this frame's CamUnder: a camera that just dipped under (or surfaced) flips the drawn
            // modes now; only the legacy spray gains inside driver.Update lag that flip by the one frame.
            foamMode = ParticleMode(_particles?.SupportedFoam ?? false, waveOn, d.CamUnder);
            splashMode = ParticleMode(_particles?.SupportedSplash ?? false, waveOn, d.CamUnder);
            ApplyParticleModes(foamMode, splashMode);
            if (foamMode || splashMode)
            {
                // This frame's FFT upload (updated above), so foam sticks to the spectral sea the water
                // draws; null until an FFT ocean exists, which WakeParticleView handles as flat + wake.
                _particles.FftUpload = _fftUpload;
                _particles.Push(d, runner.Waves, viewCamera);
                _particlesWereOn = true;
            }
            else
            {   // Mode off draws nothing (the indirect draws are queued per Push); request the clear now so
                // the pools are zeroed on the next on-frame's Push, before it emits or draws, instead of
                // resuming stale foam after a toggle / wave / HDRP gap.
                if (_particlesWereOn || d.Reset) _particles?.RequestClear();
                _particlesWereOn = false;
            }
            UpdateHullWetness(d);
            int count = 0;
            for (int i = 0; i < d.HullFxCount; i++)
            {
                var hull = d.Hulls[i];
                var e = hull.Entry;
                if (!hull.Wet) continue;
                double length = SimMath.Hypot(hull.Bow.x - hull.Stern.x, hull.Bow.z - hull.Stern.z);
                if (length <= 0.05) continue;
                bool hasRidge = e.Run > 0 && e.Port + e.Starboard > 0;
                if (!hasRidge)
                {
                    // A wet hull still needs a local-field corridor when its analytic ridge is absent.
                    e.Run = 0;
                    e.Beam = System.Math.Max(hull.ShoulderBeam, hull.MidBeam);
                    e.Width = System.Math.Max(0.1, 0.3 * e.Beam);
                    e.Spread = e.Station = 0;
                    e.Port = e.Starboard = 0;
                }
                int j = 3 * count++;
                _bowData[j] = new Vector4((float)hull.Bow.x, (float)hull.Bow.z, (float)hull.Fwd.x, (float)hull.Fwd.z);
                _bowData[j + 1] = new Vector4((float)e.Run, (float)e.Beam, (float)e.Spread, (float)e.Width);
                float ridge = wakeDiagnostics != null ? wakeDiagnostics.attachedRidge : 1f;   // diagnostics: the attached ridge's height only
                _bowData[j + 2] = new Vector4((float)e.Port * ridge, (float)e.Starboard * ridge, (float)hull.Slam, (float)e.Station);
                double wetLength = diag.oldLocalOverlap ? 0 : length;
                _hullSpan[count - 1] = new Vector4((float)wetLength, (float)LocalWideHandover.Handover(wetLength), 0, 0);
            }
            w.SetFloat("_FLBowCount", count);
            if (count > 0) { w.SetVectorArray("_FLBowData", _bowData); w.SetVectorArray("_FLHullSpan", _hullSpan); }
            w.SetVectorArray(EnvironmentViewIds.uMicroA, _microA); w.SetVectorArray(EnvironmentViewIds.uMicroB, _microB);
            w.SetVectorArray(EnvironmentViewIds.uContacts, _contacts);
            w.SetFloat(EnvironmentViewIds.uWindSpeed, (float)d.WindKt); w.SetFloat(EnvironmentViewIds.uRippleTime, (float)d.RippleTime);
            w.SetVector(EnvironmentViewIds.uWindDir, new Vector4((float)d.WindDirX, (float)d.WindDirZ, 0, 0));
            w.SetFloat(EnvironmentViewIds.uCrest, (float)d.Crest); w.SetFloat(EnvironmentViewIds.uBaseVar, (float)d.BaseVar);
            w.SetFloat(EnvironmentViewIds.uFoldRms, (float)d.FoldRms);
            w.SetFloat(EnvironmentViewIds.uNoiseAmp, (float)d.NoiseAmp); w.SetFloat(EnvironmentViewIds.uNoiseVar, (float)d.NoiseVar);
            w.SetVector(EnvironmentViewIds.uDetailAmp, new Vector4((float)d.DetailAmpX, (float)d.DetailAmpY, 0, 0));
            w.SetFloat(EnvironmentViewIds.uWhitecap, (float)d.Whitecap);
            w.SetFloat(EnvironmentViewIds.uCamUnder, d.CamUnder ? 1 : 0);
            Seg(11);
            _under?.Update(viewCamera, w, runner.Waves, d.SeaTime);
            w.SetVector(EnvironmentViewIds.uGridOffset, new Vector4((float)d.GridOffX, (float)d.GridOffZ, 0, 0));
            // The bow sheet and the chine spray ride the same pressure surface as the water.
            void PublishPressure(Material material)
            {
                material.SetFloat("_FLBowCount", count);
                if (count > 0)
                {
                    material.SetVectorArray("_FLBowData", _bowData);
                    material.SetVectorArray("_FLHullSpan", _hullSpan);
                }
                material.SetFloat("_WakeDebug", w.HasFloat("_WakeDebug") ? w.GetFloat("_WakeDebug") : 0f);
                material.SetFloat("_FLUseRealisticPressure", w.GetShaderPassEnabled("SRPDefaultUnlit") ? 1f : 0f);
                if (waveOn || _waterStyle == null || !_waterStyle.wakeField)
                    material.SetFloat(WakeFieldViewIds.uWakeOn, 0);
                else
                {
                    _wake.Publish(material);
                    material.SetFloat("uWakeHeight", _waterStyle.wakeHeight);
                }
            }
            Seg(12);
            if (_sheets != null)
            {
                PublishPressure(_sheets.Material);
                _sheets.Push(d, w, runner.Waves);
            }
            if (_chine != null)
            {
                PublishPressure(_chine.Material);
                _chine.DropletGain = sheetDroplets;
                _chine.Push(d, w, runner.Waves);
            }
            w.SetVector(EnvironmentViewIds.uBoatPos, new Vector4((float)d.BoatPosX, (float)d.BoatPosZ, 0, 0));
            w.SetVector(EnvironmentViewIds.uBoatFwd, new Vector4((float)d.BoatFwdX, (float)d.BoatFwdZ, 0, 0));
            // the sun's shadow on the near water: by day, on 'high', when the light casts (URP's map stands in for three's)
            bool shadows = day && quality == WaterQuality.High && mainLight != null && mainLight.shadows != LightShadows.None;
            w.SetVector(EnvironmentViewIds.uSunShadowP, new Vector4(shadows ? 1 : 0, 0, 0, 0));

            Seg(13);
            _sky.SetFloat(EnvironmentViewIds.uUnder, d.CamUnder ? 1 : 0);
            _sky.SetFloat(EnvironmentViewIds.uTime, (float)d.Time);
            _skyT.position = viewCamera.transform.position;
            if (ExternalSky)
            {   // SkyWeatherController owns the sky, the clouds and the light; HDRP's volumetric fog draws the light shafts
                firewatch?.Suspend();
                _atmR.enabled = false; _skyR.enabled = false;
                _ground?.SetSun(ExternalSunWeb);
                FoilLab.Godrays.Stop();
                return;
            }

            // env.applyAtmMode: atmosphere's dome by day above water, env's own sky otherwise
            // with the Firewatch layer on (the web's default), fw.update hides both by day and its own dome is the sky
            bool fwSky = firewatch != null && firewatch.ApplyFrame(day, quality != WaterQuality.High, noReflectLayer, viewCamera, _water, mainLight);
            bool atmOn = day && !d.CamUnder && !fwSky;
            _atmR.enabled = atmOn; _skyR.enabled = !atmOn && !fwSky;
            if (atmOn)
            {
                // atmosphere.update: the cloud layer scrolls with the camera's xz and drifts with the upper wind (web frame)
                float t = Time.time - _t0;
                var dr = EnvLookData.AtmCloudDrift;
                var off = new Vector4((float)camWeb.x + dr[0] * t, (float)camWeb.z + dr[1] * t, 0, 0);
                _atm.SetVector(EnvironmentViewIds.uCloudOffset, off);
                _atmBake.SetVector(EnvironmentViewIds.uCloudOffset, off);   // shared uniforms in the web build (the bake itself is not redone per frame)
                _atmT.position = viewCamera.transform.position;
            }

            // the light comes from env's moon / sun direction (web frame)
            if (mainLight != null)
            {
                var md = _water.GetVector(EnvironmentViewIds.uMoonDir);
                var dir = SimToUnity.Direction(new V3(md.x, md.y, md.z)).normalized;
                if (dir.sqrMagnitude > 1e-6f) mainLight.transform.rotation = Quaternion.LookRotation(-dir, Vector3.up);
                _ground?.SetSun(new Vector3(md.x, md.y, md.z).normalized);   // app.js points TREE_LIGHT.uTreeSun at the sun
                // app.js: the godrays raymarch the wide shadow cascade toward env.moonDir (FoilLabGodraysFeature draws them)
                Godrays.Frame(day, quality != WaterQuality.High, viewCamera, mainLight, new Vector3(md.x, md.y, md.z), d.BoatPosX, d.BoatPosZ, firewatch, Time.deltaTime);
            }
            else FoilLab.Godrays.Stop();
        }

        void OnGUI()
        {
            if (!showHullFluidBudget || _driver == null || runner == null || runner.Sim == null ||
                Event.current.type != EventType.Repaint) return;
            var d = _driver;
            var h = runner.Sim.HullPressureDiagnostics;
            var sample = _localFluid?.Latest;
            string field = "GPU sample unavailable or pending";
            if (sample.HasValue)
            {
                var b = sample.Value;
                field = $"GPU t={b.SimulationTime:F2}s  |  residual {b.FieldVolumeM3:F4} m³  |  {b.WaveEnergyJoules:F0} J\n" +
                    $"Hull source over {1000*b.IntegratedSeconds:F1} ms  +{b.InjectedVolumeM3:F4}  -{b.RemovedVolumeM3:F4} m³";
            }
            GUI.Box(new Rect(14, 70, 540, 116), field +
                $"\nFlow L/s  in {1000*d.BowIncomingFlow:F2}   film {1000*d.BowFilmFlow:F2}   spray {1000*d.BowDropletFlow:F2}   retained {1000*d.BowRetainedFlow:F2}" +
                $"\nLanding {(d.GpuBowLanding ? "GPU" : "CPU")}  |  bow input {d.BowIncomingPower:F0} W" +
                $"\nPressure {(runner.Sim.ExperimentalHullPressure ? "enabled" : "off")}  |  {h.LoadedSections} sections  |  net {h.NetBoatPowerW:F2} W");
        }

        bool ParticleMode(bool supported, bool waveOn, bool camUnder) =>
            supported && WakeParticleView.Enabled && waveOn && !camUnder;

        // One place owns every mode-coupled gain. Foam alone suppresses the shader's white wake foam. Splash
        // mode is a hybrid, not a replacement: the sheet ribbon stays on at 0.25 under the splash particles,
        // and the legacy CPU spray that would otherwise double the droplets is thinned (whisker 0.15, pierce
        // 0.3, event bursts 0.5). The pools' own gains split them inside WakeParticleView.Push, which steps
        // both supported pools: a gain of 0 emits and draws nothing for that pool.
        void ApplyParticleModes(bool foamMode, bool splashMode)
        {
            Shader.SetGlobalFloat("_WakeParticleMode", foamMode ? 1f : 0f);
            BowSheetView.Gain = splashMode ? 0.25f : 1f;   // hybrid: dimmed ribbon retained, not switched off
            if (_driver != null)
            {
                _driver.BowSprayGain = splashMode ? 0.15 : 1.0;
                _driver.PierceSprayGain = splashMode ? 0.3 : 1.0;
                _driver.EventSprayGain = splashMode ? 0.5 : 1.0;
            }
            if (_particles != null)
            {
                _particles.FoamGain = foamMode ? 1f : 0f;
                _particles.SplashGain = splashMode ? 1f : 0f;
                _particles.BowSheetGain = 1f;   // splash follows the film, not the dimmed ribbon's gain
            }
        }

        void OnDisable()
        {
            _localFluid?.Hide();
            _lastWetTime = double.NaN;
            Shader.SetGlobalVector("_FLWetFrame", Vector4.zero);
            // No mode-coupled state may leak past disable: the next enable (or another view) starts legacy-clean,
            // and the pools clear before their next on-frame rather than resuming where they stopped.
            Shader.SetGlobalFloat("_WakeParticleMode", 0f);
            BowSheetView.Gain = 1f;
            if (_driver != null) { _driver.BowSprayGain = 1.0; _driver.PierceSprayGain = 1.0; _driver.EventSprayGain = 1.0; }
            if (_particles != null) { _particles.FoamGain = 0f; _particles.SplashGain = 0f; _particles.RequestClear(); }
            _particlesWereOn = false;
        }

        void OnDestroy()
        {
            FoilLab.Godrays.Stop();
            _wake?.Dispose();
            _wakeMask?.Dispose();
            _kelvin?.Dispose();
            _fx?.Dispose();
            _localFluid?.Dispose();
            _sheets?.Dispose();
            _chine?.Dispose();
            _particles?.Dispose();
            Shader.SetGlobalFloat("_WakeParticleMode", 0f);
            BowSheetView.Gain = 1f;
            _ground?.Dispose();
            _optics?.Dispose();
            _under?.Dispose();
            if (_shoreTex != null) Destroy(_shoreTex);
            _waveUpload.Dispose();
            _fftUpload?.Dispose();
            if (_shoreFarTex != null) Destroy(_shoreFarTex);
            if (_water != null) Destroy(_water);
            if (_waterMesh != null) Destroy(_waterMesh);
            if (_sky != null) Destroy(_sky);
            if (RenderSettings.skybox == _atmBake) RenderSettings.skybox = null;
            if (_atm != null) Destroy(_atm);
            if (_atmBake != null) Destroy(_atmBake);
        }
    }
    // cached shader property IDs: string-keyed Material.Set* hashes the name on every call
    internal static class EnvironmentViewIds
    {
        public static readonly int FL_ToneMapKind = Shader.PropertyToID("FL_ToneMapKind");
        public static readonly int toneMappingExposure = Shader.PropertyToID("toneMappingExposure");
        public static readonly int uBaseVar = Shader.PropertyToID("uBaseVar");
        public static readonly int uSeaA = Shader.PropertyToID("uSeaA"), uSeaB = Shader.PropertyToID("uSeaB");
        public static readonly int uSeaCfg0 = Shader.PropertyToID("uSeaCfg0"), uSeaCfg1 = Shader.PropertyToID("uSeaCfg1"), uSeaCfg2 = Shader.PropertyToID("uSeaCfg2"), uSeaEnv = Shader.PropertyToID("uSeaEnv");
        public static readonly int uBoatFwd = Shader.PropertyToID("uBoatFwd");
        public static readonly int uBoatPos = Shader.PropertyToID("uBoatPos");
        public static readonly int uCamUnder = Shader.PropertyToID("uCamUnder");
        public static readonly int uCloudOffset = Shader.PropertyToID("uCloudOffset");
        public static readonly int uContacts = Shader.PropertyToID("uContacts");
        public static readonly int uCrest = Shader.PropertyToID("uCrest");
        public static readonly int uFoldRms = Shader.PropertyToID("uFoldRms");
        public static readonly int uDetailAmp = Shader.PropertyToID("uDetailAmp");
        public static readonly int uGridOffset = Shader.PropertyToID("uGridOffset");
        public static readonly int uMicroA = Shader.PropertyToID("uMicroA");
        public static readonly int uMicroB = Shader.PropertyToID("uMicroB");
        public static readonly int uMoonDir = Shader.PropertyToID("uMoonDir");
        public static readonly int uNoiseAmp = Shader.PropertyToID("uNoiseAmp");
        public static readonly int uNoiseVar = Shader.PropertyToID("uNoiseVar");
        public static readonly int uRippleTime = Shader.PropertyToID("uRippleTime");
        public static readonly int uShore = Shader.PropertyToID("uShore");
        public static readonly int uShoreFar = Shader.PropertyToID("uShoreFar");
        public static readonly int uShoreFarOn = Shader.PropertyToID("uShoreFarOn");
        public static readonly int uShoreOn = Shader.PropertyToID("uShoreOn");
        public static readonly int uShoreXf = Shader.PropertyToID("uShoreXf");
        public static readonly int uSunShadowP = Shader.PropertyToID("uSunShadowP");
        public static readonly int uTime = Shader.PropertyToID("uTime");
        public static readonly int uUnder = Shader.PropertyToID("uUnder");
        public static readonly int uWaveA = Shader.PropertyToID("uWaveA");
        public static readonly int uWaveB = Shader.PropertyToID("uWaveB");
        public static readonly int uWhitecap = Shader.PropertyToID("uWhitecap");
        public static readonly int uWindDir = Shader.PropertyToID("uWindDir");
        public static readonly int uWindSpeed = Shader.PropertyToID("uWindSpeed");
    }
}

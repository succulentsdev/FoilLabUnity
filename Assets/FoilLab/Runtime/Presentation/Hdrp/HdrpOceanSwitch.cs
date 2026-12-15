// HdrpOceanSwitch.cs: one key (F12) and one setting flip the ocean between FoilLab's own water (FoilLab/Water + WaterRealistic,
// the default) and HDRP's Water system. Docs/HDRP_WATER_TOGGLE.md.
//  * Physics never changes: the boat rides the C# wave core (SeaField / SpectralOcean) either way. The HDRP side draws those same
//    waves: its material uses Resources/FoilLabSeaWater.shadergraph, HDRP's default Water graph rewired (FoilLabHdrpWaterGraph,
//    Editor) to FoilLabSeaWaterSG.hlsl. EnvironmentView sets the wave uniforms on it each frame (EnvironmentView.OceanTwin).
//  * HDRP mode: an infinite WaterSurface at the origin (HDRP's own waves, ripples, foam and caustics off), a global Volume with
//    Water Rendering on, the main camera's Water frame setting on, and the custom water mesh hidden (its planar mirror skipped).
//    Off: all of it goes and the custom water comes back exactly as it was.
//  * The setting: the Inspector box below, or PlayerPrefs "FoilLab.HdrpOcean" (1 = HDRP), kept between runs. Custom is the default.
//  * If the HDRP asset's Water support is off or the material was never built, the key leaves the custom water on and says why.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
#if FOILLAB_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FoilLab
{
    [DefaultExecutionOrder(1000)]   // after EnvironmentView, so a switch lands on the frame's own uniforms
    [DisallowMultipleComponent]
    public sealed class HdrpOceanSwitch : MonoBehaviour
    {
        public const string PrefKey = "FoilLab.HdrpOcean";
        /// <summary>Resources/FoilLabHdrpOcean.mat, made by FoilLab > HDRP > HDRP Water > Build (runs by itself in the editor).</summary>
        public const string MaterialResource = "FoilLabHdrpOcean";
        /// <summary>Resources/FoilLabSeaWater.shadergraph: used directly when the material above is missing.</summary>
        public const string ShaderResource = "FoilLabSeaWater";

        [Tooltip("On: HDRP's Water system draws the ocean (the same waves the boat rides). Off: FoilLab's own water. F12 flips it; kept between runs.")]
        public bool hdrpWater;
        [Tooltip("HDRP Water Rendering triangle size in pixels (15 = finest HDRP allows).")]
        [Range(15f, 100f)] public float triangleSize = 15f;

        /// <summary>True while HDRP Water draws the ocean.</summary>
        public static bool Active { get; private set; }

        EnvironmentView _env;
        Material _mat;
        GameObject _go;
        WaterSurface _surface;
        Volume _volume;
        VolumeProfile _profile;
        WaterRendering _rendering;
        readonly List<Renderer> _hidden = new List<Renderer>();
        HDAdditionalCameraData _camData;
        bool _camCustom;
        FrameSettings _camFs;
        FrameSettingsOverrideMask _camMask;
        bool _on, _tessellation;
        string _note;
        float _noteUntil;
        static readonly FrameSettingsField[] WaterFields = { FrameSettingsField.Water, FrameSettingsField.Refraction, FrameSettingsField.TransparentObjects };

        void Awake()
        {
            _env = GetComponent<EnvironmentView>();
            hdrpWater = PlayerPrefs.GetInt(PrefKey, 0) == 1;
        }

        void Update()
        {
#if FOILLAB_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null && kb.f12Key.wasPressedThisFrame) Set(!hdrpWater);
#endif
        }

        /// <summary>Pick the ocean renderer (true = HDRP Water) and remember it.</summary>
        public void Set(bool hdrp)
        {
            hdrpWater = hdrp;
            if (!hdrp)
            {
                SaveChoice(false);
                Note("Ocean: FoilLab water");
            }
        }

        void LateUpdate()
        {
            if (!hdrpWater)
            {
                if (_mat != null || _on) TurnOff();
                return;
            }
            if (_env == null || _env.WaterMaterial == null)
            {
                Fail("HDRP water: no FoilLab water in this scene");
                return;
            }
            if (_mat == null && !PrepareMaterial()) return;
            if (!_on)
            {
                if (!_env.HasBoundOceanTwin(_mat)) return;
                TurnOn();
            }
            // HDRP sizes its culling bounds from this: the tallest crest the sea can carry, plus the wake and bow ridge
            _surface.maximumHeightOverride = Mathf.Max(2f, 1.2f * _env.SeaHs + 1.5f);
            _rendering.triangleSize.Override(triangleSize);
            foreach (var r in _hidden) if (r != null && r.enabled) r.enabled = false;   // a look change may re-enable the mesh
        }

        static void SaveChoice(bool hdrp)
        {
            int value = hdrp ? 1 : 0;
            if (PlayerPrefs.GetInt(PrefKey, 0) == value) return;
            PlayerPrefs.SetInt(PrefKey, value);
            PlayerPrefs.Save();
        }

        // The infinite surface uses the low-resolution pass for its distant grid.
        // Metal's indirect water draws use the non-tessellated pass in HDRP.
        static bool HasWaterPasses(Material material, out bool tessellation)
        {
            tessellation = false;
            if (material == null || material.shader == null || !material.shader.isSupported ||
                material.FindPass("LowRes") < 0) return false;
            tessellation = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Metal &&
                           material.FindPass("WaterGBufferTessellation") >= 0;
            return tessellation || material.FindPass("WaterGBuffer") >= 0;
        }

        bool PrepareMaterial()
        {
            var hd = GraphicsSettings.currentRenderPipeline as HDRenderPipelineAsset;
            if (hd == null) return Fail("HDRP water: the project is not on HDRP");
            if (!hd.currentPlatformRenderPipelineSettings.supportWater)
                return Fail("HDRP water: Water is off in the HDRP asset (FoilLab > HDRP > HDRP Water > Build turns it on)");
            var template = Resources.Load<Material>(MaterialResource);
            if (HasWaterPasses(template, out _tessellation))
                _mat = new Material(template);
            else
            {
                var shader = Resources.Load<Shader>(ShaderResource);
                if (shader == null) return Fail("HDRP water: Resources/FoilLabSeaWater.shadergraph is missing (FoilLab > HDRP > HDRP Water > Build)");
                if (!shader.isSupported) return Fail("HDRP water: the FoilLabSeaWater graph has shader errors (see the Console)");
                _mat = new Material(shader);
                if (!HasWaterPasses(_mat, out _tessellation))
                    return Fail("HDRP water: the FoilLabSeaWater graph is missing its water passes");
            }
            _mat.name = "FoilLab HDRP Ocean (runtime)";
            // EnvironmentView binds the current sea on its next LateUpdate before we hide the custom ocean.
            _env.OceanTwin = _mat;
            return true;
        }

        void TurnOn()
        {
            _go = new GameObject("FoilLab HDRP Ocean");
            _go.SetActive(false);
            _go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);   // object space = Unity world: the shader relies on it
            _surface = _go.AddComponent<WaterSurface>();
            _surface.surfaceType = WaterSurfaceType.OceanSeaLake;
            _surface.geometryType = WaterGeometryType.Infinite;
            _surface.tessellation = _tessellation;
            _surface.customMaterial = _mat;
            // HDRP's own simulation off: our displacement and normals replace it in the graph
            _surface.largeWindSpeed = 0f;
            _surface.largeBand0Multiplier = 0f;
            _surface.largeBand1Multiplier = 0f;
            _surface.ripples = false;
            _surface.foam = false;
            _surface.caustics = false;      // HDRP's caustics come from its own (now flat) simulation
            // A long screen-space ray picks up the above-water hull and near-horizon scene at helm height.
            _surface.maxRefractionDistance = 0.15f;
            _surface.underWater = false;    // FoilLab's UnderwaterPass keeps the underwater look
            _surface.scriptInteractions = false;
            _surface.maximumHeightOverride = 4f;

            var vgo = new GameObject("FoilLab HDRP Ocean Volume");
            vgo.transform.SetParent(_go.transform, false);
            _volume = vgo.AddComponent<Volume>();
            _volume.isGlobal = true; _volume.priority = 300f;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "FoilLab HDRP Ocean (runtime)";
            _rendering = _profile.Add<WaterRendering>(false);
            _rendering.enable.Override(true);
            _rendering.triangleSize.Override(triangleSize);
            _volume.profile = _profile;   // `profile`, not `sharedProfile`: see VisualPresets.BuildVolume
            _go.SetActive(true);

            // the custom water: every renderer of EnvironmentView's water material, hidden (mesh and planar mirror)
            _hidden.Clear();
            foreach (var r in _env.GetComponentsInChildren<Renderer>(true))
                if (r.sharedMaterial == _env.WaterMaterial && r.enabled) { r.enabled = false; _hidden.Add(r); }
            _env.HdrpOceanActive = true;

            // the main camera must draw water (it needs refraction and transparents as well)
            var cam = Camera.main;
            _camData = cam != null ? cam.GetComponent<HDAdditionalCameraData>() : null;
            if (_camData != null)
            {
                _camCustom = _camData.customRenderingSettings;
                _camMask = _camData.renderingPathCustomFrameSettingsOverrideMask;
                _camFs = _camData.renderingPathCustomFrameSettings;
                var mask = _camMask; var fs = _camFs;
                foreach (var f in WaterFields) { mask.mask[(uint)f] = true; fs.SetEnabled(f, true); }
                _camData.customRenderingSettings = true;
                _camData.renderingPathCustomFrameSettingsOverrideMask = mask;
                _camData.renderingPathCustomFrameSettings = fs;
            }

            _on = Active = true;
            SaveChoice(true);
            Note("Ocean: HDRP Water (F12 for FoilLab water)");
            Debug.Log("[FoilLab] Ocean: HDRP Water (WaterSurface + FoilLabSeaWater.shadergraph); physics unchanged");
        }

        void TurnOff()
        {
            if (_env != null)
            {
                if (_env.OceanTwin == _mat) _env.OceanTwin = null;
                _env.HdrpOceanActive = false;
            }
            foreach (var r in _hidden) if (r != null) r.enabled = true;
            _hidden.Clear();
            if (_camData != null)
            {
                _camData.renderingPathCustomFrameSettingsOverrideMask = _camMask;
                _camData.renderingPathCustomFrameSettings = _camFs;
                _camData.customRenderingSettings = _camCustom;
                _camData = null;
            }
            if (_go != null) Destroy(_go);
            if (_profile != null) Destroy(_profile);
            if (_mat != null) Destroy(_mat);
            _go = null; _surface = null; _volume = null; _profile = null; _rendering = null; _mat = null;
            if (_on) Debug.Log("[FoilLab] Ocean: FoilLab water");
            _on = Active = false;
        }

        void OnDestroy() => TurnOff();

        bool Fail(string why)
        {
            hdrpWater = false;
            TurnOff();
            Debug.LogWarning("[FoilLab] " + why + "; staying on FoilLab water");
            Note(why);
            return false;
        }

        void Note(string s) { _note = s; _noteUntil = Time.unscaledTime + 4f; }

        void OnGUI()
        {
            if (_note == null || Time.unscaledTime > _noteUntil) return;
            var r = new Rect(12, Screen.height - 40, Mathf.Min(Screen.width - 24, 720), 26);
            GUI.color = new Color(0, 0, 0, 0.55f); GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white; GUI.Label(new Rect(r.x + 8, r.y + 4, r.width - 16, r.height - 6), _note);
        }
    }
}

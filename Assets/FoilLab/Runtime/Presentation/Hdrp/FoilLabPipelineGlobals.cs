// FoilLabPipelineGlobals.cs — under HDRP, the engine no longer hands the FoilLab shaders URP's main light, ambient SH,
// fog constants or the skybox reflection probe. This feeds the globals FoilLabHDRP.hlsl reads, once per frame before
// any camera renders:
//   _FlMainLightDir / _FlMainLightColor  the sun (RenderSettings.sun, else the brightest directional light): direction
//                                         toward it, linear colour × intensity (× its colour temperature, as URP did)
//   _FlSpecCube (+ _HDR)                 RenderSettings.skybox (EnvironmentView's atmosphere bake) rendered into a mipped
//                                         cube by a hidden camera: Unity's skybox reflection probe under URP
//   _FlSH*                               that cube projected to L2 SH (async GPU readback): URP's SampleSH ambient
//   _FlFogParams / _FlFogColor            RenderSettings fog, packed as URP's unity_FogParams / unity_FogColor
// EnvironmentView calls RequestEnvironmentBake() where it used to call DynamicGI.UpdateEnvironment().
// Physical mode: SkyWeatherController sets PhysicalOverride and the sun it drives; the cube bake and the SH are then
// unused (the shaders read HDRP's own sky texture and ambient probe) and the legacy fog is off (HDRP fogs the frame).
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    public static class FoilLabPipelineGlobals
    {
        const int CubeSize = 128, ShMip = 4;   // SH from the 8² mip of each face
        public const int EnvLayer = 31;

        static readonly int SunDir = Shader.PropertyToID("_FlMainLightDir"), SunCol = Shader.PropertyToID("_FlMainLightColor");
        static readonly int FogParams = Shader.PropertyToID("_FlFogParams"), FogColor = Shader.PropertyToID("_FlFogColor");
        static readonly int SpecCube = Shader.PropertyToID("_FlSpecCube"), SpecCubeHdr = Shader.PropertyToID("_FlSpecCube_HDR");
        static readonly int[] ShIds =
        {
            Shader.PropertyToID("_FlSHAr"), Shader.PropertyToID("_FlSHAg"), Shader.PropertyToID("_FlSHAb"),
            Shader.PropertyToID("_FlSHBr"), Shader.PropertyToID("_FlSHBg"), Shader.PropertyToID("_FlSHBb"), Shader.PropertyToID("_FlSHC"),
        };

        static bool _hooked, _bakeRequested, _readbackPending;
        static RenderTexture _cube, _face;
        static Camera _bakeCam;
        static GameObject _skyDome;
        static MeshRenderer _skyRenderer;
        static SphericalHarmonicsL2 _sh;
        static bool _haveSh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            RenderPipelineManager.beginContextRendering += (ctx, cams) => Apply();
            if (Application.isPlaying)
            {   // captures must be submitted outside HDRP's own render loop: a hidden runner does them in LateUpdate
                var go = new GameObject("FoilLab Pipeline Globals") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(go);
                go.AddComponent<FoilLabPipelineRunner>();
            }
            Shader.SetGlobalVector(SpecCubeHdr, new Vector4(1, 1, 0, 0));
            Shader.SetGlobalTexture(SpecCube, BlackCube());
        }

        // ---- physical mode (SkyWeatherController) --------------------------------------------------------------------
        /// <summary>True while HDRP's physically based sky lights the scene: Apply then sends the sun below, not the scene's.</summary>
        public static bool PhysicalOverride;
        /// <summary>Toward the main light (world, w 0), and its colour × surface illuminance / π (lux), not pre-exposed.</summary>
        public static Vector4 OverrideSunDir, OverrideSunColor;
        /// <summary>Volume layers capture cameras (the planar mirror) evaluate: 0 in the legacy look, the sky volume's layers in physical mode.</summary>
        public static int CaptureVolumeMask;
        /// <summary>The main camera's exposure multiplier (1 / (1.2 · 2^EV100)) for capture cameras, which have none of their own; 0 = off.</summary>
        public static float CaptureExposure;
        static readonly int CaptureExposureId = Shader.PropertyToID("_FlCaptureExposure");

        /// <summary>Around a capture's SubmitRenderRequest: the main camera's exposure for the FoilLab shaders, and the sky volume.</summary>
        public static void BeginCapture(HDAdditionalCameraData hd)
        {
            if (hd != null) hd.volumeLayerMask = CaptureVolumeMask;
            Shader.SetGlobalFloat(CaptureExposureId, PhysicalOverride ? CaptureExposure : 0f);
        }
        public static void EndCapture() { Shader.SetGlobalFloat(CaptureExposureId, 0f); }

        /// <summary>Re-render RenderSettings.skybox into the environment cube and re-project the ambient SH (DynamicGI.UpdateEnvironment under URP).</summary>
        public static void RequestEnvironmentBake() { Hook(); _bakeRequested = true; }

        /// <summary>The ambient SH last projected from the environment cube (for tests and HUDs).</summary>
        public static bool TryGetAmbient(out SphericalHarmonicsL2 sh) { sh = _sh; return _haveSh; }

        // ---- menu stages (MenuStage) ------------------------------------------------------------------------------------
        /// <summary>While set (a menu stage's capture), Apply sends this studio light instead of the scene's, and no fog.</summary>
        public static bool StudioOverride;
        public static Vector4 StudioSunDir, StudioSunColor;

        static void Apply()
        {
            if (StudioOverride)
            {
                Shader.SetGlobalVector(SunDir, StudioSunDir);
                Shader.SetGlobalVector(SunCol, StudioSunColor);
                Shader.SetGlobalVector(FogColor, Vector4.zero);
                return;
            }
            if (PhysicalOverride)
            {
                Shader.SetGlobalVector(SunDir, OverrideSunDir);
                Shader.SetGlobalVector(SunCol, OverrideSunColor);
                Shader.SetGlobalVector(FogColor, Vector4.zero);   // mode 0: MixFog passes through
                return;
            }
            ApplySun();
            ApplyFog();
            if (!_haveSh) SetSh(RenderSettings.ambientProbe);
        }

        /// <summary>Outside rendering (LateUpdate, or a test / editor tool): run a pending environment bake.</summary>
        static Camera _aaCam;

        /// <summary>The saved AA choice must reach the main camera even when SkyWeatherController is not driving it (it only applies it from FindCamera).</summary>
        static void EnsureMainCameraAa()
        {
            var c = Camera.main;
            if (c == null || c == _aaCam) return;
            if (!c.TryGetComponent<HDAdditionalCameraData>(out var hd)) return;
            _aaCam = c;
            HdrpCameraSetup.ApplyAntialiasing(hd, HdrpCameraSetup.SavedAa);
        }

        public static void Tick()
        {
            EnsureMainCameraAa();
            if (PhysicalOverride) { _bakeRequested = false; return; }
            if (_bakeRequested && !_baking) { _bakeRequested = false; BakeEnvironment(); }
        }

        static void ApplySun()
        {
            var sun = RenderSettings.sun;
            if (sun == null || !sun.isActiveAndEnabled)
            {
                sun = null; float best = 0;
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional && l.isActiveAndEnabled && l.intensity > best) { best = l.intensity; sun = l; }
            }
            if (sun == null) { Shader.SetGlobalVector(SunCol, Vector4.zero); return; }
            var c = sun.color.linear * sun.intensity;
            if (sun.useColorTemperature && GraphicsSettings.lightsUseColorTemperature) c *= Mathf.CorrelatedColorTemperatureToRGB(sun.colorTemperature);
            var d = -sun.transform.forward;
            Shader.SetGlobalVector(SunDir, new Vector4(d.x, d.y, d.z, 0));
            Shader.SetGlobalVector(SunCol, new Vector4(c.r, c.g, c.b, 1));
        }

        static void ApplyFog()
        {
            float mode = 0; var p = Vector4.zero;
            if (RenderSettings.fog)
            {
                float dens = RenderSettings.fogDensity, start = RenderSettings.fogStartDistance, end = RenderSettings.fogEndDistance;
                float inv = 1f / Mathf.Max(end - start, 1e-4f);
                p = new Vector4(dens / Mathf.Sqrt(Mathf.Log(2f)), dens / Mathf.Log(2f), -inv, end * inv);
                mode = RenderSettings.fogMode == FogMode.Linear ? 1 : RenderSettings.fogMode == FogMode.Exponential ? 2 : 3;
            }
            var fc = RenderSettings.fogColor.linear;
            Shader.SetGlobalVector(FogParams, p);
            Shader.SetGlobalVector(FogColor, new Vector4(fc.r, fc.g, fc.b, mode));
        }

        // ---- environment cube -----------------------------------------------------------------------------------------
        static bool _baking;
        static readonly Vector3[] FaceFwd = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        static readonly Vector3[] FaceUp = { Vector3.down, Vector3.down, Vector3.forward, Vector3.back, Vector3.down, Vector3.down };

        static void BakeEnvironment()
        {
            var sky = RenderSettings.skybox;
            if (sky == null) return;
            EnsureBakeRig();
            _skyRenderer.sharedMaterial = sky;
            _skyDome.SetActive(true);
            _baking = true;
            try
            {
                for (int f = 0; f < 6; f++)
                {
                    // Unity cube faces are left-handed with v down: look along the face axis with the face's up
                    _bakeCam.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(FaceFwd[f], -FaceUp[f]));
                    var req = new RenderPipeline.StandardRequest { destination = _face };
                    if (RenderPipeline.SupportsRenderRequest(_bakeCam, req)) RenderPipeline.SubmitRenderRequest(_bakeCam, req);
                    Graphics.CopyTexture(_face, 0, 0, _cube, f, 0);
                }
                _cube.GenerateMips();
            }
            finally { _baking = false; _skyDome.SetActive(false); }
            Shader.SetGlobalTexture(SpecCube, _cube);
            if (!_readbackPending && SystemInfo.supportsAsyncGPUReadback)
            {
                _readbackPending = true;
                AsyncGPUReadback.Request(_cube, ShMip, 0, CubeSize >> ShMip, 0, CubeSize >> ShMip, 0, 6, UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat, OnReadback);
            }
        }

        static void EnsureBakeRig()
        {
            if (_cube == null)
            {
                _cube = new RenderTexture(CubeSize, CubeSize, 0, RenderTextureFormat.ARGBHalf)
                { dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, name = "FoilLab Environment Cube", hideFlags = HideFlags.HideAndDontSave };
                _cube.Create();
                _face = new RenderTexture(CubeSize, CubeSize, 24, RenderTextureFormat.ARGBHalf) { name = "FoilLab Environment Face", hideFlags = HideFlags.HideAndDontSave };
                _face.Create();
            }
            if (_bakeCam == null)
            {
                var go = new GameObject("FoilLab Environment Camera") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(go);
                _bakeCam = go.AddComponent<Camera>();
                _bakeCam.enabled = false;
                _bakeCam.fieldOfView = 90; _bakeCam.aspect = 1; _bakeCam.nearClipPlane = 0.5f; _bakeCam.farClipPlane = 100f;
                _bakeCam.cullingMask = 1 << EnvLayer;
                _bakeCam.clearFlags = CameraClearFlags.SolidColor; _bakeCam.backgroundColor = Color.black;
                var hd = go.AddComponent<HDAdditionalCameraData>();
                hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
                hd.backgroundColorHDR = Color.black;
                HdrpCameraSetup.StripForCapture(hd);
            }
            if (_skyDome == null)
            {
                _skyDome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _skyDome.name = "FoilLab Environment Dome"; _skyDome.hideFlags = HideFlags.HideAndDontSave;
                Object.DontDestroyOnLoad(_skyDome);
                Object.Destroy(_skyDome.GetComponent<Collider>());
                _skyDome.layer = EnvLayer;
                _skyDome.transform.localScale = Vector3.one * 50f;
                _skyRenderer = _skyDome.GetComponent<MeshRenderer>();
                _skyRenderer.shadowCastingMode = ShadowCastingMode.Off; _skyRenderer.receiveShadows = false;
                _skyDome.SetActive(false);
            }
        }

        static void OnReadback(AsyncGPUReadbackRequest r)
        {
            _readbackPending = false;
            if (r.hasError) return;
            int n = CubeSize >> ShMip;
            var sh = new SphericalHarmonicsL2();
            float texel = 2f / n;
            for (int f = 0; f < 6; f++)
            {
                var data = r.GetData<ushort>(f);
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) * texel - 1f, v = (y + 0.5f) * texel - 1f;
                    var dir = CubeDir(f, u, v);
                    float dw = texel * texel / Mathf.Pow(1f + u * u + v * v, 1.5f);   // solid angle of the texel
                    int i = (y * n + x) * 4;
                    var c = new Color(Mathf.HalfToFloat(data[i]), Mathf.HalfToFloat(data[i + 1]), Mathf.HalfToFloat(data[i + 2]));
                    sh.AddDirectionalLight(dir.normalized, c, dw / Mathf.PI * (17f / 32f));   // SampleSH(n) = irradiance / π, as Unity's ambient probe: AddDirectionalLight's DC term carries 32/17 (a uniform sky of 1 must evaluate to 1, as AddAmbientLight(1) does)
                }
            }
            _sh = sh; _haveSh = true;
            SetSh(sh);
        }

        // Unity / D3D cube face layout: +X, -X, +Y, -Y, +Z, -Z with (u, v) in [-1, 1], v down
        static Vector3 CubeDir(int f, float u, float v)
        {
            switch (f)
            {
                case 0: return new Vector3(1, -v, -u);
                case 1: return new Vector3(-1, -v, u);
                case 2: return new Vector3(u, 1, v);
                case 3: return new Vector3(u, -1, -v);
                case 4: return new Vector3(u, -v, 1);
                default: return new Vector3(-u, -v, -1);
            }
        }

        static void SetSh(SphericalHarmonicsL2 sh)
        {
            for (int c = 0; c < 3; c++)
            {
                Shader.SetGlobalVector(ShIds[c], new Vector4(sh[c, 3], sh[c, 1], sh[c, 2], sh[c, 0] - sh[c, 6]));
                Shader.SetGlobalVector(ShIds[3 + c], new Vector4(sh[c, 4], sh[c, 5], sh[c, 6] * 3f, sh[c, 7]));
            }
            Shader.SetGlobalVector(ShIds[6], new Vector4(sh[0, 8], sh[1, 8], sh[2, 8], 1));
        }

        static Cubemap _black;
        static Texture BlackCube()
        {
            if (_black != null) return _black;
            _black = new Cubemap(4, TextureFormat.RGBAHalf, false) { name = "FoilLab Black Cube", hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[16];
            for (int f = 0; f < 6; f++) _black.SetPixels(px, (CubemapFace)f);
            _black.Apply(false, false);
            return _black;
        }
    }

    sealed class FoilLabPipelineRunner : MonoBehaviour
    {
        void LateUpdate() { FoilLabPipelineGlobals.Tick(); BoatReflectionCube.Tick(); }
    }

    /// <summary>Frame-settings overrides for FoilLab's capture cameras (planar mirror, environment cube): no post, shadows, volumetrics, volumetric clouds or screen-space effects.</summary>
    public static class HdrpCameraSetup
    {
        public static void StripForCapture(HDAdditionalCameraData hd)
        {
            hd.customRenderingSettings = true;
            var mask = hd.renderingPathCustomFrameSettingsOverrideMask;
            var fs = hd.renderingPathCustomFrameSettings;
            foreach (var f in new[]
            {
                FrameSettingsField.Postprocess, FrameSettingsField.ShadowMaps, FrameSettingsField.Volumetrics,
                FrameSettingsField.SSAO, FrameSettingsField.SSR, FrameSettingsField.ContactShadows, FrameSettingsField.MotionVectors,
                FrameSettingsField.CustomPass, FrameSettingsField.AtmosphericScattering, FrameSettingsField.Refraction,
                // the sky volume the mirror borrows (BeginCapture) carries the volumetric clouds, so the planar mirror ray-marched
                // the whole cloud deck a second time every frame. The mirror clears to alpha 0 and the water uses it only where it
                // hit geometry (alpha coverage); the sky and clouds in the water come from HDRP's sky reflection
                FrameSettingsField.VolumetricClouds,
            })
            {
                mask.mask[(uint)f] = true;
                fs.SetEnabled(f, false);
            }
            hd.renderingPathCustomFrameSettingsOverrideMask = mask;
            hd.renderingPathCustomFrameSettings = fs;
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
            hd.volumeLayerMask = 0;
        }

        /// <summary>Re-applies the saved AA and upscaling choices to Camera.main (for callers that cannot reference the HDRP assembly, e.g. the Settings form's bridge).</summary>
        public static void ApplySavedToMainCamera()
        {
            var cam = Camera.main;
            if (cam == null || !cam.TryGetComponent<HDAdditionalCameraData>(out var hd)) return;
            ApplyAntialiasing(hd, SavedAa);
            ApplyUpscaling(hd, SavedUpscale);
        }

        public enum UpscaleMode { Off, Quality, Balanced, Performance }
        const string UpscalePref = "FoilLab.Upscale";
        static readonly float[] UpscalePct = { 100f, 67f, 58f, 50f };
        static float _upscalePct = 100f;
        static bool _scalerSet;

        public static UpscaleMode SavedUpscale
        {
            get => (UpscaleMode)Mathf.Clamp(PlayerPrefs.GetInt(UpscalePref, (int)UpscaleMode.Off), 0, 3);
            set => PlayerPrefs.SetInt(UpscalePref, (int)value);
        }

        /// <summary>Dynamic-resolution upscaling for the main camera: DLSS on NVIDIA, STP elsewhere (asset's upscaler list). The UI Toolkit overlay is composited after the upscaler at native size.</summary>
        public static void ApplyUpscaling(HDAdditionalCameraData hd, UpscaleMode mode)
        {
            if (hd == null) return;
            _upscalePct = UpscalePct[(int)mode];
            if (!_scalerSet)
            {
                DynamicResolutionHandler.SetDynamicResScaler(() => _upscalePct, DynamicResScalePolicyType.ReturnsPercentage);
                _scalerSet = true;
            }
            hd.allowDynamicResolution = mode != UpscaleMode.Off;
            hd.allowDeepLearningSuperSampling = true;
            hd.deepLearningSuperSamplingUseCustomQualitySettings = mode != UpscaleMode.Off;
            // NVIDIA quality levels: 0 MaxPerf, 1 Balanced, 2 MaxQuality
            hd.deepLearningSuperSamplingQuality = mode == UpscaleMode.Quality ? 2u : mode == UpscaleMode.Balanced ? 1u : 0u;
        }

        public enum AaMode { Off, SMAA, TAA }
        const string AaPref = "FoilLab.AA";

        public static AaMode SavedAa
        {
            get => (AaMode)Mathf.Clamp(PlayerPrefs.GetInt(AaPref, (int)AaMode.SMAA), 0, 2);
            set => PlayerPrefs.SetInt(AaPref, (int)value);
        }

        /// <summary>Main-camera AA. TAA needs the camera's motion vectors, so they are forced on in its frame settings.</summary>
        public static void ApplyAntialiasing(HDAdditionalCameraData hd, AaMode mode)
        {
            if (hd == null) return;
            if (mode == AaMode.TAA)
            {
                hd.customRenderingSettings = true;
                var mask = hd.renderingPathCustomFrameSettingsOverrideMask;
                var fs = hd.renderingPathCustomFrameSettings;
                mask.mask[(uint)FrameSettingsField.MotionVectors] = true;
                fs.SetEnabled(FrameSettingsField.MotionVectors, true);
                hd.renderingPathCustomFrameSettingsOverrideMask = mask;
                hd.renderingPathCustomFrameSettings = fs;
                hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
                hd.TAAQuality = HDAdditionalCameraData.TAAQualityLevel.High;
                hd.taaSharpenStrength = 0.4f;
                hd.taaHistorySharpening = 0.35f;
                hd.taaAntiFlicker = 0.5f;
                hd.taaAntiHistoryRinging = true;
            }
            else
                hd.antialiasing = mode == AaMode.SMAA
                    ? HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing
                    : HDAdditionalCameraData.AntialiasingMode.None;
        }
    }
}

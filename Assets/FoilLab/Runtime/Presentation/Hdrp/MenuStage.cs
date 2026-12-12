// MenuStage.cs — an off-screen 3D stage for the menus (the fleet row, the world chart, the lake model): a disabled camera
// that sees only layer 30, rendered by hand into a RenderTexture (HDRP captures go outside its render loop, as the planar
// mirror does) under a fixed studio light, so the menu looks the same at noon and at night. For the capture the FoilLab
// shaders' scene globals (sun, hemisphere fill, ambient SH, tone mapping, physical mode, cloud shadow) are swapped for the
// studio's and put back after it. The stage renders supersampled into a mipped target, so the UI's downscale is smooth
// (HDRP's anti-aliasing is post-processing, which captures don't run).
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    public sealed class MenuStage : System.IDisposable
    {
        /// <summary>The stages' layers (fleet, chart, lake model): each camera sees only its own; scene cameras see none.</summary>
        public const int Layer = 30, ChartLayer = 29, ModelLayer = 28;
        const int AllLayers = (1 << Layer) | (1 << ChartLayer) | (1 << ModelLayer);

        /// <summary>The studio: a key light (direction toward it, linear colour × intensity, URP units = three's / π), the
        /// hemisphere fill, a flat ambient and three's ACES exposure.</summary>
        public struct Studio
        {
            public Vector3 SunDir; public Color Sun, HemiSky, HemiGround, Ambient; public float Exposure;
            /// <summary>three's per-material tone mapping: 0 none (linear out), 1 ACES.</summary>
            public float ToneKind;
            // boatCarousel.js: sun 1.7 (0xfff1dc) from (8, 14, 10), rim 1.1, hemisphere 0.6 (0xbcd2ee / 0x101820), RoomEnvironment,
            // ACES 1.05. One key light here, so it carries a little of the rim, and the flat ambient stands in for the room.
            public static Studio Fleet => new Studio
            {
                SunDir = new Vector3(8, 14, -10).normalized, Sun = new Color(1f, 0.945f, 0.863f) * 0.75f,
                HemiSky = new Color(0.50f, 0.64f, 0.84f) * 0.6f, HemiGround = new Color(0.006f, 0.010f, 0.016f) * 0.6f,
                Ambient = new Color(0.30f, 0.33f, 0.38f), Exposure = 1.05f, ToneKind = 1,
            };
            // worldMap.js's lake model: hemisphere 2.3 (0xbcd3ff / 0x1a2433), sun 3.4 (0xffe2c0) from (-2, 3, 1.5), no tone mapping
            public static Studio Lake => new Studio
            {
                SunDir = new Vector3(-2, 3, -1.5f).normalized, Sun = new Color(1f, 0.886f, 0.753f) * (3.4f / Mathf.PI),
                HemiSky = new Color(0.51f, 0.64f, 1f) * (2.3f / Mathf.PI), HemiGround = new Color(0.010f, 0.018f, 0.033f) * (2.3f / Mathf.PI),
                Ambient = Color.black, Exposure = 1f, ToneKind = 0,
            };
        }

        public readonly Camera Camera;
        public RenderTexture Target { get; private set; }
        public Studio Light = Studio.Fleet;
        readonly RenderPipeline.StandardRequest _renderReq = new RenderPipeline.StandardRequest();
        public float Supersample = 1.5f;
        readonly HDAdditionalCameraData _hd;
        bool _rendering;

        static readonly int SunDirId = Shader.PropertyToID("_FlMainLightDir"), SunColId = Shader.PropertyToID("_FlMainLightColor");
        static readonly int PhysicalId = Shader.PropertyToID("_FlPhysical"), CaptureExposureId = Shader.PropertyToID("_FlCaptureExposure");
        static readonly int ToneKindId = Shader.PropertyToID("FL_ToneMapKind"), ToneExpId = Shader.PropertyToID("toneMappingExposure");
        static readonly int HemiSkyId = Shader.PropertyToID("_FlHemiSky"), HemiGroundId = Shader.PropertyToID("_FlHemiGround");
        static readonly int CloudShadowId = Shader.PropertyToID("_FlCloudShadowParams");
        static readonly int[] ShIds =
        {
            Shader.PropertyToID("_FlSHAr"), Shader.PropertyToID("_FlSHAg"), Shader.PropertyToID("_FlSHAb"),
            Shader.PropertyToID("_FlSHBr"), Shader.PropertyToID("_FlSHBg"), Shader.PropertyToID("_FlSHBb"), Shader.PropertyToID("_FlSHC"),
        };
        static readonly Vector4[] SavedSh = new Vector4[7];

        public readonly int StageLayer;

        public MenuStage(string name, Color background, float fov = 30f, int layer = Layer)
        {
            StageLayer = layer;
            var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            Camera = go.AddComponent<Camera>();
            Camera.enabled = false;
            Camera.cullingMask = 1 << layer;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = background;
            Camera.allowHDR = true; Camera.allowMSAA = false;
            Camera.fieldOfView = fov;
            _hd = go.AddComponent<HDAdditionalCameraData>();
            _hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            _hd.backgroundColorHDR = background;
            HdrpCameraSetup.StripForCapture(_hd);
            var mask = _hd.renderingPathCustomFrameSettingsOverrideMask; var fs = _hd.renderingPathCustomFrameSettings;
            mask.mask[(uint)FrameSettingsField.ExposureControl] = true; fs.SetEnabled(FrameSettingsField.ExposureControl, false);   // exposure 1: the colours are final
            _hd.renderingPathCustomFrameSettingsOverrideMask = mask; _hd.renderingPathCustomFrameSettings = fs;
        }

        /// <summary>Keep the stage's layer out of a scene camera (the main camera; the planar mirror copies its mask).</summary>
        public static void Hide(Camera cam) { if (cam != null) cam.cullingMask &= ~AllLayers; }

        /// <summary>Render the stage at w × h UI pixels (× Supersample). Call from LateUpdate, outside HDRP's render loop.</summary>
        public void Render(int w, int h)
        {
            if (_rendering || w < 4 || h < 4) return;
            int rw = Mathf.Clamp(Mathf.RoundToInt(w * Supersample), 4, 4096), rh = Mathf.Clamp(Mathf.RoundToInt(h * Supersample), 4, 4096);
            if (Target == null || Target.width != rw || Target.height != rh)
            {
                if (Target != null) { Target.Release(); Object.Destroy(Target); }
                Target = new RenderTexture(rw, rh, 24, RenderTextureFormat.ARGBHalf) { name = Camera.name, useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear };
                Target.Create();
            }
            Camera.aspect = (float)rw / rh;
            Camera.targetTexture = Target;
            Hide(Camera.main);

            var s = Light;
            float physical = Shader.GetGlobalFloat(PhysicalId), capExp = Shader.GetGlobalFloat(CaptureExposureId);
            float toneKind = Shader.GetGlobalFloat(ToneKindId), toneExp = Shader.GetGlobalFloat(ToneExpId);
            Vector4 hemiSky = Shader.GetGlobalVector(HemiSkyId), hemiGround = Shader.GetGlobalVector(HemiGroundId), cloud = Shader.GetGlobalVector(CloudShadowId);
            for (int i = 0; i < 7; i++) SavedSh[i] = Shader.GetGlobalVector(ShIds[i]);

            _rendering = true;
            FoilLabPipelineGlobals.StudioOverride = true;
            FoilLabPipelineGlobals.StudioSunDir = new Vector4(s.SunDir.x, s.SunDir.y, s.SunDir.z, 0);
            FoilLabPipelineGlobals.StudioSunColor = new Vector4(s.Sun.r, s.Sun.g, s.Sun.b, 1);
            Shader.SetGlobalFloat(PhysicalId, 0f); Shader.SetGlobalFloat(CaptureExposureId, 0f);
            Shader.SetGlobalFloat(ToneKindId, s.ToneKind); Shader.SetGlobalFloat(ToneExpId, s.Exposure);
            Shader.SetGlobalVector(HemiSkyId, (Vector4)s.HemiSky); Shader.SetGlobalVector(HemiGroundId, (Vector4)s.HemiGround);
            Shader.SetGlobalVector(CloudShadowId, Vector4.zero);
            // flat ambient: only the L0 terms (URP's SH layout keeps them in the w of SHAr / SHAg / SHAb)
            Shader.SetGlobalVector(ShIds[0], new Vector4(0, 0, 0, s.Ambient.r)); Shader.SetGlobalVector(ShIds[1], new Vector4(0, 0, 0, s.Ambient.g));
            Shader.SetGlobalVector(ShIds[2], new Vector4(0, 0, 0, s.Ambient.b));
            for (int i = 3; i < 7; i++) Shader.SetGlobalVector(ShIds[i], Vector4.zero);
            try
            {
                _renderReq.destination = Target;
                if (RenderPipeline.SupportsRenderRequest(Camera, _renderReq)) RenderPipeline.SubmitRenderRequest(Camera, _renderReq);
            }
            finally
            {
                FoilLabPipelineGlobals.StudioOverride = false;
                Shader.SetGlobalFloat(PhysicalId, physical); Shader.SetGlobalFloat(CaptureExposureId, capExp);
                Shader.SetGlobalFloat(ToneKindId, toneKind); Shader.SetGlobalFloat(ToneExpId, toneExp);
                Shader.SetGlobalVector(HemiSkyId, hemiSky); Shader.SetGlobalVector(HemiGroundId, hemiGround); Shader.SetGlobalVector(CloudShadowId, cloud);
                for (int i = 0; i < 7; i++) Shader.SetGlobalVector(ShIds[i], SavedSh[i]);
                _rendering = false;
            }
        }

        /// <summary>Put a GameObject and its children on a stage's layer.</summary>
        public static void SetLayer(GameObject go, int layer = Layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform) SetLayer(t.gameObject, layer);
        }

        public void Dispose()
        {
            if (Target != null) { Target.Release(); Object.Destroy(Target); Target = null; }
            if (Camera != null) Object.Destroy(Camera.gameObject);
        }
    }
}

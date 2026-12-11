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
        public const int Layer = 30;

        /// <summary>The studio: a key light (direction toward it, linear colour × intensity, URP units = three's / π), the
        /// hemisphere fill, a flat ambient and three's ACES exposure.</summary>
        public struct Studio
        {
            public Vector3 SunDir; public Color Sun, HemiSky, HemiGround, Ambient; public float Exposure;
            // boatCarousel.js: sun 1.7 (0xfff1dc) from (8, 14, 10), rim 1.1, hemisphere 0.6 (0xbcd2ee / 0x101820), RoomEnvironment,
            // ACES 1.05. One key light here, so it carries a little of the rim, and the flat ambient stands in for the room.
            public static Studio Fleet => new Studio
            {
                SunDir = new Vector3(8, 14, -10).normalized, Sun = new Color(1f, 0.945f, 0.863f) * 0.75f,
                HemiSky = new Color(0.50f, 0.64f, 0.84f) * 0.6f, HemiGround = new Color(0.006f, 0.010f, 0.016f) * 0.6f,
                Ambient = new Color(0.30f, 0.33f, 0.38f), Exposure = 1.05f,
            };
        }

        public readonly Camera Camera;
        public RenderTexture Target { get; private set; }
        public Studio Light = Studio.Fleet;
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

        public MenuStage(string name, Color background, float fov = 30f)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            Camera = go.AddComponent<Camera>();
            Camera.enabled = false;
            Camera.cullingMask = 1 << Layer;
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
        public static void Hide(Camera cam) { if (cam != null) cam.cullingMask &= ~(1 << Layer); }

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
            Shader.SetGlobalFloat(ToneKindId, 1f); Shader.SetGlobalFloat(ToneExpId, s.Exposure);
            Shader.SetGlobalVector(HemiSkyId, (Vector4)s.HemiSky); Shader.SetGlobalVector(HemiGroundId, (Vector4)s.HemiGround);
            Shader.SetGlobalVector(CloudShadowId, Vector4.zero);
            // flat ambient: only the L0 terms (URP's SH layout keeps them in the w of SHAr / SHAg / SHAb)
            Shader.SetGlobalVector(ShIds[0], new Vector4(0, 0, 0, s.Ambient.r)); Shader.SetGlobalVector(ShIds[1], new Vector4(0, 0, 0, s.Ambient.g));
            Shader.SetGlobalVector(ShIds[2], new Vector4(0, 0, 0, s.Ambient.b));
            for (int i = 3; i < 7; i++) Shader.SetGlobalVector(ShIds[i], Vector4.zero);
            try
            {
                var req = new RenderPipeline.StandardRequest { destination = Target };
                if (RenderPipeline.SupportsRenderRequest(Camera, req)) RenderPipeline.SubmitRenderRequest(Camera, req);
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

        /// <summary>Put a GameObject and its children on the stage's layer.</summary>
        public static void SetLayer(GameObject go)
        {
            go.layer = Layer;
            foreach (Transform t in go.transform) SetLayer(t.gameObject);
        }

        public void Dispose()
        {
            if (Target != null) { Target.Release(); Object.Destroy(Target); Target = null; }
            if (Camera != null) Object.Destroy(Camera.gameObject);
        }
    }
}

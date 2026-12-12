// MenuStage.cs — an off-screen 3D stage for the menus (the fleet row, the world chart, the lake model): a disabled camera
// that sees only layer 30, rendered by hand into a RenderTexture under a fixed studio light (URP: the scene's main light and
// ambient are swapped for the studio's for the capture and put back), so the menu looks the same at noon and at night. For the capture the FoilLab
// shaders' scene globals (hemisphere fill, tone mapping, cloud shadow) are swapped for the studio's and put back after it.
// The stage renders supersampled into a mipped target, so the UI's downscale is smooth.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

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
        public float Supersample = 1.5f;
        bool _rendering;

        static readonly int SunDirId = Shader.PropertyToID("_FlMainLightDir"), SunColId = Shader.PropertyToID("_FlMainLightColor");
        static readonly int ToneKindId = Shader.PropertyToID("FL_ToneMapKind"), ToneExpId = Shader.PropertyToID("toneMappingExposure");
        static readonly int HemiSkyId = Shader.PropertyToID("_FlHemiSky"), HemiGroundId = Shader.PropertyToID("_FlHemiGround");
        static readonly int CloudShadowId = Shader.PropertyToID("_FlCloudShadowParams");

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
            Camera.allowHDR = false; Camera.allowMSAA = false;
            Camera.fieldOfView = fov;
            var ud = go.AddComponent<UniversalAdditionalCameraData>();
            ud.renderShadows = true; ud.renderPostProcessing = false;
            ud.requiresColorOption = CameraOverrideOption.Off; ud.requiresDepthOption = CameraOverrideOption.Off;
            ud.antialiasing = AntialiasingMode.None;
        }

        /// <summary>Keep the stage's layer out of a scene camera (the main camera; the planar mirror copies its mask).</summary>
        public static void Hide(Camera cam) { if (cam != null) cam.cullingMask &= ~AllLayers; }

        /// <summary>Render the stage at w × h UI pixels (× Supersample). Call from LateUpdate.</summary>
        public void Render(int w, int h)
        {
            if (_rendering || w < 4 || h < 4) return;
            int rw = Mathf.Clamp(Mathf.RoundToInt(w * Supersample), 4, 4096), rh = Mathf.Clamp(Mathf.RoundToInt(h * Supersample), 4, 4096);
            if (Target == null || Target.width != rw || Target.height != rh)
            {
                if (Target != null) { Target.Release(); Object.Destroy(Target); }
                Target = new RenderTexture(rw, rh, 24, SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32) { name = Camera.name, useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear };
                Target.Create();
            }
            Camera.aspect = (float)rw / rh;
            Camera.targetTexture = Target;
            Hide(Camera.main);

            var s = Light;
            float toneKind = Shader.GetGlobalFloat(ToneKindId), toneExp = Shader.GetGlobalFloat(ToneExpId);
            Vector4 hemiSky = Shader.GetGlobalVector(HemiSkyId), hemiGround = Shader.GetGlobalVector(HemiGroundId), cloud = Shader.GetGlobalVector(CloudShadowId);

            // the scene's main light and ambient, swapped for the studio's
            var sun = RenderSettings.sun;
            if (sun == null) foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
            Quaternion sunRot = default; Color sunCol = default; float sunInt = 0; bool sunUseTemp = false; LightShadows sunSh = default;
            if (sun != null)
            {
                sunRot = sun.transform.rotation; sunCol = sun.color; sunInt = sun.intensity; sunUseTemp = sun.useColorTemperature; sunSh = sun.shadows;
                sun.transform.rotation = Quaternion.LookRotation(-s.SunDir, Vector3.up);
                sun.useColorTemperature = false;
                float m = Mathf.Max(s.Sun.r, s.Sun.g, s.Sun.b, 1e-4f);
                sun.color = new Color(s.Sun.r / m, s.Sun.g / m, s.Sun.b / m); sun.intensity = m; sun.shadows = LightShadows.None;
            }
            var ambMode = RenderSettings.ambientMode; var ambCol = RenderSettings.ambientLight; bool fog = RenderSettings.fog;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = s.Ambient; RenderSettings.fog = false;

            _rendering = true;
            Shader.SetGlobalFloat(ToneKindId, s.ToneKind); Shader.SetGlobalFloat(ToneExpId, s.Exposure);
            Shader.SetGlobalVector(HemiSkyId, (Vector4)s.HemiSky); Shader.SetGlobalVector(HemiGroundId, (Vector4)s.HemiGround);
            Shader.SetGlobalVector(CloudShadowId, Vector4.zero);
            try { Camera.Render(); }
            finally
            {
                Shader.SetGlobalFloat(ToneKindId, toneKind); Shader.SetGlobalFloat(ToneExpId, toneExp);
                Shader.SetGlobalVector(HemiSkyId, hemiSky); Shader.SetGlobalVector(HemiGroundId, hemiGround); Shader.SetGlobalVector(CloudShadowId, cloud);
                RenderSettings.ambientMode = ambMode; RenderSettings.ambientLight = ambCol; RenderSettings.fog = fog;
                if (sun != null) { sun.transform.rotation = sunRot; sun.color = sunCol; sun.intensity = sunInt; sun.useColorTemperature = sunUseTemp; sun.shadows = sunSh; }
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

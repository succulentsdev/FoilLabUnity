// PlanarAndRefraction.cs — the water's two scene inputs from env.js, for Water.shader's _FL_REFR / _FL_PLANAR:
//   refraction (env.js refraction pre-pass -> uSceneTex / uSceneDepth): FoilLabCustomPasses' opaque colour / depth copies, bound in the
//     shader by name; here uBufSize, uCamNF (swapped to (far, near) on reversed-Z platforms: dwLinZ of a raw reversed
//     depth is then exact) and uRefrOn. 
//   planar reflection (pass 4 "RTX on"): a half-res HDR mirror of the scene across y = 0 with mips, drawn before the main
//     camera by a camera at the mirrored eye looking at the mirrored target with the mirrored up (env.js's construction:
//     a real camera, so no winding flip), its near plane made oblique on y = -0.02 so nothing below the surface is
//     mirrored up, cleared to alpha 0 (coverage), everything on the no-reflect layer (water, skies, foam, spray, the
//     under-water meshes) left out. uPlanarMat = bias · projection (before the oblique change, as env.js) · view · F, so
//     the web-frame water positions project into it. Off when the eye is below 0.02 m, as env.js.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    public sealed class PlanarAndRefraction : System.IDisposable
    {
        // the shader fades the mirror over 3 % at the uv border; a mirror 12 % wider than the view keeps the screen edge clear of that fade (no pale band)
        const float EdgeMargin = 1.12f;
        public const float ReflNear = 0.5f, ReflFar = 60000f;   // LOOK.reflection.near / far
        /// <summary>San Diego: the mirror reaches Point Loma and the mid ring (5-6 km) plus margin; past it the fogged horizon is the sky's (coverage alpha 0).</summary>
        public const float HarborReflFar = 9000f;
        const float MirrorLodScale = 0.6f;
        float _far = ReflFar;
        public static Camera ViewCamera { get; private set; }
        public static bool RefractionActive { get; private set; }

        readonly Camera _main;
        readonly Material _water;
        readonly int _noReflectLayer;
        readonly bool _planar;
        Camera _refl;
        HDAdditionalCameraData _reflData;
        RenderTexture _rt;
        bool _rendering;
        readonly RenderPipeline.StandardRequest _renderReq = new RenderPipeline.StandardRequest();
        // the mirror's own exposure: a far-away local volume only the mirror camera sits in (volumeAnchorOverride) forces Fixed
        // exposure at the sim's metered EV. The main camera now meters with the histogram, and a second histogram on the
        // mirror camera pumped independently (the reflection flickered against the frame it sits in); the water shader rescales
        // the mirror from this fixed exposure to the main camera's live one.
        GameObject _expGo; Exposure _expFixed; VolumeProfile _expProf;
        static readonly int MirrorExposureId = Shader.PropertyToID("_FlMirrorExposure");
        static readonly int MirrorLightsId = Shader.PropertyToID("_FlMirrorLights");
        /// <summary>Night city lights in the mirror (HarborLights.shader): at least this many mirror texels either side across, and above and below.
        /// The height is the streak's length on the water (the shader's own warp and blur add to it): raise for a glassier bay.</summary>
        public static float LightStreakHalfWidth = 1.0f, LightStreakHalfHeight = 9f;

        static readonly Matrix4x4 F = Matrix4x4.Scale(new Vector3(1, 1, -1));
        static readonly Matrix4x4 Bias = Matrix4x4.TRS(new Vector3(0.5f, 0.5f, 0.5f), Quaternion.identity, new Vector3(0.5f, 0.5f, 0.5f));

        public PlanarAndRefraction(Camera main, Material water, bool refraction, bool planar, int noReflectLayer)
        {
            _main = main; _water = water; _planar = planar; _noReflectLayer = noReflectLayer; BoatReflectionCube.ExcludeLayer = noReflectLayer;
            if (refraction) { water.EnableKeyword("_FL_REFR"); water.SetFloat(PlanarAndRefractionIds.uRefrOn, 1); }
            else { water.DisableKeyword("_FL_REFR"); water.SetFloat(PlanarAndRefractionIds.uRefrOn, 0); }
            ViewCamera = _main;
            RefractionActive = refraction;
            if (planar)
            {
                var go = new GameObject("FoilLab Planar Reflection Camera") { hideFlags = HideFlags.HideAndDontSave };
                _refl = go.AddComponent<Camera>();
                _refl.enabled = false;
                _refl.clearFlags = CameraClearFlags.SolidColor;
                _refl.backgroundColor = new Color(0, 0, 0, 0);
                _refl.allowHDR = true; _refl.allowMSAA = false;
                var data = go.AddComponent<HDAdditionalCameraData>();
                data.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
                data.backgroundColorHDR = new Color(0, 0, 0, 0);   // alpha 0 = coverage
                HdrpCameraSetup.StripForCapture(data);              // env.js: no shadow redraw, no post for the mirror
                // LODGroup props shrink out of the mirror sooner (a 0.6 % screen-height prop becomes ~1 %): sub-pixel reflections only
                var lmask = data.renderingPathCustomFrameSettingsOverrideMask; var lfs = data.renderingPathCustomFrameSettings;
                lmask.mask[(uint)FrameSettingsField.LODBiasMode] = true; lmask.mask[(uint)FrameSettingsField.LODBias] = true;
                lfs.lodBiasMode = LODBiasMode.ScaleQualitySettings; lfs.lodBias = MirrorLodScale;
                data.renderingPathCustomFrameSettingsOverrideMask = lmask; data.renderingPathCustomFrameSettings = lfs;
                _reflData = data;
                _far = FoilLabLaunch.Lake == "sandiego" ? HarborReflFar : ReflFar;
                water.EnableKeyword("_FL_PLANAR");
            }
            else { water.DisableKeyword("_FL_PLANAR"); water.SetFloat(PlanarAndRefractionIds.uPlanarOn, 0); }
        }

        /// <summary>Per frame, after the camera moved: the refraction inputs.</summary>
        public void Update()
        {
            if (_main == null) return;
            ViewCamera = _main;
            RefractionActive = _water != null && _water.IsKeywordEnabled("_FL_REFR");
            _water.SetVector(PlanarAndRefractionIds.uBufSize, new Vector4(_main.pixelWidth, _main.pixelHeight, 0, 0));
            float n = _main.nearClipPlane, f = _main.farClipPlane;
            _water.SetVector(PlanarAndRefractionIds.uCamNF, SystemInfo.usesReversedZBuffer ? new Vector4(f, n, 0, 0) : new Vector4(n, f, 0, 0));
            if (_refl != null) RenderMirror(_main);   // HDRP: captures are submitted outside its render loop, after the camera moved
        }

        void RenderMirror(Camera cam)
        {
            if (_rendering) return;
            var eye = cam.transform.position;
            // the chop / helm cams ride the wave surface a few cm up, so eye.y dips below 0.02 in every trough; switching the mirror off
            // there made the reflection blink several times a second. Clamp the mirrored eye instead; give up only when really under.
            if (eye.y < -1f) { _water.SetFloat(PlanarAndRefractionIds.uPlanarOn, 0); return; }
            eye.y = Mathf.Max(eye.y, 0.05f);
            // no water on screen: every view ray (down to the frame's corners, so a rolled camera is covered) points above the horizon
            float halfDiag = Mathf.Atan(Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * Mathf.Sqrt(1f + cam.aspect * cam.aspect)) * Mathf.Rad2Deg;
            if (Mathf.Asin(Mathf.Clamp(cam.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg - halfDiag > 1f) { _water.SetFloat(PlanarAndRefractionIds.uPlanarOn, 0); return; }

            int w = Mathf.Max(1, Mathf.RoundToInt(cam.pixelWidth * 0.75f)), h = Mathf.Max(1, Mathf.RoundToInt(cam.pixelHeight * 0.75f));   // 3/4 res (was 1/2): the mirror's edges alias less
            if (_rt == null || _rt.width != w || _rt.height != h)
            {
                if (_rt != null) { _rt.Release(); Object.Destroy(_rt); }
                _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf) { name = "FoilLab Planar", useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
                _rt.Create();
            }
            // env.js: mirror the eye, the look target and the up vector in y = 0 (Unity's frame keeps y)
            var fwd = cam.transform.forward; var up = cam.transform.up;
            var target = eye + fwd;
            var reye = new Vector3(eye.x, -eye.y, eye.z);
            var rtarget = new Vector3(target.x, -target.y, target.z);
            var rup = new Vector3(up.x, -up.y, up.z);
            _refl.transform.SetPositionAndRotation(reye, Quaternion.LookRotation(rtarget - reye, rup));
            _refl.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * EdgeMargin) * Mathf.Rad2Deg; _refl.aspect = cam.aspect;   // uPlanarMat uses this projection, so the mirror just covers more
            _refl.nearClipPlane = ReflNear; _refl.farClipPlane = _far;
            _refl.cullingMask = cam.cullingMask & ~(1 << _noReflectLayer);
            _refl.ResetProjectionMatrix();
            var proj = _refl.projectionMatrix;   // GL convention; Unity flips for the target itself, sampling stays consistent
            var view = _refl.worldToCameraMatrix;
            _water.SetMatrix(PlanarAndRefractionIds.uPlanarMat, Bias * proj * view * F);   // web-frame water position -> mirror uv

            // oblique near plane = the water plane (y = -0.02, normal up), in the mirror camera's space
            var plane = view.inverse.transpose * new Vector4(0, 1, 0, 0.02f);
            _refl.projectionMatrix = _refl.CalculateObliqueMatrix(plane);
            _refl.targetTexture = _rt;
            FixMirrorExposure();

            _rendering = true;
            FoilLabPipelineGlobals.BeginCapture(_reflData);   // physical mode: the main camera's exposure and the sky volume
            // city lights as streaks (HarborLights.shader): set only for the mirror, which renders inside SubmitRenderRequest, cleared before the main camera
            float texPerM = 2f * Mathf.Tan(_refl.fieldOfView * 0.5f * Mathf.Deg2Rad) / h;
            Shader.SetGlobalVector(MirrorLightsId, new Vector4(1f, texPerM, LightStreakHalfWidth, LightStreakHalfHeight));
            try
            {
                _renderReq.destination = _rt;
                if (RenderPipeline.SupportsRenderRequest(_refl, _renderReq)) RenderPipeline.SubmitRenderRequest(_refl, _renderReq);
            }
            finally { _rendering = false; FoilLabPipelineGlobals.EndCapture(); Shader.SetGlobalVector(MirrorLightsId, Vector4.zero); }
            _water.SetTexture(PlanarAndRefractionIds.uPlanarTex, _rt);
            _water.SetFloat(PlanarAndRefractionIds.uPlanarOn, 1);
        }

        void FixMirrorExposure()
        {
            float ce = FoilLabPipelineGlobals.CaptureExposure;
            int mask = FoilLabPipelineGlobals.CaptureVolumeMask;
            if (!FoilLabPipelineGlobals.PhysicalOverride || ce <= 0f || mask == 0)
            { Shader.SetGlobalFloat(MirrorExposureId, 0f); if (_expGo != null) _expGo.SetActive(false); return; }
            if (_expGo == null)
            {
                _expGo = new GameObject("FoilLab Mirror Exposure") { hideFlags = HideFlags.HideAndDontSave };
                _expGo.transform.position = new Vector3(0f, -90000f, 0f);
                var box = _expGo.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = Vector3.one * 100f;
                var vol = _expGo.AddComponent<Volume>(); vol.isGlobal = false; vol.priority = 1000f; vol.weight = 1f; vol.blendDistance = 0f;
                var prof = ScriptableObject.CreateInstance<VolumeProfile>(); prof.hideFlags = HideFlags.HideAndDontSave;
                _expProf = prof;
                _expFixed = prof.Add<Exposure>(true);
                _expFixed.mode.Override(ExposureMode.Fixed);
                vol.sharedProfile = prof;
                var anchor = new GameObject("anchor") { hideFlags = HideFlags.HideAndDontSave };
                anchor.transform.SetParent(_expGo.transform, false);
                _reflData.volumeAnchorOverride = anchor.transform;
            }
            _expGo.SetActive(true);
            int layer = 0; while (layer < 31 && (mask & (1 << layer)) == 0) layer++;
            _expGo.layer = layer;
            // CaptureExposure = 1 / (1.2 · 2^EV): the fixed EV the metered exposure used, which is what the mirror renders at
            _expFixed.fixedExposure.Override(-Mathf.Log(ce * 1.2f, 2f));
            Shader.SetGlobalFloat(MirrorExposureId, ce);
        }

        public void Dispose()
        {
            if (ViewCamera == _main) { ViewCamera = null; RefractionActive = false; }
            if (_refl != null) Object.Destroy(_refl.gameObject);
            if (_expGo != null) Object.Destroy(_expGo);
            if (_expProf != null) Object.Destroy(_expProf);
            if (_rt != null) { _rt.Release(); Object.Destroy(_rt); _rt = null; }
        }
    }
    // cached shader property IDs: string-keyed Material.Set* hashes the name on every call
    internal static class PlanarAndRefractionIds
    {
        public static readonly int uBufSize = Shader.PropertyToID("uBufSize");
        public static readonly int uCamNF = Shader.PropertyToID("uCamNF");
        public static readonly int uPlanarMat = Shader.PropertyToID("uPlanarMat");
        public static readonly int uPlanarOn = Shader.PropertyToID("uPlanarOn");
        public static readonly int uPlanarTex = Shader.PropertyToID("uPlanarTex");
        public static readonly int uRefrOn = Shader.PropertyToID("uRefrOn");
    }
}

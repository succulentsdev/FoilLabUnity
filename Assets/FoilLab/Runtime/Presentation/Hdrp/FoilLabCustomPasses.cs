// FoilLabCustomPasses.cs — the URP renderer features of the URP build, as HDRP custom passes:
//   SceneCopyPass   (BeforeTransparent): the opaque colour and depth into _FlSceneColor / _FlSceneDepth, the inputs the
//                   water's refraction and the godrays read (URP's Opaque Texture and Depth Texture).
//   WaterDepthPass  (BeforeTransparent, right after the copy): the water's depth and motion vectors into the camera buffers, so
//                   its nearer layer alone is shaded, and TAA / DLSS / DoF / motion blur see the water, not the seabed behind it.
//   SailWindowPass  (BeforePostProcess, first): the clear sail windows (SailWindows) show the scene behind them softened and warped.
//   GodraysPass     (BeforePostProcess): godrays.js — 1/4-res raymarch, bilateral blur, depth-aware composite.
//   TripPass        (BeforePostProcess, after the godrays): the Dreaming River trip effect with its half-res echo.
//   GradePass       (AfterPostProcess): the Firewatch grade (URP's Full Screen Pass feature with FwGrade).
// FoilLabCustomPasses.Install() builds one hidden global CustomPassVolume per injection point the first time a scene loads,
// so no scene or asset has to carry them. Every intermediate texture is a fixed-size (non-scaled) RTHandle, so the
// shaders keep sampling with plain 0..1 screen uvs, as they did under URP.
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    /// <summary>The Dreaming River trip pass's inputs (FantasyMapView sets them while a voyage is crossing a seam).</summary>
    public static class FantasyTrip
    {
        public static bool Active; public static Camera ViewCamera; public static float Amount, Time; public static Color ShadowTint = Color.white, HighTint = Color.white;
    }

    public static class FoilLabCustomPasses
    {
        static GameObject _root;
        const string RootName = "FoilLab Custom Passes";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void Install()
        {
            if (_root != null) return;
            // a root from an earlier play session or domain reload outlives the static (HideAndDontSave): a second set of passes would copy
            // the scene depth after the first set's water prepass wrote into it, and the water reads itself as 5 cm deep (shore foam everywhere)
            foreach (var old in Resources.FindObjectsOfTypeAll<CustomPassVolume>())
                if (old != null && old.gameObject.name == RootName) { if (Application.isPlaying) Object.Destroy(old.gameObject); else Object.DestroyImmediate(old.gameObject); }
            _root = new GameObject(RootName) { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(_root);
            Add(CustomPassInjectionPoint.BeforeTransparent, new SceneCopyPass { name = "FoilLab Scene Copy" }, new WaterDepthPass { name = "FoilLab Water Depth" });   // after the copy: refraction must not see the water's own depth
            Add(CustomPassInjectionPoint.BeforePostProcess, new SailWindowPass { name = "FoilLab Sail Window" }, new GodraysPass { name = "FoilLab Godrays" }, new TripPass { name = "FoilLab Trip" }, new LensDropletsPass { name = "FoilLab Lens Droplets" });
            Add(CustomPassInjectionPoint.AfterPostProcess, new GradePass { name = "FoilLab Grade" });
        }

        static void Add(CustomPassInjectionPoint point, params CustomPass[] passes)
        {
            var v = _root.AddComponent<CustomPassVolume>();
            v.isGlobal = true; v.injectionPoint = point; v.priority = 100;
            foreach (var p in passes) v.customPasses.Add(p);
        }

        /// <summary>A game camera the effects apply to: not the scene view, previews or the planar-reflection / environment cameras (which render into textures).</summary>
        internal static bool IsViewCamera(Camera c) => c != null && c.cameraType == CameraType.Game && c.targetTexture == null;

        internal static bool NeedSceneCopy => PlanarAndRefraction.RefractionActive || Godrays.Active || UnderwaterPass.AnyActive;

        internal static bool IsSceneCopyCamera(Camera c)
        {
            if (c == null || c.cameraType == CameraType.Preview || c.cameraType == CameraType.Reflection) return false;
            // The editor screenshot tool's temporary cameras (named "__MCP_...") draw into a render texture from their own viewpoint. Without a copy
            // of their own the water refracted the main camera's last copy: a pale, screen-fixed outline of the boat hanging in every capture.
            if (c.cameraType == CameraType.Game && c.name.StartsWith("__MCP_", System.StringComparison.Ordinal)) return true;
            // a render-texture camera gets no copy (probes, the planar mirror), except the main camera drawn into one (ShotTool's
            // captures): without the copy the water reads no scene depth, its thickness is 0 and it draws fully transparent
            if (c.targetTexture != null && !c.CompareTag("MainCamera")) return false;
            if (c.cameraType == CameraType.SceneView) return true;
            if (c.cameraType == CameraType.Game) return c == PlanarAndRefraction.ViewCamera || c == Godrays.ViewCamera || c.CompareTag("MainCamera");
            return false;
        }

        /// <summary>xr: HDRP's TEXTURE2D_X layout (a texture array) for textures read with the _X macros; false for plain 2D
        /// textures that the FoilLab shaders declare as TEXTURE2D (binding an array there reads zeros on D3D12 / Vulkan).</summary>
        internal static RTHandle Fixed(RTHandle rt, int w, int h, GraphicsFormat fmt, FilterMode filter, string name, bool xr = true)
        {
            var dim = xr ? TextureXR.dimension : TextureDimension.Tex2D;
            if (rt != null && rt.rt != null && rt.rt.width == w && rt.rt.height == h && rt.rt.graphicsFormat == fmt && rt.rt.dimension == dim) return rt;
            rt?.Release();
            return RTHandles.Alloc(w, h, slices: xr ? TextureXR.slices : 1, dimension: dim, colorFormat: fmt, filterMode: filter, wrapMode: TextureWrapMode.Clamp, name: name);
        }

        internal static Material Mat(string shader) { var s = Shader.Find(shader); return s != null ? CoreUtils.CreateEngineMaterial(s) : null; }
        internal static readonly Vector4 Identity = new Vector4(1, 1, 0, 0);
    }

    [System.Serializable] sealed class SceneCopyPass : CustomPass
    {
        static readonly int ColorId = Shader.PropertyToID("_FlSceneColor"), DepthId = Shader.PropertyToID("_FlSceneDepth"), SrcId = Shader.PropertyToID("_FlDepthSrc");
        sealed class Targets
        {
            public Camera Cam;
            public RTHandle Color, Depth;
            public void Release() { Color?.Release(); Depth?.Release(); Color = Depth = null; }
        }
        Material _copyDepth;
        readonly System.Collections.Generic.Dictionary<int, Targets> _targets = new System.Collections.Generic.Dictionary<int, Targets>();
        readonly System.Collections.Generic.List<int> _deadKeys = new System.Collections.Generic.List<int>();
        int _pruneCountdown;

        protected override void Setup(ScriptableRenderContext ctx, CommandBuffer cmd) => _copyDepth = FoilLabCustomPasses.Mat("Hidden/FoilLab/CopyDepth");

        protected override void Execute(CustomPassContext ctx)
        {
            var cam = ctx.hdCamera.camera;
            if (_copyDepth == null || !FoilLabCustomPasses.NeedSceneCopy || !FoilLabCustomPasses.IsSceneCopyCamera(cam)) return;
            int id = cam.GetInstanceID();
            if (!_targets.TryGetValue(id, out var t))
            {
                t = new Targets { Cam = cam };
                _targets[id] = t;
            }
            else if (t.Cam == null) t.Cam = cam;
            int w = ctx.hdCamera.actualWidth, h = ctx.hdCamera.actualHeight;
            t.Color = FoilLabCustomPasses.Fixed(t.Color, w, h, GraphicsFormat.B10G11R11_UFloatPack32, FilterMode.Bilinear, "FoilLab Scene Color", xr: false);
            t.Depth = FoilLabCustomPasses.Fixed(t.Depth, w, h, GraphicsFormat.R32_SFloat, FilterMode.Point, "FoilLab Scene Depth", xr: false);
            Blitter.BlitCameraTexture(ctx.cmd, ctx.cameraColorBuffer, t.Color);
            ctx.cmd.SetGlobalTexture(SrcId, ctx.cameraDepthBuffer);
            CoreUtils.SetRenderTarget(ctx.cmd, t.Depth, ClearFlag.None);
            Blitter.BlitTexture(ctx.cmd, FoilLabCustomPasses.Identity, _copyDepth, 0);
            ctx.cmd.SetGlobalTexture(ColorId, t.Color);
            ctx.cmd.SetGlobalTexture(DepthId, t.Depth);
            if (++_pruneCountdown >= 120) { _pruneCountdown = 0; PruneDeadTargets(); }
        }

        void PruneDeadTargets()
        {
            if (_targets.Count == 0) return;
            _deadKeys.Clear();
            foreach (var kv in _targets) if (kv.Value.Cam == null) _deadKeys.Add(kv.Key);
            for (int i = 0; i < _deadKeys.Count; i++)
            {
                int key = _deadKeys[i];
                if (_targets.TryGetValue(key, out var t)) { t.Release(); _targets.Remove(key); }
            }
        }

        protected override void Cleanup()
        {
            CoreUtils.Destroy(_copyDepth);
            foreach (var kv in _targets) kv.Value.Release();
            _targets.Clear();
        }
    }

    /// <summary>Kill switch for the water's depth + motion-vector prepass (FoilLabWaterPrepass in WaterRealistic). Off = the old water: no depth, no motion
    /// vectors. Default on; off with env FOILLAB_WATER_DEPTH=0, or PlayerPrefs "FoilLab.WaterDepth" = 0, or by setting Enabled.</summary>
    public static class FoilLabWaterDepth
    {
        const string Pref = "FoilLab.WaterDepth";
        static int _on = -1;
        public static bool Enabled
        {
            get
            {
                if (_on < 0) _on = System.Environment.GetEnvironmentVariable("FOILLAB_WATER_DEPTH") == "0" || PlayerPrefs.GetInt(Pref, 1) == 0 ? 0 : 1;
                return _on == 1;
            }
            set { _on = value ? 1 : 0; PlayerPrefs.SetInt(Pref, _on); }
        }
    }

    [System.Serializable] sealed class WaterDepthPass : CustomPass
    {
        static ShaderTagId[] _tags;   // built lazily: new ShaderTagId calls Shader.TagToID, which is illegal while the type loads during serialization

        protected override void Execute(CustomPassContext ctx)
        {
            var hd = ctx.hdCamera;
            // MSAA: the motion-vector target handed to custom passes is the resolved one, a different sample count from the depth
            if (!FoilLabWaterDepth.Enabled || hd.msaaEnabled || !FoilLabCustomPasses.IsSceneCopyCamera(hd.camera)) return;
            var depth = ctx.cameraDepthBuffer; var mv = ctx.cameraMotionVectorsBuffer;
            if (depth == null || mv == null || mv.rt == null) return;   // frame settings without motion vectors: leave the water as it was
            CoreUtils.SetRenderTarget(ctx.cmd, mv, depth);
            CustomPassUtils.DrawRenderers(ctx, _tags ??= new[] { new ShaderTagId("FoilLabWaterPrepass") }, ~0);
        }
    }

    /// <summary>The clear vinyl windows sewn into the sails (ClassSailCloth, ClassJib register their panes). Tuning lives here.</summary>
    public static class SailWindows
    {
        static readonly System.Collections.Generic.List<Renderer> _panes = new System.Collections.Generic.List<Renderer>();
        /// <summary>Blur radius and warp, in screen-height fractions; haze 0..1 (contrast lost to the milky vinyl).</summary>
        public static float Blur = 0.0016f, Warp = 0.0009f, Haze = 0.12f;
        public static void Add(Renderer r) { if (r != null && !_panes.Contains(r)) _panes.Add(r); }
        public static void Remove(Renderer r) => _panes.Remove(r);
        /// <summary>A pane is on screen somewhere (any camera): only then does the pass copy the frame.</summary>
        internal static bool AnyVisible
        {
            get
            {
                for (int i = _panes.Count - 1; i >= 0; i--)
                {
                    var r = _panes[i];
                    if (r == null) { _panes.RemoveAt(i); continue; }
                    if (r.enabled && r.isVisible && r.gameObject.activeInHierarchy) return true;
                }
                return false;
            }
        }
    }

    [System.Serializable] sealed class SailWindowPass : CustomPass
    {
        static ShaderTagId[] _tags;
        static readonly int SrcId = Shader.PropertyToID("_FlWindowSrc"), ParamsId = Shader.PropertyToID("_FlWindowParams");
        RTHandle _half;

        protected override void Execute(CustomPassContext ctx)
        {
            var hd = ctx.hdCamera; var cam = hd.camera;
            // MSAA: the depth here is multisampled and the colour resolved; the panes then keep only their transparent sheen
            if (cam == null || cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection || hd.msaaEnabled || !SailWindows.AnyVisible) return;
            int w = Mathf.Max(1, hd.actualWidth / 2), h = Mathf.Max(1, hd.actualHeight / 2);
            _half = FoilLabCustomPasses.Fixed(_half, w, h, GraphicsFormat.B10G11R11_UFloatPack32, FilterMode.Bilinear, "FoilLab Sail Window", xr: false);
            var cmd = ctx.cmd;
            Blitter.BlitCameraTexture(cmd, ctx.cameraColorBuffer, _half);
            cmd.SetGlobalTexture(SrcId, _half);
            cmd.SetGlobalVector(ParamsId, new Vector4(SailWindows.Blur, SailWindows.Warp, Mathf.Clamp01(SailWindows.Haze), 0f));
            CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer, ctx.cameraDepthBuffer);
            CustomPassUtils.DrawRenderers(ctx, _tags ??= new[] { new ShaderTagId("FoilLabSailWindow") }, ~0, RenderQueueType.AllTransparent, sorting: SortingCriteria.CommonTransparent);
        }

        protected override void Cleanup() { _half?.Release(); _half = null; }
    }

    [System.Serializable] sealed class GodraysPass : CustomPass
    {
        static readonly int LowRes = Shader.PropertyToID("_GrLowRes"), GrTex = Shader.PropertyToID("_GrTex");
        Material _m; RTHandle _illum, _blur, _copy;

        protected override void Setup(ScriptableRenderContext ctx, CommandBuffer cmd) => _m = FoilLabCustomPasses.Mat("Hidden/FoilLab/Godrays");

        protected override void Execute(CustomPassContext ctx)
        {
            if (_m == null || !Godrays.Active || ctx.hdCamera.camera != Godrays.ViewCamera) return;
            int w = ctx.hdCamera.actualWidth, h = ctx.hdCamera.actualHeight;
            int lw = Mathf.Max(1, Mathf.CeilToInt(w * Godrays.ResolutionScale)), lh = Mathf.Max(1, Mathf.CeilToInt(h * Godrays.ResolutionScale));
            _illum = FoilLabCustomPasses.Fixed(_illum, lw, lh, GraphicsFormat.R16G16B16A16_SFloat, FilterMode.Point, "godrays.illum");
            _blur = FoilLabCustomPasses.Fixed(_blur, lw, lh, GraphicsFormat.R16G16B16A16_SFloat, FilterMode.Point, "godrays.blur");
            _copy = FoilLabCustomPasses.Fixed(_copy, w, h, GraphicsFormat.R16G16B16A16_SFloat, FilterMode.Bilinear, "godrays.scene");
            var cmd = ctx.cmd;
            _m.SetVector(LowRes, new Vector4(lw, lh, w, h));
            CoreUtils.SetRenderTarget(cmd, _illum, ClearFlag.None);
            Blitter.BlitTexture(cmd, FoilLabCustomPasses.Identity, _m, 0);                 // 1: raymarch
            Blitter.BlitCameraTexture(cmd, _illum, _blur, _m, 1);                         // 2: bilateral blur
            Blitter.BlitCameraTexture(cmd, ctx.cameraColorBuffer, _copy);                 // 3: composite over the scene
            _m.SetTexture(GrTex, _blur);
            Blitter.BlitCameraTexture(cmd, _copy, ctx.cameraColorBuffer, _m, 2);
        }

        protected override void Cleanup() { CoreUtils.Destroy(_m); _illum?.Release(); _blur?.Release(); _copy?.Release(); }
    }

    [System.Serializable] sealed class TripPass : CustomPass
    {
        static readonly int Amt = Shader.PropertyToID("_TripAmt"), Tm = Shader.PropertyToID("_TripTime"), Sh = Shader.PropertyToID("_TripShadow"), Hi = Shader.PropertyToID("_TripHigh"), Res = Shader.PropertyToID("_TripRes"), PrevId = Shader.PropertyToID("_TripPrev");
        Material _m; RTHandle _prev, _copy, _out;

        protected override void Setup(ScriptableRenderContext ctx, CommandBuffer cmd) => _m = FoilLabCustomPasses.Mat("Hidden/FoilLab/Trip");

        protected override void Execute(CustomPassContext ctx)
        {
            if (_m == null || !FantasyTrip.Active || ctx.hdCamera.camera != FantasyTrip.ViewCamera) return;
            int w = ctx.hdCamera.actualWidth, h = ctx.hdCamera.actualHeight;
            _prev = FoilLabCustomPasses.Fixed(_prev, Mathf.Max(2, w / 2), Mathf.Max(2, h / 2), GraphicsFormat.R16G16B16A16_SFloat, FilterMode.Bilinear, "trip.echo");
            _copy = FoilLabCustomPasses.Fixed(_copy, w, h, GraphicsFormat.R16G16B16A16_SFloat, FilterMode.Bilinear, "trip.scene");
            _out = FoilLabCustomPasses.Fixed(_out, w, h, GraphicsFormat.R16G16B16A16_SFloat, FilterMode.Bilinear, "trip.composite");
            _m.SetFloat(Amt, FantasyTrip.Amount); _m.SetFloat(Tm, FantasyTrip.Time);
            _m.SetVector(Sh, (Vector4)FantasyTrip.ShadowTint); _m.SetVector(Hi, (Vector4)FantasyTrip.HighTint);
            _m.SetVector(Res, new Vector4(w, h, 0, 0));
            _m.SetTexture(PrevId, _prev);
            var cmd = ctx.cmd;
            Blitter.BlitCameraTexture(cmd, ctx.cameraColorBuffer, _copy);
            Blitter.BlitCameraTexture(cmd, _copy, _out, _m, 0);                    // the trip, with last frame's echo
            Blitter.BlitCameraTexture(cmd, _out, _prev, _m, 1);                    // keep it for the next frame
            Blitter.BlitCameraTexture(cmd, _out, ctx.cameraColorBuffer);
        }

        protected override void Cleanup() { CoreUtils.Destroy(_m); _prev?.Release(); _copy?.Release(); _out?.Release(); }
    }

    [System.Serializable] sealed class GradePass : CustomPass
    {
        static readonly int GradeOn = Shader.PropertyToID("uFwGrade");
        Material _m; RTHandle _copy;

        protected override void Setup(ScriptableRenderContext ctx, CommandBuffer cmd) => _m = FoilLabCustomPasses.Mat("FoilLab/FwGrade");

        protected override void Execute(CustomPassContext ctx)
        {
            if (_m == null || !FoilLabCustomPasses.IsViewCamera(ctx.hdCamera.camera) || Shader.GetGlobalFloat(GradeOn) < 0.5f) return;
            int w = ctx.hdCamera.actualWidth, h = ctx.hdCamera.actualHeight;
            _copy = FoilLabCustomPasses.Fixed(_copy, w, h, GraphicsFormat.R16G16B16A16_SFloat, FilterMode.Bilinear, "grade.scene");
            Blitter.BlitCameraTexture(ctx.cmd, ctx.cameraColorBuffer, _copy);
            Blitter.BlitCameraTexture(ctx.cmd, _copy, ctx.cameraColorBuffer, _m, 0);
        }

        protected override void Cleanup() { CoreUtils.Destroy(_m); _copy?.Release(); }
    }
}

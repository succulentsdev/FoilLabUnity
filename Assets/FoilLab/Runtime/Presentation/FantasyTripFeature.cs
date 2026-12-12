// FantasyTripFeature.cs — trip.js's TripPass as a URP renderer feature (Hidden/FoilLab/Trip). FantasyMapView's voyage sets FantasyTrip.Amount (0.12 mid-reach .. 1 on a seam), the time and the
// split-tone tints each frame; the pass runs for FantasyTrip.ViewCamera only while Active. The echo (last frame at half resolution) lives in an RTHandle the feature owns.
// Add the feature to the renderer asset (FoilLab > Add Trip Pass Feature does it for PC_Renderer).
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace FoilLab
{
    public static class FantasyTrip
    {
        public static bool Active; public static Camera ViewCamera; public static float Amount, Time; public static Color ShadowTint = Color.white, HighTint = Color.white;
    }

    public sealed class FantasyTripFeature : ScriptableRendererFeature
    {
        [SerializeField] Shader shader;
        Material _mat; TripPass _pass;

        public override void Create()
        {
            if (shader == null) shader = Shader.Find("Hidden/FoilLab/Trip");
            if (shader == null) return;
            _mat = CoreUtils.CreateEngineMaterial(shader);
            _pass = new TripPass(_mat) { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing + 1 };   // after godrays, before bloom / grade / output
        }
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (_pass == null || !FantasyTrip.Active || renderingData.cameraData.camera != FantasyTrip.ViewCamera) return;
            renderer.EnqueuePass(_pass);
        }
        protected override void Dispose(bool disposing) { _pass?.Release(); CoreUtils.Destroy(_mat); }

        sealed class TripPass : ScriptableRenderPass
        {
            readonly Material _m; RTHandle _prev;
            static readonly int Amt = Shader.PropertyToID("_TripAmt"), Tm = Shader.PropertyToID("_TripTime"), Sh = Shader.PropertyToID("_TripShadow"), Hi = Shader.PropertyToID("_TripHigh"), Res = Shader.PropertyToID("_TripRes"), PrevId = Shader.PropertyToID("_TripPrev");
            sealed class PassData { public Material m; public TextureHandle src, prev; public int pass; public Vector4 res; }
            public TripPass(Material m) { _m = m; }
            public void Release() { _prev?.Release(); _prev = null; }

            public override void RecordRenderGraph(RenderGraph rg, ContextContainer frameData)
            {
                var res = frameData.Get<UniversalResourceData>(); var cam = frameData.Get<UniversalCameraData>();
                if (res.isActiveTargetBackBuffer) return;
                var full = cam.cameraTargetDescriptor; full.depthBufferBits = 0; full.msaaSamples = 1;
                int hw = Mathf.Max(2, full.width / 2), hh = Mathf.Max(2, full.height / 2);
                if (_prev == null || _prev.rt.width != hw || _prev.rt.height != hh)
                {
                    _prev?.Release(); var d = full; d.width = hw; d.height = hh;
                    _prev = RTHandles.Alloc(hw, hh, colorFormat: UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat, filterMode: FilterMode.Bilinear, name: "trip.echo");
                }
                _m.SetFloat(Amt, FantasyTrip.Amount); _m.SetFloat(Tm, FantasyTrip.Time);
                _m.SetVector(Sh, (Vector4)FantasyTrip.ShadowTint); _m.SetVector(Hi, (Vector4)FantasyTrip.HighTint);
                var v = new Vector4(full.width, full.height, 0, 0);
                var dst = UniversalRenderer.CreateRenderGraphTexture(rg, full, "trip.composite", false, FilterMode.Bilinear);
                var prev = rg.ImportTexture(_prev);
                using (var b = rg.AddRasterRenderPass<PassData>("FoilLab Trip", out var d))
                {
                    d.m = _m; d.src = res.activeColorTexture; d.prev = prev; d.pass = 0; d.res = v;
                    b.UseTexture(d.src); b.UseTexture(prev); b.SetRenderAttachment(dst, 0);
                    b.SetRenderFunc((PassData p, RasterGraphContext ctx) => { p.m.SetVector(Res, p.res); p.m.SetTexture(PrevId, (RTHandle)p.prev); Blitter.BlitTexture(ctx.cmd, p.src, new Vector4(1, 1, 0, 0), p.m, 0); });
                }
                using (var b = rg.AddRasterRenderPass<PassData>("FoilLab Trip echo", out var d))
                {   // keep this frame (with its echo) for the next one
                    d.m = _m; d.src = dst; d.pass = 1;
                    b.UseTexture(dst); b.SetRenderAttachment(prev, 0);
                    b.SetRenderFunc((PassData p, RasterGraphContext ctx) => Blitter.BlitTexture(ctx.cmd, p.src, new Vector4(1, 1, 0, 0), p.m, 1));
                }
                res.cameraColor = dst;
            }
        }
    }
}

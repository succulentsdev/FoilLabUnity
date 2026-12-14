// WakeMaskView.cs — the world-space wake mask: every frame the foam trail ribbons (FoamTrails.cs, uploaded by
// FoamSprayView) are drawn top-down by WakeMask.shader into one RGBA8 target that follows the boat, and the water
// (WaterRealistic, Include/FoilLabWake.hlsl) turns it into the two wake layers: a turquoise bubble trail under crisp
// world-space foam lace that erodes with age. The ribbon is no longer drawn on screen while the realistic water pass is
// on, so its quads, its 5-vertex width and its ribbon-local pattern never show; the web pass (FoilLab/Water's own) still
// gets the old visible ribbon. EnvironmentView owns it. Everything is allocated once: no per-frame GC.
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class WakeMaskView : System.IDisposable
    {
        public readonly bool Supported;
        public readonly int N;          // texels per side
        public readonly float Size;     // window side, m
        // Look (sent to the water every frame; WaterRealistic declares no Properties for them, so set them here)
        public float FoamScale = 1f;            // cell size multiplier (1: ~1.25 m cells, ~0.45 m fine cells)
        public float EdgeSoftness = 0.035f;     // filament edge width in cell units (crisp lace: small)
        public float Erosion = 1f;              // how fast the lace thins with age
        public float Spread = 0.05f;            // outward drift of the lace, m/s of age (capped at 1.5 m)
        public Color AirDeep = new Color32(0x0E, 0x5A, 0x68, 0xFF);     // aerated water, old / deep
        public Color AirShallow = new Color32(0x2A, 0x8F, 0x9D, 0xFF);  // aerated water, fresh
        public float AirStrength = 0.75f;

        readonly RenderTexture _rt;
        readonly Material _mat;
        readonly CommandBuffer _cmd = new CommandBuffer { name = "FoilLab Wake Mask" };
        readonly Mesh _ribbon;
        readonly GameObject _ribbonGo;
        readonly float _texel;
        Vector4 _xf;
        bool _ribbonHidden;

        static readonly int IdXf = Shader.PropertyToID("uWakeMaskXf"), IdDrift = Shader.PropertyToID("uWakeMaskDrift"),
            IdMask = Shader.PropertyToID("uWakeMask"), IdLook = Shader.PropertyToID("uWakeLook"),
            IdAirDeep = Shader.PropertyToID("uWakeAirDeep"), IdAirShallow = Shader.PropertyToID("uWakeAirShallow");

        /// <summary>small: phone / ≤ 4 cores (512² over 200 m), else 1024² over 300 m (0.29 m texels; the lace itself is
        /// procedural, the mask only carries smooth coverage and age).</summary>
        public WakeMaskView(bool small, Shader maskShader, FoamSprayView fx)
        {
            N = small ? 512 : 1024;
            Size = small ? 200f : 300f;
            _texel = Size / N;
            _ribbon = fx != null ? fx.TrailMesh : null;
            _ribbonGo = fx != null ? fx.TrailObject : null;
            Supported = maskShader != null && maskShader.isSupported && _ribbon != null
                        && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32);
            if (!Supported) return;
            _mat = new Material(maskShader) { name = "FoilLab Wake Mask (runtime)", hideFlags = HideFlags.HideAndDontSave };
            _rt = new RenderTexture(N, N, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = "FoilLab Wake Mask", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                useMipMap = false, autoGenerateMips = false, hideFlags = HideFlags.HideAndDontSave,
            };
            _rt.Create();
        }

        /// <summary>After FoamSprayView.Push: redraw the mask around the boat and hand it to the water.
        /// realistic: the water's realistic pass is the one drawing (then the on-screen ribbon is hidden).</summary>
        public void Render(WaterUniformDriver d, Material water, bool realistic)
        {
            bool on = Supported && realistic && water != null;
            if (_ribbonGo != null && _ribbonHidden != on) { _ribbonGo.SetActive(!on); _ribbonHidden = on; }
            if (!on) { if (water != null) water.SetVector(IdXf, Vector4.zero); return; }

            // window: centred a quarter of its size behind the boat (the trail lies aft), snapped to whole texels so the
            // ribbons rasterise to the same texels from frame to frame
            float cx = (float)(d.BoatPosX - d.BoatFwdX * Size * 0.25), cz = (float)(d.BoatPosZ - d.BoatFwdZ * Size * 0.25);
            float ox = Mathf.Round((cx - Size * 0.5f) / _texel) * _texel, oz = Mathf.Round((cz - Size * 0.5f) / _texel) * _texel;
            _xf = new Vector4(ox, oz, 1f / Size, 1f);

            _cmd.Clear();
            _cmd.SetRenderTarget(_rt);
            _cmd.ClearRenderTarget(false, true, Color.clear);
            _cmd.SetGlobalVector(IdXf, _xf);
            _cmd.SetGlobalVector(IdDrift, new Vector4((float)d.FoamDriftX, (float)d.FoamDriftZ, 0, 0));
            if (_ribbon.vertexCount > 0) _cmd.DrawMesh(_ribbon, Matrix4x4.identity, _mat, 0, 0);
            Graphics.ExecuteCommandBuffer(_cmd);

            water.SetTexture(IdMask, _rt);
            water.SetVector(IdXf, _xf);
            water.SetVector(IdLook, new Vector4(FoamScale, EdgeSoftness, Erosion, Spread));
            water.SetVector(IdAirDeep, new Vector4(AirDeep.linear.r, AirDeep.linear.g, AirDeep.linear.b, AirStrength));
            water.SetVector(IdAirShallow, new Vector4(AirShallow.linear.r, AirShallow.linear.g, AirShallow.linear.b, 0));
        }

        public void Dispose()
        {
            if (_ribbonGo != null && _ribbonHidden) _ribbonGo.SetActive(true);
            if (_rt != null) { _rt.Release(); Object.Destroy(_rt); }
            if (_mat != null) Object.Destroy(_mat);
            _cmd.Release();
        }
    }
}

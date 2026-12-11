// FftOceanUpload.cs — puts the spectral ocean's grids where WaterRealistic reads them. Two textures per kind (grids n and
// n+1 of the render time); when the render time crosses a grid step only the new grid is packed and uploaded (about 0.8 MB
// at 30 Hz). Per ridden cascade: D (RGBAFloat, no mips: Dx, Dy, Dz, Jxz, read with Load in the vertex stage, exactly as the
// physics reads the arrays) and N (RGBAHalf mip chain: Sx, Sz, Jxx, Jzz); the detail cascade one RGHalf mip chain. The blend
// weight is flipped when texture 1 holds the earlier grid. No allocation after construction. uFft[0].x = 0 turns the shader
// back to the Gerstner sea (no ocean, or spectral off).
using System;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    public sealed class FftOceanUpload : IDisposable
    {
        public static readonly int uFft = Shader.PropertyToID("uFft");
        static readonly int[,] DId =
        {
            { Shader.PropertyToID("_FftD0_0"), Shader.PropertyToID("_FftD0_1") },
            { Shader.PropertyToID("_FftD1_0"), Shader.PropertyToID("_FftD1_1") },
        };
        static readonly int[,] NId =
        {
            { Shader.PropertyToID("_FftN0_0"), Shader.PropertyToID("_FftN0_1") },
            { Shader.PropertyToID("_FftN1_0"), Shader.PropertyToID("_FftN1_1") },
        };
        static readonly int[] SId = { Shader.PropertyToID("_FftS2_0"), Shader.PropertyToID("_FftS2_1") };

        readonly Texture2D[,] _d = new Texture2D[2, 2], _n = new Texture2D[2, 2];
        readonly Texture2D[] _s = new Texture2D[2];
        readonly long[] _held = { long.MinValue, long.MinValue };
        readonly float[] _dBuf;
        readonly ushort[] _nBuf, _sBuf;
        readonly float[] _cfg = new float[SpectralOcean.GpuFloats];
        readonly Vector4[] _cfgV = new Vector4[SpectralOcean.GpuFloats / 4];
        SpectralOcean _owner;
        int _rev = -1;
        Material _boundMat;
        bool _detail;

        public FftOceanUpload()
        {
            int n0 = SpectralOcean.Sizes[0], n1 = SpectralOcean.Sizes[1], n2 = SpectralOcean.Sizes[2], nr = Math.Max(n0, n1);
            for (int c = 0; c < 2; c++)
                for (int l = 0; l < 2; l++)
                {
                    int n = SpectralOcean.Sizes[c];
                    _d[c, l] = new Texture2D(n, n, TextureFormat.RGBAFloat, false, true)
                    { name = $"FFT ocean D{c}.{l}", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
                    _n[c, l] = new Texture2D(n, n, TextureFormat.RGBAHalf, true, true)
                    { name = $"FFT ocean N{c}.{l}", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                }
            for (int l = 0; l < 2; l++)
                _s[l] = new Texture2D(n2, n2, TextureFormat.RGHalf, true, true)
                { name = $"FFT ocean S2.{l}", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            _dBuf = new float[nr * nr * 4];
            _nBuf = new ushort[SpectralOcean.MipChainLength(nr, 4)];
            _sBuf = new ushort[SpectralOcean.MipChainLength(n2, 2)];
        }

        /// <summary>Bring the textures to the render time t and set the uniforms on the water material. (ox, oz): the water mesh's
        /// origin (WaterUniformDriver.GridOffX / Z, web frame). ocean null: the shader draws the Gerstner sea.</summary>
        public void Update(SpectralOcean ocean, double t, double ox, double oz, Material m)
        {
            if (m == null) return;
            Prepare(ocean, t, ox, oz);
            if (m != _boundMat)
            {
                for (int c = 0; c < 2; c++) for (int l = 0; l < 2; l++) { m.SetTexture(DId[c, l], _d[c, l]); m.SetTexture(NId[c, l], _n[c, l]); }
                for (int l = 0; l < 2; l++) m.SetTexture(SId[l], _s[l]);
                _boundMat = m;
            }
            m.SetVectorArray(uFft, _cfgV);
        }

        /// <summary>The same for a compute kernel (GerstnerGpuParityTests): textures and uFft.</summary>
        public void Apply(ComputeShader cs, int kernel)
        {
            for (int c = 0; c < 2; c++) for (int l = 0; l < 2; l++) { cs.SetTexture(kernel, DId[c, l], _d[c, l]); cs.SetTexture(kernel, NId[c, l], _n[c, l]); }
            for (int l = 0; l < 2; l++) cs.SetTexture(kernel, SId[l], _s[l]);
            cs.SetVectorArray(uFft, _cfgV);
        }

        /// <summary>Upload what the render time t needs and fill the uniforms (uFft[0].x = 0 with no ocean).</summary>
        public void Prepare(SpectralOcean ocean, double t, double ox, double oz)
        {
            if (ocean == null) { _cfgV[0] = Vector4.zero; return; }
            if (ocean != _owner) { _owner = ocean; _held[0] = _held[1] = long.MinValue; }
            // a new layout (regime, length scale) or the detail cascade switched on voids what the textures hold; a spectrum change
            // does not (a grid's spectrum is fixed by its time, and the switch is always ahead of the render time)
            if (ocean.LayoutRevision != _rev || ocean.DetailEnabled != _detail) { _rev = ocean.LayoutRevision; _detail = ocean.DetailEnabled; _held[0] = _held[1] = long.MinValue; }
            long nA = SpectralOcean.GridIndex(t, out float w);
            int la = _held[0] == nA ? 0 : _held[1] == nA ? 1 : -1;
            int lb = _held[0] == nA + 1 ? 0 : _held[1] == nA + 1 ? 1 : -1;
            if (la < 0 && lb < 0) { Upload(ocean, nA, 0); Upload(ocean, nA + 1, 1); la = 0; }
            else if (la < 0) { la = 1 - lb; Upload(ocean, nA, la); }
            else if (lb < 0) Upload(ocean, nA + 1, 1 - la);
            ocean.FillGpu(nA, ox, oz, _cfg);
            _cfg[1] = la == 0 ? w : 1 - w;   // texture 0 → texture 1
            for (int i = 0; i < _cfgV.Length; i++) _cfgV[i] = new Vector4(_cfg[4 * i], _cfg[4 * i + 1], _cfg[4 * i + 2], _cfg[4 * i + 3]);
        }

        void Upload(SpectralOcean o, long n, int layer)
        {
            for (int c = 0; c < 2; c++)
            {
                int sz = SpectralOcean.Sizes[c];
                o.PackGrid(n, c, _dBuf, _nBuf);
                var d = _d[c, layer];
                d.SetPixelData(_dBuf, 0, 0);
                d.Apply(false, false);
                var t = _n[c, layer];
                for (int lv = 0, s = sz; s >= 1; lv++, s >>= 1) t.SetPixelData(_nBuf, lv, SpectralOcean.MipOffset(sz, 4, lv));
                t.Apply(false, false);
            }
            if (o.DetailEnabled)
            {
                int sz = SpectralOcean.Sizes[2];
                o.PackGrid(n, 2, _dBuf, _sBuf);
                var t = _s[layer];
                for (int lv = 0, s = sz; s >= 1; lv++, s >>= 1) t.SetPixelData(_sBuf, lv, SpectralOcean.MipOffset(sz, 2, lv));
                t.Apply(false, false);
            }
            _held[layer] = n;
        }

        public void Dispose()
        {
            foreach (var t in _d) Kill(t);
            foreach (var t in _n) Kill(t);
            foreach (var t in _s) Kill(t);
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}

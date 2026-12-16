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
        // normal-only cascades 2..4 (Sx, Sz) and, for every cascade, the slope moments (Sx², Sz², SxSz) for LEAN mapping
        static readonly int[,] SId =
        {
            { Shader.PropertyToID("_FftS2_0"), Shader.PropertyToID("_FftS2_1") },
            { Shader.PropertyToID("_FftS3_0"), Shader.PropertyToID("_FftS3_1") },
            { Shader.PropertyToID("_FftS4_0"), Shader.PropertyToID("_FftS4_1") },
        };
        static readonly int[,] MId =
        {
            { Shader.PropertyToID("_FftM0_0"), Shader.PropertyToID("_FftM0_1") },
            { Shader.PropertyToID("_FftM1_0"), Shader.PropertyToID("_FftM1_1") },
            { Shader.PropertyToID("_FftM2_0"), Shader.PropertyToID("_FftM2_1") },
            { Shader.PropertyToID("_FftM3_0"), Shader.PropertyToID("_FftM3_1") },
            { Shader.PropertyToID("_FftM4_0"), Shader.PropertyToID("_FftM4_1") },
        };

        readonly Texture2D[,] _d = new Texture2D[2, 2], _n = new Texture2D[2, 2];
        readonly Texture2D[,] _s = new Texture2D[SpectralOcean.DetailCascades, 2];
        readonly Texture2D[,] _m = new Texture2D[5, 2];
        readonly long[] _held = { long.MinValue, long.MinValue };
        readonly float[] _dBuf;
        readonly ushort[] _nBuf, _sBuf, _mBuf;
        readonly float[] _cfg = new float[SpectralOcean.GpuFloats];
        readonly Vector4[] _cfgV = new Vector4[SpectralOcean.GpuFloats / 4];
        SpectralOcean _owner;

        // persistent crest foam (Ocean regime only): two 256² ARGBHalf targets in the wind-sea cascade's grid space, ping-ponged once per frame
        // by Hidden/FoilLab/CrestFoam. Foam grows on folding crests (horizontal Jacobian) and decays exponentially, so crests leave streaks.
        public const int FoamSize = 256;
        public const float FoamTau = 2.6f, FoamGrow = 30f;   // a crest sweeps a texel in ~0.05 s: grow fast, then the foam lies behind it for a few seconds
        /// <summary>Persistent crest-foam decay time (s); &lt;= 0 = FoamTau. Set by WaterVisualTuner's presets.</summary>
        public static float FoamTauOverride;
        /// <summary>Whitecap threshold in σ of the sea's crest compression (WaveModel.FoldRms), shared with WaterRealistic's _WVCapThr.</summary>
        public static float CapThresholdSigma = 1.8f;
        /// <summary>Whitecap coverage 0..1, onset wind (kt) and cluster scale (m): WaterVisualTuner's values, read by the crest spray
        /// (WaterUniformDriver.SprayFromCrests) so spray flies where FoilLabSeaWaterSG.hlsl draws the breaking foam.</summary>
        public static float CapCoverage = 0.55f, CapOnsetKt = 10f, CapBreakScale = 35f;
        static readonly int IdFoamTex = Shader.PropertyToID("_FftFoam"), IdFoamOn = Shader.PropertyToID("uFoamOn"), IdFoamDt = Shader.PropertyToID("_FoamDt"),
            IdFoamTau = Shader.PropertyToID("_FoamTau"), IdFoamGrow = Shader.PropertyToID("_FoamGrow"), IdFoamThr = Shader.PropertyToID("_FoamThr"),
            IdFoamSoft = Shader.PropertyToID("_FoamSoft"), IdFoamF = Shader.PropertyToID("_FoamF"), IdFoamPrev = Shader.PropertyToID("_FoamPrev"), IdFoamTexel = Shader.PropertyToID("_FoamTexel"), IdFoamK = Shader.PropertyToID("_FoamK");
        RenderTexture _fa, _fb, _fd;   // ping-pong (no mips, as WakeFieldView), and the display copy the water samples (with its mip chain)
        readonly UnityEngine.Rendering.CommandBuffer _cmd = new UnityEngine.Rendering.CommandBuffer { name = "FoilLab Crest Foam" };
        Material _foamMat;
        double _foamT = double.NaN; 
        /// <summary>The foam target the water reads (null off the Ocean regime).</summary>
        public RenderTexture Foam => _fd;
        int _rev = -1;
        Material _boundMat;
        bool _detail;

        public FftOceanUpload()
        {
            int n0 = SpectralOcean.Sizes[0], n1 = SpectralOcean.Sizes[1], n2 = SpectralOcean.Sizes[2], nr = Math.Max(n0, n1);
            for (int c = 0; c < 5; c++)
                for (int l = 0; l < 2; l++)
                    _m[c, l] = new Texture2D(SpectralOcean.Sizes[c], SpectralOcean.Sizes[c], TextureFormat.RGBAHalf, true, true)
                    { name = $"FFT ocean M{c}.{l}", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            for (int c = 0; c < 2; c++)
                for (int l = 0; l < 2; l++)
                {
                    int n = SpectralOcean.Sizes[c];
                    _d[c, l] = new Texture2D(n, n, TextureFormat.RGBAFloat, false, true)
                    { name = $"FFT ocean D{c}.{l}", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
                    _n[c, l] = new Texture2D(n, n, TextureFormat.RGBAHalf, true, true)
                    { name = $"FFT ocean N{c}.{l}", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
                }
            for (int c = 0; c < SpectralOcean.DetailCascades; c++)
                for (int l = 0; l < 2; l++)
                    _s[c, l] = new Texture2D(n2, n2, TextureFormat.RGHalf, true, true)
                    { name = $"FFT ocean S{c + 2}.{l}", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            _dBuf = new float[nr * nr * 4];
            _mBuf = new ushort[SpectralOcean.MipChainLength(nr, 4)];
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
                BindTextures(m);
                _boundMat = m;
            }
            m.SetVectorArray(uFft, _cfgV);
            StepFoam(ocean, t, m);
        }

        /// <summary>Set this frame's grids and uFft on a second material (the unused HDRP Water material), after Update.</summary>
        public void Bind(Material m)
        {
            if (m == null) return;
            BindTextures(m);
            m.SetVectorArray(uFft, _cfgV);
            // the persistent crest foam too (HDRP Water's whitecaps read it)
            if (_foamLive && _fd != null) { m.SetTexture(IdFoamTex, _fd); m.SetFloat(IdFoamOn, 1); } else m.SetFloat(IdFoamOn, 0);
        }

        bool _foamLive;

        void BindTextures(Material m)
        {
            for (int c = 0; c < 2; c++) for (int l = 0; l < 2; l++) { m.SetTexture(DId[c, l], _d[c, l]); m.SetTexture(NId[c, l], _n[c, l]); }
            for (int c = 0; c < SpectralOcean.DetailCascades; c++) for (int l = 0; l < 2; l++) m.SetTexture(SId[c, l], _s[c, l]);
            for (int c = 0; c < 5; c++) for (int l = 0; l < 2; l++) m.SetTexture(MId[c, l], _m[c, l]);
        }

        void StepFoam(SpectralOcean ocean, double t, Material water)
        {
            // every regime: the threshold is in σ of the sea's own compression, so a lake chop breaks as readily as an ocean sea
            bool on = ocean != null;
            _foamLive = false;
            if (!on) { water.SetFloat(IdFoamOn, 0); _foamT = double.NaN; return; }
            if (_foamMat == null)
            {
                var sh = Shader.Find("Hidden/FoilLab/CrestFoam");
                if (sh == null || !sh.isSupported) { water.SetFloat(IdFoamOn, 0); return; }
                _foamMat = new Material(sh) { name = "FoilLab Crest Foam (runtime)", hideFlags = HideFlags.HideAndDontSave };
                _fa = MakeFoam("A", false); _fb = MakeFoam("B", false); _fd = MakeFoam("D", true);
            }
            double dt = t - _foamT;
            bool restart = double.IsNaN(_foamT) || dt < 0 || dt > 0.5;
            if (restart)
            {
                // first frame, a seek or a long stall: start from clear water
                Graphics.SetRenderTarget(_fa); GL.Clear(false, true, Color.clear); Graphics.SetRenderTarget(_fb); GL.Clear(false, true, Color.clear);
                Graphics.SetRenderTarget(null); dt = 0;
            }
            if (dt > 1e-4 || restart)
            {
                for (int c = 0; c < 2; c++) { _foamMat.SetTexture(NId[c, 0], _n[c, 0]); _foamMat.SetTexture(NId[c, 1], _n[c, 1]); _foamMat.SetTexture(DId[c, 0], _d[c, 0]); _foamMat.SetTexture(DId[c, 1], _d[c, 1]); }
                _foamMat.SetVectorArray(uFft, _cfgV);
                _foamMat.SetFloat(IdFoamDt, (float)dt); _foamMat.SetFloat(IdFoamTau, FoamTauOverride > 0 ? FoamTauOverride : FoamTau); _foamMat.SetFloat(IdFoamGrow, FoamGrow);
                float rms = (float)Math.Max(ocean.FoldRms, 0.02);   // (1 − J)/rms ≥ σ threshold: the same test as the shader's live mask
                _foamMat.SetFloat(IdFoamThr, CapThresholdSigma); _foamMat.SetFloat(IdFoamSoft, 0.8f); _foamMat.SetFloat(IdFoamF, 1f); _foamMat.SetFloat(IdFoamK, 1f / rms);
                _foamMat.SetFloat(IdFoamTexel, 1f / FoamSize);
                _cmd.Clear(); _cmd.SetGlobalTexture(IdFoamPrev, _fa); _cmd.Blit(_fa, _fb, _foamMat); _cmd.Blit(_fb, _fd); _cmd.GenerateMips(_fd); Graphics.ExecuteCommandBuffer(_cmd);   // as WakeFieldView: a command buffer, executed now
                (_fa, _fb) = (_fb, _fa);
                _foamT = t;
            }
            water.SetTexture(IdFoamTex, _fd); water.SetFloat(IdFoamOn, 1);
            _foamLive = true;
        }

        static RenderTexture MakeFoam(string tag, bool mips)
        {
            var rt = new RenderTexture(FoamSize, FoamSize, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = "FoilLab Crest Foam " + tag, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Repeat,
                useMipMap = mips, autoGenerateMips = false, hideFlags = HideFlags.HideAndDontSave,
            };
            rt.Create();
            return rt;
        }

        /// <summary>The same for a compute kernel (GerstnerGpuParityTests): textures and uFft.</summary>
        public void Apply(ComputeShader cs, int kernel)
        {
            for (int c = 0; c < 2; c++) for (int l = 0; l < 2; l++) { cs.SetTexture(kernel, DId[c, l], _d[c, l]); cs.SetTexture(kernel, NId[c, l], _n[c, l]); }
            for (int c = 0; c < SpectralOcean.DetailCascades; c++) for (int l = 0; l < 2; l++) cs.SetTexture(kernel, SId[c, l], _s[c, l]);
            for (int c = 0; c < 5; c++) for (int l = 0; l < 2; l++) cs.SetTexture(kernel, MId[c, l], _m[c, l]);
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
                for (int c = 2; c < 2 + SpectralOcean.DetailCascades; c++)
                {
                    int sz = SpectralOcean.Sizes[c];
                    o.PackGrid(n, c, _dBuf, _sBuf);
                    var t = _s[c - 2, layer];
                    for (int lv = 0, s = sz; s >= 1; lv++, s >>= 1) t.SetPixelData(_sBuf, lv, SpectralOcean.MipOffset(sz, 2, lv));
                    t.Apply(false, false);
                }
            for (int c = 0; c < 5; c++)
            {
                int sz = SpectralOcean.Sizes[c];
                o.PackMoments(n, c, _mBuf);
                var t = _m[c, layer];
                for (int lv = 0, s = sz; s >= 1; lv++, s >>= 1) t.SetPixelData(_mBuf, lv, SpectralOcean.MipOffset(sz, 4, lv));
                t.Apply(false, false);
            }
            _held[layer] = n;
        }

        public void Dispose()
        {
            foreach (var t in _d) Kill(t);
            foreach (var t in _n) Kill(t);
            foreach (var t in _s) Kill(t);
            foreach (var t in _m) Kill(t);
            if (_fa != null) { _fa.Release(); UnityEngine.Object.Destroy(_fa); _fa = null; }
            if (_fb != null) { _fb.Release(); UnityEngine.Object.Destroy(_fb); _fb = null; }
            if (_fd != null) { _fd.Release(); UnityEngine.Object.Destroy(_fd); _fd = null; }
            if (_foamMat != null) { UnityEngine.Object.Destroy(_foamMat); _foamMat = null; }
            _cmd.Release();
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}

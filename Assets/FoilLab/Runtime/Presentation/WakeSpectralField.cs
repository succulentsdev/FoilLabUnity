// WakeSpectralField.cs — runs FoilLabWakeSpectral.compute: the physical wide wake (Docs/WAKE_OVERHAUL_PLAN.md 3.1, 6.A).
// A plain class that owns the render textures, buffers and command buffer, and mirrors FoilLab.Sim.WakeSpectralReference.Step
// dispatch for dispatch (the reference is the specification; the compute's uniform comments give every packing):
//   Pre -> FftPass x log2 N along x, x log2 N along z (forward) -> Advance -> FftPass x 2 log2 N (inverse) -> Post -> Foam -> Half
// = 45 dispatches at N = 1024 (Half only there), 40 at 512. The two FFT targets ping-pong; a 2D transform is an even number of
// passes, so forward runs A -> A, Advance A -> B, inverse B -> B, and Post reads B.
// One frame: Place (window corner, lead, current carry; the dozen lines of WakeWavePlanner.Plan, copied), build the footprint
// and blobs at that corner (WakeSpectralSources), then Step. No allocation per frame.
using System;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class WakeSpectralField
    {
        /// <summary>Buffer capacities: 3 hulls x 34 segments, 16 strut points, 16 deposit blobs (WakeSpectralSources').</summary>
        public const int MaxSegments = FoilSim.MaxHullEmitters * (FoilSim.SectionCount + 1), MaxPoints = 16, MaxBlobs = 16;
        /// <summary>Longest frame the field steps, s (a longer one is stepped as this).</summary>
        public const double MaxDt = 1.0 / 15.0;

        /// <summary>One frame's input. Place fills the window fields; the caller fills the sources at that window.</summary>
        public struct Frame
        {
            /// <summary>Frame time, s (clamped to [0, MaxDt] by Step).</summary>
            public double Dt;
            /// <summary>Window corner this frame, whole texels (web-frame corner = Origin x Dx).</summary>
            public long OriginX, OriginZ;
            /// <summary>Whole texels the surface current carried the water's content this frame (+x: towards +x).</summary>
            public int CarryX, CarryZ;
            /// <summary>The boat's move this frame, texels (WakeSpectralReference.Step's lead: the waves are forced by the
            /// footprint half that far back). 0 on the first frame and after a teleport.</summary>
            public double LeadX, LeadZ;
            /// <summary>Boat speed over the water, m/s (gates the high-speed foam; 0 keeps the slow-speed clear wake).</summary>
            public double BoatSpeed;
            /// <summary>The footprint at the END of the frame, in texels from the window corner (OriginX, OriginZ).</summary>
            public WakeFootprintSegment[] Segments;
            public int SegmentCount;
            public WakeFootprintPoint[] Points;
            public int PointCount;
            /// <summary>Deposit blobs in the compute's _Blobs layout, 3 per blob: (cx, cz, dirX, dirZ) texels / unit,
            /// (halfLength, halfWidth texels, foam, bubbles), (agitation, 0, 0, 0). BlobCount counts blobs, not Vector4s.</summary>
            public Vector4[] Blobs;
            public int BlobCount;
        }

        // ---- solver constants, as WakeSpectralReference's (none is a look constant) ----
        /// <summary>Water depth, m (infinity or &lt;= 0: deep water).</summary>
        public double Depth = double.PositiveInfinity;
        public double FilterTime = 0.5;
        public double SpongeShare = 0.12, SpongeRate = 4.0;
        public double HeightClamp = 2.0;
        public bool BreakingLoss = true;
        /// <summary>After a clear the first Step starts settled round the hull (eta = -D), as the reference.</summary>
        public bool SettleOnClear = true;

        public int N { get; private set; }
        public double W { get; private set; }
        public double Dx { get; private set; }
        public bool Supported { get; private set; }
        /// <summary>Window corner of the last Step, whole texels (web-frame corner, m = Origin x Dx).</summary>
        public long OriginX { get; private set; }
        public long OriginZ { get; private set; }
        public bool HasOrigin { get; private set; }

        /// <summary>Published height H = eta + D, m (RFloat, N x N): _WakeHeightTex.</summary>
        public RenderTexture Height => _height;
        /// <summary>2 x 2 mean of Height (N/2 x N/2) for the physics readback; null unless N is 1024.</summary>
        public RenderTexture HalfHeight => _half;
        /// <summary>White water (R foam, G bubbles, B youth, A agitation): _WakeFoamTex.</summary>
        public RenderTexture Foam => _foam0;
        /// <summary>(eta, phi, w, a) after the last Step.</summary>
        public RenderTexture State => _state;
        /// <summary>(D at the mid-frame place, D at the end-of-frame place) of the last Step.</summary>
        public RenderTexture Draft => _draft;

        ComputeShader _cs;
        int _kPre, _kFft, _kAdvance, _kPost, _kFoam, _kHalf;
        RenderTexture _state, _fftA, _fftB, _draft, _height, _half, _foam0, _foam1;
        ComputeBuffer _segBuf, _ptBuf, _blobBuf;
        CommandBuffer _cmd;
        readonly Vector4[] _segData = new Vector4[MaxSegments * 3];
        readonly Vector4[] _ptData = new Vector4[MaxPoints];
        readonly Vector4[] _blobData = new Vector4[MaxBlobs * 3];
        bool _settle = true;

        // window placement (WakeWavePlanner.Plan's)
        long _pox, _poz;
        bool _placed, _havePrev;
        double _prevX, _prevZ, _driftX, _driftZ;

        static readonly int IdN = Shader.PropertyToID("_N"), IdDx = Shader.PropertyToID("_Dx"), IdW = Shader.PropertyToID("_W"),
            IdDt = Shader.PropertyToID("_Dt"),
            IdStateIn = Shader.PropertyToID("_StateIn"), IdFftOut = Shader.PropertyToID("_FftOut"), IdDraftOut = Shader.PropertyToID("_DraftOut"),
            IdSegments = Shader.PropertyToID("_Segments"), IdPoints = Shader.PropertyToID("_Points"),
            IdSegmentCount = Shader.PropertyToID("_SegmentCount"), IdPointCount = Shader.PropertyToID("_PointCount"),
            IdFootBounds = Shader.PropertyToID("_FootBounds"), IdShift = Shader.PropertyToID("_Shift"), IdLead = Shader.PropertyToID("_Lead"),
            IdFftIn = Shader.PropertyToID("_FftIn"), IdM = Shader.PropertyToID("_M"), IdColumns = Shader.PropertyToID("_Columns"),
            IdSign = Shader.PropertyToID("_Sign"),
            IdDepth = Shader.PropertyToID("_Depth"), IdFilterDt = Shader.PropertyToID("_FilterDt"),
            IdDraft = Shader.PropertyToID("_Draft"), IdStateOut = Shader.PropertyToID("_StateOut"), IdHeightOut = Shader.PropertyToID("_HeightOut"),
            IdSponge = Shader.PropertyToID("_Sponge"), IdSpongeDt = Shader.PropertyToID("_SpongeDt"), IdClamp = Shader.PropertyToID("_Clamp"),
            IdBreakLoss = Shader.PropertyToID("_BreakLoss"),
            IdFoamIn = Shader.PropertyToID("_FoamIn"), IdFoamOut = Shader.PropertyToID("_FoamOut"), IdState = Shader.PropertyToID("_State"),
            IdHeight = Shader.PropertyToID("_Height"), IdBlobs = Shader.PropertyToID("_Blobs"), IdBlobCount = Shader.PropertyToID("_BlobCount"),
            IdDecay = Shader.PropertyToID("_Decay"), IdRates = Shader.PropertyToID("_Rates"), IdBreak = Shader.PropertyToID("_Break"),
            IdYouthRate = Shader.PropertyToID("_YouthRate"), IdLocalState = Shader.PropertyToID("_LocalState"),
            IdLocalGrid = Shader.PropertyToID("_LocalGrid"), IdOrigin = Shader.PropertyToID("_Origin"), IdLocalHandoff = Shader.PropertyToID("_LocalHandoff"),
            IdHeightIn = Shader.PropertyToID("_HeightIn"), IdHalfOut = Shader.PropertyToID("_HalfOut"),
            IdFLLocalState = Shader.PropertyToID("_FLLocalState"), IdFLLocalGrid = Shader.PropertyToID("_FLLocalGrid");

        public static double ClampDt(double dt) => Math.Min(Math.Max(double.IsNaN(dt) ? 0 : dt, 0), MaxDt);

        /// <summary>Set up for an n x n grid (a power of two, at least 16) over a window of the given size, m.</summary>
        public void Init(int n, double window, ComputeShader cs)
        {
            Release();
            if (n < 16 || (n & (n - 1)) != 0) throw new ArgumentException("size must be a power of two, at least 16", nameof(n));
            N = n; W = window; Dx = window / n;
            _cs = cs;
            Supported = cs != null && SystemInfo.supportsComputeShaders
                && Fmt(RenderTextureFormat.ARGBFloat) && Fmt(RenderTextureFormat.RGFloat)
                && Fmt(RenderTextureFormat.RFloat) && Fmt(RenderTextureFormat.ARGBHalf)
                && Kernel(cs, "Pre", out _kPre) && Kernel(cs, "FftPass", out _kFft) && Kernel(cs, "Advance", out _kAdvance)
                && Kernel(cs, "Post", out _kPost) && Kernel(cs, "Foam", out _kFoam) && Kernel(cs, "Half", out _kHalf);
            if (!Supported) return;
            _state = Make(n, RenderTextureFormat.ARGBFloat, "State");
            _fftA = Make(n, RenderTextureFormat.ARGBFloat, "FFT A");
            _fftB = Make(n, RenderTextureFormat.ARGBFloat, "FFT B");
            _draft = Make(n, RenderTextureFormat.RGFloat, "Draft");
            _height = Make(n, RenderTextureFormat.RFloat, "Height");
            _half = n == 1024 ? Make(n / 2, RenderTextureFormat.RFloat, "Half Height") : null;
            _foam0 = Make(n, RenderTextureFormat.ARGBHalf, "Foam A");
            _foam1 = Make(n, RenderTextureFormat.ARGBHalf, "Foam B");
            // never null or empty, even with no segments, points or blobs this frame
            _segBuf = new ComputeBuffer(MaxSegments * 3, 16, ComputeBufferType.Structured);
            _ptBuf = new ComputeBuffer(MaxPoints, 16, ComputeBufferType.Structured);
            _blobBuf = new ComputeBuffer(MaxBlobs * 3, 16, ComputeBufferType.Structured);
            _segBuf.SetData(_segData); _ptBuf.SetData(_ptData); _blobBuf.SetData(_blobData);
            _cmd = new CommandBuffer { name = "FoilLab Wake Spectral" };
            Clear();
        }

        static bool Fmt(RenderTextureFormat f) =>
            SystemInfo.SupportsRenderTextureFormat(f) && SystemInfo.SupportsRandomWriteOnRenderTextureFormat(f);

        static bool Kernel(ComputeShader cs, string name, out int k)
        {
            k = -1;
            if (!cs.HasKernel(name)) return false;
            k = cs.FindKernel(name);
            return cs.IsSupported(k);
        }

        static RenderTexture Make(int n, RenderTextureFormat fmt, string tag)
        {
            var rt = new RenderTexture(n, n, 0, fmt, RenderTextureReadWrite.Linear)
            {
                name = "FoilLab Wake Spectral " + tag, enableRandomWrite = true, filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp, useMipMap = false, autoGenerateMips = false, hideFlags = HideFlags.HideAndDontSave,
            };
            rt.Create();
            return rt;
        }

        /// <summary>Calm water, no window: the next Place starts afresh and the next Step starts settled (reference Clear).</summary>
        public void Clear()
        {
            HasOrigin = false; _settle = true;
            _placed = false; _havePrev = false; _driftX = _driftZ = 0;
            if (!Supported) return;
            _cmd.Clear();
            ClearTarget(_state); ClearTarget(_draft); ClearTarget(_height); ClearTarget(_foam0); ClearTarget(_foam1);
            if (_half != null) ClearTarget(_half);
            Graphics.ExecuteCommandBuffer(_cmd);
            _cmd.Clear();
        }

        void ClearTarget(RenderTexture rt) { _cmd.SetRenderTarget(rt); _cmd.ClearRenderTarget(false, true, Color.clear); }

        static long Round(double v) => (long)Math.Floor(v + 0.5);

        /// <summary>The window for this frame, as WakeWavePlanner.Plan places it: corner in whole texels with the centre at
        /// (centreX, centreZ) (a quarter of the window behind the boat), the surface current carried as whole-texel drift, a
        /// jump of more than N/2 texels clears. Fills f.OriginX/Z, f.CarryX/Z and f.LeadX/Z (the window centre's move, texels;
        /// 0 on the first frame, after a clear and on a jump of over 10 m). Uses f.Dt.</summary>
        public void Place(ref Frame f, double centreX, double centreZ, double curX = 0, double curZ = 0)
        {
            double dt = ClampDt(f.Dt);
            long tox = Round((centreX - W / 2) / Dx), toz = Round((centreZ - W / 2) / Dx);
            if (!_placed) { _pox = tox; _poz = toz; _placed = true; }
            long shx = tox - _pox, shz = toz - _poz;
            if (Math.Abs(shx) > N / 2 || Math.Abs(shz) > N / 2) { Clear(); _placed = true; }
            long ddx = 0, ddz = 0;
            if (curX != 0 || curZ != 0)
            {   // content carried +d texels looks like the window moving -d
                _driftX += curX * dt / Dx; _driftZ += curZ * dt / Dx;
                ddx = (long)Math.Floor(_driftX); ddz = (long)Math.Floor(_driftZ);
                _driftX -= ddx; _driftZ -= ddz;
            }
            _pox = tox; _poz = toz;

            double mx = 0, mz = 0;
            if (_havePrev)
            {
                mx = centreX - _prevX; mz = centreZ - _prevZ;
                if (mx * mx + mz * mz > 100) { mx = mz = 0; }
            }
            _prevX = centreX; _prevZ = centreZ; _havePrev = true;

            f.OriginX = tox; f.OriginZ = toz;
            f.CarryX = (int)ddx; f.CarryZ = (int)ddz;
            f.LeadX = mx / Dx; f.LeadZ = mz / Dx;
        }

        /// <summary>One frame (WakeSpectralReference.Step, dispatch for dispatch, plus Foam and Half).</summary>
        public void Step(in Frame f)
        {
            if (!Supported) return;
            int n = N;
            double dt = ClampDt(f.Dt);
            long shx = HasOrigin ? f.OriginX - OriginX - f.CarryX : 0, shz = HasOrigin ? f.OriginZ - OriginZ - f.CarryZ : 0;
            shx = Math.Max(-n, Math.Min(n, shx)); shz = Math.Max(-n, Math.Min(n, shz));   // further than N reads all-outside either way
            OriginX = f.OriginX; OriginZ = f.OriginZ; HasOrigin = true;
            bool settle = _settle && SettleOnClear; _settle = false;

            // sources, packed as the compute documents them
            int segs = f.Segments == null ? 0 : Math.Max(0, Math.Min(Math.Min(f.SegmentCount, f.Segments.Length), MaxSegments));
            int pts = f.Points == null ? 0 : Math.Max(0, Math.Min(Math.Min(f.PointCount, f.Points.Length), MaxPoints));
            int blobs = f.Blobs == null ? 0 : Math.Max(0, Math.Min(Math.Min(f.BlobCount, f.Blobs.Length / 3), MaxBlobs));
            for (int i = 0; i < segs; i++)
            {
                var s = f.Segments[i];
                _segData[i * 3] = new Vector4(s.X0, s.Z0, s.X1, s.Z1);
                _segData[i * 3 + 1] = new Vector4(s.Peak0, s.Peak1, s.HalfWidth0, s.HalfWidth1);
                _segData[i * 3 + 2] = new Vector4(s.Cap0, s.Cap1, 0, 0);
            }
            for (int i = 0; i < pts; i++)
            {
                var p = f.Points[i];
                _ptData[i] = new Vector4(p.X, p.Z, p.Sigma, p.Peak);
            }
            for (int i = 0; i < blobs * 3; i++) _blobData[i] = f.Blobs[i];
            float hx = (float)(0.5 * f.LeadX), hz = (float)(0.5 * f.LeadZ);
            WakeSpectralReference.Bounds(new ReadOnlySpan<WakeFootprintSegment>(f.Segments, 0, segs),
                new ReadOnlySpan<WakeFootprintPoint>(f.Points, 0, pts), hx, hz, out float bx0, out float bz0, out float bx1, out float bz1);

            var cs = _cs;
            var cmd = _cmd;
            cmd.Clear();
            if (segs > 0) cmd.SetBufferData(_segBuf, _segData, 0, 0, segs * 3);
            if (pts > 0) cmd.SetBufferData(_ptBuf, _ptData, 0, 0, pts);
            if (blobs > 0) cmd.SetBufferData(_blobBuf, _blobData, 0, 0, blobs * 3);

            // every scalar uniform the compute declares (shared by all its kernels)
            float fdt = (float)dt, dx = (float)Dx;
            const double g = WakeWhiteWater.G, twoPi = 2 * Math.PI;
            cmd.SetComputeIntParam(cs, IdN, n);
            cmd.SetComputeFloatParam(cs, IdDx, dx);
            cmd.SetComputeFloatParam(cs, IdW, (float)W);
            cmd.SetComputeFloatParam(cs, IdDt, fdt);
            cmd.SetComputeIntParam(cs, IdSegmentCount, segs);
            cmd.SetComputeIntParam(cs, IdPointCount, pts);
            cmd.SetComputeIntParam(cs, IdBlobCount, blobs);
            cmd.SetComputeVectorParam(cs, IdFootBounds, new Vector4(bx0, bz0, bx1, bz1));
            cmd.SetComputeVectorParam(cs, IdShift, new Vector4(shx, shz, settle ? 1 : 0, 0));
            cmd.SetComputeVectorParam(cs, IdLead, new Vector4(hx, hz, 0, 0));
            cmd.SetComputeFloatParam(cs, IdDepth, Depth > 0 && !double.IsInfinity(Depth) ? (float)Depth : 0f);
            cmd.SetComputeFloatParam(cs, IdFilterDt, (float)(dt / Math.Max(FilterTime, 1e-3)));
            cmd.SetComputeFloatParam(cs, IdSponge, (float)(SpongeShare * n));
            cmd.SetComputeFloatParam(cs, IdSpongeDt, (float)(SpongeRate * dt));
            cmd.SetComputeFloatParam(cs, IdClamp, (float)HeightClamp);
            double omegaMax = WakeWhiteWater.MaxOmega(Dx);
            // read by Post (the waves' breaking loss) and Foam (its .w)
            cmd.SetComputeVectorParam(cs, IdBreakLoss, new Vector4((float)(WakeWhiteWater.BreakOnset * g),
                BreakingLoss ? (float)(WakeWhiteWater.BreakFull * g) : 0f,
                (float)(0.5 * WakeWhiteWater.BreakingLossPerPeriod * dt / twoPi), (float)omegaMax));
            cmd.SetComputeVectorParam(cs, IdDecay, new Vector4(
                (float)Math.Exp(-dt / WakeWhiteWater.FoamLifeAt(f.BoatSpeed)), (float)Math.Exp(-dt / WakeWhiteWater.BubbleLife),
                (float)Math.Exp(-dt / WakeWhiteWater.YouthLife), (float)Math.Exp(-dt / WakeWhiteWater.AgitationLife)));
            cmd.SetComputeVectorParam(cs, IdRates, new Vector4((float)WakeWhiteWater.FoamPerJoule, (float)WakeWhiteWater.BubblesPerJoule,
                (float)WakeWhiteWater.AgitationPerJoule, (float)(WakeWhiteWater.SpreadDiffusivity * dt / (Dx * Dx))));
            cmd.SetComputeVectorParam(cs, IdBreak, new Vector4((float)(WakeWhiteWater.BreakOnset * g), (float)(WakeWhiteWater.BreakFull * g),
                (float)(WakeWhiteWater.BreakingLossPerPeriod * WakeWhiteWater.Rho * g / twoPi), (float)WakeWhiteWater.MaxDiffusionNumber));
            cmd.SetComputeFloatParam(cs, IdYouthRate, (float)WakeWhiteWater.YouthRate);
            cmd.SetComputeFloatParam(cs, IdLocalHandoff, (float)WakeWhiteWater.LocalHandoffAt(f.BoatSpeed));
            cmd.SetComputeVectorParam(cs, IdOrigin, new Vector4((float)(OriginX * Dx), (float)(OriginZ * Dx), 0, 0));
            // the near-hull solver's state, read only (zero grid and a black texture when it is not running)
            Texture local = Shader.GetGlobalTexture(IdFLLocalState);
            Vector4 localGrid = Shader.GetGlobalVector(IdFLLocalGrid);
            if (local == null || !(localGrid.z > 0)) { local = Texture2D.blackTexture; localGrid = Vector4.zero; }
            cmd.SetComputeVectorParam(cs, IdLocalGrid, localGrid);

            int groups = (n + 7) / 8;

            // Pre: last frame's state (shifted) + footprint at both places -> Z in FFT A, draft
            cmd.SetComputeTextureParam(cs, _kPre, IdStateIn, _state);
            cmd.SetComputeTextureParam(cs, _kPre, IdFftOut, _fftA);
            cmd.SetComputeTextureParam(cs, _kPre, IdDraftOut, _draft);
            cmd.SetComputeBufferParam(cs, _kPre, IdSegments, _segBuf);
            cmd.SetComputeBufferParam(cs, _kPre, IdPoints, _ptBuf);
            cmd.DispatchCompute(cs, _kPre, groups, groups, 1);

            // forward FFT: A -> A (2 log2 N passes)
            RenderTexture spec = Fft(_fftA, _fftB, -1f, groups);
            RenderTexture other = ReferenceEquals(spec, _fftA) ? _fftB : _fftA;

            // Advance: spec -> other
            cmd.SetComputeTextureParam(cs, _kAdvance, IdFftIn, spec);
            cmd.SetComputeTextureParam(cs, _kAdvance, IdFftOut, other);
            cmd.DispatchCompute(cs, _kAdvance, groups, groups, 1);

            // inverse FFT: other -> other
            RenderTexture field = Fft(other, spec, 1f, groups);

            // Post: 1 / N^2, sponge, breaking loss, store state, publish H
            cmd.SetComputeTextureParam(cs, _kPost, IdFftIn, field);
            cmd.SetComputeTextureParam(cs, _kPost, IdDraft, _draft);
            cmd.SetComputeTextureParam(cs, _kPost, IdStateOut, _state);
            cmd.SetComputeTextureParam(cs, _kPost, IdHeightOut, _height);
            cmd.DispatchCompute(cs, _kPost, groups, groups, 1);

            // Foam: the white-water state, ping-ponged
            cmd.SetComputeTextureParam(cs, _kFoam, IdFoamIn, _foam0);
            cmd.SetComputeTextureParam(cs, _kFoam, IdFoamOut, _foam1);
            cmd.SetComputeTextureParam(cs, _kFoam, IdState, _state);
            cmd.SetComputeTextureParam(cs, _kFoam, IdHeight, _height);
            cmd.SetComputeTextureParam(cs, _kFoam, IdDraft, _draft);
            cmd.SetComputeTextureParam(cs, _kFoam, IdLocalState, local);
            cmd.SetComputeBufferParam(cs, _kFoam, IdBlobs, _blobBuf);
            cmd.DispatchCompute(cs, _kFoam, groups, groups, 1);
            (_foam0, _foam1) = (_foam1, _foam0);

            // Half: the physics readback at N / 2
            if (_half != null)
            {
                cmd.SetComputeTextureParam(cs, _kHalf, IdHeightIn, _height);
                cmd.SetComputeTextureParam(cs, _kHalf, IdHalfOut, _half);
                int hg = (n / 2 + 7) / 8;
                cmd.DispatchCompute(cs, _kHalf, hg, hg, 1);
            }

            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Clear();
        }

        /// <summary>2D FFT as WakeSpectralReference.Fft: log2 N passes along x (_Columns 0), then along z (_Columns 1), _M = 1, 2
        /// ... N/2, ping-ponging from a. Returns the target holding the result (a: the pass count is even).</summary>
        RenderTexture Fft(RenderTexture a, RenderTexture b, float sign, int groups)
        {
            var cs = _cs;
            RenderTexture src = a, dst = b;
            _cmd.SetComputeFloatParam(cs, IdSign, sign);
            for (int axis = 0; axis < 2; axis++)
                for (int m = 1; m < N; m <<= 1)
                {
                    _cmd.SetComputeIntParam(cs, IdM, m);
                    _cmd.SetComputeIntParam(cs, IdColumns, axis);
                    _cmd.SetComputeTextureParam(cs, _kFft, IdFftIn, src);
                    _cmd.SetComputeTextureParam(cs, _kFft, IdFftOut, dst);
                    _cmd.DispatchCompute(cs, _kFft, groups, groups, 1);
                    (src, dst) = (dst, src);
                }
            return src;
        }

        public void Release()
        {
            _cmd?.Release(); _cmd = null;
            _segBuf?.Release(); _segBuf = null;
            _ptBuf?.Release(); _ptBuf = null;
            _blobBuf?.Release(); _blobBuf = null;
            Free(ref _state); Free(ref _fftA); Free(ref _fftB); Free(ref _draft); Free(ref _height); Free(ref _half);
            Free(ref _foam0); Free(ref _foam1);
            Supported = false; HasOrigin = false; _placed = false; _havePrev = false;
        }

        static void Free(ref RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            if (Application.isPlaying) UnityEngine.Object.Destroy(rt); else UnityEngine.Object.DestroyImmediate(rt);
            rt = null;
        }
    }
}

// SpectralOcean.cs — the multi-cascade FFT ocean (Tessendorf, JONSWAP / TMA, Hasselmann-type spreading). Pure C#.
//
// Cascades (OceanCascade): 0 swell / long sea and 1 wind sea, 128² each, displaced and ridden; 2, 3, 4 detail, 64², normals only (3 and 4: the ripple bands, 4 m and 0.6 m patches in the Ocean regime)
// (DetailEnabled, the quality-tier hook). Patch sides are non-harmonic (ratio ≈ 6.4) so the tiles never line up:
//   Ocean 1013 / 157.3 / 24.6 m, Lake and Bay 331 / 51.7 / 8.13 m. Each carries the wave vectors from its parent's
//   four-cells-per-wavelength limit up to its own (π·N / 2L), so no wave is counted twice.
//
// Timeline: grids are synthesized at fixed times t_n = n·Step (30 Hz) into a ring of slots; a query at time t blends the two
// grids bracketing t linearly (the shader does the same with the same two grids and weight, so drawn and ridden agree).
// Async mode: a background thread computes ahead of the newest time queried; a query whose grid is missing waits for it (or
// computes it, if the worker has not claimed it). Synchronous mode: everything on the calling thread (tests, replays).
// Both produce bit-identical grids: a grid depends only on n and the spectrum in force at n.
//
// Spectrum changes (wind, fetch, depth, current, headings) take effect at a grid index fixed when they are posted
// (newest queried n + Lead), so async and sync runs agree; the build itself runs on the worker in async mode.
//
// Surface at a world point (x, z): the undisplaced point p solves p + Σ_c F_c(p)·D_c(p, t) = (x, z) by Newton steps with the
// grids' Jacobian (factors held); F_c = the ShelterGrid's wind / swell attenuation blended by the cascade's swell share ×
// Green's-law shoaling at its mean k × the 0.78·h breaking cap (as SeaField.BandFactors, per cascade). Height, normal and
// crest factor at p from the blended grids; orbital velocity at depth from the surface and VelDepth fields (cascade 1) or
// the surface field decaying as e^{k̄y} (cascade 0). Bilinear sampling with exact weights (the shader uses Load, not the
// filtering hardware). Queries allocate nothing.
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace FoilLab.Sim
{
    public sealed class SpectralOcean : IDisposable
    {
        public const double Step = 1.0 / 30;
        public const int SlotCount = 8;
        /// <summary>Grid steps between posting a spectrum change and its taking effect (longer than the worker's lookahead).</summary>
        public const int Lead = 4;
        /// <summary>Grid steps the worker computes ahead of the newest queried time.</summary>
        public const int Lookahead = 2;
        public static readonly int[] Sizes = { 128, 128, 64, 64, 64 };
        /// <summary>Normal-only cascades (2..4): the detail band, then two finer ones carrying the ripples the old procedural layers faked.</summary>
        public const int DetailCascades = 3;

        public readonly OceanCascade[] Cascades;
        public readonly bool Synchronous;
        public SeaStateParams Params { get; private set; }
        /// <summary>Quality tier: the 64² normal-only detail cascade (off on Low / Steam Deck: the shader keeps its procedural
        /// ripple normals). Takes effect with the next spectrum.</summary>
        public bool DetailEnabled
        {
            get => _detail;
            set { if (_detail != value) { _detail = value; _dirty = true; Rebuild(_cond, _wind, _amp, _len); } }   // main thread
        }
        public int Revision { get; private set; }
        /// <summary>Times a query on the main thread had to compute a grid itself or wait for a worker to finish one (each a stall of up to a grid's cost).</summary>
        public int MainStalls { get; private set; }
        /// <summary>Bumped by Configure only (new patches and random fields): every grid uploaded before it is void.</summary>
        public int LayoutRevision { get; private set; }
        public double SwellToward { get; private set; }

        // ---- spectra: three buffers (in force, pending, spare); refs = grids computing from it
        readonly OceanSpectrum[] _spec = new OceanSpectrum[3];
        readonly int[] _specRefs = new int[3];
        int _active, _pending = -1;
        long _pendingFrom;
        bool _pendingBuilt;
        // what the pending spectrum is to be built from
        SeaConditions _pc; double _pWind, _pSwell, _pAmp; bool _pDetail;

        // ---- grid slots
        sealed class Slot
        {
            public long N = long.MinValue;
            public int State;   // 0 free, 1 computing, 2 ready
            public int Spec = -1;
            public readonly float[][][] F;
            // the GPU upload's packing (PackGrid / PackMoments), done by whichever thread computed the grid, so the main thread
            // only copies: d (ridden), the normal / slope half mip chain, the slope-moment half mip chain; per cascade
            public float[][] PD; public ushort[][] PN, PM;
            public bool Packed, PackedDetail;
            public Slot(OceanCascade[] cs)
            {
                F = new float[cs.Length][][];
                for (int c = 0; c < cs.Length; c++)
                {
                    F[c] = new float[OceanCascade.FieldCount][];
                    for (int f = 0; f < OceanCascade.FieldCount; f++) if (cs[c].Produces(f)) F[c][f] = new float[cs[c].N * cs[c].N];
                }
            }
        }
        readonly Slot[] _slots = new Slot[SlotCount];
        readonly object _gate = new object();
        readonly OceanCascade.Scratch[] _mainScratch;
        readonly OceanCascade.Scratch[][] _workScratch;   // one set per worker
        long _maxN = long.MinValue;   // newest grid index queried (the worker computes up to _maxN + 1 + Lookahead)
        int _pinA = -1, _pinB = -1;   // the slots the main thread's last query reads: never recycled under it
        bool _building;               // a thread is building the pending spectrum
        bool _detail = true, _dirty = true, _disposed;
        readonly Thread _worker;      // the first worker
        readonly Thread[] _workers;
        /// <summary>Background threads synthesizing grids. One grid costs more than the 33 ms between grids on a desktop core, so a single
        /// worker fell behind real time and the sim step computed (or waited for) the missing grids on the main thread: 15-30 ms stalls.</summary>
        public static int WorkerCount => Math.Max(1, Math.Min(3, Environment.ProcessorCount / 2 - 1));

        ShelterGrid _grid;
        SeaConditions _cond;
        double _wind, _amp = 1, _len = 1;

        public SpectralOcean(in SeaStateParams p, bool synchronous = false)
        {
            Synchronous = synchronous;
            Cascades = new OceanCascade[Sizes.Length];
            for (int i = 0; i < Sizes.Length; i++) Cascades[i] = new OceanCascade(i, Sizes[i], i == 0 ? 0 : i == 1 ? 1 : 2);
            for (int i = 0; i < 3; i++) _spec[i] = new OceanSpectrum(Cascades);
            for (int i = 0; i < SlotCount; i++) _slots[i] = new Slot(Cascades);
            _mainScratch = new OceanCascade.Scratch[Sizes.Length];
            for (int i = 0; i < Sizes.Length; i++) _mainScratch[i] = new OceanCascade.Scratch(Sizes[i]);
            if (!synchronous)
            {
                _workScratch = new OceanCascade.Scratch[WorkerCount][];
                _workMip = new float[WorkerCount][];
                for (int k = 0; k < _workScratch.Length; k++)
                {
                    _workScratch[k] = new OceanCascade.Scratch[Sizes.Length];
                    for (int i = 0; i < Sizes.Length; i++) _workScratch[k][i] = new OceanCascade.Scratch(Sizes[i]);
                }
            }
            _cond = SeaConditions.Lake(0, -Math.PI / 2);
            Configure(p);
            if (!synchronous)
            {
                var weak = new WeakReference<SpectralOcean>(this);
                var gate = _gate;
                _workers = new Thread[_workScratch.Length];
                for (int k = 0; k < _workers.Length; k++)
                {
                    int id = k;
                    _workers[k] = new Thread(() => WorkerLoop(weak, gate, id)) { IsBackground = true, Name = "FoilLab spectral ocean " + k };
                }
                _worker = _workers[0];
                foreach (var th in _workers) th.Start();
            }
        }

        public void SetGrid(ShelterGrid g) { _grid = g; }
        public ShelterGrid Grid => _grid;

        /// <summary>The patch sides (m) for a regime (times the debug length scale).</summary>
        public static void PatchSizes(SeaRegime r, out double l0, out double l1, out double l2, out double l3, out double l4)
        {
            if (r == SeaRegime.Ocean) { l0 = 1013; l1 = 157.3; l2 = 24.6; l3 = 3.92; l4 = 0.62; }
            else { l0 = 331; l1 = 51.7; l2 = 8.13; l3 = 1.55; l4 = 0.41; }
        }

        /// <summary>Lay out the cascades for a sea state (patch sides, bands, random fields). Drops every grid and spectrum: a
        /// map load, not a per-frame call. Amplitudes follow at the next Rebuild.</summary>
        public void Configure(in SeaStateParams raw)
        {
            var p = raw.Sanitized();
            lock (_gate)
            {
                while (AnyComputing() || _building) Monitor.Wait(_gate);
                Params = p;
                _pinA = _pinB = -1;
                LayoutCascades();
                for (int i = 0; i < SlotCount; i++) { _slots[i].State = 0; _slots[i].N = long.MinValue; _slots[i].Spec = -1; }
                _pending = -1; _active = 0; _pendingBuilt = false;
                SwellToward = double.IsNaN(p.SwellTowardRad) ? _wind + p.SwellAngleFromWindDeg * SimMath.D2R : p.SwellTowardRad;
                _spec[0].Build(Cascades, p, _cond, _wind, SwellToward, _amp, _detail);
                _maxN = long.MinValue;
                _dirty = true;
                Revision++; LayoutRevision++;
                Monitor.PulseAll(_gate);
            }
        }

        void LayoutCascades()
        {
            var p = Params;
            PatchSizes(p.Regime, out double l0, out double l1, out double l2, out double l3, out double l4);
            double[] l = { l0 * _len, l1 * _len, l2 * _len, l3 * _len, l4 * _len };
            uint seed = 0xf17u + (uint)p.Regime * 104729u;
            double lo = 0;
            for (int i = 0; i < Cascades.Length; i++)
            {
                double hi = Math.PI * Cascades[i].N / (2 * l[i]);
                Cascades[i].Layout(l[i], lo, hi, seed + (uint)i * 7919u);
                lo = hi;
            }
        }

        bool AnyComputing() { for (int i = 0; i < SlotCount; i++) if (_slots[i].State == 1) return true; return false; }

        // ------------------------------------------------------------------------------------------------ conditions
        /// <summary>New conditions (when they changed enough to matter, at most one change in flight): the spectrum for them takes
        /// effect Lead grid steps after the newest time queried. Same signature as SeaField.Rebuild.</summary>
        public void Rebuild(in SeaConditions c, double windToward, double ampScale = 1, double lenScale = 1)
        {
            ampScale = SimMath.Clamp(double.IsNaN(ampScale) ? 1 : ampScale, 0, 4);
            lenScale = SimMath.Clamp(double.IsNaN(lenScale) ? 1 : lenScale, 0.4, 3);
            if (lenScale != _len) { _len = lenScale; _cond = c; _wind = windToward; _amp = ampScale; Configure(Params); return; }
            var p = Params;
            double U = Math.Max(0, double.IsNaN(c.WindMs) ? 0 : c.WindMs);
            bool change = _dirty || Math.Abs(U - _cond.WindMs) > Math.Max(0.15, 0.02 * U) || c.FetchM != _cond.FetchM || c.DepthM != _cond.DepthM
                || c.CurrentX != _cond.CurrentX || c.CurrentZ != _cond.CurrentZ || ampScale != _amp
                || Math.Abs(Math.Sin(0.5 * (windToward - _wind))) > Math.Sin(0.5 * 2 * SimMath.D2R);
            if (!change) return;
            lock (_gate)
            {
                if (_maxN == long.MinValue)
                {   // nothing queried yet: no grid to keep consistent, so the change takes effect at once and replaces any queued
                    // one (else a change made right after construction, e.g. the quality tier, would hold the real conditions back)
                    while (AnyComputing() || _building) Monitor.Wait(_gate);
                    var c0 = c; c0.WindMs = U;
                    _cond = c0; _wind = windToward; _amp = ampScale; _dirty = false;
                    SwellToward = double.IsNaN(p.SwellTowardRad) ? windToward + p.SwellAngleFromWindDeg * SimMath.D2R : p.SwellTowardRad;
                    _pending = -1; _pendingBuilt = false;
                    for (int i = 0; i < SlotCount; i++) { _slots[i].State = 0; _slots[i].N = long.MinValue; _slots[i].Spec = -1; }
                    _spec[_active].Build(Cascades, p, c0, windToward, SwellToward, ampScale, _detail);
                    Revision++;
                    Monitor.PulseAll(_gate);
                    return;
                }
                if (_pending >= 0) return;   // one change in flight; the next call retries
                int b = -1;
                for (int i = 0; i < 3; i++) if (i != _active && _specRefs[i] == 0) { b = i; break; }
                if (b < 0) return;
                var cc = c; cc.WindMs = U;
                _cond = cc; _wind = windToward; _amp = ampScale; _dirty = false;
                SwellToward = double.IsNaN(p.SwellTowardRad) ? windToward + p.SwellAngleFromWindDeg * SimMath.D2R : p.SwellTowardRad;
                _pc = cc; _pWind = windToward; _pSwell = SwellToward; _pAmp = ampScale; _pDetail = _detail;
                _pending = b; _pendingBuilt = false;
                _pendingFrom = (_maxN == long.MinValue ? 0 : _maxN) + Lead;
                // grids at or past the switch built from the old spectrum (only after a time jump) are stale
                for (int i = 0; i < SlotCount; i++) if (_slots[i].State == 2 && _slots[i].N >= _pendingFrom) _slots[i].State = 0;
                Revision++;
                Monitor.PulseAll(_gate);
            }
            if (Synchronous) BuildPending();
        }

        // builds the pending spectrum (worker in async mode, the caller in sync mode); called without the lock held
        void BuildPending()
        {
            int b; SeaConditions c; double w, s, a; bool d;
            lock (_gate)
            {
                while (_building) Monitor.Wait(_gate);
                if (_pending < 0 || _pendingBuilt) return;
                b = _pending; c = _pc; w = _pWind; s = _pSwell; a = _pAmp; d = _pDetail; _specRefs[b]++; _building = true;
            }
            _spec[b].Build(Cascades, Params, c, w, s, a, d);
            lock (_gate) { _specRefs[b]--; _pendingBuilt = true; _building = false; Monitor.PulseAll(_gate); }
        }

        // the spectrum in force at grid n (lock held)
        int SpecFor(long n) => _pending >= 0 && n >= _pendingFrom ? _pending : _active;

        // the pending spectrum becomes the one in force once no grid before its switch is still wanted (lock held)
        void Promote(long lo)
        {
            if (_pending < 0 || !_pendingBuilt || lo < _pendingFrom) return;
            _active = _pending; _pending = -1;
        }

        /// <summary>The newest built spectrum (the pending one once it is built, else the one in force): its Hs and choppiness
        /// are what the sea is becoming. The grids use the spectrum in force at their own time.</summary>
        public OceanSpectrum Spectrum { get { lock (_gate) return _spec[_pending >= 0 && _pendingBuilt ? _pending : _active]; } }
        public double HsTotal => Spectrum.HsTotal;
        /// <summary>rms of the crest compression 1 − J of the ridden surface (the whitecap threshold's unit).</summary>
        public double FoldRms => Spectrum.FoldRms;
        public double HsWind => Spectrum.HsWind;
        public double HsSwell => Spectrum.HsSwell;

        // ------------------------------------------------------------------------------------------------ grids
        // claim a slot for grid n (lock held): a free slot, else the ready slot furthest below `keepLo` that is not `keep`
        int ClaimFor(long n, long keepLo, int keep)
        {
            int best = -1; long bestN = long.MaxValue;
            for (int i = 0; i < SlotCount; i++)
            {
                var s = _slots[i];
                if (s.State == 0) { best = i; break; }
                if (i == _pinA || i == _pinB) continue;
                if (s.State == 2 && i != keep && (s.N < keepLo || s.N > n + Lookahead + 1) && s.N < bestN) { best = i; bestN = s.N; }
            }
            if (best < 0)   // everything is in the wanted window or computing: take the oldest ready one
                for (int i = 0; i < SlotCount; i++) if (_slots[i].State == 2 && i != keep && i != _pinA && i != _pinB && _slots[i].N < bestN) { best = i; bestN = _slots[i].N; }
            if (best < 0) return -1;
            _slots[best].State = 1; _slots[best].N = n; _slots[best].Spec = SpecFor(n);
            _specRefs[_slots[best].Spec]++;
            return best;
        }

        void Compute(int si, OceanCascade.Scratch[] w, float[] mip)
        {
            var s = _slots[si]; var sp = _spec[s.Spec];
            double t = s.N * Step;
            bool det = _detail;
            s.Packed = false;
            for (int c = 0; c < Cascades.Length; c++)
            {
                if (!Cascades[c].Ridden && !det) continue;
                Cascades[c].Synthesize(sp.Bands[c], sp.Chop, t, w[c], s.F[c]);
            }
            // pack for the GPU here (the worker, normally) instead of on the main thread at upload: ~5.5 ms a grid
            int nc = Cascades.Length;
            if (s.PN == null) { s.PD = new float[nc][]; s.PN = new ushort[nc][]; s.PM = new ushort[nc][]; }
            for (int c = 0; c < nc; c++)
            {
                var cc = Cascades[c]; int nn = cc.N;
                if (s.PN[c] == null)
                {
                    if (cc.Ridden) s.PD[c] = new float[nn * nn * 4];
                    s.PN[c] = new ushort[MipChainLength(nn, cc.Ridden ? 4 : 2)];
                    s.PM[c] = new ushort[MipChainLength(nn, 4)];
                }
                PackNrm(s.F[c], cc, det, s.PD[c], s.PN[c], mip);
                PackMom(s.F[c], cc, det, s.PM[c], mip);
            }
            s.PackedDetail = det;
            s.Packed = true;
        }

        float[] _mainMip; float[][] _workMip;
        float[] MipScratch(int worker)
        {
            int m = Sizes[0] * Sizes[0] * 4;
            for (int i = 1; i < Sizes.Length; i++) m = Math.Max(m, Sizes[i] * Sizes[i] * 4);
            if (worker >= 0) return _workMip[worker] ?? (_workMip[worker] = new float[m]);
            return _mainMip ?? (_mainMip = new float[m]);
        }

        int Find(long n)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                var s = _slots[i];
                if (Volatile.Read(ref s.State) == 2 && s.N == n) return i;
            }
            return -1;
        }

        // the ready slot of grid n, computing or waiting for it if needed (main thread)
        int Need(long n, int keep)
        {
            int i = Find(n);
            if (i >= 0)
            {
                bool ok;
                lock (_gate) ok = _slots[i].State == 2 && _slots[i].N == n && _slots[i].Spec == SpecFor(n);
                if (ok) return i;
            }
            while (true)
            {
                int claim;
                lock (_gate)
                {
                    // a stale grid (built before a spectrum change) is dropped
                    for (int k = 0; k < SlotCount; k++)
                        if (_slots[k].State == 2 && _slots[k].N == n && _slots[k].Spec != SpecFor(n)) _slots[k].State = 0;
                    for (int k = 0; k < SlotCount; k++)
                        if (_slots[k].State == 2 && _slots[k].N == n) return k;
                    bool computing = false;
                    for (int k = 0; k < SlotCount; k++) if (_slots[k].State == 1 && _slots[k].N == n) computing = true;
                    if (computing) { MainStalls++; Monitor.Wait(_gate); continue; }
                    claim = ClaimFor(n, n - 1, keep);
                    if (claim < 0) { Monitor.Wait(_gate); continue; }
                }
                if (SpecFor(n) == _pending && !_pendingBuilt) BuildPending();   // waits if the worker is building it
                MainStalls++;
                Compute(claim, _mainScratch, MipScratch(-1));
                lock (_gate)
                {
                    _specRefs[_slots[claim].Spec]--;
                    Volatile.Write(ref _slots[claim].State, 2);
                    Monitor.PulseAll(_gate);
                }
                return claim;
            }
        }

        // note the newest grid wanted; frees slots far behind it and wakes the worker. A clock rewound by more than the render lag
        // (FoilSim.Reset sets T to 0: TakeoffDemo, CourseAutopilot, RaceSetup) moves it back too, else the worker keeps computing
        // ahead of the old time and every grid the sim needs is synthesized on the main thread (~25 ms each) until it catches up.
        void Advance(long n)
        {
            bool rewind = _maxN != long.MinValue && n < _maxN - Lookahead - 2;
            if (n <= _maxN && !rewind) return;
            lock (_gate)
            {
                if (rewind && _pending >= 0 && _pendingFrom > n + Lead) _pendingFrom = n + Lead;   // a queued change still lands Lead steps on
                _maxN = n;
                Promote(n - 2);
                Monitor.PulseAll(_gate);
            }
        }

        static void WorkerLoop(WeakReference<SpectralOcean> weak, object gate, int id)
        {
            while (WorkOnce(weak, gate, id)) { }
        }

        // the next background job (lock held): 1 = build the pending spectrum, 2 = grid `n`, 0 = none
        int PickWork(out long job)
        {
            job = 0;
            if (_pending >= 0 && !_pendingBuilt && !_building) return 1;
            if (_maxN == long.MinValue) return 0;
            for (long n = _maxN; n <= _maxN + 1 + Lookahead; n++)
            {
                bool have = false;
                for (int k = 0; k < SlotCount; k++) if (_slots[k].State != 0 && _slots[k].N == n && _slots[k].Spec == SpecFor(n)) have = true;
                if (have) continue;
                if (SpecFor(n) == _pending && !_pendingBuilt) return 0;
                job = n; return 2;
            }
            return 0;
        }

        // Hold the gate from the work check through the start of the wait so a notification cannot be missed.
        // Keep the work's strong reference on this stack frame and release it before the next idle wait.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool WorkOnce(WeakReference<SpectralOcean> weak, object gate, int id)
        {
            SpectralOcean ocean;
            int claim, kind;
            lock (gate)
            {
                while ((kind = TryTakeWork(weak, out ocean, out claim)) == 0)
                    Monitor.Wait(gate, 500);
            }
            if (kind < 0) return false;
            if (kind == 1) ocean.BuildPending();
            else ocean.FinishGrid(claim, id);
            return true;
        }

        // With no work, leave the target only on this frame so the idle wait cannot keep it alive.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int TryTakeWork(WeakReference<SpectralOcean> weak, out SpectralOcean ocean, out int claim)
        {
            ocean = null;
            claim = -1;
            if (!weak.TryGetTarget(out var target) || target._disposed) return -1;
            int kind = target.PickWork(out long n);
            if (kind == 2)
            {
                claim = target.ClaimFor(n, target._maxN - 3, -1);
                if (claim < 0) return 0;
            }
            if (kind != 0) ocean = target;
            return kind;
        }

        void FinishGrid(int claim, int id)
        {
            Compute(claim, _workScratch[id], MipScratch(id));
            lock (_gate)
            {
                _specRefs[_slots[claim].Spec]--;
                Volatile.Write(ref _slots[claim].State, 2);
                Monitor.PulseAll(_gate);
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (!_disposed)
                {
                    _disposed = true;
                    Monitor.PulseAll(_gate);
                }
            }
            // Finish any grid already claimed by the worker before returning to the owner.
            if (_workers != null) foreach (var th in _workers) th.Join();
        }

        // ------------------------------------------------------------------------------------------------ sampling
        // the two grids bracketing t and the blend weight, for one query (main thread)
        struct Frame { public int A, B; public float W; public OceanSpectrum Sp; }

        Frame Bracket(double t)
        {
            double u = t / Step;
            long n = (long)Math.Floor(u);
            Advance(n + 1);
            var f = new Frame();
            f.A = Need(n, -1);
            lock (_gate) _pinA = f.A;
            f.B = Need(n + 1, f.A);
            f.W = (float)(u - n);
            lock (_gate) { _pinB = f.B; f.Sp = _spec[_slots[f.A].Spec]; }
            return f;
        }

        // bilinear, exact weights, periodic: value of field fi of cascade c at (x, z), blended between the frame's grids
        float Sample(in Frame fr, int c, int fi, int i0, int j0, float fx, float fz)
        {
            int n = Cascades[c].N, msk = n - 1;
            int i1 = (i0 + 1) & msk, j1 = (j0 + 1) & msk;
            float[] a = _slots[fr.A].F[c][fi], b = _slots[fr.B].F[c][fi];
            int o00 = j0 * n + i0, o10 = j0 * n + i1, o01 = j1 * n + i0, o11 = j1 * n + i1;
            float w = fr.W;
            float v00 = a[o00] + (b[o00] - a[o00]) * w, v10 = a[o10] + (b[o10] - a[o10]) * w;
            float v01 = a[o01] + (b[o01] - a[o01]) * w, v11 = a[o11] + (b[o11] - a[o11]) * w;
            float r0 = v00 + (v10 - v00) * fx, r1 = v01 + (v11 - v01) * fx;
            return r0 + (r1 - r0) * fz;
        }

        void Cell(int c, double x, double z, out int i0, out int j0, out float fx, out float fz)
        {
            var cc = Cascades[c];
            double gx = x / cc.L * cc.N, gz = z / cc.L * cc.N;
            double fi = Math.Floor(gx), fj = Math.Floor(gz);
            fx = (float)(gx - fi); fz = (float)(gz - fj);
            int msk = cc.N - 1;
            i0 = (int)((long)fi & msk); j0 = (int)((long)fj & msk);
        }

        /// <summary>The shore / depth factor of each ridden cascade at the undisplaced point (x, z) (open water at the reference
        /// depth: 1), and the depth there.</summary>
        void Factors(OceanSpectrum sp, double x, double z, out double f0, out double f1, out double depth)
        {
            double aw = 1, asw = 1, h = sp.RefDepth;
            if (_grid != null) _grid.Fields(x, z, sp.RefDepth, out aw, out asw, out h);
            double hs = Math.Min(Math.Max(h, 0), sp.RefDepth), cap = sp.CapCoef * hs;
            f0 = Factor(sp, 0, aw, asw, hs, cap); f1 = Factor(sp, 1, aw, asw, hs, cap);
            depth = h;
        }

        static double Factor(OceanSpectrum sp, int c, double aw, double asw, double hs, double cap)
        {
            double a = aw + (asw - aw) * sp.SwellShare[c];
            return a * Math.Min(SimMath.Clamp(SeaSpectrum.Shoaling(sp.KMean[c], hs) * sp.InvKsRef[c], 0, SeaField.MaxShoal), cap);
        }

        /// <summary>Shore-only factors (wind sea, swell) at (x, z), as SeaField.BandFactors (no time).</summary>
        public void BandFactors(double x, double z, out double fw, out double fs, out double depth)
        {
            var sp = Spectrum;
            double aw = 1, asw = 1, h = sp.RefDepth;
            if (_grid != null) _grid.Fields(x, z, sp.RefDepth, out aw, out asw, out h);
            double hs = Math.Min(Math.Max(h, 0), sp.RefDepth), cap = sp.CapCoef * hs;
            fw = Factor(sp, 1, aw, aw, hs, cap); fs = Factor(sp, 0, asw, asw, hs, cap);
            depth = h;
        }

        // displacement D and its Jacobian terms at the undisplaced point (px, pz), factors held
        void DispJ(in Frame fr, double px, double pz, double f0, double f1, out double ox, out double oy, out double oz,
            out double xx, out double xz, out double zz, out double yx, out double yz)
        {
            ox = oy = oz = xx = xz = zz = yx = yz = 0;
            for (int c = 0; c < 2; c++)
            {
                double f = c == 0 ? f0 : f1;
                if (f == 0) continue;
                Cell(c, px, pz, out int i0, out int j0, out float fx, out float fz);
                ox += f * Sample(fr, c, OceanCascade.FDx, i0, j0, fx, fz);
                oy += f * Sample(fr, c, OceanCascade.FDy, i0, j0, fx, fz);
                oz += f * Sample(fr, c, OceanCascade.FDz, i0, j0, fx, fz);
                xx += f * Sample(fr, c, OceanCascade.FJxx, i0, j0, fx, fz);
                zz += f * Sample(fr, c, OceanCascade.FJzz, i0, j0, fx, fz);
                xz += f * Sample(fr, c, OceanCascade.FJxz, i0, j0, fx, fz);
                yx += f * Sample(fr, c, OceanCascade.FSx, i0, j0, fx, fz);
                yz += f * Sample(fr, c, OceanCascade.FSz, i0, j0, fx, fz);
            }
        }

        /// <summary>Newton steps on p + D(p) = (x, z).</summary>
        public int SolveIterations = 4;

        void Solve(in Frame fr, double x, double z, out double px, out double pz, out double f0, out double f1, out double depth,
            out double oy, out double xx, out double xz, out double zz, out double yx, out double yz)
        {
            px = x; pz = z;
            Factors(fr.Sp, px, pz, out f0, out f1, out depth);
            DispJ(fr, px, pz, f0, f1, out double ox, out oy, out double oz, out xx, out xz, out zz, out yx, out yz);
            for (int it = 0; it < SolveIterations; it++)
            {
                double rx = px + ox - x, rz = pz + oz - z;
                if (rx * rx + rz * rz < 1e-12) break;
                double j11 = 1 + xx, j12 = xz, j21 = xz, j22 = 1 + zz, det = j11 * j22 - j12 * j21;
                if (det > 0.15) { px -= (j22 * rx - j12 * rz) / det; pz -= (j11 * rz - j21 * rx) / det; }
                else { px = x - ox; pz = z - oz; }
                Factors(fr.Sp, px, pz, out f0, out f1, out depth);
                DispJ(fr, px, pz, f0, f1, out ox, out oy, out oz, out xx, out xz, out zz, out yx, out yz);
            }
        }

        /// <summary>The forward map at the undisplaced point (what the shader's vertex stage does to a vertex at p).</summary>
        public void Displace(double px, double pz, double t, out double ox, out double oy, out double oz)
        {
            var fr = Bracket(t);
            Factors(fr.Sp, px, pz, out double f0, out double f1, out _);
            DispJ(fr, px, pz, f0, f1, out ox, out oy, out oz, out _, out _, out _, out _, out _);
        }

        /// <summary>Surface height at world (x, z), time t.</summary>
        public double HeightAt(double x, double z, double t)
        {
            var fr = Bracket(t);
            Solve(fr, x, z, out _, out _, out _, out _, out _, out double oy, out _, out _, out _, out _, out _);
            return oy;
        }

        /// <summary>The full query: height, normal, crest factor, orbital velocity, depth and shore terms.</summary>
        public void Sample(double x, double z, double t, out WaveSample s)
        {
            s = default;
            var fr = Bracket(t);
            Solve(fr, x, z, out double px, out double pz, out double f0, out double f1, out double depth,
                out double oy, out double xx, out double xz, out double zz, out double yx, out double yz);
            s.SourceX = px; s.SourceZ = pz; s.Depth = depth; s.Attenuation = f1; s.SwellAttenuation = f0;
            s.Shelter = _grid != null ? _grid.ShelterAt(x, z) : 1;
            s.Height = oy;
            double tx0 = 1 + xx, tx1 = yx, tx2 = xz, tz0 = xz, tz1 = yz, tz2 = 1 + zz;
            double nx = tz1 * tx2 - tz2 * tx1, ny = tz2 * tx0 - tz0 * tx2, nz = tz0 * tx1 - tz1 * tx0;
            double il = 1 / Math.Max(SimMath.Hypot(nx, ny, nz), 1e-12);
            if (ny < 0) il = -il;
            s.Normal = new V3(nx * il, ny * il, nz * il);
            s.CrestFactor = SimMath.Clamp(1 - ((1 + xx) * (1 + zz) - xz * xz), 0, 1);
            Velocity(fr, x, oy, z, out double vx, out double vy, out double vz);
            s.OrbitalVelocity = new V3(vx, vy, vz);
        }

        /// <summary>Water particle velocity at (x, y, z), t: per cascade, at depth y below the mean surface (y ≥ 0 reads the
        /// surface), times the cascade's shore factor at (x, z).</summary>
        public void VelocityAt(double x, double y, double z, double t, out double vx, out double vy, out double vz)
        {
            var fr = Bracket(t);
            Velocity(fr, x, y, z, out vx, out vy, out vz);
        }

        /// <summary>∂/∂t of VelocityAt: the query blends grids n and n+1 linearly in time, so its rate is their difference over Step.</summary>
        public void AccelerationAt(double x, double y, double z, double t, out double ax, out double ay, out double az)
        {
            var fr = Bracket(t);
            fr.W = 0; Velocity(fr, x, y, z, out double x0, out double y0, out double z0);
            fr.W = 1; Velocity(fr, x, y, z, out double x1, out double y1, out double z1);
            double r = 1 / Step;
            ax = (x1 - x0) * r; ay = (y1 - y0) * r; az = (z1 - z0) * r;
        }

        void Velocity(in Frame fr, double x, double y, double z, out double vx, out double vy, out double vz)
        {
            var sp = fr.Sp;
            Factors(sp, x, z, out double f0, out double f1, out double depth);
            double yy = Math.Max(Math.Min(0, y), -Math.Max(0.3, depth));
            vx = vy = vz = 0;
            // cascade 0: the surface field, decaying as e^{k̄ y}
            if (f0 != 0)
            {
                Cell(0, x, z, out int i0, out int j0, out float fx, out float fz);
                double d = f0 * Math.Exp(sp.KMean[0] * yy);
                vx += d * Sample(fr, 0, OceanCascade.FU0, i0, j0, fx, fz);
                vz += d * Sample(fr, 0, OceanCascade.FV0, i0, j0, fx, fz);
                vy += d * Sample(fr, 0, OceanCascade.FW0, i0, j0, fx, fz);
            }
            // cascade 1: the surface and VelDepth fields, blended along the decay of its mean k (exact at both depths)
            if (f1 != 0)
            {
                Cell(1, x, z, out int i0, out int j0, out float fx, out float fz);
                double k = sp.KMean[1], y1 = -sp.VelDepth;
                double u0 = Sample(fr, 1, OceanCascade.FU0, i0, j0, fx, fz), v0 = Sample(fr, 1, OceanCascade.FV0, i0, j0, fx, fz), w0 = Sample(fr, 1, OceanCascade.FW0, i0, j0, fx, fz);
                double u1 = Sample(fr, 1, OceanCascade.FU1, i0, j0, fx, fz), v1 = Sample(fr, 1, OceanCascade.FV1, i0, j0, fx, fz), w1 = Sample(fr, 1, OceanCascade.FW1, i0, j0, fx, fz);
                double ux, uy, uz;
                if (yy >= y1)
                {
                    double den = 1 - Math.Exp(k * y1), b = den > 1e-9 ? (1 - Math.Exp(k * yy)) / den : (y1 < 0 ? yy / y1 : 0);
                    ux = u0 + (u1 - u0) * b; uz = v0 + (v1 - v0) * b; uy = w0 + (w1 - w0) * b;
                }
                else { double e = Math.Exp(k * (yy - y1)); ux = u1 * e; uz = v1 * e; uy = w1 * e; }
                vx += f1 * ux; vz += f1 * uz; vy += f1 * uy;
            }
        }

        /// <summary>The highest crest to expect (about 1.6 × Hs/2 + the swell), for shading scales.</summary>
        public double Crest() => 0.8 * HsTotal;

        // ------------------------------------------------------------------------------------------------ GPU
        // The shader draws the same grids: per ridden cascade c a displacement texture D (RGBA float: Dx, Dy, Dz, Jxz; read
        // with Load and exact bilinear weights in the vertex stage, as Sample reads the arrays) and a normal texture (RGBA half
        // mip chain: Sx, Sz, Jxx, Jzz; filtered in the fragment stage); the detail cascade one RG half mip chain (Sx, Sz).
        // Two of each (grids n and n+1), blended by the same weight as a query at the render time.
        /// <summary>Floats in FillGpu's uniform block (10 float4):
        ///   [0] (1 = on, blend weight, cap coefficient, reference depth)
        ///   [1..3] per cascade (N / L, origin grid x, origin grid z, N)
        ///   [4..5] per ridden cascade (mean k, 1/Ks_ref, swell share, slope variance)
        ///   [6] (detail slope variance, 1 = detail on, 0, 0)
        ///   [7..8] cascades 3 and 4 as [1..3]
        ///   [9] (cascade 3 slope variance, cascade 4 slope variance, 1 = the two finer cascades on, 0)</summary>
        public const int GpuFloats = 40;

        /// <summary>The grid index at or before t and the blend weight toward the next.</summary>
        public static long GridIndex(double t, out float w)
        {
            double u = t / Step;
            long n = (long)Math.Floor(u);
            w = (float)(u - n);
            return n;
        }

        /// <summary>The uniforms for drawing the grids (nA, nA + 1) with the mesh origin (ox, oz) (web frame). The blend weight
        /// (cfg[1]) is the caller's: it knows which texture holds which grid. Main thread.</summary>
        public void FillGpu(long nA, double ox, double oz, float[] cfg)
        {
            int a = Need(nA, -1);
            OceanSpectrum sp;
            lock (_gate) { _pinA = a; sp = _spec[_slots[a].Spec]; }
            cfg[0] = 1; cfg[1] = 0; cfg[2] = (float)sp.CapCoef; cfg[3] = (float)sp.RefDepth;
            for (int c = 0; c < Cascades.Length; c++)
            {
                var cc = Cascades[c];
                double nl = cc.N / cc.L, gx = ox * nl, gz = oz * nl;
                gx -= cc.N * Math.Floor(gx / cc.N); gz -= cc.N * Math.Floor(gz / cc.N);
                int o = c < 3 ? 4 + 4 * c : 28 + 4 * (c - 3);
                cfg[o] = (float)nl; cfg[o + 1] = (float)gx; cfg[o + 2] = (float)gz; cfg[o + 3] = cc.N;
            }
            for (int c = 0; c < 2; c++)
            {
                int o = 16 + 4 * c;
                cfg[o] = (float)sp.KMean[c]; cfg[o + 1] = (float)sp.InvKsRef[c]; cfg[o + 2] = (float)sp.SwellShare[c]; cfg[o + 3] = (float)sp.SlopeVar[c];
            }
            cfg[24] = (float)sp.SlopeVar[2]; cfg[25] = _detail ? 1 : 0; cfg[26] = 0; cfg[27] = 0;
            cfg[36] = (float)sp.SlopeVar[3]; cfg[37] = (float)sp.SlopeVar[4]; cfg[38] = _detail ? 1 : 0; cfg[39] = 0;
        }

        /// <summary>Length of a mip chain of an n² texture with `ch` channels (elements).</summary>
        public static int MipChainLength(int n, int ch) { int t = 0; for (int s = n; s >= 1; s >>= 1) t += s * s * ch; return t; }
        /// <summary>Offset of mip `level` in such a chain.</summary>
        public static int MipOffset(int n, int ch, int level) { int t = 0, s = n; for (int l = 0; l < level; l++, s >>= 1) t += s * s * ch; return t; }


        /// <summary>Pack grid n of cascade c for upload. Ridden cascades: d = N²·4 floats (Dx, Dy, Dz, Jxz) and nrm = the half
        /// mip chain of (Sx, Sz, Jxx, Jzz); the detail cascade: nrm = the half mip chain of (Sx, Sz), d unused. Main thread.
        /// Copies what the computing thread packed (Compute); packs here only if the detail switch changed since.</summary>
        public void PackGrid(long n, int c, float[] d, ushort[] nrm)
        {
            int si = Need(n, -1);
            lock (_gate) _pinA = si;
            var s = _slots[si]; var cc = Cascades[c];
            if (s.Packed && s.PackedDetail == _detail)
            {
                if (cc.Ridden) Array.Copy(s.PD[c], d, s.PD[c].Length);
                Array.Copy(s.PN[c], nrm, s.PN[c].Length);
                return;
            }
            PackNrm(s.F[c], cc, _detail, d, nrm, MipScratch(-1));
        }

        /// <summary>Pack the second moments of cascade c's slope at grid n for LEAN mapping: the half mip chain of (Sx², Sz², SxSz, 0),
        /// box-filtered like the slopes themselves, so mip(Sx²) − mip(Sx)² is the slope variance inside a pixel's footprint
        /// (Olano and Baker 2010). Zero when the detail cascades are off. mom = MipChainLength(N, 4) elements. Main thread.</summary>
        public void PackMoments(long n, int c, ushort[] mom)
        {
            var cc = Cascades[c];
            if (!cc.Ridden && !_detail) { Array.Clear(mom, 0, MipChainLength(cc.N, 4)); return; }
            int si = Need(n, -1);
            lock (_gate) _pinA = si;
            var s = _slots[si];
            if (s.Packed && s.PackedDetail == _detail) { Array.Copy(s.PM[c], mom, s.PM[c].Length); return; }
            PackMom(s.F[c], cc, _detail, mom, MipScratch(-1));
        }

        // the packing itself: thread-safe given its own scratch mf (>= N²·4 floats)
        static void PackNrm(float[][] f, OceanCascade cc, bool detail, float[] d, ushort[] nrm, float[] mf)
        {
            int nn = cc.N, m = nn * nn, ch = cc.Ridden ? 4 : 2;
            if (cc.Ridden)
            {
                float[] dx = f[OceanCascade.FDx], dy = f[OceanCascade.FDy], dz = f[OceanCascade.FDz], jxz = f[OceanCascade.FJxz];
                float[] sx = f[OceanCascade.FSx], sz = f[OceanCascade.FSz], jxx = f[OceanCascade.FJxx], jzz = f[OceanCascade.FJzz];
                for (int i = 0; i < m; i++)
                {
                    int o = 4 * i;
                    d[o] = dx[i]; d[o + 1] = dy[i]; d[o + 2] = dz[i]; d[o + 3] = jxz[i];
                    mf[o] = sx[i]; mf[o + 1] = sz[i]; mf[o + 2] = jxx[i]; mf[o + 3] = jzz[i];
                }
            }
            else
            {
                float[] sx = f[OceanCascade.FSx], sz = f[OceanCascade.FSz];
                for (int i = 0; i < m; i++) { mf[2 * i] = detail ? sx[i] : 0; mf[2 * i + 1] = detail ? sz[i] : 0; }
            }
            MipChain(mf, nn, ch, nrm);
        }

        static void PackMom(float[][] f, OceanCascade cc, bool detail, ushort[] mom, float[] mf)
        {
            int nn = cc.N, m = nn * nn;
            if (!cc.Ridden && !detail) { Array.Clear(mom, 0, MipChainLength(nn, 4)); return; }
            float[] sx = f[OceanCascade.FSx], sz = f[OceanCascade.FSz];
            for (int i = 0; i < m; i++)
            {
                int o = 4 * i;
                mf[o] = sx[i] * sx[i]; mf[o + 1] = sz[i] * sz[i]; mf[o + 2] = sx[i] * sz[i]; mf[o + 3] = 0;
            }
            MipChain(mf, nn, 4, mom);
        }

        // level 0, then box-filtered levels (the float averages are kept in place at the head of mf)
        static void MipChain(float[] mf, int nn, int ch, ushort[] dst)
        {
            int m = nn * nn;
            for (int i = 0; i < m * ch; i++) dst[i] = Half(mf[i]);
            int size = nn, off = m * ch;
            while (size > 1)
            {
                int h = size >> 1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < h; x++)
                        for (int k = 0; k < ch; k++)
                        {
                            float v = 0.25f * (mf[((2 * y) * size + 2 * x) * ch + k] + mf[((2 * y) * size + 2 * x + 1) * ch + k]
                                             + mf[((2 * y + 1) * size + 2 * x) * ch + k] + mf[((2 * y + 1) * size + 2 * x + 1) * ch + k]);
                            mf[(y * h + x) * ch + k] = v;   // reads stay ahead of writes (row 2y >= y)
                            dst[off + (y * h + x) * ch + k] = Half(v);
                        }
                off += h * h * ch;
                size = h;
            }
        }

        [StructLayout(LayoutKind.Explicit)] struct Bits { [FieldOffset(0)] public float F; [FieldOffset(0)] public uint U; }

        /// <summary>IEEE half (round to nearest; overflow → ±inf, NaN not expected).</summary>
        public static ushort Half(float v)
        {
            var b = new Bits { F = v };
            uint u = b.U, sign = (u >> 16) & 0x8000u, mant = u & 0x7fffffu;
            int exp = (int)((u >> 23) & 0xff) - 127 + 15;
            if (exp <= 0)
            {
                if (exp < -10) return (ushort)sign;
                mant |= 0x800000u;
                int shift = 14 - exp;
                uint h = mant >> shift;
                if (((mant >> (shift - 1)) & 1u) != 0) h++;
                return (ushort)(sign | h);
            }
            if (exp >= 31) return (ushort)(sign | 0x7c00u);
            uint hm = mant >> 13;
            if ((mant & 0x1000u) != 0) { hm++; if (hm == 0x400u) { hm = 0; exp++; if (exp >= 31) return (ushort)(sign | 0x7c00u); } }
            return (ushort)(sign | ((uint)exp << 10) | hm);
        }
    }
}

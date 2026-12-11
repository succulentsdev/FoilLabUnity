// SeaField.cs — the multi-band sea behind WaveSpectrum.Sea: ONE surface that the hull, the foils and the water shader all use.
//
// Slots (at most MaxSlots = 32, the shader's uSeaA / uSeaB arrays), in this order:
//   [0, SwellCount)                      swell        (band 1)  displaced, ridden
//   [SwellCount, Displaced)              wind sea     (band 0)  displaced, ridden
//   [Displaced, Count)                   detail       (band 2)  NORMAL-ONLY in the shader: never displaces, never ridden
// Every displaced slot is in both the physics and the drawn surface (no low-pass, no visual-only displacement), so the
// waterline the boat rides IS the drawn one; the hull averages short waves itself by integrating over its stations.
//
// Each slot is a Gerstner wave: undisplaced point p -> p + F_b(p)·(−ha·d·sinθ, a·cosθ),  θ = k·(d·p) − ωt + φ.
// Amplitudes: the JONSWAP wind sea for (U10, fetch), scaled to the fetch-limited growth law's Hs (2.3 m fully developed at
// 20 kt), and a JONSWAP-shaped swell scaled to its Hs, each integrated over the
// slot's frequency band (edge slots take the tails, so Hs is right even when the peak is outside the band), times the TMA depth
// factor for the reference depth, capped at H/λ = 1/7 per slot; Σ k·ha over the displaced slots is capped at MaxKH.
// Dispersion ω² = g·k·tanh(k·h_ref).
//
// Shore, fetch and depth (F_b, per band, evaluated at the undisplaced point p exactly as FoilLabGerstner.hlsl does):
//   F_b(p) = A_b(p) · min( clamp(Ks(k0_b, h) / Ks(k0_b, h_ref), 0, MaxShoal),  0.78·h / Hs_total )
// A_b = the ShelterGrid's wind (fetch shelter) or swell (swell shadow) attenuation, both × the 0.5 m depth fade; h = the grid's
// bilinear depth (h_ref off the grid or without one); Ks = Green's-law shoaling; the last term is the depth-limited breaking
// cap. In open water at the reference depth F_b = 1 exactly.
//
// GPU: FillGpu packs the slots with the phase evaluated in double at the render time and re-based on an origin near the camera
// (θ = k·d·(p − o) + φ'), so the shader never sees a large float time or position: the drawn and ridden surfaces agree to
// float rounding at any session length. Allocates nothing after construction.
using System;

namespace FoilLab.Sim
{
    public sealed class SeaField
    {
        public const int MaxSlots = 32, MaxDisplaced = 24, MaxSwell = 6;
        public const int BandWind = 0, BandSwell = 1, BandDetail = 2;
        /// <summary>Per-slot H/λ cap (Stokes limit 1/7 → a ≤ λ/14).</summary>
        public const double MaxAmpOverLam = 1.0 / 14;
        /// <summary>Depth-limited breaking: H ≤ 0.78·h (McCowan).</summary>
        public const double Breaking = 0.78;
        /// <summary>Largest shoaling gain relative to the reference depth.</summary>
        public const double MaxShoal = 2;
        /// <summary>Floats per slot in each of FillGpu's two arrays, and in the config array.</summary>
        public const int GpuStride = 4, GpuConfig = 12;
        const double G = SimMath.G, TwoPi = 2 * Math.PI;

        // slots (struct of arrays)
        public readonly double[] Lam = new double[MaxSlots], K = new double[MaxSlots], Om = new double[MaxSlots];
        public readonly double[] Dx = new double[MaxSlots], Dz = new double[MaxSlots], A = new double[MaxSlots], Ha = new double[MaxSlots];
        public readonly double[] Ph = new double[MaxSlots], Off = new double[MaxSlots];
        public readonly int[] Band = new int[MaxSlots];
        readonly double[] _lam0 = new double[MaxSlots], _energy = new double[MaxSlots], _r1 = new double[MaxSlots];

        public SeaStateParams Params { get; private set; }
        public int SwellCount { get; private set; }
        public int WindCount { get; private set; }
        public int DetailCount { get; private set; }
        public int Displaced => SwellCount + WindCount;
        public int Count => SwellCount + WindCount + DetailCount;

        /// <summary>Significant heights (m) of the bands at the reference depth, and their peak deep-water wavenumbers.</summary>
        public double HsWind { get; private set; }
        public double HsSwell { get; private set; }
        public double HsTotal { get; private set; }
        public double K0Wind { get; private set; }
        public double K0Swell { get; private set; }
        public double RefDepth { get; private set; } = 30;
        public double InvKsRefWind { get; private set; } = 1;
        public double InvKsRefSwell { get; private set; } = 1;
        /// <summary>Breaking cap coefficient 0.78 / Hs_total (the cap is CapCoef·h).</summary>
        public double CapCoef { get; private set; } = 1e6;
        public double SwellToward { get; private set; }
        public int Revision { get; private set; }

        ShelterGrid _grid;
        SeaConditions _built;
        double _builtAmp = double.NaN, _builtLen = double.NaN, _builtToward = double.NaN;
        bool _dirty = true;

        public SeaField() : this(SeaStateParams.Lake()) { }
        public SeaField(in SeaStateParams p) { Configure(p); }

        public ShelterGrid Grid => _grid;
        public void SetGrid(ShelterGrid g) { _grid = g; }

        /// <summary>Lay out the slots for a sea state: wavelengths (geometric per band, long to short), seeded direction offsets
        /// and phases. Amplitudes follow at the next Rebuild.</summary>
        public void Configure(in SeaStateParams raw)
        {
            var p = raw.Sanitized();
            Params = p;
            SwellCount = p.SwellSlots; WindCount = p.WindSlots; DetailCount = p.DetailSlots;
            uint seed = 0x5ea0u + (uint)p.Regime * 7919u;
            int s = 0;
            for (int j = 0; j < SwellCount; j++, s++)
                Slot(s, BandSwell, Geo(p.SwellLamMax, p.SwellLamMin, j, SwellCount), p.SwellSpreadDeg, j, SwellCount, ref seed);
            for (int j = 0; j < WindCount; j++, s++)
                Slot(s, BandWind, Geo(p.WindLamMax, p.WindLamMin, j, WindCount), p.WindSpreadDeg * (0.4 + 0.6 * j / Math.Max(1.0, WindCount - 1)), j, WindCount, ref seed);
            for (int j = 0; j < DetailCount; j++, s++)
                Slot(s, BandDetail, Geo(p.DetailLamMax, p.DetailLamMin, j, DetailCount), 75, j, DetailCount, ref seed);
            for (; s < MaxSlots; s++) { _lam0[s] = Lam[s] = 1; K[s] = TwoPi; Om[s] = Math.Sqrt(G * TwoPi); A[s] = Ha[s] = 0; Band[s] = BandDetail; Dx[s] = 1; Dz[s] = 0; }
            _dirty = true;
            Revision++;
        }

        static double Geo(double hi, double lo, int j, int n) => n <= 1 ? Math.Sqrt(hi * lo) : hi * Math.Pow(lo / hi, j / (double)(n - 1));

        void Slot(int s, int band, double lam, double spreadDeg, int j, int n, ref uint seed)
        {
            double r1 = Rnd(ref seed), r2 = Rnd(ref seed);
            Band[s] = band; _lam0[s] = Lam[s] = lam; _r1[s] = r1;
            // alternate sides of the mean heading; the longest wave of a band sits nearest it
            Off[s] = (j % 2 == 0 ? 1 : -1) * spreadDeg * SimMath.D2R * (j == 0 ? 0.15 : 0.3 + 0.7 * r1);
            Ph[s] = r2 * TwoPi;
        }

        static double Rnd(ref uint s) { unchecked { s = s * 1664525u + 1013904223u; } return (s + 0.5) / 4294967296.0; }

        /// <summary>Amplitudes for these conditions (when they changed) and headings (always). ampScale / lenScale are debug
        /// overrides (1 = physical). windToward: world angle the wind blows toward. Allocates nothing.</summary>
        public void Rebuild(in SeaConditions c, double windToward, double ampScale = 1, double lenScale = 1)
        {
            ampScale = SimMath.Clamp(double.IsNaN(ampScale) ? 1 : ampScale, 0, 4);
            lenScale = SimMath.Clamp(double.IsNaN(lenScale) ? 1 : lenScale, 0.4, 3);
            double U = Math.Max(0, double.IsNaN(c.WindMs) ? 0 : c.WindMs);
            bool current = c.CurrentX != 0 || c.CurrentZ != 0 || _built.CurrentX != 0 || _built.CurrentZ != 0;
            if (_dirty || Math.Abs(U - _built.WindMs) > 0.02 || c.FetchM != _built.FetchM || c.DepthM != _built.DepthM
                || ampScale != _builtAmp || lenScale != _builtLen || c.CurrentX != _built.CurrentX || c.CurrentZ != _built.CurrentZ
                || (current && !(Math.Abs(Math.Sin(windToward - _builtToward)) < 0.01)))   // wind vs current: the angle matters
            {
                var cc = c; cc.WindMs = U;
                Spectral(cc, ampScale, lenScale, windToward);
                _built = cc; _builtAmp = ampScale; _builtLen = lenScale; _builtToward = windToward; _dirty = false;
                Revision++;
            }
            var p = Params;
            SwellToward = double.IsNaN(p.SwellTowardRad) ? windToward + p.SwellAngleFromWindDeg * SimMath.D2R : p.SwellTowardRad;
            for (int s = 0; s < Count; s++)
            {
                double ang = (Band[s] == BandSwell ? SwellToward : windToward) + Off[s];
                Dx[s] = Math.Cos(ang); Dz[s] = Math.Sin(ang);
            }
        }

        void Spectral(in SeaConditions c, double am, double ls, double windToward)
        {
            var p = Params;
            double h = Math.Max(0.5, double.IsNaN(c.DepthM) ? 30 : c.DepthM), U = c.WindMs, F = Math.Max(10, c.FetchM);
            RefDepth = h;
            for (int s = 0; s < Count; s++) { Lam[s] = _lam0[s] * ls; K[s] = TwoPi / Lam[s]; Om[s] = SeaSpectrum.Omega(K[s], h); }

            // wind sea: JONSWAP(U, F); the longest slot takes everything below it (down to half the peak), the detail band the rest
            double wpW = SeaSpectrum.PeakOmega(U, F);
            WindSpread(wpW);
            Bands(SwellCount, WindCount, 0, U, F, 0, p.WindGamma, Math.Min(0.5 * wpW, 0.5 * Om[SwellCount]), double.NaN);
            {   // the spectrum gives the shape, the growth law the height (JONSWAP alone overshoots PM when fully developed)
                double m0 = 0; for (int s = SwellCount; s < SwellCount + WindCount; s++) m0 += _energy[s];
                double hs = SeaSpectrum.WindSeaHs(U, F), sc = m0 > 0 ? (hs / 4) * (hs / 4) / m0 : 0;
                for (int s = SwellCount; s < SwellCount + WindCount; s++) _energy[s] *= sc;
            }
            int d0 = Displaced;
            if (DetailCount > 0)
            {
                double wTop = Math.Sqrt(Om[d0 - 1] * Om[d0]);
                Bands(d0, DetailCount, 0, Math.Max(U, p.DetailMinWindMs), F, 0, p.WindGamma, wTop, double.NaN);
            }
            // swell: the JONSWAP shape about Tp, every tail folded into the edge slots, scaled to SwellHs
            double wpS = TwoPi / p.SwellTp;
            if (SwellCount > 0)
            {
                Bands(0, SwellCount, 1, 0, 0, wpS, p.SwellGamma, Math.Min(0.3 * wpS, 0.5 * Om[0]), Math.Max(4 * wpS, 2 * Om[SwellCount - 1]));
                double m0 = 0; for (int s = 0; s < SwellCount; s++) m0 += _energy[s];
                double sc = m0 > 0 ? (p.SwellHs / 4) * (p.SwellHs / 4) / m0 : 0;
                for (int s = 0; s < SwellCount; s++) _energy[s] *= sc;
            }
            double ew = 0, es = 0, kh = 0;
            for (int s = 0; s < Count; s++)
            {
                double a = Math.Sqrt(2 * _energy[s] * SeaSpectrum.DepthFactor(Om[s], h)) * am;
                if (s < d0) a *= CurrentFactor(s, c.CurrentX, c.CurrentZ, windToward);
                a = Math.Min(a, MaxAmpOverLam * Lam[s]);
                A[s] = a; Ha[s] = p.Choppiness * a;
                if (Band[s] == BandWind) ew += a * a; else if (Band[s] == BandSwell) es += a * a;
                if (s < d0) kh += K[s] * Ha[s];
            }
            if (kh > p.MaxKH) { double f = p.MaxKH / kh; for (int s = 0; s < d0; s++) Ha[s] *= f; }
            HsWind = 4 * Math.Sqrt(ew / 2); HsSwell = 4 * Math.Sqrt(es / 2); HsTotal = Math.Sqrt(HsWind * HsWind + HsSwell * HsSwell);
            K0Wind = wpW * wpW / G; K0Swell = wpS * wpS / G;
            InvKsRefWind = 1 / SeaSpectrum.Shoaling(K0Wind, h);
            InvKsRefSwell = SwellCount > 0 ? 1 / SeaSpectrum.Shoaling(K0Swell, h) : 1;
            CapCoef = Breaking / Math.Max(HsTotal, 0.01);
        }

        /// <summary>Wave-current amplitude factor (wave action, deep water, wavelength change ignored): 1/sqrt(1 + 2U/c) for the
        /// current U along slot s's direction and its phase speed c; held in [0.75, 1.6] (an opposing current near c/4 blocks
        /// the wave, where the steepness cap takes over). 1 exactly with no current.</summary>
        double CurrentFactor(int s, double cx, double cz, double windToward)
        {
            if (cx == 0 && cz == 0) return 1;
            double ang = (Band[s] == BandSwell ? (double.IsNaN(Params.SwellTowardRad) ? windToward + Params.SwellAngleFromWindDeg * SimMath.D2R : Params.SwellTowardRad) : windToward) + Off[s];
            double ua = cx * Math.Cos(ang) + cz * Math.Sin(ang), c = Om[s] / K[s];
            return SimMath.Clamp(1 / Math.Sqrt(Math.Max(0.2, 1 + 2 * ua / c)), 0.75, 1.6);
        }

        /// <summary>Directional spread of the wind sea about its peak (Mitsuyasu-like): the slots near the spectral peak sit within
        /// a fifth of the band's spread of the wind, so the dominant waves run as long-crested trains; the spread opens to the full
        /// band value for slots 2.5× off the peak frequency (short chop stays short-crested and confused).</summary>
        void WindSpread(double wp)
        {
            var p = Params;
            double ln = Math.Log(2.5);
            for (int j = 0; j < WindCount; j++)
            {
                int s = SwellCount + j;
                double x = wp > 0 ? Math.Abs(Math.Log(Om[s] / wp)) / ln : 1;
                double g = 0.2 + 0.8 * SimMath.Clamp(x, 0, 1);
                Off[s] = (j % 2 == 0 ? 1 : -1) * p.WindSpreadDeg * SimMath.D2R * g * (0.4 + 0.6 * _r1[s]);
            }
        }

        // energy per slot over [s0, s0 + n): band edges at the geometric mid-frequencies; loEdge / hiEdge (NaN = mirrored) widen the ends
        void Bands(int s0, int n, int kind, double U, double F, double wp, double gamma, double loEdge, double hiEdge)
        {
            for (int j = 0; j < n; j++)
            {
                int s = s0 + j;
                double w = Om[s];
                double wPrev = j > 0 ? Om[s - 1] : double.NaN, wNext = j < n - 1 ? Om[s + 1] : double.NaN;
                double lo = j > 0 ? Math.Sqrt(wPrev * w) : n > 1 ? w * w / Math.Sqrt(w * Om[s + 1]) : w / 1.2;
                double hi = j < n - 1 ? Math.Sqrt(w * wNext) : n > 1 ? w * w / Math.Sqrt(Om[s - 1] * w) : w * 1.2;
                if (j == 0 && !double.IsNaN(loEdge)) lo = Math.Min(lo, loEdge);
                if (j == n - 1 && !double.IsNaN(hiEdge)) hi = Math.Max(hi, hiEdge);
                // wide edge bands: more Simpson intervals so a peak inside them is resolved
                int intervals = hi / lo > 1.6 ? 48 : 16;
                _energy[s] = SeaSpectrum.Integrate(kind, lo, hi, U, F, wp, gamma, intervals);
            }
        }

        // ------------------------------------------------------------------------------------------------ shore / depth factors
        /// <summary>The wind-sea and swell amplitude factors at the undisplaced point (x, z), and the depth there.</summary>
        public void BandFactors(double x, double z, out double fw, out double fs, out double depth)
        {
            double aw = 1, asw = 1, h = RefDepth;
            if (_grid != null) _grid.Fields(x, z, RefDepth, out aw, out asw, out h);
            // the spectrum is set at RefDepth, so water deeper than that leaves it as it is (factor 1); shallower water shoals it
            double hs = Math.Min(Math.Max(h, 0), RefDepth), cap = CapCoef * hs;
            fw = aw * Math.Min(SimMath.Clamp(SeaSpectrum.Shoaling(K0Wind, hs) * InvKsRefWind, 0, MaxShoal), cap);
            fs = asw * Math.Min(SimMath.Clamp(SeaSpectrum.Shoaling(K0Swell, hs) * InvKsRefSwell, 0, MaxShoal), cap);
            depth = h;
        }

        // ------------------------------------------------------------------------------------------------ surface
        /// <summary>Displacement D(p) with per-band factors, and its derivatives with the factors held (Newton's Jacobian).</summary>
        void DispJ(double px, double pz, double t, double fw, double fs, out double ox, out double oy, out double oz,
            out double xx, out double xz, out double zx, out double zz, out double yx, out double yz)
        {
            ox = oy = oz = xx = xz = zx = zz = yx = yz = 0;
            int n = Displaced;
            for (int i = 0; i < n; i++)
            {
                double f = Band[i] == BandSwell ? fs : fw;
                if (f == 0) continue;
                double k = K[i], dx = Dx[i], dz = Dz[i];
                double th = k * (dx * px + dz * pz) - Om[i] * t + Ph[i];
                double sn = Math.Sin(th), c = Math.Cos(th), ha = Ha[i] * f, a = A[i] * f;
                ox -= ha * dx * sn; oz -= ha * dz * sn; oy += a * c;
                double hk = ha * k * c, ak = a * k * sn;
                xx -= hk * dx * dx; xz -= hk * dx * dz; zx -= hk * dz * dx; zz -= hk * dz * dz;
                yx -= ak * dx; yz -= ak * dz;
            }
        }

        /// <summary>The forward map: displacement of the undisplaced point (px, pz) at time t, with its own band factors (what the
        /// shader's vertex stage does to a grid vertex at p).</summary>
        public void Displace(double px, double pz, double t, out double ox, out double oy, out double oz)
        {
            BandFactors(px, pz, out double fw, out double fs, out _);
            DispJ(px, pz, t, fw, fs, out ox, out oy, out oz, out _, out _, out _, out _, out _, out _);
        }

        /// <summary>Newton steps on p + D(p) = (x, z); 3 lands well under a millimetre for MaxKH seas.</summary>
        public int SolveIterations = 3;

        void Solve(double x, double z, double t, out double px, out double pz, out double fw, out double fs, out double depth,
            out double ox, out double oy, out double oz, out double xx, out double xz, out double zx, out double zz, out double yx, out double yz)
        {
            px = x; pz = z;
            BandFactors(px, pz, out fw, out fs, out depth);
            DispJ(px, pz, t, fw, fs, out ox, out oy, out oz, out xx, out xz, out zx, out zz, out yx, out yz);
            for (int it = 0; it < SolveIterations; it++)
            {
                double rx = px + ox - x, rz = pz + oz - z;
                if (rx * rx + rz * rz < 1e-12) break;
                double j11 = 1 + xx, j12 = xz, j21 = zx, j22 = 1 + zz, det = j11 * j22 - j12 * j21;
                if (det > 0.15) { px -= (j22 * rx - j12 * rz) / det; pz -= (j11 * rz - j21 * rx) / det; }
                else { px = x - ox; pz = z - oz; }
                BandFactors(px, pz, out fw, out fs, out depth);
                DispJ(px, pz, t, fw, fs, out ox, out oy, out oz, out xx, out xz, out zx, out zz, out yx, out yz);
            }
        }

        /// <summary>Surface height at world (x, z), time t: the drawn surface (the shader's vertex displacement), inverted.</summary>
        public double HeightAt(double x, double z, double t)
        {
            if (Displaced == 0) return 0;
            Solve(x, z, t, out _, out _, out _, out _, out _, out _, out double oy, out _, out _, out _, out _, out _, out _, out _);
            return oy;
        }

        /// <summary>The full query: height, analytic normal, crest factor, orbital velocity, depth and shore terms.</summary>
        public void Sample(double x, double z, double t, out WaveSample s)
        {
            s = default;
            Solve(x, z, t, out double px, out double pz, out double fw, out double fs, out double depth,
                out _, out double oy, out _, out double xx, out double xz, out double zx, out double zz, out double yx, out double yz);
            s.SourceX = px; s.SourceZ = pz; s.Depth = depth; s.Attenuation = fw; s.SwellAttenuation = fs;
            s.Shelter = _grid != null ? _grid.ShelterAt(x, z) : 1;
            s.Height = oy;
            double tx0 = 1 + xx, tx1 = yx, tx2 = zx, tz0 = xz, tz1 = yz, tz2 = 1 + zz;
            double nx = tz1 * tx2 - tz2 * tx1, ny = tz2 * tx0 - tz0 * tx2, nz = tz0 * tx1 - tz1 * tx0;
            double il = 1 / Math.Max(SimMath.Hypot(nx, ny, nz), 1e-12);
            if (ny < 0) il = -il;
            s.Normal = new V3(nx * il, ny * il, nz * il);
            s.CrestFactor = SimMath.Clamp(1 - ((1 + xx) * (1 + zz) - xz * zx), 0, 1);
            VelocityAt(x, oy, z, t, out double vx, out double vy, out double vz);
            s.OrbitalVelocity = new V3(vx, vy, vz);
        }

        /// <summary>Water particle velocity at (x, y, z): finite-depth linear theory over the local depth, with the band factors.</summary>
        public void VelocityAt(double x, double y, double z, double t, out double vx, out double vy, out double vz)
        {
            BandFactors(x, z, out double fw, out double fs, out double depth);
            double h = Math.Max(0.3, depth), yy = Math.Max(Math.Min(0, y), -h), ax = 0, ay = 0, az = 0;
            int n = Displaced;
            for (int i = 0; i < n; i++)
            {
                double f = Band[i] == BandSwell ? fs : fw;
                if (f == 0 || A[i] == 0) continue;
                double k = K[i], th = k * (Dx[i] * x + Dz[i] * z) - Om[i] * t + Ph[i], kh = k * h, ch, sh;
                if (kh > 20) { ch = sh = Math.Exp(k * yy); }
                else { double sk = Math.Sinh(kh); ch = Math.Cosh(k * (yy + h)) / sk; sh = Math.Sinh(k * (yy + h)) / sk; }
                double e = A[i] * f * Om[i], c = Math.Cos(th), sn = Math.Sin(th);
                ax += e * ch * c * Dx[i]; az += e * ch * c * Dz[i]; ay += e * sh * sn;
            }
            vx = ax; vy = ay; vz = az;
        }

        /// <summary>Σ a over the displaced slots (the highest crest possible).</summary>
        public double Crest() { double c = 0; for (int i = 0; i < Displaced; i++) c += A[i]; return c; }

        // ------------------------------------------------------------------------------------------------ GPU
        /// <summary>Pack the shader's uniforms for render time t (s) and origin (ox, oz) (web frame; the water mesh's own origin, so
        /// the shader works with small local coordinates). a / b: MaxSlots·4 floats each, cfg: GpuConfig floats.
        ///   a[i] = (dir.x, dir.z, k, band)    b[i] = (amp, horizontal amp, φ' = φ + k·d·o − ω·t mod 2π, wavelength)
        ///   cfg  = (displaced, count, refDepth, capCoef,  k0Wind, k0Swell, 1/Ks_ref wind, 1/Ks_ref swell,  ox, oz, HsTotal, 1 = on)
        /// The shader's θ = k·d·(p − o) + φ' equals the CPU's k·d·p − ω·t + φ.</summary>
        public void FillGpu(double t, double ox, double oz, float[] a, float[] b, float[] cfg)
        {
            for (int i = 0; i < MaxSlots; i++)
            {
                int o = i * GpuStride;
                if (i >= Count) { a[o] = 1; a[o + 1] = 0; a[o + 2] = 0; a[o + 3] = BandDetail; b[o] = b[o + 1] = b[o + 2] = 0; b[o + 3] = 1; continue; }
                double ph = Ph[i] + K[i] * (Dx[i] * ox + Dz[i] * oz) - Om[i] * t;
                ph -= TwoPi * Math.Floor(ph / TwoPi);
                a[o] = (float)Dx[i]; a[o + 1] = (float)Dz[i]; a[o + 2] = (float)K[i]; a[o + 3] = Band[i];
                b[o] = (float)A[i]; b[o + 1] = (float)Ha[i]; b[o + 2] = (float)ph; b[o + 3] = (float)Lam[i];
            }
            cfg[0] = Displaced; cfg[1] = Count; cfg[2] = (float)RefDepth; cfg[3] = (float)CapCoef;
            cfg[4] = (float)K0Wind; cfg[5] = (float)K0Swell; cfg[6] = (float)InvKsRefWind; cfg[7] = (float)InvKsRefSwell;
            cfg[8] = (float)ox; cfg[9] = (float)oz; cfg[10] = (float)HsTotal; cfg[11] = 1;   // sea on
        }

        /// <summary>The `n` most energetic displaced slots (indices into the slot arrays, by amplitude), for the legacy 14-slot
        /// shaders (foam trails, the web-parity styles). Allocates nothing.</summary>
        public int Strongest(int[] idx, int n)
        {
            int m = 0, d = Displaced;
            for (int i = 0; i < d && m < n; i++) idx[m++] = i;
            for (int i = m; i < d; i++)
            {
                int w = 0; for (int j = 1; j < m; j++) if (A[idx[j]] < A[idx[w]]) w = j;
                if (A[i] > A[idx[w]]) idx[w] = i;
            }
            return m;
        }
    }
}

// WaveModel.cs — waves.js: the shared lake-wave model. One source of truth for the water shader and the physics, so the
// boat rides exactly the waves that are drawn. World frame: +y up, lake level y = 0 (the web build's frame; SimToUnity
// mirrors z for the scene). Each component is a Gerstner wave:
//   surface point p0 -> p0 + (−ha·dir·sinθ, a·cosθ),  θ = k·(dir·p0) − ωt + φ
// Spectra: Jonswap (look 40, the web default), Gerstner4 (look 36's four NW chop waves + short classic chop), Classic (the
// original 10-component calm / chop sea), Sea (SeaField.cs: the Lake / Bay / Open Ocean sea states, swell + wind-sea +
// normal-only detail bands from wind, fetch and depth, per-band shore damping and shoaling; the Unity build's default; the
// physics rides exactly the drawn surface). Near shore every spectrum is attenuated by a ShelterGrid when one is set
// (depth fade × fetch shelter), applied at the undisplaced point exactly as FoilLabGerstner.hlsl does.
using System;
using System.Collections.Generic;

namespace FoilLab.Sim
{
    public enum WaveSpectrum { Jonswap, Gerstner4, Classic, Sea }
    public enum WaveMode { Calm, Chop }

    /// <summary>What the physics needs from a sea (FoilSim samples it at hull points and foil sections).</summary>
    public interface IWaveField
    {
        bool PhysicsSync { get; }
        double HeightAt(double x, double z, double t, bool phys);
        void VelocityAt(double x, double y, double z, double t, bool phys, out double vx, out double vy, out double vz);
        /// <summary>∂u/∂t of the water at (x, y, z): in linear theory −∇p_dynamic/ρ, the wave's own pressure gradient (Froude–Krylov),
        /// so it fades with depth like the orbital velocity and points along the local slope in any direction.</summary>
        void AccelerationAt(double x, double y, double z, double t, bool phys, out double ax, out double ay, out double az);
        void SetPhysLength(double L);
        /// <summary>Height, normal, orbital velocity, crest factor and shore terms in one query (see WaveModel.SampleWave).</summary>
        void SampleWave(double x, double z, double t, bool phys, out WaveSample s);
    }

    public sealed class WaveModel : IWaveField
    {
        public const int NW = 14;   // shader / physics slots
        const double G = SimMath.G, D2R = SimMath.D2R, KT = SimMath.KT;
        static double Clamp(double v, double a, double b) => SimMath.Clamp(v, a, b);

        // [wavelength m, direction offset from the wind (deg), phase, calm amp m @14 kt, chop amp m @12.5 kt]
        static readonly double[][] COMP =
        {
            new[] { 9.0, 0, 0.0, 0.010, 0.045 }, new[] { 6.5, -12, 2.3, 0.012, 0.075 }, new[] { 5.2, 22, 1.7, 0.012, 0.060 },
            new[] { 4.0, -30, 4.2, 0.012, 0.045 }, new[] { 3.1, 40, 0.9, 0.011, 0.035 }, new[] { 2.4, -50, 2.9, 0.010, 0.025 },
            new[] { 1.7, 15, 5.1, 0.008, 0.016 }, new[] { 1.2, 65, 3.3, 0.005, 0.010 }, new[] { 0.8, -70, 0.4, 0.003, 0.006 },
            new[] { 0.5, 30, 1.1, 0.002, 0.004 },
        };
        static readonly double REF_CALM = 14 * KT, REF_CHOP = 12.5 * KT;

        /// <summary>look 36: four NW chop waves [wavelength, steepness Q, amplitude @10 kt, dir x, dir z].</summary>
        public static readonly double[][] WAVES =
        {
            new[] { 5.2, 0.16, 0.075, 0.71, 0.71 }, new[] { 3.4, 0.14, 0.048, 0.86, 0.51 },
            new[] { 2.1, 0.12, 0.028, 0.52, 0.85 }, new[] { 1.3, 0.10, 0.015, 0.78, 0.62 },
        };
        public const double PHYS_L = 2.6;
        public static double PhysResponse(double lambda) => 1 / (1 + (PHYS_L / lambda) * (PHYS_L / lambda));
        public const double SHALLOW_FADE = 0.5;
        public static double WindFactorOf(double knots) => Clamp((knots - 4) / 16, 0, 1);
        static readonly double CHOP_REF = 0.25 + 1.1 * Clamp((10.0 - 4) / 16, 0, 1);
        public static double ChopScale(double knots) => (0.25 + 1.1 * WindFactorOf(knots)) / CHOP_REF;
        public static double DepthFadeOf(double depth) { double t = Clamp(depth / SHALLOW_FADE, 0, 1); return t * t * (3 - 2 * t); }

        // ---- look 40: JONSWAP-sampled directional sea ----
        public static class SEA
        {
            public const double WindKt = 10, FetchKm = 8, Gamma = 3.3, DirX = 0.71, DirZ = 0.71, LamMax = 10, LamMin = 0.8;
            public const uint Seed = 40;
            public const double SMax = 10, Choppiness = 1.2, MaxKH = 0.7, ChopGain = 1.35;
        }

        public readonly struct SeaComp
        {
            public readonly double lam, k, om, dx, dz, a, ph, spread;
            public SeaComp(double lam, double k, double om, double dx, double dz, double a, double ph, double spread)
            { this.lam = lam; this.k = k; this.om = om; this.dx = dx; this.dz = dz; this.a = a; this.ph = ph; this.spread = spread; }
        }

        public static readonly SeaComp[] JONSWAP_SEA = JonswapSea();

        static SeaComp[] JonswapSea()
        {
            double U = SEA.WindKt * KT, F = SEA.FetchKm * 1000, X = Math.Min(G * F / (U * U), 2.17e4);
            double alpha = 0.076 * Math.Pow(X, -0.22), wp = 22 * (G / U) * Math.Pow(X, -0.33);
            Func<double, double> Sw = (w) =>
            {
                if (w <= 0) return 0;
                double sg = w <= wp ? 0.07 : 0.09, dd = w - wp, r = Math.Exp(-(dd * dd) / (2 * sg * sg * wp * wp));
                return alpha * G * G / Math.Pow(w, 5) * Math.Exp(-1.25 * Math.Pow(wp / w, 4)) * Math.Pow(SEA.Gamma, r);
            };
            uint seed = SEA.Seed;
            Func<double> rnd = () => { unchecked { seed = seed * 1664525u + 1013904223u; } return (seed + 0.5) / 4294967296.0; };
            Func<double, double> om = (l) => Math.Sqrt(2 * Math.PI * G / l);
            double w0 = om(SEA.LamMax), w1 = om(SEA.LamMin), bse = Math.Atan2(SEA.DirZ, SEA.DirX);
            var outp = new SeaComp[NW];
            const int M = 721;
            var tab = new double[M];
            for (int i = 0; i < NW; i++)
            {
                double a0 = w0 * Math.Pow(w1 / w0, (double)i / NW), a1 = w0 * Math.Pow(w1 / w0, (double)(i + 1) / NW), wc = Math.Sqrt(a0 * a1);
                double e = 0, dw = (a1 - a0) / 200; for (int j = 0; j < 200; j++) e += Sw(a0 + (j + 0.5) * dw) * dw;
                double k = wc * wc / G, lam = 2 * Math.PI / k;
                double sx = Math.Max(1, wc <= wp ? SEA.SMax * Math.Pow(wc / wp, 5) : SEA.SMax * Math.Pow(wc / wp, -2.5));
                double acc = 0;
                for (int j = 0; j < M; j++) { double th = -Math.PI + 2 * Math.PI * j / (M - 1); acc += Math.Pow(Math.Abs(Math.Cos(th / 2)), 2 * sx); tab[j] = acc; }
                double u = ((i * 0.618034 + rnd() * 0.35) % 1) * acc;
                int jj = 0; while (jj < M - 1 && tab[jj] < u) jj++;
                double ang = bse - Math.PI + 2 * Math.PI * jj / (M - 1);
                double ph = rnd() * 2 * Math.PI;
                outp[i] = new SeaComp(lam, k, Math.Sqrt(G * k), Math.Cos(ang), Math.Sin(ang), Math.Sqrt(2 * e), ph, sx);
            }
            return outp;
        }

        /// <summary>Stateless sea sample (waves.js sampleWaveSurface) at wind `windSpeed` kt and water depth m.</summary>
        public static void SampleWaveSurface(WaveSpectrum spec, double x, double z, double time, double windSpeed, double depth,
            out double height, out V3 normal, out V3 orbitalVelocity)
        {
            double sc = ChopScale(windSpeed) * DepthFadeOf(depth);
            int n = spec == WaveSpectrum.Jonswap ? NW : WAVES.Length;
            var k = new double[n]; var om = new double[n]; var dx = new double[n]; var dz = new double[n]; var ph = new double[n]; var a = new double[n]; var ha = new double[n];
            if (spec == WaveSpectrum.Jonswap)
            {
                double kh0 = 0;
                for (int i = 0; i < n; i++)
                {
                    var c = JONSWAP_SEA[i];
                    k[i] = c.k; om[i] = c.om; dx[i] = c.dx; dz[i] = c.dz; ph[i] = c.ph; a[i] = c.a * sc; ha[i] = SEA.Choppiness * c.a * sc;
                    kh0 += k[i] * ha[i];
                }
                if (kh0 > SEA.MaxKH) for (int i = 0; i < n; i++) ha[i] *= SEA.MaxKH / kh0;
            }
            else
            {
                double kh = 0;
                for (int i = 0; i < n; i++)
                {
                    var w = WAVES[i];
                    double kk = 2 * Math.PI / w[0], nn = SimMath.OrElse(SimMath.Hypot(w[3], w[4]), 1);
                    k[i] = kk; om[i] = Math.Sqrt(G * kk); dx[i] = w[3] / nn; dz[i] = w[4] / nn; ph[i] = 0; a[i] = w[2] * sc; ha[i] = w[1] / kk * sc;
                    kh += k[i] * ha[i];
                }
                double hk = kh > 0.85 ? 0.85 / kh : 1;
                for (int i = 0; i < n; i++) ha[i] *= hk;
            }
            void Disp(double px, double pz, out double ox, out double oy, out double oz)
            {
                ox = 0; oy = 0; oz = 0;
                for (int i = 0; i < n; i++)
                {
                    double th = k[i] * (dx[i] * px + dz[i] * pz) - om[i] * time + ph[i], s = Math.Sin(th), c = Math.Cos(th);
                    ox -= ha[i] * dx[i] * s; oz -= ha[i] * dz[i] * s; oy += a[i] * c;
                }
            }
            double HAt(double qx, double qz)
            {
                double px = qx, pz = qz, ox, oy, oz;
                for (int i = 0; i < 3; i++) { Disp(px, pz, out ox, out oy, out oz); px = qx - ox; pz = qz - oz; }
                Disp(px, pz, out ox, out oy, out oz); return oy;
            }
            height = HAt(x, z);
            const double e = 0.1;
            double gx = (HAt(x + e, z) - HAt(x - e, z)) / (2 * e), gz = (HAt(x, z + e) - HAt(x, z - e)) / (2 * e), il = 1 / SimMath.Hypot(gx, 1, gz);
            normal = new V3(-gx * il, il, -gz * il);
            double vx = 0, vy = 0, vz = 0;
            for (int i = 0; i < n; i++)
            {
                double th = k[i] * (dx[i] * x + dz[i] * z) - om[i] * time + ph[i], ee = a[i] * om[i] * Math.Exp(k[i] * Math.Min(0, height));
                vx += ee * Math.Cos(th) * dx[i]; vz += ee * Math.Cos(th) * dz[i]; vy += ee * Math.Sin(th);
            }
            orbitalVelocity = new V3(vx, vy, vz);
        }

        // ---------------------------------------------------------------- live sea (createWaves)
        sealed class W
        {
            public double lam, k, om, off, ph, dx, dz, a, ha, pf;
            public double lam0, k0, om0;   // shipped wavelength / wavenumber / frequency (SetLengthScale rescales from these)
            public bool isFixed, empty;
            public int js = -1;     // JONSWAP_SEA index
            public int g4 = -1;     // WAVES index
        }

        public readonly WaveSpectrum Spectrum;
        readonly bool _js, _g4, _sea;
        SeaConditions _cond = SeaConditions.Lake(14 * KT, -Math.PI / 2);
        ShelterGrid _shelter;
        readonly W[] _w = new W[NW];
        readonly List<W> _active = new List<W>(NW);
        Func<double, double, double> _depthFn;

        WaveMode _mode;
        double _mix, _scaleCalm = 1, _scaleChop = 1, _base = -Math.PI / 2, _windKt = 10, _g4Scale = ChopScale(10);
        bool _init, _init2, _init3;
        double? _amp;

        public WaveModel(WaveSpectrum spectrum = WaveSpectrum.Jonswap, WaveMode mode = WaveMode.Calm, Func<double, double, double> depthAt = null)
        {
            Spectrum = spectrum;
            _js = spectrum == WaveSpectrum.Jonswap;
            _sea = spectrum == WaveSpectrum.Sea;
            _g4 = spectrum == WaveSpectrum.Gerstner4 || _js || _sea;
            if (_sea) _field = new SeaField(SeaStateParams.Lake());
            for (int i = 0; i < NW; i++)
            {
                if (_sea)
                {   // the Sea spectrum lives in _field; these slots only carry the legacy 14-wave export (FillUniforms)
                    _w[i] = new W { lam = 1, k = 2 * Math.PI, om = Math.Sqrt(G * 2 * Math.PI), dx = 1, dz = 0, isFixed = true, empty = true, pf = 1 };
                }
                else if (_js)
                {
                    var c = JONSWAP_SEA[i];
                    _w[i] = new W { lam = c.lam, k = c.k, om = c.om, off = 0, ph = c.ph, dx = c.dx, dz = c.dz, js = i, isFixed = true, pf = PhysResponse(c.lam) };
                }
                else if (i >= COMP.Length)
                {
                    _w[i] = new W { lam = 1, k = 2 * Math.PI, om = Math.Sqrt(G * 2 * Math.PI), dx = 1, dz = 0, isFixed = true, empty = true, pf = 1 };
                }
                else if (_g4 && i < WAVES.Length)
                {
                    var g = WAVES[i]; double k = 2 * Math.PI / g[0], n = SimMath.OrElse(SimMath.Hypot(g[3], g[4]), 1);
                    _w[i] = new W { lam = g[0], k = k, om = Math.Sqrt(G * k), dx = g[3] / n, dz = g[4] / n, g4 = i, isFixed = true, pf = PhysResponse(g[0]) };
                }
                else
                {
                    double lam = COMP[i][0], k = 2 * Math.PI / lam;
                    _w[i] = new W { lam = lam, k = k, om = Math.Sqrt(G * k), off = COMP[i][1] * D2R, ph = COMP[i][2], dx = 1, dz = 0, pf = _g4 ? PhysResponse(lam) : 1 };
                }
            }
            foreach (var w in _w) { w.lam0 = w.lam; w.k0 = w.k; w.om0 = w.om; }
            _depthFn = depthAt;
            _mode = mode;
            _mix = mode == WaveMode.Chop ? 1 : 0;
            Rebuild();
        }

        public bool PhysicsSync => _g4;
        /// <summary>The multi-band sea (Spectrum == Sea), else null.</summary>
        public SeaField Sea => _field;

        // ---- spectral ocean (Sea spectrum only). Off by default until the shader draws it (Phase 2): while it is off the
        // Gerstner SeaField is both the drawn and the ridden surface.
        SpectralOcean _ocean;
        /// <summary>The FFT ocean when it is on (the ridden surface), else null.</summary>
        public SpectralOcean Ocean => _ocean;
        /// <summary>Sea spectrum: ride the spectral FFT ocean instead of the Gerstner SeaField. synchronous: no background thread
        /// (tests, replays). Off disposes it.</summary>
        public void SetSpectral(bool on, bool synchronous = false)
        {
            if (!_sea) return;
            if (!on) { _ocean?.Dispose(); _ocean = null; return; }
            if (_ocean != null && _ocean.Synchronous == synchronous) return;
            _ocean?.Dispose();
            _ocean = new SpectralOcean(_field.Params, synchronous);
            _ocean.SetGrid(_shelter);
            _ocean.Rebuild(_cond, _base, _amp ?? 1, _lenScale);
        }
        readonly SeaField _field;
        readonly int[] _legacyIdx = new int[NW];
        public WaveMode Mode => _mode;
        public double Mix => _mix;
        public double Base => _base;
        public int ActiveCount => _sea ? _field.Displaced : _active.Count;

        void Rebuild()
        {
            if (_sea) { RebuildSea(); return; }
            double m = _mix;
            _active.Clear();
            double kh = 0;
            if (_js)
            {
                double g = _g4Scale * (1 + (SEA.ChopGain - 1) * m);
                foreach (var w in _w)
                {
                    double ja = JONSWAP_SEA[w.js].a;
                    w.a = ja * g; w.ha = SEA.Choppiness * ja * g; kh += w.k * w.ha;
                    if (w.a > 1e-5) _active.Add(w);
                }
                if (kh > SEA.MaxKH) { double f = SEA.MaxKH / kh; foreach (var w in _active) w.ha *= f; }
                return;
            }
            for (int i = 0; i < NW; i++)
            {
                var w = _w[i];
                if (w.empty) continue;
                if (w.isFixed)
                {
                    var g = WAVES[w.g4];
                    w.a = g[2] * _g4Scale; w.ha = g[1] / w.k * _g4Scale; kh += w.k * w.ha;
                    if (w.a > 1e-5) _active.Add(w);
                    continue;
                }
                var c = COMP[i];
                if (_g4 && c[0] > 5.5) { w.a = 0; w.ha = 0; continue; }
                w.a = _g4 ? c[4] * m * _scaleChop * 0.4 : c[3] * (1 - m) * _scaleCalm + c[4] * m * _scaleChop;
                double ang = _base + w.off;
                w.dx = Math.Cos(ang); w.dz = Math.Sin(ang);
                w.ha = Math.Min((1.0 + 0.3 * m) * w.a, 0.09 / w.k);
                if (w.a > 1e-5) _active.Add(w);
                if (_g4) kh += w.k * w.ha;
            }
            if (_g4 && kh > 0.85) { double f = 0.85 / kh; foreach (var w in _active) w.ha *= f; }
        }

        // ---------------------------------------------------------------- Sea spectrum
        void RebuildSea()
        {
            _field.Rebuild(_cond, _base, _amp ?? 1, _lenScale);
            _ocean?.Rebuild(_cond, _base, _amp ?? 1, _lenScale);
            _active.Clear();
        }

        /// <summary>Sea spectrum: switch the sea state (Lake / Bay / Ocean, or a tuned variant). Slot wavelengths change, so the
        /// waves are re-laid; the wind, fetch and depth carry over.</summary>
        public void SetSeaState(in SeaStateParams p)
        {
            if (!_sea) return;
            _field.Configure(p);
            _ocean?.Configure(p);
            RebuildSea();
            _shelter?.Rebuild(_base, _field.SwellToward, true);
        }

        /// <summary>Sea spectrum: the lake's fetch and reference depth (and the wind, which Update then smooths toward).</summary>
        public void SetSea(in SeaConditions c)
        {
            _cond.FetchM = Math.Max(10, c.FetchM); _cond.DepthM = Math.Max(0.5, c.DepthM);
            _cond.CurrentX = double.IsNaN(c.CurrentX) ? 0 : c.CurrentX; _cond.CurrentZ = double.IsNaN(c.CurrentZ) ? 0 : c.CurrentZ;
            if (!_init) { _cond.WindMs = c.WindMs; _base = c.WindToward; }
            Rebuild();
        }
        public SeaConditions Conditions { get { var c = _cond; c.WindToward = _base; return c; } }

        /// <summary>Shore attenuation (depth fade × fetch shelter) for every spectrum; null = open water everywhere.</summary>
        public void SetShelter(ShelterGrid g)
        {
            _shelter = g;
            if (_sea) { _field.SetGrid(g); _ocean?.SetGrid(g); _shelter?.Rebuild(_base, _field.SwellToward, true); }
            else _shelter?.Rebuild(_base, true);
        }
        public ShelterGrid Shelter => _shelter;

        /// <summary>dt s, tws m/s, travel = world angle (atan2(z, x)) the wind blows TOWARD (the web build: −π/2).</summary>
        public void Update(double dt, double tws, double travel)
        {
            if (!double.IsNaN(WindOverrideMs)) tws = Math.Max(0, WindOverrideMs);   // a sea preset builds its own sea; the boat still sails the true wind
            double target = _mode == WaveMode.Chop ? 1 : 0;
            double am = _amp ?? 1;
            double sc = am * 0.6 * Clamp(Math.Pow(tws / REF_CALM, 1.5), 0.15, 2.0);
            double sh = am * Clamp(Math.Pow(tws / REF_CHOP, 1.6), 0.55, 1.45);
            if (!_init) { _scaleCalm = sc; _scaleChop = sh; _base = travel; _init = true; }
            double k = 1 - Math.Exp(-dt / 2.5);
            _scaleCalm += (sc - _scaleCalm) * k;
            _scaleChop += (sh - _scaleChop) * k;
            _mix += (target - _mix) * (1 - Math.Exp(-dt / 3.0));
            if (Math.Abs(_mix - target) < 1e-3) _mix = target;
            double d = travel - _base; d = Math.Atan2(Math.Sin(d), Math.Cos(d));
            _base += d * (1 - Math.Exp(-dt / 6));
            _windKt = tws / KT;
            double g4t = am * ChopScale(_windKt);
            _g4Scale = _init2 ? _g4Scale + (g4t - _g4Scale) * k : g4t; _init2 = true;
            if (_sea) _cond.WindMs = _init3 ? _cond.WindMs + (tws - _cond.WindMs) * k : tws;
            _init3 = true;
            Rebuild();
            if (_sea) _shelter?.Rebuild(_base, _field.SwellToward, false);
            else _shelter?.Rebuild(_base);
        }
        public void Update(double dt) => Update(dt, 14 * KT, -Math.PI / 2);

        /// <summary>The wind (m/s) the sea is built from; NaN (the default) = the sailing wind passed to Update. Lets a sea-state
        /// preset size the waves independently of the breeze. The physics rides whatever is built, so sync is unaffected.</summary>
        public double WindOverrideMs { get; set; } = double.NaN;

        /// <summary>rms of the crest compression 1 − J of the drawn (= ridden) surface: the unit of the whitecap threshold.</summary>
        public double FoldRms
        {
            get
            {
                if (_ocean != null) return _ocean.FoldRms;
                if (_sea) return _field.FoldRms;
                double f = 0; foreach (var w in _active) f += 0.5 * (w.k * w.ha) * (w.k * w.ha);
                return Math.Sqrt(f);
            }
        }

        public void SetMode(WaveMode mode) { _mode = mode; }
        public void SetAmpScale(double m) { _amp = Clamp(double.IsNaN(m) ? 0 : m, 0, 4); }
        public double AmpScale => _amp ?? 1;
        public double LengthScale => _lenScale;
        double _lenScale = 1;

        /// <summary>Scales every wavelength (1 = shipped). Deep-water dispersion keeps ω = sqrt(g·k). The boat's sampling and the shader
        /// uniforms (FillUniforms) read the same lam / k / ω, so they stay in step. 1 restores the shipped values exactly.</summary>
        public void SetLengthScale(double s)
        {
            s = Clamp(double.IsNaN(s) ? 1 : s, 0.4, 3);
            if (s == _lenScale) return;
            _lenScale = s;
            if (_sea) { Rebuild(); return; }
            foreach (var w in _w)
            {
                if (w.empty) continue;
                if (s == 1) { w.lam = w.lam0; w.k = w.k0; w.om = w.om0; }
                else { w.lam = w.lam0 * s; w.k = 2 * Math.PI / w.lam; w.om = _sea ? SeaSpectrum.Omega(w.k, _cond.DepthM) : Math.Sqrt(G * w.k); }
            }
            if (_g4)
            {
                if (_physL > 0) ApplyPhysFilter();
                else foreach (var w in _w) if (!w.empty) w.pf = PhysResponse(w.lam);
            }
            Rebuild();
        }

        public void SetDepthFn(Func<double, double, double> fn) { _depthFn = fn; }

        /// <summary>Gerstner displacement of the undisplaced point (px, pz).</summary>
        public void Disp(double px, double pz, double t, bool phys, out double ox, out double oy, out double oz)
        {
            if (_ocean != null) { _ocean.Displace(px, pz, t, out ox, out oy, out oz); return; }
            if (_sea) { _field.Displace(px, pz, t, out ox, out oy, out oz); return; }
            double dx = 0, dy = 0, dz = 0;
            for (int i = 0; i < _active.Count; i++)
            {
                var w = _active[i]; double f = phys ? w.pf : 1;
                double th = w.k * (w.dx * px + w.dz * pz) - w.om * t + w.ph;
                double s = Math.Sin(th), c = Math.Cos(th);
                dx -= w.ha * f * w.dx * s; dz -= w.ha * f * w.dz * s; dy += w.a * f * c;
            }
            ox = dx; oy = dy; oz = dz;
        }

        double FadeAt(double x, double z)
        {
            if (_ocean != null) { _ocean.BandFactors(x, z, out double ow, out _, out _); return ow; }
            if (_sea) { _field.BandFactors(x, z, out double fw, out _, out _); return fw; }
            if (_shelter != null) return _shelter.Attenuation(x, z);
            if (_depthFn == null) return 1;
            double d = _depthFn(x, z);
            return !double.IsNaN(d) && !double.IsInfinity(d) ? DepthFadeOf(d) : 1;
        }

        public const int ExportStride = 7;
        // Active wave count (for sizing an export buffer): see ActiveCount above.
        /// <summary>Pack the active components as [k, om, dx, dz, ph, a, ha] x n into buf (length >= ActiveCount * ExportStride); no allocation.
        /// Lets a Burst job evaluate the same Gerstner sum off the main thread.</summary>
        public int ExportActive(double[] buf)
        {
            if (_sea)
            {   // the displaced slots; the job applies one per-point factor (Fade = the wind-sea band's), so a swell under a
                // swell shadow is only approximate there (WaveSampler is not used by the sim)
                var f = _field;
                for (int i = 0; i < f.Displaced; i++)
                {
                    int o = i * ExportStride;
                    buf[o] = f.K[i]; buf[o + 1] = f.Om[i]; buf[o + 2] = f.Dx[i]; buf[o + 3] = f.Dz[i]; buf[o + 4] = f.Ph[i]; buf[o + 5] = f.A[i]; buf[o + 6] = f.Ha[i];
                }
                return f.Displaced;
            }
            for (int i = 0; i < _active.Count; i++)
            {
                var w = _active[i]; int o = i * ExportStride;
                buf[o] = w.k; buf[o + 1] = w.om; buf[o + 2] = w.dx; buf[o + 3] = w.dz; buf[o + 4] = w.ph; buf[o + 5] = w.a; buf[o + 6] = w.ha;
            }
            return _active.Count;
        }
        /// <summary>Depth fade (1 in open water) at world (x, z); public for callers that pre-compute it for a job.</summary>
        public double Fade(double x, double z) => FadeAt(x, z);

        /// <summary>Surface height at world (x, z): the horizontal displacement inverted by 3 fixed-point steps. phys: the boat's filtered view.</summary>
        // Only physics consumes this extra height. The ocean shader samples the GPU field directly.
        public WakeSurface Wake { get; set; }

        public double HeightAt(double x, double z, double t, bool phys = false)
        {
            double sea = SeaHeight(x, z, t, phys);
            return phys && Wake != null ? sea + Wake.Sample(x, z, t) : sea;
        }

        double SeaHeight(double x, double z, double t, bool phys = false)
        {
            if (_ocean != null) return _ocean.HeightAt(x, z, t);
            if (_sea) return _field.HeightAt(x, z, t);   // one surface: phys and drawn are the same
            if (_active.Count == 0) return 0;
            if (_shelter != null) { SampleWave(x, z, t, phys, out var ws); return ws.Height; }
            double f = FadeAt(x, z); if (f <= 0) return 0;
            double px = x, pz = z, ox, oy, oz;
            for (int i = 0; i < 3; i++) { Disp(px, pz, t, phys, out ox, out oy, out oz); px = x - ox * f; pz = z - oz * f; }
            Disp(px, pz, t, phys, out ox, out oy, out oz);
            return oy * f;
        }

        /// <summary>Gerstner displacement and its derivatives d(D)/d(px, pz) at the undisplaced point. No allocation.</summary>
        void DispJ(double px, double pz, double t, bool phys, out double ox, out double oy, out double oz,
            out double xx, out double xz, out double zx, out double zz, out double yx, out double yz)
        {
            ox = oy = oz = xx = xz = zx = zz = yx = yz = 0;
            for (int i = 0; i < _active.Count; i++)
            {
                var w = _active[i]; double f = phys ? w.pf : 1;
                if (f == 0) continue;
                double th = w.k * (w.dx * px + w.dz * pz) - w.om * t + w.ph;
                double s = Math.Sin(th), c = Math.Cos(th), ha = w.ha * f, a = w.a * f;
                ox -= ha * w.dx * s; oz -= ha * w.dz * s; oy += a * c;
                double hk = ha * w.k * c, ak = a * w.k * s;
                xx -= hk * w.dx * w.dx; xz -= hk * w.dx * w.dz; zx -= hk * w.dz * w.dx; zz -= hk * w.dz * w.dz;
                yx -= ak * w.dx; yz -= ak * w.dz;
            }
        }

        /// <summary>Newton steps on p + f(p)·D(p) = (x, z) after this many; 3 lands well under a millimetre for MaxKH seas.</summary>
        public int SolveIterations = 3;

        /// <summary>The full wave query at web-frame (x, z): solve the undisplaced point p with p + f(p)·Dxz(p) = (x, z) (Newton on the
        /// Gerstner Jacobian, a plain fixed-point step where the surface folds), then height f·Dy(p), the analytic normal, the crest
        /// factor, the orbital velocity, and the shore terms. f is the shelter attenuation at p, as the shader applies it. phys: the
        /// boat's filtered view (no visual-only chop). Allocates nothing.</summary>
        public void SampleWave(double x, double z, double t, bool phys, out WaveSample s)
        {
            if (_ocean != null) { _ocean.Sample(x, z, t, out s); return; }
            if (_sea) { _field.Sample(x, z, t, out s); return; }
            s = default;
            double depth = _shelter != null ? _shelter.DepthAt(x, z, _cond.DepthM) : _sea ? _cond.DepthM : double.PositiveInfinity;
            s.Depth = depth; s.Shelter = _shelter != null ? _shelter.ShelterAt(x, z) : 1;
            s.Normal = new V3(0, 1, 0);
            s.SourceX = x; s.SourceZ = z;
            if (_active.Count == 0) { s.Attenuation = FadeAt(x, z); return; }
            double px = x, pz = z, f = 1, ox = 0, oy = 0, oz = 0, xx = 0, xz = 0, zx = 0, zz = 0, yx = 0, yz = 0;
            for (int it = 0; it <= SolveIterations; it++)
            {
                f = FadeAt(px, pz);
                DispJ(px, pz, t, phys, out ox, out oy, out oz, out xx, out xz, out zx, out zz, out yx, out yz);
                if (it == SolveIterations) break;
                double rx = px + f * ox - x, rz = pz + f * oz - z;   // residual
                double j11 = 1 + f * xx, j12 = f * xz, j21 = f * zx, j22 = 1 + f * zz, det = j11 * j22 - j12 * j21;
                if (det > 0.15) { px -= (j22 * rx - j12 * rz) / det; pz -= (j11 * rz - j21 * rx) / det; }
                else { px = x - f * ox; pz = z - f * oz; }
                if (rx * rx + rz * rz < 1e-12) { f = FadeAt(px, pz); DispJ(px, pz, t, phys, out ox, out oy, out oz, out xx, out xz, out zx, out zz, out yx, out yz); break; }
            }
            s.SourceX = px; s.SourceZ = pz; s.Attenuation = f;
            s.Height = f * oy;
            // tangents of the displaced surface: Tx = (1 + f·xx, f·yx, f·zx), Tz = (f·xz, f·yz, 1 + f·zz); n = Tz × Tx
            double tx0 = 1 + f * xx, tx1 = f * yx, tx2 = f * zx, tz0 = f * xz, tz1 = f * yz, tz2 = 1 + f * zz;
            double nx = tz1 * tx2 - tz2 * tx1, ny = tz2 * tx0 - tz0 * tx2, nz = tz0 * tx1 - tz1 * tx0;
            double il = 1 / Math.Max(SimMath.Hypot(nx, ny, nz), 1e-12);
            if (ny < 0) il = -il;
            s.Normal = new V3(nx * il, ny * il, nz * il);
            double jac = (1 + f * xx) * (1 + f * zz) - f * xz * f * zx;
            s.CrestFactor = SimMath.Clamp(1 - jac, 0, 1);
            VelocityAt(x, s.Height, z, t, phys, out double vx, out double vy, out double vz);
            s.OrbitalVelocity = new V3(vx, vy, vz);
        }

        /// <summary>Water particle velocity at world (x, y, z): linear theory, decaying as e^{k·y} below the mean level.</summary>
        public void VelocityAt(double x, double y, double z, double t, bool phys, out double vx, out double vy, out double vz)
        {
            if (_ocean != null) { _ocean.VelocityAt(x, y, z, t, out vx, out vy, out vz); return; }
            if (_sea) { _field.VelocityAt(x, y, z, t, out vx, out vy, out vz); return; }   // finite-depth theory, per band
            double ax = 0, ay = 0, az = 0;
            double f = FadeAt(x, z), yy = Math.Min(0, y);
            for (int i = 0; i < _active.Count; i++)
            {
                var w = _active[i];
                double th = w.k * (w.dx * x + w.dz * z) - w.om * t + w.ph;
                double e = w.a * (phys ? w.pf : 1) * w.om * Math.Exp(w.k * yy);
                double c = Math.Cos(th), s = Math.Sin(th);
                ax += e * c * w.dx; az += e * c * w.dz; ay += e * s;
            }
            vx = ax * f; vy = ay * f; vz = az * f;
        }

        /// <summary>∂/∂t of VelocityAt (θ = k·d·x − ω·t + φ): the local water acceleration, −∇p_dynamic/ρ in linear theory.</summary>
        public void AccelerationAt(double x, double y, double z, double t, bool phys, out double ax, out double ay, out double az)
        {
            if (_ocean != null) { _ocean.AccelerationAt(x, y, z, t, out ax, out ay, out az); return; }
            if (_sea) { _field.AccelerationAt(x, y, z, t, out ax, out ay, out az); return; }
            double sx = 0, sy = 0, sz = 0;
            double f = FadeAt(x, z), yy = Math.Min(0, y);
            for (int i = 0; i < _active.Count; i++)
            {
                var w = _active[i];
                double th = w.k * (w.dx * x + w.dz * z) - w.om * t + w.ph;
                double e = w.a * (phys ? w.pf : 1) * w.om * w.om * Math.Exp(w.k * yy);
                double c = Math.Cos(th), s = Math.Sin(th);
                sx += e * s * w.dx; sz += e * s * w.dz; sy -= e * c;
            }
            ax = sx * f; ay = sy * f; az = sz * f;
        }

        public void Sample(double x, double z, double t, out double height, out V3 normal, out V3 orbitalVelocity)
        {
            double h = HeightAt(x, z, t); const double e = 0.1;
            double gx = (HeightAt(x + e, z, t) - HeightAt(x - e, z, t)) / (2 * e), gz = (HeightAt(x, z + e, t) - HeightAt(x, z - e, t)) / (2 * e);
            double il = 1 / SimMath.Hypot(gx, 1, gz);
            normal = new V3(-gx * il, il, -gz * il);
            VelocityAt(x, h, z, t, false, out double vx, out double vy, out double vz);
            orbitalVelocity = new V3(vx, vy, vz);
            height = h;
        }

        public double Crest() { if (_ocean != null) return _ocean.Crest(); if (_sea) return _field.Crest(); double c = 0; foreach (var w in _active) c += w.a; return c; }
        public double Hs() { if (_ocean != null) return _ocean.HsTotal; if (_sea) return _field.HsTotal; double s = 0; foreach (var w in _active) s += w.a * w.a; return 4 * Math.Sqrt(s / 2); }

        /// <summary>Shader uniforms per slot: A = (dir.x, dir.z, k, ω), B = (amp, horizontal amp, phase, wavelength). Arrays of length NW.</summary>
        public void FillUniforms(double[] ax, double[] az, double[] ak, double[] aom, double[] ba, double[] bha, double[] bph, double[] blam)
        {
            if (_sea)
            {   // legacy 14-slot shaders (foam trails, the web-parity styles): the strongest displaced slots, no band factors.
                // WaterRealistic draws the full sea from FillSea instead.
                var f = _field; int n = f.Strongest(_legacyIdx, NW);
                for (int i = 0; i < NW; i++)
                {
                    if (i >= n) { ax[i] = 1; az[i] = 0; ak[i] = 2 * Math.PI; aom[i] = Math.Sqrt(G * 2 * Math.PI); ba[i] = bha[i] = bph[i] = 0; blam[i] = 1; continue; }
                    int j = _legacyIdx[i];
                    ax[i] = f.Dx[j]; az[i] = f.Dz[j]; ak[i] = f.K[j]; aom[i] = f.Om[j];
                    ba[i] = f.A[j]; bha[i] = f.Ha[j]; bph[i] = f.Ph[j]; blam[i] = f.Lam[j];
                }
                return;
            }
            for (int i = 0; i < NW; i++)
            {
                var w = _w[i];
                ax[i] = w.dx; az[i] = w.dz; ak[i] = w.k; aom[i] = w.om;
                ba[i] = w.a; bha[i] = w.ha; bph[i] = w.ph; blam[i] = w.lam;
            }
        }

        /// <summary>Sea spectrum: the GPU uniforms for render time t and the water mesh's origin (see SeaField.FillGpu).</summary>
        public void FillSea(double t, double originX, double originZ, float[] a, float[] b, float[] cfg)
        {
            if (_sea) _field.FillGpu(t, originX, originZ, a, b, cfg);
            if (_ocean != null) cfg[10] = (float)_ocean.HsTotal;   // uSeaCfg2.z: the shore-break scale follows the drawn sea
        }

        /// <summary>The boat's spatial filter follows its length (PHYS_L ≈ 0.6 × LOA); FoilSim calls this per class.
        /// The Sea spectrum has no filter: the hull, the foils and the shader share one surface.</summary>
        public void SetPhysLength(double L)
        {
            if (_sea || !_g4 || !(L > 0)) return;
            _physL = L;
            ApplyPhysFilter();
        }

        double _physL, _physScale = 1;
        void ApplyPhysFilter()
        {
            double L = _physL * _physScale;   // _physScale 0 = the hull sees every wave that is drawn
            foreach (var w in _w) if (!w.empty) w.pf = 1 / (1 + (L / w.lam) * (L / w.lam));
        }

        /// <summary>Scales the boat's spatial wave filter: 1 = shipped (0.6 x LOA), 0 = unfiltered (the hull rides exactly the drawn surface).</summary>
        public void SetPhysFilterScale(double s)
        {
            s = Clamp(double.IsNaN(s) ? 1 : s, 0, 1);
            if (_sea || s == _physScale) return;
            _physScale = s;
            if (_g4 && _physL > 0) ApplyPhysFilter();
        }
    }

    /// <summary>Successive GPU snapshots retain their own world origins. Interpolate in
    /// time at the physics clock, with a finite response and expiry on stalled frames.</summary>
    public sealed class WakeSurface
    {
        struct Frame
        {
            public float[] Data;
            public double X, Z, Dx, Time, Scale;

            public double Sample(int n, double x, double z)
            {
                double u = (x - X) / Dx - 0.5, v = (z - Z) / Dx - 0.5;
                if (!(u >= 0 && v >= 0 && u < n - 1 && v < n - 1)) return 0;
                int i = (int)u, j = (int)v, k = j * n + i;
                double a = u - i, b = v - j;
                double h = ((1-a)*Data[k] + a*Data[k+1])*(1-b)
                         + ((1-a)*Data[k+n] + a*Data[k+n+1])*b;
                if (double.IsNaN(h) || double.IsInfinity(h)) return 0;
                double r = (u + 0.5) / n - 0.5, s = (v + 0.5) / n - 0.5;
                double fade = Math.Max(0, Math.Min(1, (0.5 - Math.Sqrt(r*r+s*s)) / 0.14));
                return 0.22 * Math.Tanh(h * Scale / 0.22) * fade * fade * (3 - 2 * fade);
            }
        }

        readonly int _n;
        Frame _last, _next;
        bool _ready;
        public WakeSurface(int n)
        {
            _n = n;
            _last.Data = new float[n*n];
            _next.Data = new float[n*n];
        }

        public void Reset() => _ready = false;
        public float[] WriteBuffer => _last.Data;
        public void Publish(double x, double z, double dx, double time, double scale)
        {
            (_last, _next) = (_next, _last);
            _next.X = x; _next.Z = z; _next.Dx = dx; _next.Time = time; _next.Scale = scale;
            if (!_ready || time <= _last.Time || time - _last.Time > 0.2)
            {
                _last.Scale = 0;
                _last.Time = time - 0.04;
            }
            _ready = true;
        }

        public double Sample(double x, double z, double time)
        {
            double age = time - _next.Time;
            if (!_ready || !(age >= 0 && age < 0.3)) return 0;
            double t = Math.Min(1, age / (_next.Time - _last.Time));
            double h = _next.Sample(_n, x, z) * t;
            if (t < 1 && _last.Scale > 0) h += _last.Sample(_n, x, z) * (1 - t);
            return h * Math.Min(1, (0.3 - age) / 0.15);
        }
    }
}

// OceanSpectrum.cs — the spectral ocean's complex amplitudes c_k for one sea state, on every cascade's grid of wave vectors.
//
// Wind sea: JONSWAP(U10, fetch) × the TMA depth factor, spread about the wind with a Hasselmann-type cos^{2s}(θ/2)
// whose width narrows toward the spectral peak (σ = WindSpreadDeg · (f + (1 − f)·min(1, |ln ω/ωp| / ln 2.5)), f = PeakSpreadFrac, s = 2/σ²),
// scaled so the ridden cascades carry the fetch-limited growth law's Hs (as SeaField). Swell: the JONSWAP shape about Tp,
// a narrow lobe (s = 2/σ², σ = SwellSpreadDeg) plus a cross-swell lobe CrossSwellDeg off with CrossSwellEnergy of its weight,
// scaled to SwellHs. Detail cascade: the same wind spectrum (at least DetailMinWindMs), unscaled. Each mode's amplitude
// a = sqrt(2·E(k,θ)·Δk²) (E = S(ω)·dω/dk·D(θ)/k) × the wave-current factor 1/sqrt(1 + 2U·k̂/c) in [0.75, 1.6]; its complex
// value a·(ξ0 + iξ1)/√2 from the cascade's fixed normals, so E|c|² = a² and the variance of η is Σ|c|²/2; the ridden modes
// are then rescaled together so that variance is the target exactly (no seed-dependent Hs).
// Choppiness λ = Choppiness · min(1, MaxKH / (2.33·σ_slope)) keeps the surface from folding but in rare crests.
using System;

namespace FoilLab.Sim
{
    public sealed class OceanSpectrum
    {
        public sealed class Band
        {
            internal readonly float[] Cr, Ci, C0, C1, S1;
            internal readonly double[] Om;
            public Band(int n) { int m = n * n; Cr = new float[m]; Ci = new float[m]; C0 = new float[m]; C1 = new float[m]; S1 = new float[m]; Om = new double[m]; }
        }

        public readonly Band[] Bands;
        /// <summary>Per cascade: energy-weighted mean wavenumber (the shoaling k0 and the deep velocity decay), 1/Ks(k0, h_ref),
        /// and the swell share of its energy (which blends the ShelterGrid's wind and swell attenuation).</summary>
        public readonly double[] KMean, InvKsRef, SwellShare;
        /// <summary>Per cascade: the slope variance it carries (Σ k²a²/2): the roughness a pixel adds for what it cannot resolve.</summary>
        public readonly double[] SlopeVar;
        public double HsWind, HsSwell, HsTotal, FoldRms, Chop = 1, RefDepth = 30, CapCoef = 1e6, VelDepth = OceanCascade.VelDepth;

        public OceanSpectrum(OceanCascade[] cs)
        {
            Bands = new Band[cs.Length];
            for (int i = 0; i < cs.Length; i++) Bands[i] = new Band(cs[i].N);
            KMean = new double[cs.Length]; InvKsRef = new double[cs.Length]; SwellShare = new double[cs.Length]; SlopeVar = new double[cs.Length];
        }

        const double G = SimMath.G, TwoPi = 2 * Math.PI;

        /// <summary>Fill the amplitudes for these conditions. windToward / swellToward: world angles (web frame) the wind sea and
        /// the swell travel toward. Allocates nothing.</summary>
        public void Build(OceanCascade[] cs, in SeaStateParams p, in SeaConditions c, double windToward, double swellToward, double ampScale, bool detail)
        {
            double h = Math.Max(0.5, double.IsNaN(c.DepthM) ? 30 : c.DepthM), U = Math.Max(0, double.IsNaN(c.WindMs) ? 0 : c.WindMs), F = Math.Max(10, c.FetchM);
            RefDepth = h;
            double y1 = -Math.Min(OceanCascade.VelDepth, h);
            VelDepth = -y1;
            double wp = SeaSpectrum.PeakOmega(U, F), wpS = TwoPi / Math.Max(0.5, p.SwellTp);
            double sigW = p.WindSpreadDeg * SimMath.D2R, sS = SpreadS(p.SwellSpreadDeg * SimMath.D2R);
            double cross = p.CrossSwellEnergy > 0 && p.CrossSwellDeg != 0 ? p.CrossSwellEnergy : 0, crossAng = p.CrossSwellDeg * SimMath.D2R;
            double qS = SpreadNorm(sS), Ud = Math.Max(U, p.DetailMinWindMs);
            bool swell = p.SwellSlots > 0 && p.SwellHs > 0;
            double cx = double.IsNaN(c.CurrentX) ? 0 : c.CurrentX, cz = double.IsNaN(c.CurrentZ) ? 0 : c.CurrentZ;

            // pass 1: raw energies (wind into Cr, swell into Ci, as a²/2 before scaling), the dispersion and depth profiles
            double ew = 0, es = 0;
            for (int ci = 0; ci < cs.Length; ci++)
            {
                var cc = cs[ci]; var b = Bands[ci];
                bool det = !cc.Ridden;
                double dk = TwoPi / cc.L, area = dk * dk;
                for (int m = 0; m < cc.N * cc.N; m++)
                {
                    double k = cc.K[m];
                    b.Cr[m] = b.Ci[m] = 0; b.Om[m] = 0; b.C0[m] = 1; b.C1[m] = 0; b.S1[m] = 0;
                    if (!(k >= cc.KLo && k < cc.KHi && k > 0) || (det && !detail)) continue;
                    double kh = k * h, th = kh < 20 ? Math.Tanh(kh) : 1;
                    double w = Math.Sqrt(G * k * th);
                    double dwdk = G * (th + (kh < 20 ? kh * (1 - th * th) : 0)) / (2 * w);
                    b.Om[m] = w;
                    if (kh < 20)
                    {
                        double sk = Math.Sinh(kh);
                        b.C0[m] = (float)(Math.Cosh(kh) / sk);
                        b.C1[m] = (float)(Math.Cosh(k * (y1 + h)) / sk); b.S1[m] = (float)(Math.Sinh(k * (y1 + h)) / sk);
                    }
                    else { b.C0[m] = 1; b.C1[m] = b.S1[m] = (float)Math.Exp(k * y1); }
                    double ang = Math.Atan2(cc.Kz[m], cc.Kx[m]), tma = SeaSpectrum.DepthFactor(w, h);
                    double jac = dwdk / k * area;   // S(ω)·D(θ)·this = the mode's energy (a²/2)
                    // wind sea
                    double x = wp > 0 ? Math.Abs(Math.Log(w / wp)) / Math.Log(2.5) : 1;
                    double sw = SpreadS(sigW * (p.PeakSpreadFrac + (1 - p.PeakSpreadFrac) * Math.Min(1, x)));
                    double dW = SpreadNorm(sw) * Math.Pow(Math.Abs(Math.Cos(0.5 * Wrap(ang - windToward))), 2 * sw);
                    double eW = (det ? SeaSpectrum.Jonswap(w, Ud, F, p.WindGamma) : SeaSpectrum.Jonswap(w, U, F, p.WindGamma)) * tma * dW * jac;
                    // swell
                    double eS = 0;
                    if (swell && !det)
                    {
                        double d = Math.Pow(Math.Abs(Math.Cos(0.5 * Wrap(ang - swellToward))), 2 * sS)
                                 + cross * Math.Pow(Math.Abs(Math.Cos(0.5 * Wrap(ang - swellToward - crossAng))), 2 * sS);
                        eS = SeaSpectrum.Shape(w, wpS, p.SwellGamma) * tma * qS * d / (1 + cross) * jac;
                    }
                    b.Cr[m] = (float)eW; b.Ci[m] = (float)eS;
                    if (!det) { ew += eW; es += eS; }
                }
            }
            double hsW = SeaSpectrum.WindSeaHs(U, F) * p.WindSeaScale, scW = ew > 0 ? (hsW / 4) * (hsW / 4) / ew : 0;
            double scS = swell && es > 0 ? (p.SwellHs / 4) * (p.SwellHs / 4) / es : 0;
            double a2 = Math.Max(0, ampScale) * Math.Max(0, ampScale);

            // pass 2: amplitudes × current, complex values, statistics
            double vW = 0, vS = 0, slope2 = 0;
            for (int ci = 0; ci < cs.Length; ci++)
            {
                var cc = cs[ci]; var b = Bands[ci];
                double sk = 0, s0 = 0, sSw = 0, sv = 0;
                for (int m = 0; m < cc.N * cc.N; m++)
                {
                    double eW = b.Cr[m], eS = b.Ci[m];
                    if (eW == 0 && eS == 0) { b.Cr[m] = b.Ci[m] = 0; continue; }
                    double k = cc.K[m];
                    double cf = 1;
                    if (cx != 0 || cz != 0)
                    {
                        double ua = (cx * cc.Kx[m] + cz * cc.Kz[m]) / k, cph = b.Om[m] / k;
                        cf = SimMath.Clamp(1 / Math.Sqrt(Math.Max(0.2, 1 + 2 * ua / cph)), 0.75, 1.6);
                    }
                    double wind = cc.Ridden ? eW * scW : eW, sw = eS * scS;
                    double e = (wind + sw) * a2 * cf * cf;          // a²/2
                    double amp = Math.Sqrt(2 * e) / Math.Sqrt(2);  // a/√2 (ξ0, ξ1 are standard normals)
                    b.Cr[m] = (float)(amp * cc.Xi0[m]); b.Ci[m] = (float)(amp * cc.Xi1[m]);
                    sv += e * k * k;
                    if (cc.Ridden)
                    {
                        double fw = wind + sw > 0 ? wind / (wind + sw) : 1;
                        vW += e * fw; vS += e * (1 - fw); slope2 += e * k * k;
                        sk += e * k; s0 += e; sSw += e * (1 - fw);
                    }
                }
                KMean[ci] = s0 > 0 ? sk / s0 : 0.5 * (cc.KLo + cc.KHi);
                SlopeVar[ci] = sv;
                SwellShare[ci] = s0 > 0 ? sSw / s0 : 0;
                InvKsRef[ci] = 1 / SeaSpectrum.Shoaling(KMean[ci], h);
            }
            // the random normals carry their own energy (Σ|ξ|²/2 ≠ the count): rescale the ridden modes so the surface's variance
            // is the target exactly (Parseval: the patch's height variance is Σ|c|²/2), not a seed-dependent ±10 %
            double real = 0;
            for (int ci = 0; ci < cs.Length; ci++)
            {
                if (!cs[ci].Ridden) continue;
                var b = Bands[ci];
                for (int m = 0; m < b.Cr.Length; m++) real += 0.5 * ((double)b.Cr[m] * b.Cr[m] + (double)b.Ci[m] * b.Ci[m]);
            }
            if (real > 0 && vW + vS > 0)
            {
                float g = (float)Math.Sqrt((vW + vS) / real);
                for (int ci = 0; ci < cs.Length; ci++)
                {
                    if (!cs[ci].Ridden) continue;
                    var b = Bands[ci];
                    for (int m = 0; m < b.Cr.Length; m++) { b.Cr[m] *= g; b.Ci[m] *= g; }
                    SlopeVar[ci] *= (double)g * g;
                }
            }
            HsWind = 4 * Math.Sqrt(vW); HsSwell = 4 * Math.Sqrt(vS); HsTotal = 4 * Math.Sqrt(vW + vS);
            double sigSlope = Math.Sqrt(slope2);   // rms slope of the ridden surface (Σ k²a²/2)
            Chop = p.Choppiness * (sigSlope > 0 ? Math.Min(1, p.MaxKH / (2.33 * sigSlope)) : 1);
            FoldRms = Chop * sigSlope;   // rms of 1 − J = rms of the horizontal divergence, Chop·k·η summed over the ridden bands
            CapCoef = SeaField.Breaking / Math.Max(HsTotal, 0.01);
        }

        static double Wrap(double a) { a %= TwoPi; if (a > Math.PI) a -= TwoPi; else if (a < -Math.PI) a += TwoPi; return a; }

        /// <summary>cos^{2s}(θ/2) exponent for a spread of rms σ (rad): for large s the lobe is a Gaussian of variance 2/s.</summary>
        static double SpreadS(double sigma) => Math.Max(0.5, 2 / Math.Max(1e-4, sigma * sigma));

        /// <summary>Normaliser of cos^{2s}(θ/2) over (−π, π]: 2^{2s−1}·Γ(s+1)² / (π·Γ(2s+1)).</summary>
        static double SpreadNorm(double s) => Math.Exp((2 * s - 1) * Math.Log(2) + 2 * LogGamma(s + 1) - LogGamma(2 * s + 1)) / Math.PI;

        // Lanczos (g = 7, n = 9)
        static readonly double[] Lz = { 0.99999999999980993, 676.5203681218851, -1259.1392167224028, 771.32342877765313, -176.61502916214059,
            12.507343278686905, -0.13857109526572012, 9.9843695780195716e-6, 1.5056327351493116e-7 };
        static double LogGamma(double x)
        {
            if (x < 0.5) return Math.Log(Math.PI / Math.Sin(Math.PI * x)) - LogGamma(1 - x);
            x -= 1;
            double a = Lz[0], t = x + 7.5;
            for (int i = 1; i < 9; i++) a += Lz[i] / (x + i);
            return 0.5 * Math.Log(2 * Math.PI) + (x + 0.5) * Math.Log(t) - t + Math.Log(a);
        }
    }
}

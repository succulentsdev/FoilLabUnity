// SeaSpectrum.cs — WaveSpectrum.Sea: a wind / fetch / depth-driven Gerstner sea in WaveModel's 14 shader slots.
//   slots 0..7   PHYSICS waves, wavelengths 90 m .. 2.2 m (geometric): the hull, the foils and the shader all see them
//   slots 8..13  VISUAL-ONLY chop, 2.0 m .. 0.5 m: drawn by the shader, excluded from the physics view (phys = true)
// Amplitudes: the JONSWAP spectrum for wind U10 and fetch F (Hasselmann et al. 1973: α = 0.076·X^-0.22,
// ωp = 22·(g/U)·X^-0.33, γ = 3.3, X = gF/U²), integrated over each component's frequency band, times the
// Kitaigorodskii depth factor φ(ωh) (TMA) for the reference depth, capped at the breaking limit H/λ = 1/7.
// Dispersion includes the depth term ω² = g·k·tanh(k·h). Total steepness Σ k·ha is capped at MaxKH as WaveModel does.
// Directions and phases are fixed per slot (seeded), spread about the wind, wider for shorter waves. Allocates nothing.
using System;

namespace FoilLab.Sim
{
    public static class SeaSpectrum
    {
        public const int PhysN = 8, VisN = 6, N = PhysN + VisN;
        public const double LamPhysMax = 90, LamPhysMin = 2.2, LamVisMax = 2.0, LamVisMin = 0.5;
        public const double Gamma = 3.3, Choppiness = 0.9, MaxKH = 0.7, BreakingAmpOverLam = 1.0 / 14;
        const double G = SimMath.G;

        public static readonly double[] Lam = new double[N], DirOff = new double[N], Phase = new double[N];

        static SeaSpectrum()
        {
            for (int i = 0; i < PhysN; i++) Lam[i] = LamPhysMax * Math.Pow(LamPhysMin / LamPhysMax, i / (double)(PhysN - 1));
            for (int i = 0; i < VisN; i++) Lam[PhysN + i] = LamVisMax * Math.Pow(LamVisMin / LamVisMax, i / (double)(VisN - 1));
            uint seed = 0x5eau;
            for (int i = 0; i < N; i++)
            {
                double r1 = Rnd(ref seed), r2 = Rnd(ref seed);
                double spread = (8 + 47 * i / (double)(N - 1)) * SimMath.D2R;   // long swell near the wind, short chop wide
                DirOff[i] = (i % 2 == 0 ? 1 : -1) * spread * (0.35 + 0.65 * r1);
                Phase[i] = r2 * 2 * Math.PI;
            }
        }

        static double Rnd(ref uint s) { unchecked { s = s * 1664525u + 1013904223u; } return (s + 0.5) / 4294967296.0; }

        /// <summary>Wavenumber → angular frequency with the finite-depth term.</summary>
        public static double Omega(double k, double depth) => Math.Sqrt(G * k * (depth > 0 && k * depth < 20 ? Math.Tanh(k * depth) : 1));

        /// <summary>JONSWAP spectral density S(ω) (m²·s) for wind U (m/s) at 10 m over fetch F (m).</summary>
        public static double Jonswap(double w, double U, double F)
        {
            if (w <= 0) return 0;
            U = Math.Max(U, 0.5);
            double X = Math.Min(G * Math.Max(F, 10) / (U * U), 2.17e4);
            double alpha = 0.076 * Math.Pow(X, -0.22), wp = 22 * (G / U) * Math.Pow(X, -0.33);
            double sg = w <= wp ? 0.07 : 0.09, dd = w - wp, r = Math.Exp(-(dd * dd) / (2 * sg * sg * wp * wp));
            double w2 = w * w;
            return alpha * G * G / (w2 * w2 * w) * Math.Exp(-1.25 * Math.Pow(wp / w, 4)) * Math.Pow(Gamma, r);
        }

        /// <summary>Kitaigorodskii depth factor φ(ωh), ωh = ω·sqrt(h/g): 1 in deep water, → 0 for long waves in shallow water.</summary>
        public static double DepthFactor(double w, double depth)
        {
            if (!(depth > 0) || depth > 500) return 1;
            double wh = w * Math.Sqrt(depth / G);
            if (wh <= 1) return 0.5 * wh * wh;
            if (wh < 2) { double t = 2 - wh; return 1 - 0.5 * t * t; }
            return 1;
        }

        /// <summary>Fill one slot's wavenumber, frequency and amplitudes for these conditions. ha before the steepness cap.</summary>
        public static void Component(int i, in SeaConditions c, out double k, out double om, out double a, out double ha)
        {
            double lam = Lam[i];
            k = 2 * Math.PI / lam;
            om = Omega(k, c.DepthM);
            // band edges halfway (geometrically) to the neighbouring components within the same group
            int lo = i < PhysN ? 0 : PhysN, hi = i < PhysN ? PhysN - 1 : N - 1;
            double wPrev = i > lo ? Omega(2 * Math.PI / Lam[i - 1], c.DepthM) : om * om / Omega(2 * Math.PI / Lam[i + 1], c.DepthM);
            double wNext = i < hi ? Omega(2 * Math.PI / Lam[i + 1], c.DepthM) : om * om / wPrev;
            double w0 = Math.Sqrt(wPrev * om), w1 = Math.Sqrt(om * wNext);
            const int S = 24;   // Simpson
            double h = (w1 - w0) / S, e = Jonswap(w0, c.WindMs, c.FetchM) + Jonswap(w1, c.WindMs, c.FetchM);
            for (int j = 1; j < S; j++) e += (j % 2 == 1 ? 4 : 2) * Jonswap(w0 + j * h, c.WindMs, c.FetchM);
            e *= h / 3;
            a = Math.Sqrt(2 * Math.Max(e, 0)) * Math.Sqrt(DepthFactor(om, c.DepthM));
            a = Math.Min(a, BreakingAmpOverLam * lam);
            ha = Choppiness * a;
        }
    }
}

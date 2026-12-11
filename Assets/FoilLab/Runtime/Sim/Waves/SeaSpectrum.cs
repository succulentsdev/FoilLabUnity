// SeaSpectrum.cs — the ocean-wave formulas behind WaveSpectrum.Sea (SeaField), in one place:
//   dispersion        ω² = g·k·tanh(k·h)
//   wind sea          JONSWAP for wind U10 and fetch F (Hasselmann et al. 1973: α = 0.076·X^-0.22, ωp = 22·(g/U)·X^-0.33,
//                     X = gF/U², capped at the fully developed X = 2.17e4, where it matches Pierson-Moskowitz)
//   wind-sea height   fetch-limited growth Hs = 0.0016·sqrt(X)·U²/g (JONSWAP), capped at the fully developed
//                     Hs∞ = 0.214·U²/g (≈ 2.3 m at 20 kt); the spectrum's shape sets how that energy spreads over the slots
//   swell             the JONSWAP shape about a given peak period, scaled to a given significant height
//   finite depth      Kitaigorodskii's depth factor φ(ωh) (the TMA spectrum) for the reference depth
//   shoaling          Green's-law amplitude factor Ks = 1/sqrt(2·n·tanh(kh)) from deep-water k0 (Eckart's explicit kh)
// Allocates nothing.
using System;

namespace FoilLab.Sim
{
    public static class SeaSpectrum
    {
        public const double Gamma = 3.3;
        /// <summary>Fully developed sea: the JONSWAP fetch parameter X stops growing here (PM limit).</summary>
        public const double XMax = 2.17e4;
        const double G = SimMath.G;

        /// <summary>Wavenumber → angular frequency with the finite-depth term (depth ≤ 0 or huge = deep water).</summary>
        public static double Omega(double k, double depth) => Math.Sqrt(G * k * (depth > 0 && k * depth < 20 ? Math.Tanh(k * depth) : 1));

        /// <summary>JONSWAP peak frequency (rad/s) for wind U (m/s) over fetch F (m).</summary>
        public static double PeakOmega(double U, double F)
        {
            U = Math.Max(U, 0.5);
            double X = Math.Min(G * Math.Max(F, 10) / (U * U), XMax);
            return 22 * (G / U) * Math.Pow(X, -0.33);
        }

        /// <summary>Fully developed wind-sea Hs over U²/g (Pierson-Moskowitz, U10): 2.3 m at 20 kt.</summary>
        public const double FullyDevelopedHs = 0.214;

        /// <summary>Significant height (m) of the wind sea for wind U (m/s) at 10 m over fetch F (m).</summary>
        public static double WindSeaHs(double U, double F)
        {
            if (!(U > 0.05)) return 0;
            double X = G * Math.Max(F, 10) / (U * U);
            return Math.Min(0.0016 * Math.Sqrt(X), FullyDevelopedHs) * U * U / G;
        }

        /// <summary>JONSWAP spectral density S(ω) (m²·s) for wind U (m/s) at 10 m over fetch F (m).</summary>
        public static double Jonswap(double w, double U, double F, double gamma = Gamma)
        {
            if (w <= 0 || !(U > 0.05)) return 0;
            U = Math.Max(U, 0.5);
            double X = Math.Min(G * Math.Max(F, 10) / (U * U), XMax);
            double alpha = 0.076 * Math.Pow(X, -0.22), wp = 22 * (G / U) * Math.Pow(X, -0.33);
            return alpha * G * G * Shape(w, wp, gamma);
        }

        /// <summary>The JONSWAP shape ω^-5·exp(-1.25(ωp/ω)^4)·γ^r without α·g² (the swell spectrum is scaled to its Hs instead).</summary>
        public static double Shape(double w, double wp, double gamma)
        {
            if (w <= 0) return 0;
            double sg = w <= wp ? 0.07 : 0.09, dd = w - wp, r = Math.Exp(-(dd * dd) / (2 * sg * sg * wp * wp));
            double w2 = w * w, q = wp / w, q2 = q * q;
            return 1 / (w2 * w2 * w) * Math.Exp(-1.25 * q2 * q2) * Math.Pow(gamma, r);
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

        /// <summary>Green's-law shoaling coefficient for a wave of deep-water wavenumber k0 in depth h (1 in deep water, dips to
        /// ~0.91 at k0·h ≈ 0.8, then grows as the water shoals). Eckart's kh ≈ k0h/sqrt(tanh k0h). Mirrored in FoilLabGerstner.hlsl.</summary>
        public static double Shoaling(double k0, double h)
        {
            double x = k0 * h;
            if (x >= 10) return 1;
            if (!(x > 1e-6)) return 1e6;
            double kh = x / Math.Sqrt(Math.Tanh(x));
            double n = 0.5 + kh / Math.Sinh(2 * kh);
            return 1 / Math.Sqrt(2 * n * Math.Tanh(kh));
        }

        /// <summary>∫ f(ω) dω over [w0, w1] by Simpson's rule (n even). `kind` 0 = JONSWAP(U, F, gamma), 1 = Shape(wp, gamma).</summary>
        public static double Integrate(int kind, double w0, double w1, double U, double F, double wp, double gamma, int n = 16)
        {
            if (!(w1 > w0)) return 0;
            if ((n & 1) == 1) n++;
            double h = (w1 - w0) / n;
            double e = F_(kind, w0, U, F, wp, gamma) + F_(kind, w1, U, F, wp, gamma);
            for (int j = 1; j < n; j++) e += (j % 2 == 1 ? 4 : 2) * F_(kind, w0 + j * h, U, F, wp, gamma);
            return Math.Max(0, e * h / 3);
        }

        static double F_(int kind, double w, double U, double F, double wp, double gamma) => kind == 0 ? Jonswap(w, U, F, gamma) : Shape(w, wp, gamma);
    }
}

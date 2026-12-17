using System;

namespace FoilLab.Sim
{
    public sealed partial class FoilSim
    {
        /// <summary>Catamaran wave-resistance interference factor τ: Rr(cat) = (1 + τ)·Σ Rr(demihull alone), Fn on hull length, s = hull
        /// centre spacing. Source: Insel &amp; Molland 1992 (Trans. RINA, "An investigation into the resistance components of
        /// high speed displacement catamarans") and Molland, Wellicome &amp; Couser 1994 (Southampton series, s/L 0.2–0.5): positive over
        /// the hump (Fn ~0.35–0.55), peak ~+0.9 at s/L 0.2 falling to ~+0.2 at 0.5; back to ≈0 by Fn ~0.65 and slightly negative
        /// (~-0.25 of the peak) around Fn 0.75–0.9 where the hulls' wave systems fall in phase. The curves were read from memory of the
        /// published figures (not digitised, no web access used), so the amplitudes are an estimate: A(s/L) = 0.30·(0.4/s/L)^1.6
        /// gives 0.90 / 0.47 / 0.30 / 0.21 at s/L 0.2 / 0.3 / 0.4 / 0.5. Smooth, allocation-free.</summary>
        public static double InterferenceFactor(double fn, double sOverL)
        {
            double s = Math.Max(0.1, sOverL);
            double a = 0.30 * Math.Pow(0.4 / s, 1.6);
            double h = (fn - 0.45) / 0.10, n = (fn - 0.78) / 0.15;
            return a * (Math.Exp(-h * h) - 0.25 * Math.Exp(-n * n));
        }

        /// <summary>Share of the interference acting: both hulls equally in the water 1, one flown 0 (smoothstep of the min/max of the
        /// two hulls' buoyancy), so a boat on one hull has no second wave system to interfere with.</summary>
        public static double InterferenceWeight(double b0, double b1)
        {
            double hi = Math.Max(b0, b1);
            if (hi <= 0) return 0;
            double r = Math.Max(0, Math.Min(b0, b1)) / hi;
            return r * r * (3 - 2 * r);
        }
    }
}

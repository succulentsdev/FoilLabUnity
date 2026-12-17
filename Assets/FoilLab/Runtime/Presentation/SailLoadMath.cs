// SailLoadMath.cs — the scalars behind the GPU sail load (SailLoadDriver, FoilLabSailLoad.hlsl), derived on the view side from what the
// sim already reports (apparent wind, sheet angle): normalised dynamic pressure, sheet tension, smoothing and flutter phase.
// Engine-free, so the offline test runner compiles it beside its tests.
using System;

namespace FoilLab
{
    public static class SailLoadMath
    {
        public const double KT = 0.514444, Rho = 1.225, D2R = Math.PI / 180, TwoPi = 2 * Math.PI;

        public static double Clamp01(double v) => v > 0 ? (v < 1 ? v : 1) : 0;   // NaN gives 0
        public static double Smooth01(double t) { t = Clamp01(t); return t * t * (3 - 2 * t); }

        /// <summary>q = 0.5 rho V^2 (Pa) for an apparent wind speed in m/s.</summary>
        public static double DynamicPressure(double awsMs) => 0.5 * Rho * awsMs * awsMs;

        /// <summary>Dynamic pressure as a fraction of that at <paramref name="refKt"/>, capped at 1.5 so a squall cannot tear the sail off its shape.</summary>
        public static double Q01(double awsMs, double refKt)
        {
            double r = Math.Max(refKt, 1) * KT, q = awsMs * awsMs / (r * r);
            return q > 0 ? Math.Min(q, 1.5) : 0;
        }

        /// <summary>Sheet tension 0..1 from the sail's drawn angle off the centreline (rad): hard in at 6 degrees or less, slack by 56.</summary>
        public static double Tension(double sheetAngleRad) => 1 - Smooth01((Math.Abs(sheetAngleRad) - 6 * D2R) / (50 * D2R));

        /// <summary>0 while the sail crosses the centreline in a tack or gybe, 1 once it has drawn 2 degrees to either side: the load
        /// fades out and back in through the crossing instead of jumping from one side to the other.</summary>
        public static double TackEnvelope(double sheetAngleRad) => Smooth01(Math.Abs(sheetAngleRad) / 0.035);

        /// <summary>First-order follow with its own time constant rising and falling (s). dt 0 holds; a non-positive constant snaps.</summary>
        public static double Follow(double current, double target, double dt, double tauUp, double tauDown)
        {
            if (!(dt > 0)) return current;
            double tau = target > current ? tauUp : tauDown;
            return tau > 0 ? current + (target - current) * (1 - Math.Exp(-dt / tau)) : target;
        }

        /// <summary>A flutter frequency (Hz) that rises with the apparent wind between two speeds and never leaves its band.</summary>
        public static double BandHz(double awsMs, double loKt, double hiKt, double hzLo, double hzHi)
            => hzLo + (hzHi - hzLo) * Smooth01((awsMs / KT - loKt) / Math.Max(hiKt - loKt, 1e-6));

        /// <summary>Advance a phase (rad) by hz over dt, wrapped to 0..2 pi: a changing frequency then never jumps the wave.</summary>
        public static double Advance(double phase, double hz, double dt)
        {
            if (!(dt > 0) || !(hz > 0)) return phase;
            phase += TwoPi * hz * dt;
            return phase - TwoPi * Math.Floor(phase / TwoPi);
        }
    }
}

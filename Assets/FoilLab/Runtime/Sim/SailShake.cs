// SailShake.cs — the wind-driven shake / turbulence on fabric sails: nothing below 10 kt, a slight tremor from 10 kt that grows slowly to
// 20 kt (30% of full), then keeps building toward a hard shudder by about 35 kt. Pure C# (engine-free), shared by HobieSails, JibRig and
// the class boats' cloth (ClassSailCloth).
using System;

namespace FoilLab.Sim
{
    public static class SailShake
    {
        const double KT = 0.514444;

        /// <summary>0..1 shake amount for a true wind speed in m/s.</summary>
        public static double Amount(double twsMs)
        {
            double kt = twsMs / KT;
            if (!(kt > 10)) return 0;
            double a = 0.30 * Math.Pow(Math.Min((kt - 10) / 10, 1), 0.8);
            if (kt > 20) { double t = Math.Min((kt - 20) / 15, 1); a += 0.70 * t * t * (3 - 2 * t); }
            return a;
        }

        /// <summary>0..1 slackness for a true wind speed in m/s: 1 at dead calm (most deflated), about 0.25 at 3 kt (a little baggy still), gone by 5 kt.</summary>
        public static double Slack(double twsMs)
        {
            double kt = Math.Max(0, twsMs / KT);
            if (kt >= 5) return 0;
            if (kt <= 3) return 1 - 0.75 * kt / 3;
            double t = (kt - 3) / 2; return 0.25 * (1 - t * t * (3 - 2 * t));
        }

        /// <summary>Baggy, deflated cloth (m): a sag toward <paramref name="side"/> (the lee, +-1) across the chord plus slow soft wrinkles; luff-pinned by the caller.</summary>
        public static double Baggy(double slack, double t, double v, double f, double size, double side)
        {
            if (slack <= 0) return 0;
            double sag = side * Math.Sin(Math.PI * Math.Pow(f, 0.8)) * (0.10 + 0.04 * Math.Sin(t * 0.5 + v * 3.0));
            double wr = 0.035 * Math.Sin(v * 9.0 + f * 7.0 + t * 0.9) * Math.Sin(f * 4.0 - v * 5.0 + t * 0.6) + 0.02 * Math.Sin(v * 17.0 - f * 11.0 + t * 1.3);
            return slack * size * (sag * Math.Sin(Math.PI * v * 0.9 + 0.15) + wr * (0.4 + f));
        }

        /// <summary>Weight 1 at a sail's sheeted corner falling smoothly to 0 at <paramref name="radius"/> away: where the sheet's pull gathers the cloth into the corner.</summary>
        public static double CornerW(double dist, double radius)
        {
            double t = 1 - dist / radius; if (t <= 0) return 0; if (t >= 1) return 1; return t * t * (3 - 2 * t);
        }

        /// <summary>How far (as a fraction of the corner radius) the sheet draws the corner out along its pull, for sail load 0..1.</summary>
        public static double CornerPull(double load) => 0.35 * (0.5 + 0.5 * Math.Max(0, Math.Min(1, load)));

        /// <summary>Out-of-plane displacement (m) at height fraction v and chord fraction f (0 luff, 1 leech): irregular, strongest at the leech.
        /// <paramref name="size"/> is the sail's size relative to the Hobie 14 main; the caller applies the luff pin.</summary>
        public static double Offset(double amount, double t, double v, double f, double size)
        {
            if (amount <= 0) return 0;
            double s = amount * size * 0.030;
            double w = 0.5 * Math.Sin(t * 17.3 + v * 11.0 + f * 5.1) + 0.35 * Math.Sin(t * 24.1 + v * 6.7 - f * 8.3) + 0.4 * Math.Sin(t * 9.7 + v * 3.1 + f * 2.0);
            return s * Math.Pow(f, 1.8) * w * (0.7 + 0.3 * Math.Sin(t * 1.9 + v * 2.3));
        }
    }
}

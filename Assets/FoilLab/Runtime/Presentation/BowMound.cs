// Pressure pair shared by the live waterline and the wake planner.
using System;
using FoilLab.Sim;

namespace FoilLab
{
    public sealed class BowMound
    {
        /// <summary>Extra mound push at a full crest slam (0 = none).</summary>
        public double SlamGain = 0.6;

        readonly double[] _k, _speed;

        public BowMound(int hulls) { _k = new double[hulls]; _speed = new double[hulls]; }

        public void Reset() { Array.Clear(_k, 0, _k.Length); Array.Clear(_speed, 0, _speed.Length); }

        /// <summary>Writes two impulses (mound, trough) per hull that is in the water or still fading out; hullGain and
        /// hullOsc are the simulator's own tunables. Returns the count written.</summary>
        public int Build(WaterUniformDriver.HullFx[] hulls, int hullCount, double hullGain, double hullOsc, Span<WakeImpulse> output)
        {
            int n = 0;
            for (int h = 0; h < hullCount && h < _k.Length; h++)
            {
                var e = hulls[h];
                double k, u;
                if (e.Wet && e.Immersion > 0)
                {
                    k = Clamp(e.Immersion / 0.15, 0, 1) * Smooth(0.3, 1.5, e.Speed);
                    u = Math.Min(e.Speed, 12);
                    _k[h] = k; _speed[h] = u;
                }
                else
                {   // lifted clear: the last wet push, ebbing with the bow wave
                    k = _k[h] * e.Fade; u = _speed[h];
                    if (e.Fade <= 0) { _k[h] = 0; _speed[h] = 0; }
                }
                k *= hullGain;
                if (!(k >= 1e-3) || n + 2 > output.Length) continue;
                double wl = Math.Sqrt((e.Bow.x - e.Stern.x) * (e.Bow.x - e.Stern.x) + (e.Bow.z - e.Stern.z) * (e.Bow.z - e.Stern.z));
                if (!(wl > 0.05)) continue;
                double L = wl;
                double hb = Math.Max(0.06, Math.Max(e.MidBeam, e.ShoulderBeam));
                if (e.MidBeam + e.ShoulderBeam <= 0) hb = Math.Max(0.06, e.HalfBeam);
                // Scale dynamic pressure by immersed cross section. Limit the head as
                // the hull approaches planing speed, without boosting slender hulls.
                double head = u * u / (1 + u * u / (9.81 * L));
                double accel = 0.14 * Math.Sqrt(hb / L) * head * k;
                double slam = 1 + SlamGain * Clamp(e.Slam, 0, 1);
                double fx = e.Fwd.x, fz = e.Fwd.z;
                double rate = 2 * Math.PI * Math.Max(u / 3, 1) / Math.Max(0.3 * L, 1.5);
                for (int part = 0; part < 2; part++)
                {
                    double off = part == 0 ? 0.12 : 0.62;   // mound just abaft the stem's waterline, trough past mid-hull
                    output[n++] = new WakeImpulse
                    {
                        X = e.Bow.x - fx * off * L, Z = e.Bow.z - fz * off * L, DirX = fx, DirZ = fz,
                        RAlong = 0.16 * L, RAcross = hb,
                        Accel = part == 0 ? accel * slam : -accel,
                        Foam = 0, Bub = 0,
                        Osc = hullOsc, OscRate = rate, Phase = h,
                    };
                }
            }
            return n;
        }

        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        static double Smooth(double a, double b, double x) { double t = Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
    }
}

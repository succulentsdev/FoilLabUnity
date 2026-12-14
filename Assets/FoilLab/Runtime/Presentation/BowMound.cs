// BowMound.cs — each hull's bow pressure mound and amidships trough, stamped into the wave-equation wake
// (WakeWaveSimulator.AddImpulse) from the bow wave's waterline coupling, in plain C# (no UnityEngine), web frame.
// The mound and trough match WakeWavePlanner's own hull dipole (same size, placement and push, so the wake's V is unchanged
// at steady speed), and add what the bow wave knows: a hull that lifts clear ebbs out over the coupling's fade instead of
// stopping in one frame, and a crest slam heaps the mound up for a moment. While it runs, the simulator's own hull dipoles
// are switched off (builtInHullDipoles = false). No allocation per frame.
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
                if (k < 1e-3 || n + 2 > output.Length) continue;
                double wl = Math.Sqrt((e.Bow.x - e.Stern.x) * (e.Bow.x - e.Stern.x) + (e.Bow.z - e.Stern.z) * (e.Bow.z - e.Stern.z));
                double L = Math.Max(Math.Max(e.Length, wl), 1.0), hb = Math.Max(e.HalfBeam, 0.15);
                double slender = Math.Pow(Math.Min(Math.Max(1.6 / hb, 1), 4), 0.75);
                double accel = 0.1 * Math.Sqrt(hb / L) * slender * u * u * k;
                double slam = 1 + SlamGain * Clamp(e.Slam, 0, 1);
                double fx = e.Fwd.x, fz = e.Fwd.z;
                double rate = 2 * Math.PI * Math.Max(u / 3, 1) / Math.Max(0.3 * L, 1.5);
                for (int part = 0; part < 2; part++)
                {
                    double off = part == 0 ? 0.12 : 0.62;   // mound just abaft the stem's waterline, trough past mid-hull
                    output[n++] = new WakeImpulse
                    {
                        X = e.Bow.x - fx * off * L, Z = e.Bow.z - fz * off * L, DirX = fx, DirZ = fz,
                        RAlong = 0.22 * L, RAcross = hb,
                        Accel = part == 0 ? accel * slam : -accel,
                        Foam = (part == 0 ? 1.0 : 0.3) * k, Bub = (part == 0 ? 1.0 : 3.0) * k,
                        Osc = hullOsc, OscRate = rate, Phase = 7 * off + h,
                    };
                }
            }
            return n;
        }

        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        static double Smooth(double a, double b, double x) { double t = Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
    }
}

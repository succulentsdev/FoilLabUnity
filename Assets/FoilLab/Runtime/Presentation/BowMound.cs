// Pressure pair shared by the live waterline and the wake planner.
using System;
using FoilLab.Sim;

namespace FoilLab
{
    public sealed class BowMound
    {
        /// <summary>Extra mound push at a full crest slam (0 = none).</summary>
        public double SlamGain = 0.6;

        /// <summary>0..1 blend from the original beam/length law (0) to the displaced-section budget (1): the pair's total
        /// push follows the hull's displacement load (see <see cref="DisplacementLoad"/>), so every class parts the same
        /// water for the section it actually sinks.</summary>
        public double Budget = 1;

        /// <summary>Mound+trough push (m/s² · m², both stamps) per unit displacement load, set so the Hobie 14 keeps its
        /// old mound across Fr 0.35-0.5.</summary>
        public const double MoundPerLoad = 4.2;

        public const double MaxAttachedPressureFraction = 0.4;

        /// <summary>Share of incoming displacement flux reserved for the attached ridge, film and droplets.
        /// Dynamic head approaches the immersion head smoothly so a skimming stem cannot consume the residual wake.</summary>
        public static double AttachedFlowFraction(double bowSurge, double entryDown, double immersion, double fade)
        {
            double u = Math.Max(0, bowSurge), w = Math.Max(0, entryDown);
            double speed2 = u * u + w * w;
            if (!(immersion > 0) || !(speed2 > 0)) return 0;
            double head = 2 * 9.81 * immersion;
            return MaxAttachedPressureFraction * speed2 / (speed2 + head) * Smooth(0, 0.06, immersion) * Clamp(fade, 0, 1);
        }

        internal static double ResidualFraction(double attached) => 1 - Clamp(attached, 0, MaxAttachedPressureFraction);

        readonly double[] _k, _speed, _load, _ease;

        public BowMound(int hulls)
        {
            _k = new double[hulls]; _speed = new double[hulls]; _load = new double[hulls]; _ease = new double[hulls];
        }

        public void Reset()
        {
            Array.Clear(_k, 0, _k.Length); Array.Clear(_speed, 0, _speed.Length);
            Array.Clear(_load, 0, _load.Length); Array.Clear(_ease, 0, _ease.Length);
        }

        /// <summary>The hull's displacement load (m³/s²): the dynamic head over its widest immersed section, per metre of
        /// waterline, U²·A/L with the head capped at the immersed depth (2gT) so a fast hull skimming the surface cannot
        /// drive a full wake. A slender-body hull makes waves in proportion to this. 0 when the hull has no section.</summary>
        public static double DisplacementLoad(double speed, double immersion, double sectionArea, double length)
        {
            if (!(sectionArea > 0) || !(length > 0.05) || !(immersion > 0)) return 0;
            double u2 = speed * speed, cap = 2 * 9.81 * immersion;
            return u2 * cap / (u2 + cap) * sectionArea / length;
        }

        /// <summary>Writes two impulses (mound, trough) per hull that is in the water or still fading out; hullGain and
        /// hullOsc are the simulator's own tunables. Returns the count written.</summary>
        public int Build(WaterUniformDriver.HullFx[] hulls, int hullCount, double hullGain, double hullOsc, Span<WakeImpulse> output)
        {
            int n = 0;
            for (int h = 0; h < hullCount && h < _k.Length; h++)
            {
                var e = hulls[h];
                double wl = Math.Sqrt((e.Bow.x - e.Stern.x) * (e.Bow.x - e.Stern.x) + (e.Bow.z - e.Stern.z) * (e.Bow.z - e.Stern.z));
                double k, u, load, ease;
                if (e.Wet && e.Immersion > 0)
                {
                    k = Clamp(e.Immersion / 0.15, 0, 1) * Smooth(0.3, 1.5, e.Speed);
                    u = Math.Min(e.Speed, 12);
                    ease = Smooth(0.3, 1.5, e.Speed);
                    load = DisplacementLoad(u, e.Immersion, e.SectionArea, wl);
                    _k[h] = k; _speed[h] = u; _load[h] = load; _ease[h] = ease;
                }
                else
                {   // lifted clear: the last wet push, ebbing with the bow wave
                    k = _k[h] * e.Fade; u = _speed[h]; load = _load[h]; ease = _ease[h] * e.Fade;
                    if (e.Fade <= 0) { _k[h] = 0; _speed[h] = 0; _load[h] = 0; _ease[h] = 0; }
                }
                k *= hullGain; ease *= hullGain;
                if (!(wl > 0.05) || n + 2 > output.Length) continue;
                double L = wl;
                double hb = Math.Max(0.06, Math.Max(e.MidBeam, e.ShoulderBeam));
                if (e.MidBeam + e.ShoulderBeam <= 0) hb = Math.Max(0.06, e.HalfBeam);
                // Scale dynamic pressure by immersed cross section. Limit the head as
                // the hull approaches planing speed, without boosting slender hulls.
                double head = u * u / (1 + u * u / (9.81 * L));
                double accel = 0.14 * Math.Sqrt(hb / L) * head * k;
                // Budget: both stamps together push MoundPerLoad x the displacement load. A hull with no section data
                // (or the law geometry) keeps the old law.
                double budget = load > 0 ? Clamp(Budget, 0, 1) : 0;
                if (budget > 0)
                    accel += budget * (MoundPerLoad * load * ease / (2 * Math.PI * 0.16 * L * hb) - accel);
                if (budget > 0 ? !(accel >= 1e-6) : !(k >= 1e-3)) continue;
                double slam = 1 + SlamGain * Clamp(e.Slam, 0, 1);
                accel *= ResidualFraction(e.AttachedPressureFraction);
                double fx = e.Fwd.x, fz = e.Fwd.z;
                double rate = 2 * Math.PI * Math.Max(u / 3, 1) / Math.Max(0.3 * L, 1.5);
                for (int part = 0; part < 2; part++)
                {
                    // Release at the wet exit. A fine run recovers gradually while a full transom sheds at its edge.
                    double off = part == 0 ? 0.12 : 0.62 + budget * (0.17 + 0.17 * Smooth(0.1, 1, e.ExitBeam / hb));
                    double pulse = part == 0 ? slam : 1;
                    output[n++] = new WakeImpulse
                    {
                        X = e.Bow.x - fx * off * L, Z = e.Bow.z - fz * off * L, DirX = fx, DirZ = fz,
                        // Concentrate the slam without changing the integrated lift of the budgeted pair.
                        RAlong = 0.16 * L / (1 + budget * (pulse - 1)), RAcross = hb,
                        Accel = part == 0 ? accel * pulse : -accel,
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

// WhiteWater.cs — how much white water a hull makes, from the energy it spends making waves instead of from its speed alone.
//
// A hull pushes its immersed section A through the water at speed U, doing work at about rho * A * U^3 (dynamic head times
// section times speed). Only part of that work goes into waves steep enough to break: almost none at a walk (the bow wave is a
// low swell), rising through Froude 0.25-0.5 as the bow and shoulder waves steepen past breaking, all of it from the hump on
// (above it the spray root and the shoulder keep breaking). White water therefore grows with the cube of speed once the onset
// is passed, not linearly from a slow walk as the speed-gated law did. How deep the hull sits (lift-out) is left to the
// callers, which already taper every hull source by its immersion.
//
// Power is given relative to the same hull at Froude 0.5 (where the old speed-gated law reached full strength), so at Fr 0.5
// every hull makes the foam it made before; below it much less (Fr 0.3: about 2 %), above it more, softly limited (Visible) so
// a fast boat churns a wider, longer white trail instead of painting the whole wake white.
//
// Slow boats are not left with nothing, though: even at a few knots the water a transom drags along is turbulent and full of
// fine bubbles, a faint aerated lane behind each hull (a Hobie 16 at 3 kt in a drone photo). SlowWash is that floor: it fades in
// from a crawl to Fr 0.22 and holds 0.8 of the Fr 0.5 amount (a quarter read as nothing in a 3 kt capture), for the stern wash and the stern foam trails only (no bow or
// flank foam, no push). Plain C#, no allocation.
using System;

namespace FoilLab
{
    public static class WhiteWater
    {
        /// <summary>Froude number on wet length where the power is 1 (the old law's full strength).</summary>
        public const double FrRef = 0.5;
        /// <summary>Froude range over which the bow and shoulder waves go from unbroken to breaking.</summary>
        public const double OnsetLo = 0.25, OnsetHi = 0.5;
        /// <summary>Froude range over which the flow leaving the stern turns from smooth to a churned wash.</summary>
        public const double SternLo = 0.3, SternHi = 0.65;
        /// <summary>Soft upper limit of Visible: the most foam a hull makes, as a multiple of its Fr 0.5 foam.</summary>
        public const double Cap = 3;
        /// <summary>SlowWash: the Froude range it fades in over, and its level as a share of the Fr 0.5 amount.</summary>
        public const double SlowLo = 0.08, SlowHi = 0.22, SlowFloor = 0.8;

        /// <summary>0..1: share of the wave-making work that goes into breaking water at this Froude number.</summary>
        public static double Breaking(double froude) => Smooth(OnsetLo, OnsetHi, froude);

        /// <summary>0..1: how churned the water leaving the stern is.</summary>
        public static double SternWash(double froude) => Smooth(SternLo, SternHi, froude);

        /// <summary>The aerated wash any moving wet hull leaves behind its stern, as a share of the Fr 0.5 amount (0 still, SlowFloor
        /// from Fr 0.22 up). A floor under the breaking-power law: callers take the larger of the two.</summary>
        public static double SlowWash(double froude) => SlowFloor * Smooth(SlowLo, SlowHi, froude);

        /// <summary>Breaking power relative to the same hull at Froude 0.5: (U / U_ref)^3 times the breaking share (0 dry or
        /// still). wetLength in m; immersion only says whether the hull is in the water (callers taper by depth).</summary>
        public static double Power(double speed, double wetLength, double immersion)
        {
            if (!(speed > 0) || !(wetLength > 0.05) || !(immersion > 0)) return 0;
            double c = Math.Sqrt(9.81 * wetLength), r = speed / (FrRef * c);
            return r * r * r * Breaking(speed / c);
        }

        /// <summary>Power softly limited to Cap: equal to it up to 1 (Fr 0.5 keeps the old amount), then bending smoothly
        /// over to Cap far above.</summary>
        public static double Visible(double power)
        {
            if (!(power > 0)) return 0;
            if (power <= 1) return power;
            return 1 + (Cap - 1) * (1 - Math.Exp(-(power - 1) / (Cap - 1)));
        }

        /// <summary>Gain on the local hull water's foam source (compression already grows with speed, so this is the breaking
        /// power over the speed ratio): 1 at Fr 0.5, near 0 below the onset, up to Cap fast. Takes the most churned wet hull;
        /// amount 0 returns 1 (no change).</summary>
        public static double LocalFoamGain(WaterUniformDriver.HullFx[] hulls, int count, double amount)
        {
            amount = Clamp(amount, 0, 1);
            if (amount <= 0 || hulls == null) return 1;
            double g = 0;
            for (int i = 0; i < count && i < hulls.Length; i++)
            {
                var e = hulls[i];
                if (!e.Wet) continue;
                double L = WetLength(e);
                if (!(L > 0.05) || !(e.Speed > 0)) continue;
                double fr = e.Speed / Math.Sqrt(9.81 * L);
                g = Math.Max(g, Math.Min(Cap, Power(e.Speed, L, e.Immersion) * FrRef / fr));
            }
            return 1 + amount * (g - 1);
        }

        /// <summary>Most air a hull's skin layer entrains at its waterline, as a multiple of its Fr 0.5 amount.</summary>
        public const double SkinCap = 1.5;

        /// <summary>The air one hull's skin layer pulls under along its waterline (the white edge down each side), relative to the
        /// same hull at Froude 0.5: the Visible breaking power limited to SkinCap, tapered by immersion; 0 dry or still. amount 0
        /// (the web look) keeps the speed-gated onset instead of the power law.</summary>
        /// <summary>0..1 by hull depth (m): a skimming hull (under ~4 cm) lays almost no skin foam, a normally loaded one (~18 cm) full.</summary>
        static double SkimFade(double immersion)
        {
            double s = Clamp((immersion - 0.04) / 0.14, 0, 1);
            return s * s * (3 - 2 * s);
        }

        public static double Skin(in WaterUniformDriver.HullFx e, double amount)
        {
            if (!e.Wet) return 0;
            double L = WetLength(e);
            if (!(L > 0.05) || !(e.Speed > 0)) return 0;
            amount = Clamp(amount, 0, 1);
            double gated = Breaking(e.Speed / Math.Sqrt(9.81 * L));
            double power = Math.Min(SkinCap, Visible(Power(e.Speed, L, e.Immersion)));
            return (gated + amount * (power - gated)) * SkimFade(e.Immersion);
        }

        /// <summary>The most churned wet hull's Visible power, never under its SlowWash (for the stern foam trails; 0 when no hull is
        /// wet).</summary>
        public static double BoatVisible(WaterUniformDriver.HullFx[] hulls, int count)
        {
            double v = 0;
            if (hulls == null) return 0;
            for (int i = 0; i < count && i < hulls.Length; i++)
            {
                var e = hulls[i];
                if (!e.Wet) continue;
                double L = WetLength(e);
                double slow = L > 0.05 && e.Speed > 0 ? SlowWash(e.Speed / Math.Sqrt(9.81 * L)) : 0;
                v = Math.Max(v, Math.Max(Visible(Power(e.Speed, L, e.Immersion)), slow));
            }
            return v;
        }

        public static double WetLength(in WaterUniformDriver.HullFx e)
        {
            double dx = e.Stern.x - e.Bow.x, dz = e.Stern.z - e.Bow.z;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        static double Smooth(double a, double b, double x) { double t = Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
    }
}

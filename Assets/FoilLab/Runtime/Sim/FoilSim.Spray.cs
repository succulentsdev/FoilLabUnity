// FoilSim.Spray.cs — spray drag of a fast displacement hull (whisker spray and the bow sheet). Past Fn ~0.8 a slender hull
// throws a sheet of water off its forefoot that carries momentum away: drag the friction line and the wave wall do not price.
// It scales on the dynamic pressure and the square of the waterline beam at the spray root (Savitsky & Morabito's whisker spray
// area goes as b²), comes in over Fn 0.8 → 1.4 on hull length, and grows as the bow goes down (a deeper, wider spray root).
// Pure and allocation-free; FoilSim.Hull applies it per hull (Realism.SprayCdHull) and per rudder blade (SprayCdRudder).
using System;

namespace FoilLab.Sim
{
    public sealed partial class FoilSim
    {
        /// <summary>Spray drag (N) on one hull: speed v (m/s), its waterline beam at the bow shoulder bwl (m), Froude number on hull
        /// length fnL, bow-down trim (deg, + = bow down), coefficient cd (on ½ρv²·bwl²).</summary>
        public static double SprayDrag(double v, double bwl, double fnL, double bowDownDeg, double cd)
        {
            if (cd <= 0 || bwl <= 0) return 0;
            double t = Math.Max(0, Math.Min(1, (fnL - 0.8) / 0.6)), on = t * t * (3 - 2 * t);
            double trim = 1 + Math.Max(0, Math.Min(5, bowDownDeg)) / 5;   // 5° bow down doubles the spray root (and no more)
            return 0.5 * 1025 * v * v * bwl * bwl * cd * on * trim;
        }
    }
}

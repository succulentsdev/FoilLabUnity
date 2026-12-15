using System;

namespace FoilLab
{
    /// <summary>
    /// Where the 24 m local hull field takes over from the 120 m wide wake. Both grids are driven by the same displaced
    /// volume, so near a hull only one of them may carry the hull's elevation. Inside the envelope the local field replaces
    /// the wide one (weights sum to 1); behind the stern the envelope fades over a handover length, and beyond it the wide
    /// field carries the detached wake alone. Mirrors FL_LocalHullBlend in WaterRealistic.shader: keep the two in step.
    /// </summary>
    public static class LocalWideHandover
    {
        /// <summary>Handover length behind the wet stern, as a fraction of the wet length, clamped to keep it inside the
        /// local window's good region (24 m window, 15% sponge).</summary>
        public const double HandoverFraction = 0.5, MinHandover = 1.5, MaxHandover = 4;

        /// <summary>m: how far behind the wet stern the local field fades out (0 for a dry hull).</summary>
        public static double Handover(double wetLength) =>
            wetLength > 0 ? Math.Min(MaxHandover, Math.Max(MinHandover, HandoverFraction * wetLength)) : 0;

        static double Smoothstep(double e0, double e1, double x)
        {
            double t = Math.Max(0, Math.Min(1, (x - e0) / (e1 - e0)));
            return t * t * (3 - 2 * t);
        }

        /// <summary>
        /// 0..1 envelope for one hull. aft: m behind the stem along the hull; cross: m from the centreline.
        /// run, beam, spread, width: the bow entry (BowEntry); wetLength: m from wet stem to wet stern, 0 = the older
        /// bow-only corridor; handover: m behind the stern (Handover).
        /// </summary>
        public static double Envelope(double aft, double cross, double run, double beam, double spread, double width,
            double wetLength, double handover)
        {
            double corridor = beam + spread * Math.Max(aft, 0) + 2 * width;
            double fadeStart = Math.Max(0.5 * run, wetLength);
            double fadeEnd = Math.Max(run + 3, wetLength + handover);
            return (1 - Smoothstep(corridor, corridor + 1.5, Math.Abs(cross)))
                * Smoothstep(-2, -0.25, aft)
                * (1 - Smoothstep(fadeStart, fadeEnd, aft));
        }
    }
}

// Grounding.cs — the seabed as a penalty contact for hull keel points and foil tips (Realism): a spring of the boat's weight
// over 5 cm of penetration, critically-damped-ish in its normal direction, Coulomb friction along the bed. The bed is the
// still-water level minus the ShelterGrid's baked depth (land: depth 0, the bed at the waterline).
using System;

namespace FoilLab.Sim
{
    public static class Grounding
    {
        public const double SinkAtWeight = 0.05;   // m of penetration that carries the full weight
        public const double Zeta = 0.7, Mu = 0.45;

        /// <summary>Contact force (level frame, y up) at a point `pen` metres into the bed moving at v (level frame).</summary>
        public static V3 Force(double pen, V3 v, double mass, int nContacts)
        {
            if (!(pen > 0)) return V3.Zero;
            double share = mass / Math.Max(1, nContacts);
            double k = SimMath.G * mass / SinkAtWeight / Math.Max(1, nContacts);
            double c = 2 * Zeta * Math.Sqrt(k * share);
            double fn = Math.Max(0, k * Math.Min(pen, 0.5) - c * v.y);
            double vt = Math.Sqrt(v.x * v.x + v.z * v.z);
            double ft = vt > 1e-4 ? Mu * fn * Math.Min(1, vt / 0.2) / vt : 0;   // regularised Coulomb (no stick-slip chatter)
            return new V3(-ft * v.x, fn, -ft * v.z);
        }
    }
}

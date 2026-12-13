// FoilSim.Emitters.cs — per hull / ama water-deflection telemetry for the presentation (bow wave, wake, bow sheet, whisker
// spray). Read-only: it samples the surface along each hull's keel line with the step's own pose and touches no force, state
// or random stream, so the physics is unchanged. Cats: two hulls at ±CentreZ. Monohulls: one. Trimarans (SpringPointsY set):
// the main hull plus an ama at each raised lateral point. Allocates nothing.
using System;
using static FoilLab.Sim.SimMath;

namespace FoilLab.Sim
{
    public sealed partial class FoilSim
    {
        public const int MaxHullEmitters = 3;
        const int EmitterStations = 6;
        const double AmaLengthK = 0.9, WetDepth = 0.003;

        /// <summary>Fills o.Hulls / o.HullCount from this step's pose (call after the integration, with the contacts' pose).</summary>
        void FillHullEmitters(SimOutput o)
        {
            var hull = Boat.Hull;
            o.HullCount = 0;
            if (hull == null) return;
            if (hull.SpringPointsZ == null)
            {
                AddEmitter(o, -hull.CentreZ, 0, false);
                AddEmitter(o, hull.CentreZ, 0, false);
                return;
            }
            AddEmitter(o, 0, 0, false);
            var ys = hull.SpringPointsY;
            if (ys == null) return;
            var zs = hull.SpringPointsZ;
            // port ama first, so Hulls runs port → starboard (main hull at index 0 stays the "main" for single-hull consumers)
            for (int iz = 0; iz < zs.Length && o.HullCount < MaxHullEmitters; iz++)
                if (Math.Abs(zs[iz]) > 0.01 && ys[iz] > 0) AddEmitter(o, zs[iz], ys[iz], true);
        }

        void AddEmitter(SimOutput o, double zc, double yOff, bool ama)
        {
            var hull = Boat.Hull;
            double lenK = ama ? AmaLengthK : 1, half = hull.HalfLength * lenK, len = hull.Length * lenK;
            double maxD = 0, bowX = double.NaN, sternX = double.NaN, prevD = 0, prevX = 0;
            for (int i = 0; i < EmitterStations; i++)
            {
                // stern (i = 0) to bow; the ama's keel line is the main hull's rocker scaled to its length, raised by yOff
                double x = -half + len * i / (EmitterStations - 1);
                var pL = ToLevel(new V3(x, KeelY(x / lenK) + yOff, zc));
                double d = Surf(pL) - pL.y;
                if (d > maxD) maxD = d;
                bool wet = d > WetDepth, prevWet = i > 0 && prevD > WetDepth;
                if (wet && double.IsNaN(sternX)) sternX = i == 0 ? x : prevX + (x - prevX) * (WetDepth - prevD) / (d - prevD);
                if (wet) bowX = x;
                else if (prevWet) bowX = prevX + (x - prevX) * (prevD - WetDepth) / (prevD - d);
                prevD = d; prevX = x;
            }
            bool isWet = maxD > WetDepth && !double.IsNaN(bowX);
            var R = Boat.Realism;
            double halfBeam = ama ? 0.045 * len
                : (R != null && R.HalfBeam.HasValue ? R.HalfBeam.Value : hull.SpringPointsZ == null ? 0.06 * hull.Length : 0.45 * hull.BeamOverall);
            double slender = len / Math.Max(0.05, 2 * halfBeam);
            double speed = 0;
            if (isWet)
            {
                var v = RelVel(ToLevel(new V3(0.5 * (bowX + sternX), KeelY(0) + yOff, zc)));
                speed = Hypot(v.x, v.z);
            }
            o.Hulls[o.HullCount++] = new HullEmitter
            {
                BowLocal = new V3(isWet ? bowX : half, KeelY((isWet ? bowX : half) / lenK) + yOff, zc),
                SternLocal = new V3(isWet ? sternX : -half, KeelY((isWet ? sternX : -half) / lenK) + yOff, zc),
                CentreZ = zc, Length = len,
                Immersion = isWet ? maxD : 0, Speed = speed, HullSpeed = 0.4 * Math.Sqrt(G * len),
                HalfBeam = halfBeam, Sharpness = Clamp((slender - 3) / 9, 0, 1),
                Wet = isWet, Ama = ama,
            };
        }
    }
}

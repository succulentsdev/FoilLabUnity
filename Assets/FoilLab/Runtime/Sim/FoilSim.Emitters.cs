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
        const int EmitterStations = 11;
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
            double speed = 0, entryDepth = 0;
            V3 entryVelocity = default;
            if (isWet)
            {
                var v = RelVel(ToLevel(new V3(0.5 * (bowX + sternX), KeelY(0) + yOff, zc)));
                speed = Hypot(v.x, v.z);
                double x = bowX - 0.12 * (bowX - sternX);
                var entry = ToLevel(new V3(x, KeelY(x / lenK) + yOff, zc));
                entryDepth = Math.Max(0, Surf(entry) - entry.y - WetDepth);
                entryVelocity = RelVel(entry);
            }
            // Evaluate the waterplane at the sampled section, even when planing
            // has moved first contact well aft of the stem. Use the same section
            // law as HalfBreadth, with the emitter's own beam and rocker for amas.
            double Breadth(double fraction, double immersion = -1)
            {
                if (!isWet) return 0;
                double x = bowX - fraction * (bowX - sternX);
                if (immersion < 0)
                {
                    var point = ToLevel(new V3(x, KeelY(x / lenK) + yOff, zc));
                    immersion = Surf(point) - point.y - WetDepth;
                }
                if (!(immersion > 0)) return 0;
                double u = Clamp(x / half, -1, 1);
                double taper = Math.Pow(Math.Abs(u), ama ? 2 : R?.BreadthPow ?? 2);
                double plan = 1 - taper * (u > 0 ? 1 : 1 - (R?.TransomK ?? 0.5));
                double depth = Math.Max(0.1 * hull.Depth, hull.Depth * (1 + 0.25 * u * u) - KeelY(x / lenK));
                double chine = Math.Max(0.001, depth * (R?.ChineK ?? 1));
                double q = Math.Pow(Math.Min(1, immersion / chine), Math.Max(0, R?.SectionQ ?? 0.5));
                return halfBeam * plan * q * (1 + (R?.Flare ?? 0) * Math.Max(0, immersion - chine) / depth);
            }
            o.Hulls[o.HullCount++] = new HullEmitter
            {
                BowLocal = new V3(isWet ? bowX : half, KeelY((isWet ? bowX : half) / lenK) + yOff, zc),
                SternLocal = new V3(isWet ? sternX : -half, KeelY((isWet ? sternX : -half) / lenK) + yOff, zc),
                CentreZ = zc, Length = len,
                Immersion = isWet ? maxD : 0, Speed = speed, HullSpeed = 0.4 * Math.Sqrt(G * len),
                HalfBeam = halfBeam, Sharpness = Clamp((slender - 3) / 9, 0, 1),
                BowSurge = entryVelocity.x, BowSway = entryVelocity.z, EntryDepth = entryDepth,
                EntryHalfBeam = Breadth(0.12, entryDepth),
                ShoulderBeam = Breadth(0.25), MidBeam = Breadth(0.52), ExitBeam = Breadth(0.81),
                Wet = isWet, Ama = ama,
            };
        }
    }
}

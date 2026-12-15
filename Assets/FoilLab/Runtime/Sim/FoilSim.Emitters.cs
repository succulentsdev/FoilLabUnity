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
        public const int SectionCount = 33;
        const double AmaLengthK = 0.9, WetDepth = 0.003;
        BoatParams _waterlineBoat;
        HullWaterline _waterlineMain, _waterlineAma;

        /// <summary>The model's own baked waterlines for this hull (HullWaterlines), or null: the section law.</summary>
        HullWaterline ModelWaterline(bool ama)
        {
            if (!HullWaterlines.Enabled) return null;
            if (!ReferenceEquals(_waterlineBoat, Boat))
            {
                _waterlineBoat = Boat;
                _waterlineMain = HullWaterlines.Find(Boat.Id, false);
                _waterlineAma = HullWaterlines.Find(Boat.Id, true);
            }
            return ama ? _waterlineAma : _waterlineMain;
        }

        /// <summary>Fills o.Hulls / o.HullCount from this step's pose (call after the integration, with the contacts' pose).</summary>
        void FillHullEmitters(SimOutput o)
        {
            var hull = Boat.Hull;
            o.HullCount = 0;
            o.HullVolumeScale = 1;
            if (hull == null) return;
            if (hull.SpringPointsZ == null)
            {
                AddEmitter(o, -hull.CentreZ, 0, false);
                AddEmitter(o, hull.CentreZ, 0, false);
            }
            else
            {
                AddEmitter(o, 0, 0, false);
                var ys = hull.SpringPointsY;
                var zs = hull.SpringPointsZ;
                // port ama first, so Hulls runs port → starboard (main hull at index 0 stays the "main" for single-hull consumers)
                if (ys != null)
                    for (int iz = 0; iz < zs.Length && o.HullCount < MaxHullEmitters; iz++)
                        if (Math.Abs(zs[iz]) > 0.01 && ys[iz] > 0) AddEmitter(o, zs[iz], ys[iz], true);
            }
            MatchDisplacement(o);
        }

        /// <summary>The model's sections are cut at the physics hull's draft, but the physics hull has its own shape, so the
        /// two volumes disagree (a wide flat model at a law hull's draft can hold twice the boat's weight). Scale every
        /// section area, keeping the model's split between hulls and along each hull, so the wake's hulls displace exactly
        /// what this step's buoyancy carries (o.Buoy / ρg). Output only: the physics never reads it.</summary>
        void MatchDisplacement(SimOutput o)
        {
            if (!HullWaterlines.Enabled || !(o.Buoy > 0)) return;
            double emitted = 0;
            for (int h = 0; h < o.HullCount; h++)
            {
                if (ModelWaterline(o.Hulls[h].Ama) == null) return;   // law sections: leave the old volumes alone
                for (int i = 0, first = h * SectionCount; i < SectionCount; i++)
                    emitted += o.HullSections[first + i].Area * o.HullSections[first + i].Spacing;
            }
            if (!(emitted > 1e-6)) return;
            double k = Clamp(o.Buoy / (RHO_WATER * G) / emitted, MinVolumeScale, MaxVolumeScale);
            o.HullVolumeScale = k;
            for (int h = 0; h < o.HullCount; h++)
            {
                for (int i = 0, first = h * SectionCount; i < SectionCount; i++) o.HullSections[first + i].Area *= k;
                o.Hulls[h].EntryArea *= k;
            }
        }

        /// <summary>Bounds on the displacement match: a wave crest or slam can briefly make the two volumes disagree hugely.</summary>
        public const double MinVolumeScale = 0.25, MaxVolumeScale = 4;

        void AddEmitter(SimOutput o, double zc, double yOff, bool ama)
        {
            var hull = Boat.Hull;
            double lenK = ama ? AmaLengthK : 1, half = hull.HalfLength * lenK, len = hull.Length * lenK;
            var R = Boat.Realism;
            var model = ModelWaterline(ama);   // the drawn hull's waterlines, when its model has them
            double halfBeam = model != null ? model.MaxHalfBreadth : ama ? 0.045 * len
                : (R != null && R.HalfBeam.HasValue ? R.HalfBeam.Value : hull.SpringPointsZ == null ? 0.06 * hull.Length : 0.45 * hull.BeamOverall);
            int first = o.HullCount * SectionCount;
            double spacing = len / (SectionCount - 1);
            double maxD = 0, bowX = double.NaN, sternX = double.NaN, prevD = 0, prevX = 0;
            for (int i = 0; i < SectionCount; i++)
            {
                // stern (i = 0) to bow; the ama's keel line is the main hull's rocker scaled to its length, raised by yOff
                double x = -half + len * i / (SectionCount - 1);
                var pL = ToLevel(new V3(x, KeelY(x / lenK) + yOff, zc));
                double d = Surf(pL) - pL.y;
                // a modelled hull is wet where its own bottom is under water: its rocker can differ from the keel line's
                if (model != null) d += KeelY(x / lenK) + yOff - model.BottomY(x);
                // Preserve dry positions as the endpoints of the GPU's station axis.
                // Reuse this wave sample for the existing moving waterline search.
                double draft = Math.Max(0, d - WetDepth);
                var relative = draft > 0 ? RelVel(pL) : V3.Zero;
                double areaHere = 0, beamHere = 0;
                if (draft > 0 && model != null)
                {
                    double level = model.BottomY(x) + draft;   // the water's height on this station, class frame
                    areaHere = model.Area(x, level);
                    beamHere = model.HalfBreadth(x, level);
                    if (level >= model.TopY) relative = new V3(relative.x, 0, relative.z);
                }
                else if (draft > 0)
                {
                    double u = Clamp(x / half, -1, 1);
                    double depth = Math.Max(0.1 * hull.Depth, hull.Depth * (1 + 0.25 * u * u) - KeelY(x / lenK));
                    double chine = Math.Max(0.001, depth * (R?.ChineK ?? 1));
                    double q = Math.Max(0, R?.SectionQ ?? 0.5);
                    double flare = R?.Flare ?? 0;
                    double taper = Math.Pow(Math.Abs(u), ama ? 2 : R?.BreadthPow ?? 2);
                    double beam = halfBeam * (1 - taper * (u > 0 ? 1 : 1 - (R?.TransomK ?? 0.5)));
                    // Integrate the same power-law section and linear flare as Breadth.
                    // Cap at deck level. A buried section keeps its volume but no waterline.
                    double h = Math.Min(depth, draft);
                    double lower = Math.Min(h, chine), upper = h - lower;
                    double atLower = beam * Math.Pow(lower / chine, q);
                    areaHere = 2 * (atLower * lower / (q + 1) + beam * upper * (1 + 0.5 * flare * upper / depth));
                    beamHere = atLower + beam * flare * upper / depth;
                    if (draft >= depth) relative = new V3(relative.x, 0, relative.z);
                }
                o.HullSections[first + i] = new HullSection {
                    X = WorldX(pL), Z = WorldZ(pL), Spacing = spacing,
                    Area = areaHere, HalfBeam = beamHere,
                    Surge = relative.x, Sway = relative.z, Down = -relative.y
                };
                if (d > maxD) maxD = d;
                bool wet = d > WetDepth, prevWet = i > 0 && prevD > WetDepth;
                if (wet && double.IsNaN(sternX)) sternX = i == 0 ? x : prevX + (x - prevX) * (WetDepth - prevD) / (d - prevD);
                if (wet) bowX = x;
                else if (prevWet) bowX = prevX + (x - prevX) * (prevD - WetDepth) / (prevD - d);
                prevD = d; prevX = x;
            }
            bool isWet = maxD > WetDepth && !double.IsNaN(bowX);
            double slender = len / Math.Max(0.05, 2 * halfBeam);
            double speed = 0, entryDepth = 0;
            V3 entryVelocity = default;
            if (isWet)
            {
                var v = RelVel(ToLevel(new V3(0.5 * (bowX + sternX), KeelY(0) + yOff, zc)));
                speed = Hypot(v.x, v.z);
                double x = bowX - 0.12 * (bowX - sternX);
                var entry = ToLevel(new V3(x, KeelY(x / lenK) + yOff, zc));
                entryDepth = Surf(entry) - entry.y - WetDepth;
                if (model != null) entryDepth += KeelY(x / lenK) + yOff - model.BottomY(x);
                entryDepth = Math.Max(0, entryDepth);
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
                    if (model != null) immersion += KeelY(x / lenK) + yOff - model.BottomY(x);
                }
                if (!(immersion > 0)) return 0;
                if (model != null) return model.HalfBreadth(x, model.BottomY(x) + immersion);   // immersion above the model's bottom
                double u = Clamp(x / half, -1, 1);
                double taper = Math.Pow(Math.Abs(u), ama ? 2 : R?.BreadthPow ?? 2);
                double plan = 1 - taper * (u > 0 ? 1 : 1 - (R?.TransomK ?? 0.5));
                double depth = Math.Max(0.1 * hull.Depth, hull.Depth * (1 + 0.25 * u * u) - KeelY(x / lenK));
                double chine = Math.Max(0.001, depth * (R?.ChineK ?? 1));
                double q = Math.Pow(Math.Min(1, immersion / chine), Math.Max(0, R?.SectionQ ?? 0.5));
                return halfBeam * plan * q * (1 + (R?.Flare ?? 0) * Math.Max(0, immersion - chine) / depth);
            }
            // Integrate the actual section law through the draft, including chine and flare.
            // Simpson quadrature uses the same station as the local relative velocity.
            double entryBeam = Breadth(0.12, entryDepth);
            double area;
            if (model != null)
            {
                double ex = bowX - 0.12 * (bowX - sternX);
                area = isWet && entryDepth > 0 ? model.Area(ex, model.BottomY(ex) + entryDepth) : 0;
            }
            else area = entryDepth / 6 * (entryBeam + 4 * Breadth(0.12, 0.25 * entryDepth)
                + 2 * Breadth(0.12, 0.5 * entryDepth) + 4 * Breadth(0.12, 0.75 * entryDepth));
            o.Hulls[o.HullCount++] = new HullEmitter
            {
                BowLocal = new V3(isWet ? bowX : half, KeelY((isWet ? bowX : half) / lenK) + yOff, zc),
                SternLocal = new V3(isWet ? sternX : -half, KeelY((isWet ? sternX : -half) / lenK) + yOff, zc),
                CentreZ = zc, Length = len,
                Immersion = isWet ? maxD : 0, Speed = speed, HullSpeed = 0.4 * Math.Sqrt(G * len),
                HalfBeam = halfBeam, Sharpness = Clamp((slender - 3) / 9, 0, 1),
                BowSurge = entryVelocity.x, BowSway = entryVelocity.z, EntryDepth = entryDepth,
                EntryHalfBeam = entryBeam, EntryArea = area, EntryDown = Math.Max(0, -entryVelocity.y),
                ShoulderBeam = Breadth(0.25), MidBeam = Breadth(0.52), ExitBeam = Breadth(0.81),
                Wet = isWet, Ama = ama,
            };
        }
    }
}

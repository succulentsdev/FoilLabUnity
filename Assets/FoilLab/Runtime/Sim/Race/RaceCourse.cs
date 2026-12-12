// RaceCourse.cs — a windward-leeward course in the sim's wind frame (wind from +z, so every leg is axis-aligned):
//   windward mark (left to port) at +z, start / finish line across x at LineZ, leeward gate GateOffset below the line.
//   1 lap : start -> windward mark -> leeward gate -> finish (upwind, through the start line)
//   2 laps: start -> W -> gate -> W -> gate -> finish
// The line is crossed upward (toward +z); the pre-start side is below it. Committee boat is the starboard (-x) end, the pin the port (+x) end.
using System;

namespace FoilLab.Sim
{
    public struct RaceHazard { public double X, Z, R; }

    public sealed class RaceCourse
    {
        public double LineZ, CommX, PinX;          // start / finish line from the committee boat (-x) to the pin (+x)
        public double MarkX, MarkZ;                // windward mark
        public double GateX0, GateX1, GateZ;       // leeward gate (two marks, x0 < x1)
        public int Laps = 1;
        public double MarkRadius = 4;              // m: a boat inside this touches the mark
        public double CenterX => 0.5 * (CommX + PinX);
        public double LineLength => PinX - CommX;
        public double Length => MarkZ - LineZ;
        public double GateCenterX => 0.5 * (GateX0 + GateX1);
        /// <summary>Stage numbering after the start: 2k = windward mark of lap k, 2k+1 = the gate of lap k, 2*Laps = the finish.</summary>
        public int FinishStage => 2 * Laps;
        public int Stages => 2 * Laps + 1;
        /// <summary>Where the boats sail to for a stage (the gate and finish use their centre).</summary>
        public void StageTarget(int stage, out double x, out double z)
        {
            if (stage >= FinishStage) { x = CenterX; z = LineZ; }
            else if ((stage & 1) == 0) { x = MarkX; z = MarkZ; }
            else { x = GateCenterX; z = GateZ; }
        }

        /// <summary>Remaining straight-line distance from a position to the finish, through every remaining mark.</summary>
        public double DistanceToGo(double px, double pz, int stage)
        {
            if (stage > FinishStage) return 0;
            double d = 0, x = px, z = pz;
            for (int s = stage; s <= FinishStage; s++)
            {
                StageTarget(s, out double tx, out double tz);
                d += Math.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z)); x = tx; z = tz;
            }
            return d;
        }

        public static RaceCourse Simple(double centerX, double lineZ, double legLength, int laps, double lineWidth = 160, double gateWidth = 50, double gateOffset = 120)
        {
            return new RaceCourse
            {
                LineZ = lineZ, CommX = centerX - lineWidth / 2, PinX = centerX + lineWidth / 2,
                MarkX = centerX, MarkZ = lineZ + legLength,
                GateZ = lineZ - gateOffset, GateX0 = centerX - gateWidth / 2, GateX1 = centerX + gateWidth / 2,
                Laps = laps,
            };
        }
    }

    public struct CourseSpec
    {
        public double AnchorX, AnchorZ;        // where to build (the venue spawn): the nearest valid spot is used
        public double LegLength, MinLegLength; // sim m, upwind leg wanted / the shortest acceptable
        public double LineWidth, GateWidth;
        public double GateOffset;              // below the line
        public double ShoreMargin;             // clearance every mark and the sailing area must have from land / hazards
        public double MinDepth;                // water depth the area must have (m)
        public double UpwindAngleDeg;          // used to size the lateral sailing room
        public int Laps;
        public static CourseSpec Default(double ax, double az) => new CourseSpec
        {
            AnchorX = ax, AnchorZ = az, LegLength = 700, MinLegLength = 350, LineWidth = 160, GateWidth = 50, GateOffset = 150,
            ShoreMargin = 90, MinDepth = 3.5, UpwindAngleDeg = 45, Laps = 1,
        };
    }

    public static class RaceCourseBuilder
    {
        /// <summary>
        /// Finds open, navigable water for a windward-leeward course nearest the anchor. clearance(x, z) is the distance to the nearest
        /// land (negative on land; TerrainQueries.DistanceToShore), depth(x, z) the water depth (null = unknown, accepted).
        /// Hazard circles (moored carriers, bridge piers) are kept clear as well. Returns false when no spot fits.
        /// </summary>
        public static bool TryBuild(CourseSpec s, Func<double, double, double> clearance, Func<double, double, double> depth, RaceHazard[] hazards, out RaceCourse course)
        {
            course = null;
            double[] fr = { 1.0, 0.8, 0.65, 0.5 };
            for (int ring = 0; ring <= 40; ring++)
            {
                double r = ring * 120; int n = ring == 0 ? 1 : Math.Min(36, 6 + ring * 3);
                for (int k = 0; k < n; k++)
                {
                    double a = 2 * Math.PI * k / n, cx = s.AnchorX + r * Math.Cos(a), cz = s.AnchorZ + r * Math.Sin(a);
                    for (int f = 0; f < fr.Length; f++)
                    {
                        double L = Math.Max(s.MinLegLength, s.LegLength * fr[f]);
                        if (L < s.MinLegLength - 1e-6) continue;
                        if (Fits(s, cx, cz, L, clearance, depth, hazards))
                        {
                            course = RaceCourse.Simple(cx, cz, L, s.Laps, s.LineWidth, s.GateWidth, s.GateOffset);
                            return true;
                        }
                        if (fr[f] * s.LegLength <= s.MinLegLength) break;
                    }
                }
            }
            return false;
        }

        static bool Fits(CourseSpec s, double cx, double lineZ, double L, Func<double, double, double> clearance, Func<double, double, double> depth, RaceHazard[] hazards)
        {
            double halfW = s.LineWidth / 2 + 40 + 0.28 * L * Math.Tan(s.UpwindAngleDeg * Math.PI / 180);   // tacking room either side of the centre line
            double z0 = lineZ - s.GateOffset - 70, z1 = lineZ + L + 70, step = 55;
            for (double z = z0; z <= z1; z += step)
                for (double x = cx - halfW; x <= cx + halfW; x += step)
                {
                    if (clearance(x, z) < s.ShoreMargin) return false;
                    if (depth != null && depth(x, z) < s.MinDepth) return false;
                    if (hazards != null)
                        for (int i = 0; i < hazards.Length; i++)
                        { double dx = x - hazards[i].X, dz = z - hazards[i].Z, rr = hazards[i].R + s.ShoreMargin * 0.6; if (dx * dx + dz * dz < rr * rr) return false; }
                }
            return true;
        }
    }
}

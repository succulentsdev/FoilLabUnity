// Mooring.cs — a boat tied up in a slip: mooring lines (taut-only damped springs from a boat-frame tie point to a cleat fixed in
// the world) and fender boxes (the dock's walkways and fingers as soft penalty walls in the water plane). The presentation fills
// it (PlayerMarina); FoilSim.ApplyMooring turns it into forces each step through ApplyAt, so both physics models feel it and the
// boat keeps riding the waves in heave, pitch and roll. Fixed arrays, value structs: nothing here allocates per step.
using System;

namespace FoilLab.Sim
{
    /// <summary>One mooring line. Attach is boat frame (x forward, y up, z across); the anchor (cleat) is web world x / z and its
    /// height above still water. Rest is the line's slack length now; it is hauled toward Target at <see cref="Mooring.HaulRate"/>.</summary>
    public struct MooringLine
    {
        public bool On;
        public V3 Attach;
        public double Ax, Ay, Az;
        public double Rest, Target;
        /// <summary>Last step: the line's tension (N) and the straight distance tie point to cleat (m). Read by the rope view.</summary>
        public double Tension, Length;
    }

    /// <summary>A rectangle of dock in the water plane (web world): centre, unit axis along its length, half length and half width.</summary>
    public struct FenderBox
    {
        public double Cx, Cz, Ux, Uz, HalfLen, HalfWid;
    }

    public sealed class Mooring
    {
        public const int MaxLines = 4, MaxFenders = 32;
        public readonly MooringLine[] Lines = new MooringLine[MaxLines];
        public readonly FenderBox[] Fenders = new FenderBox[MaxFenders];
        public int FenderCount { get; private set; }

        /// <summary>Natural period (s) of the boat's mass on one taut line, its damping ratio, the haul-in speed (m/s) and a cap on
        /// the tension (multiples of the boat's weight) so a line tied from far off reels her in instead of snapping her across.</summary>
        public double LinePeriod = 2.5, LineZeta = 1.0, HaulRate = 0.5, MaxTensionG = 0.6;
        /// <summary>Fender walls: period (s) of the boat's mass against the dock, damping ratio, rubbing friction, the rubber's
        /// thickness (m, added round every box) and the deepest a hull point is pushed back from (deeper: she is under / past it).</summary>
        public double FenderPeriod = 0.6, FenderZeta = 0.9, FenderMu = 0.25, Pad = 0.15, MaxPen = 1.0;

        /// <summary>Last step: hull probe points touching a fender, and the largest push-in (m).</summary>
        public int Touching; public double TouchPen;

        double _bx0 = double.PositiveInfinity, _bz0 = double.PositiveInfinity, _bx1 = double.NegativeInfinity, _bz1 = double.NegativeInfinity;

        public bool Active => FenderCount > 0 || AnyLine;

        public bool AnyLine { get { for (int i = 0; i < MaxLines; i++) if (Lines[i].On) return true; return false; } }

        public int LineCount { get { int n = 0; for (int i = 0; i < MaxLines; i++) if (Lines[i].On) n++; return n; } }

        /// <summary>Tie line `slot` from the boat-frame point to the cleat. Slack starts at `rest` and is hauled in to `target`.</summary>
        public void Tie(int slot, V3 attach, double ax, double ay, double az, double rest, double target)
        {
            if ((uint)slot >= MaxLines) return;
            Lines[slot] = new MooringLine { On = true, Attach = attach, Ax = ax, Ay = ay, Az = az, Rest = Math.Max(0.05, rest), Target = Math.Max(0.05, target) };
        }

        public void Untie(int slot) { if ((uint)slot < MaxLines) Lines[slot] = default; }

        public void UntieAll() { for (int i = 0; i < MaxLines; i++) Lines[i] = default; }

        public void ClearFenders()
        {
            FenderCount = 0; Touching = 0; TouchPen = 0;
            _bx0 = _bz0 = double.PositiveInfinity; _bx1 = _bz1 = double.NegativeInfinity;
        }

        /// <summary>Add a dock rectangle (axis need not be unit length). False when full.</summary>
        public bool AddFender(double cx, double cz, double ux, double uz, double halfLen, double halfWid)
        {
            if (FenderCount >= MaxFenders) return false;
            double l = Math.Sqrt(ux * ux + uz * uz); if (!(l > 1e-9)) { ux = 1; uz = 0; l = 1; }
            ux /= l; uz /= l;
            Fenders[FenderCount++] = new FenderBox { Cx = cx, Cz = cz, Ux = ux, Uz = uz, HalfLen = halfLen, HalfWid = halfWid };
            double ex = Math.Abs(ux) * halfLen + Math.Abs(uz) * halfWid + Pad, ez = Math.Abs(uz) * halfLen + Math.Abs(ux) * halfWid + Pad;
            _bx0 = Math.Min(_bx0, cx - ex); _bx1 = Math.Max(_bx1, cx + ex);
            _bz0 = Math.Min(_bz0, cz - ez); _bz1 = Math.Max(_bz1, cz + ez);
            return true;
        }

        /// <summary>True when a point within `radius` of (x, z) can reach any fender (a cheap bounds test before the probes).</summary>
        public bool NearFenders(double x, double z, double radius) =>
            FenderCount > 0 && x > _bx0 - radius && x < _bx1 + radius && z > _bz0 - radius && z < _bz1 + radius;

        /// <summary>Push-out of a world point from fender box b: the outward normal and the depth (0 when clear).</summary>
        public double Penetration(int b, double x, double z, out double nx, out double nz)
        {
            ref readonly var f = ref Fenders[b];
            double dx = x - f.Cx, dz = z - f.Cz;
            double a = dx * f.Ux + dz * f.Uz, c = -dx * f.Uz + dz * f.Ux;   // along / across the box
            double ea = f.HalfLen + Pad - Math.Abs(a), ec = f.HalfWid + Pad - Math.Abs(c);
            nx = 0; nz = 0;
            if (ea <= 0 || ec <= 0) return 0;
            if (ec <= ea) { double s = c >= 0 ? 1 : -1; nx = -f.Uz * s; nz = f.Ux * s; return ec; }
            double t = a >= 0 ? 1 : -1; nx = f.Ux * t; nz = f.Uz * t; return ea;
        }
    }
}

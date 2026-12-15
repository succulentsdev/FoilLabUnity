// HullWaterlines.cs — each boat model's own waterline breadth and section area, for the wake emitter (FoilSim.Emitters.cs).
// The section law in BoatParams (HalfBeam, SectionQ, ChineK, …) is tuned for hydrostatics and handling, and for some classes it
// draws a hull far from the model on screen (the Corsair F27's fallback beam is 2.4x its hull's). The wake, bow wave and local
// hull water push the water the model visibly displaces, so they read these tables, baked from the .glb by
// Tools/HullWaterlineBake (HullWaterlines.Generated.cs). Hydrostatics and handling keep the section law: nothing here is a force.
// Frame: the class frame (keel line at y 0, +x bow), with the model placed as GlbBoatView places it. Allocates nothing per call.
using System;

namespace FoilLab.Sim
{
    /// <summary>One hull's (or ama's) baked waterlines: at NX evenly spaced stations, the section's lowest point, and the
    /// half-breadth and the section area (both sides) below each of a set of heights.</summary>
    public sealed class HullWaterline
    {
        public readonly string Source;
        public readonly double X0, X1;
        public readonly int NX, NY;
        readonly float[] _y, _bottom, _halfBreadth, _area;
        /// <summary>Largest half-breadth anywhere on the hull, m (sheer included).</summary>
        public readonly double MaxHalfBreadth;
        /// <summary>Lowest point of the model, class frame.</summary>
        public double KeelY => _y[0];
        public double TopY => _y[NY - 1];

        public HullWaterline(string source, double x0, double x1, int nx, float[] heights, float[] bottom, float[] halfBreadth, float[] area)
        {
            if (nx < 2 || heights.Length < 2 || bottom.Length != nx || halfBreadth.Length != nx * heights.Length || area.Length != halfBreadth.Length)
                throw new ArgumentException("hull waterline table shape", nameof(halfBreadth));
            Source = source; X0 = x0; X1 = x1; NX = nx; NY = heights.Length;
            _y = heights; _bottom = bottom; _halfBreadth = halfBreadth; _area = area;
            double m = 0;
            for (int i = 0; i < halfBreadth.Length; i++) m = Math.Max(m, halfBreadth[i]);
            MaxHalfBreadth = m;
        }

        /// <summary>The modelled hull's lowest point at station x (class frame); off the hull, a height above its sheer.</summary>
        public double BottomY(double x)
        {
            if (!(x >= X0 && x <= X1)) return TopY + 1;
            double fx = (x - X0) / (X1 - X0) * (NX - 1);
            int i = Math.Min(NX - 2, (int)fx);
            return _bottom[i] + (_bottom[i + 1] - _bottom[i]) * (fx - i);
        }

        /// <summary>Half-breadth of the waterline at station x when the water stands at height y (class frame); 0 off the hull.</summary>
        public double HalfBreadth(double x, double y) => Lookup(_halfBreadth, x, y);

        /// <summary>Immersed section area (both sides, m²) at station x when the water stands at height y; capped at the sheer.</summary>
        public double Area(double x, double y) => Lookup(_area, x, y);

        double Lookup(float[] t, double x, double y)
        {
            if (!(x >= X0 && x <= X1) || !(y > _y[0])) return 0;
            double fx = (x - X0) / (X1 - X0) * (NX - 1);
            int i = Math.Min(NX - 2, (int)fx);
            double ax = fx - i;
            int j; double ay;
            if (y >= _y[NY - 1]) { j = NY - 2; ay = 1; }
            else
            {
                j = 0;
                while (j < NY - 2 && y >= _y[j + 1]) j++;
                ay = (y - _y[j]) / (_y[j + 1] - _y[j]);
            }
            int a = i * NY + j, b = a + NY;
            double lo = t[a] + (t[a + 1] - t[a]) * ay, hi = t[b] + (t[b + 1] - t[b]) * ay;
            return lo + (hi - lo) * ax;
        }
    }

    public static partial class HullWaterlines
    {
        /// <summary>Diagnostic switch: false puts the emitter back on the BoatParams section law for every class.</summary>
        public static bool Enabled = true;

        static readonly object _gate = new object();
        static readonly System.Collections.Generic.Dictionary<string, HullWaterline> _main = new System.Collections.Generic.Dictionary<string, HullWaterline>(),
            _ama = new System.Collections.Generic.Dictionary<string, HullWaterline>();

        /// <summary>The baked waterlines of a class's main hull (or, with ama, its ama), or null when its model has none.</summary>
        public static HullWaterline Find(string classId, bool ama)
        {
            if (classId == null) return null;
            var cache = ama ? _ama : _main;
            lock (_gate)
            {
                if (!cache.TryGetValue(classId, out var t)) cache[classId] = t = Build(classId, ama);
                return t;
            }
        }
    }
}

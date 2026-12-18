using System;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    /// <summary>The exact pose the boat view uses, expressed in the water's right-handed frame.</summary>
    public readonly struct RenderWaterPose
    {
        public readonly V3 Origin, Forward, Up, Right;

        RenderWaterPose(V3 origin, V3 forward, V3 up, V3 right)
        {
            Origin = origin; Forward = forward; Up = up; Right = right;
        }

        public static RenderWaterPose FromUnity(Vector3 position, Quaternion rotation)
            => new RenderWaterPose(SimToUnity.ToSim(position), SimToUnity.ToSim(rotation * Vector3.right),
                SimToUnity.ToSim(rotation * Vector3.up), SimToUnity.ToSim(rotation * Vector3.back));

        public static RenderWaterPose FromOutput(SimOutput output)
        {
            double c = Math.Cos(output.Heading), s = Math.Sin(output.Heading);
            double cp = Math.Cos(output.Pitch), sp = Math.Sin(output.Pitch);
            double cr = Math.Cos(output.Roll), sr = Math.Sin(output.Roll);
            return new RenderWaterPose(new V3(output.Px, output.Ride, output.Pz), new V3(c * cp, sp, -s * cp),
                new V3(-c * sp * cr + s * sr, cp * cr, s * sp * cr + c * sr),
                new V3(c * sp * sr + s * cr, -cp * sr, -s * sp * sr + c * cr));
        }

        public V3 Point(V3 local) => Origin + Forward * local.x + Up * local.y + Right * local.z;
    }

    /// <summary>A side of one hull at the render instant. Coordinates and velocities use the water frame.</summary>
    public struct HullSideContact
    {
        public V3 Bow, Stern, Entry, EntryRelativeVelocity;
        public double Length, EntryDepth, EntryHalfBeam, EntryArea, Immersion;
        public bool Wet, Piercing;
    }

    /// <summary>Presentation-only view of a hull's baked section table or its authored fallback profile.</summary>
    internal readonly struct RenderHullContact
    {
        readonly FoilSim _sim;
        readonly HullEmitter _hull;
        readonly HullWaterline _model;
        readonly RenderWaterPose _pose;
        readonly IWaveField _waves;
        readonly double _time, _lengthRatio, _offsetY;
        public readonly double MinX, MaxX;
        public bool Baked => _model != null;

        public RenderHullContact(FoilSim sim, HullEmitter hull, HullWaterline model, RenderWaterPose pose, IWaveField waves, double time)
        {
            _sim = sim; _hull = hull; _model = model; _pose = pose; _waves = waves; _time = time;
            _lengthRatio = hull.Length / sim.Boat.Hull.Length;
            // The baked ama already includes its installed height. AC40/F50's tables were lifted for emitter
            // telemetry. Restore their displayed GLB offsets without changing that telemetry or the tables.
            _offsetY = model == null ? hull.SternLocal.y - sim.KeelProfileY(hull.SternLocal.x / _lengthRatio)
                : sim.Boat.Id == "ac40" ? -0.357 : sim.Boat.Id == "f50" ? -0.280 : 0;
            MinX = model?.X0 ?? -0.5 * hull.Length;
            MaxX = model?.X1 ?? 0.5 * hull.Length;
        }

        double Bottom(double x) => _offsetY + (_model?.BottomY(x) ?? _sim.KeelProfileY(x / _lengthRatio));

        double Top(double x)
        {
            if (_model != null) return _model.TopY + _offsetY;
            var hull = _sim.Boat.Hull;
            double depth = _hull.Ama ? Math.Min(hull.Depth, Math.Max(0.12, 2.2 * _hull.HalfBeam)) : hull.Depth;
            double u = 2 * x / _hull.Length;
            return _offsetY + depth * (1 + 0.25 * u * u);
        }

        public V3 Keel(double x) => _pose.Point(new V3(x, Bottom(x), _hull.CentreZ));
        public double Height(V3 p) => _waves?.HeightAt(p.x, p.z, _time, false) ?? 0;
        public V3 Surface(V3 p) => new V3(p.x, Height(p), p.z);
        public double Depth(V3 p) => Height(p) - p.y;
        public double DeckDepth(double x) => Depth(_pose.Point(new V3(x, Top(x), _hull.CentreZ)));

        public void Section(double x, double draft, out double halfBeam, out double area)
        {
            double bottom = Bottom(x);
            double limit = Math.Max(0.001, Top(x) - bottom);
            double depth = Math.Min(draft, limit);
            if (_model != null)
            {
                double y = bottom + depth - _offsetY;
                halfBeam = _model.HalfBreadth(x, y);
                area = Math.Max(0, _model.Area(x, y) - _model.Area(x, bottom - _offsetY));
                return;
            }

            var realism = _sim.Boat.Realism;
            double u = 2 * x / _hull.Length;
            double taper = Math.Pow(Math.Abs(u), _hull.Ama ? 2 : realism.BreadthPow);
            double beam = _hull.HalfBeam * (1 - taper * (u > 0 ? 1 : 1 - realism.TransomK));
            double chine = Math.Max(0.001, limit * realism.ChineK);
            double lower = Math.Min(depth, chine), upper = depth - lower;
            double q = Math.Max(0, realism.SectionQ);
            double atChine = beam * Math.Pow(lower / chine, q);
            halfBeam = atChine + beam * realism.Flare * upper / limit;
            area = 2 * (atChine * lower / (q + 1) + beam * upper * (1 + 0.5 * realism.Flare * upper / limit));
        }

        // A bounded section solve is only needed at the entry and stern. The GPU draws the surface between them.
        public V3 Waterline(double x, int side, out double draft, out double breadth)
        {
            double bottom = Bottom(x), lo = 0, hi = Math.Max(0, Top(x) - bottom);
            var keel = Keel(x);
            double d0 = Depth(keel);
            if (d0 <= 0)
            {
                draft = breadth = 0;
                return Surface(keel);
            }

            V3 p = SidePoint(x, bottom, hi, side, out breadth);
            double d1 = Depth(p);
            if (d1 >= 0)
            {
                draft = hi;
                return new V3(p.x, p.y + d1, p.z);
            }
            for (int i = 0; i < 12; i++)
            {
                draft = RootStep(lo, hi, d0, d1);
                p = SidePoint(x, bottom, draft, side, out breadth);
                double d = Depth(p);
                if (Math.Abs(d) <= 0.001) return p;
                if (d > 0) { lo = draft; d0 = d; }
                else { hi = draft; d1 = d; }
            }
            draft = 0.5 * (lo + hi);
            p = SidePoint(x, bottom, draft, side, out breadth);
            return Surface(p);
        }

        public double FreeboardAtSide(double x, double draft) => Top(x) - Bottom(x) - draft;

        // Differentiate the rolled hull surface at constant body height. Following
        // the waterline instead would mistake an incoming wave for hull curvature.
        public V3 SurfaceNormal(double x, double draft, int side)
        {
            double y = Bottom(x) + draft;
            double left = Math.Max(MinX, x - 0.035), right = Math.Min(MaxX, x + 0.035);
            Section(left, Math.Max(0, y - Bottom(left)), out double a, out _);
            Section(right, Math.Max(0, y - Bottom(right)), out double b, out _);
            double lo = Math.Max(0, draft - 0.012), hi = Math.Min(Top(x) - Bottom(x), draft + 0.012);
            Section(x, lo, out double lower, out _);
            Section(x, hi, out double upper, out _);
            return (_pose.Right * side - _pose.Forward * ((b - a) / Math.Max(0.001, right - left))
                - _pose.Up * ((upper - lower) / Math.Max(0.001, hi - lo))).Normalized;
        }

        V3 SidePoint(double x, double bottom, double draft, int side, out double breadth)
        {
            Section(x, draft, out breadth, out _);
            return _pose.Point(new V3(x, bottom + draft, _hull.CentreZ + side * breadth));
        }

        public double KeelRoot(double lo, double hi, double d0, double d1)
        {
            if (d0 == 0) return lo;
            if (d1 == 0) return hi;
            for (int i = 0; i < 14; i++)
            {
                double x = RootStep(lo, hi, d0, d1);
                double d = Depth(Keel(x));
                if (Math.Abs(d) <= 0.0005) return x;
                if ((d > 0) == (d0 > 0)) { lo = x; d0 = d; }
                else { hi = x; d1 = d; }
            }
            return 0.5 * (lo + hi);
        }

        public static double RootStep(double lo, double hi, double d0, double d1)
            => SimMath.Lerp(lo, hi, SimMath.Clamp(d0 / (d0 - d1), 0.15, 0.85));
    }
}

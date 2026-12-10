// FantasyVoyage.cs — src/maps/fantasy/voyage.js for Unity: the Dreaming River's route maths (no scene state; FantasyMapViewVoyage.cs owns worlds, raft and camera).
// The river flows toward world +x. Reach k covers x ∈ [k·Reach, (k+1)·Reach) and shows biome Order[k mod 10]; the boundary into reach k is a ~4 s mist
// "transition scene" in which the worlds swap. Everything is in the web frame (z mirrored for Unity by the caller), doubles as the web's numbers.
using System;
using System.Collections.Generic;

namespace FoilLab
{
    public static class FantasyVoyage
    {
        public const string Id = "dreaming-river";
        const double TAU = Math.PI * 2;
        public const double Biome = 360, TransLen = 32, Reach = Biome + TransLen;   // m of a biome (~45 s), of the transition, of one reach
        public static double Speed = 8, Fade = 110; public static bool Paused;       // voyage.js CFG
        public const double StartX = 40, NextLead = 130, PrevTail = TransLen + 20;

        public static readonly string[] Order =
        {
            "astral-coral-reverie", "chromatic-mirage", "prismatic-salt-flats", "sunken-megacity", "flooded-canopy",
            "clockwork-lotus", "antarctic-labyrinth", "bioluminescent-trench", "volcanic-caldera", "cloud-sea",
        };
        public static readonly string[] Space = { "Open sea", "Hero gorge", "Open expanse", "Urban corridor", "Overhead tunnel", "Open basin", "Channeled labyrinth", "Abyssal gorge", "Dramatic bowl", "Boundless finale" };
        public static readonly double Loop = Reach * Order.Length;

        /// <summary>A biome's channel: z = Σ a·sin(k·x + p); width: props rooted within 2× it slide out of the path (0: the canyon maps use their own canyon).</summary>
        public sealed class Channel { public double[] a, k, p; public double width; }
        static Channel Ch(double[] a, double[] L, double[] p, double w) { var k = new double[3]; for (int i = 0; i < 3; i++) k[i] = L[i] != 0 ? TAU / L[i] : 0; return new Channel { a = a, k = k, p = p, width = w }; }
        static readonly Dictionary<string, Channel> Channels = new Dictionary<string, Channel>
        {
            ["astral-coral-reverie"] = Ch(new double[] { 120, 45, 18 }, new double[] { 820, 330, 150 }, new[] { 0.4, 2.1, 4.0 }, 110),
            ["chromatic-mirage"] = new Channel { a = new double[] { 300, 110, 40 }, k = new[] { TAU / 2600, 2 * TAU / 2600, 3 * TAU / 2600 }, p = new double[] { 0, 0.7, 2 }, width = 0 },
            ["prismatic-salt-flats"] = Ch(new double[] { 100, 50, 18 }, new double[] { 700, 300, 140 }, new[] { 1.7, 0.3, 2.9 }, 110),
            ["sunken-megacity"] = Ch(new double[] { 70, 26, 9 }, new double[] { 430, 150, 75 }, new[] { 0.9, 2.6, 1.1 }, 90),
            ["flooded-canopy"] = Ch(new double[] { 60, 30, 12 }, new double[] { 380, 190, 95 }, new[] { 2.2, 0.5, 3.3 }, 80),
            ["clockwork-lotus"] = Ch(new double[] { 140, 30, 10 }, new double[] { 1100, 400, 160 }, new[] { 0.1, 1.9, 0.6 }, 110),
            ["antarctic-labyrinth"] = Ch(new double[] { 80, 38, 14 }, new double[] { 420, 200, 95 }, new[] { 3.0, 1.2, 0.2 }, 90),
            ["bioluminescent-trench"] = new Channel { a = new double[] { 240, 80, 0 }, k = new[] { TAU / 2400, 2 * TAU / 2400, 0 }, p = new double[] { 0, 1, 0 }, width = 0 },
            ["volcanic-caldera"] = Ch(new double[] { 130, 50, 16 }, new double[] { 900, 340, 150 }, new[] { 1.4, 3.6, 2.4 }, 110),
            ["cloud-sea"] = Ch(new double[] { 150, 60, 20 }, new double[] { 1000, 380, 170 }, new[] { 2.7, 0.8, 1.6 }, 120),
        };
        public static Channel ChannelOf(string id) => Channels[id];
        public static double ChanZ(Channel c, double x) => c.a[0] * Math.Sin(c.k[0] * x + c.p[0]) + c.a[1] * Math.Sin(c.k[1] * x + c.p[1]) + c.a[2] * Math.Sin(c.k[2] * x + c.p[2]);
        public static double ChanDZ(Channel c, double x) => c.a[0] * c.k[0] * Math.Cos(c.k[0] * x + c.p[0]) + c.a[1] * c.k[1] * Math.Cos(c.k[1] * x + c.p[1]) + c.a[2] * c.k[2] * Math.Cos(c.k[2] * x + c.p[2]);
        public static double ChanDDZ(Channel c, double x) => -(c.a[0] * c.k[0] * c.k[0] * Math.Sin(c.k[0] * x + c.p[0]) + c.a[1] * c.k[1] * c.k[1] * Math.Sin(c.k[1] * x + c.p[1]) + c.a[2] * c.k[2] * c.k[2] * Math.Sin(c.k[2] * x + c.p[2]));

        static int Mod(int a, int n) => ((a % n) + n) % n;
        public static int ReachOf(double x) => (int)Math.Floor(x / Reach);
        public static string IdOf(int k) => Order[Mod(k, Order.Length)];
        public static int BiomeIndex(int k) => Mod(k, Order.Length);
        public static string ActOf(int k) => Space[Mod(k, Space.Length)];

        static readonly Dictionary<int, double> ZOffs = new Dictionary<int, double> { [0] = 0 };
        public static double ZOff(int k)
        {
            if (ZOffs.TryGetValue(k, out var c)) return c;
            double v;
            if (k > 0) { double xb = k * Reach; v = ZOff(k - 1) + ChanZ(ChannelOf(IdOf(k - 1)), xb) - ChanZ(ChannelOf(IdOf(k)), xb); }
            else { double xb = (k + 1) * Reach; v = ZOff(k + 1) - ChanZ(ChannelOf(IdOf(k)), xb) + ChanZ(ChannelOf(IdOf(k + 1)), xb); }
            ZOffs[k] = v; return v;
        }
        public static double RiverZ(double x) { int k = ReachOf(x); return ZOff(k) + ChanZ(ChannelOf(IdOf(k)), x); }
        public static double RiverSlope(double x) => ChanDZ(ChannelOf(IdOf(ReachOf(x))), x);
        public static double RiverCurv(double x) { var c = ChannelOf(IdOf(ReachOf(x))); double m = ChanDZ(c, x); return ChanDDZ(c, x) / Math.Pow(1 + m * m, 1.5); }

        // ---- elevation ----
        public static readonly double[] Levels = { 0, 0, -30, -30, -30, -30, -30, -70, -55, 10 };
        public struct Feature { public string name; public double before, after; public int n; public double pool, band, spin; }
        static Feature Fe(string name, double before, double after, int n, double pool, double band, double spin) => new Feature { name = name, before = before, after = after, n = n, pool = pool, band = band, spin = spin };
        public static readonly Feature[] Features =
        {
            Fe("cloud glide", 120, 160, 1, 0, 34, 0), Fe("sea gate", 0, 0, 1, 0, 30, 0), Fe("cascades", 270, 40, 3, 0.4, 150, 0), Fe("crystal arch", 0, 0, 1, 0, 30, 0),
            Fe("root arch", 0, 0, 1, 0, 30, 0), Fe("torii gate", 0, 0, 1, 0, 30, 0), Fe("snow veil", 0, 0, 1, 0, 30, 0), Fe("parted sea", 160, 160, 1, 0, 22, 1),
            Fe("vent lift", 60, 100, 2, 0.3, 26, 0), Fe("sky ramp", 220, 220, 2, 0.25, 20, 0),
        };
        public static Feature FeatureOf(int s) => Features[Mod(s, Features.Length)];
        public static double Level(int k) => Levels[Mod(k, Levels.Length)];
        static double Smoother(double t) => t * t * t * (t * (t * 6 - 15) + 10);
        static double Clamp01(double t) => t < 0 ? 0 : t > 1 ? 1 : t;
        public static double Stairs(double t, int n, double pool)
        {
            t = Clamp01(t) * n; int i = Math.Min((int)Math.Floor(t), n - 1); double f = t - i;
            double u = pool > 0 ? Clamp01((f - pool * 0.5) / (1 - pool)) : f;
            return (i + Smoother(u)) / n;
        }
        /// <summary>The path's water height at x (m, absolute).</summary>
        public static double PathY(double x)
        {
            int s1 = ReachOf(x) + 1, s0 = s1 - 1; double x1 = s1 * Reach, x0 = s0 * Reach; var f1 = FeatureOf(s1); var f0 = FeatureOf(s0);
            if (f1.before > 0 && x >= x1 - f1.before) return Level(s1 - 1) + (Level(s1) - Level(s1 - 1)) * Stairs((x - (x1 - f1.before)) / (f1.before + f1.after), f1.n, f1.pool);
            if (f0.after > 0 && x <= x0 + f0.after) return Level(s0 - 1) + (Level(s0) - Level(s0 - 1)) * Stairs((x - (x0 - f0.before)) / (f0.before + f0.after), f0.n, f0.pool);
            return Level(s0);
        }
        public static double BaseY(double x)
        {
            int s = (int)Math.Round(x / Reach, MidpointRounding.AwayFromZero); double xb = s * Reach, u = Clamp01((x - xb) / TransLen + 0.5);
            return Level(s - 1) + (Level(s) - Level(s - 1)) * Smoother(u);
        }
        public static double PathSlope(double x) => (PathY(x + 0.5) - PathY(x - 0.5)) / Math.Sqrt(1 + RiverSlope(x) * RiverSlope(x));

        // ---- the raft ----
        /// <summary>Speed along the path: a little faster down a chute, slower up a ramp (never stalls).</summary>
        public static double RaftSpeed(double x) { double g = PathSlope(x); return Speed * Math.Max(0.82, Math.Min(1.6, 1 - 1.6 * g)); }
        static double Sst(double a, double b, double x) { double t = Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        /// <summary>How far the raft has turned away from the flow (rad): a lazy wander, plus a full turn down the parted sea.</summary>
        public static double RaftYaw(double x, double t)
        {
            double y = 0.45 * Math.Sin(0.11 * t) + 0.22 * Math.Sin(0.27 * t + 1.3);
            int s = (int)Math.Round(x / Reach, MidpointRounding.AwayFromZero); var f = FeatureOf(s);
            if (f.spin != 0) y += f.spin * TAU * Sst(s * Reach - f.before, s * Reach + f.after, x);
            return y;
        }
        /// <summary>ψ of the flow (bow = (cos ψ, −sin ψ) in x, z).</summary>
        public static double HeadingAt(double x) => Math.Atan2(-RiverSlope(x), 1);

        // ---- crossings ----
        public struct Crossing { public int k, s; public double xb; public int a, b; public double t, mist, trip; }
        /// <summary>The boundary nearest x: crossfade t from a to b; mist 0..1 bell on the boundary.</summary>
        public static Crossing CrossingAt(double x)
        {
            int k = ReachOf(x), s = (int)Math.Round(x / Reach, MidpointRounding.AwayFromZero); double xb = s * Reach, F = Fade;
            double t = Sst(xb - 0.7 * F, xb + 0.3 * F, x); int a = s - 1, b = s;
            double mist = Math.Exp(-Math.Pow((x - xb) / (TransLen * 0.75), 2));
            if (t <= 0) return new Crossing { k = k, s = s, xb = xb, a = a, b = a, t = 0, mist = mist, trip = 0.12 + 0.88 * mist };
            if (t >= 1) return new Crossing { k = k, s = s, xb = xb, a = b, b = b, t = 0, mist = mist, trip = 0.12 + 0.88 * mist };
            return new Crossing { k = k, s = s, xb = xb, a = a, b = b, t = t, mist = mist, trip = 0.12 + 0.88 * Math.Max(mist, 4 * t * (1 - t) * 0.6) };
        }
        public static string FeatureName(double x)
        {
            int s = (int)Math.Round(x / Reach, MidpointRounding.AwayFromZero); var f = FeatureOf(s); double xb = s * Reach;
            return x > xb - f.before - 40 && x < xb + f.after + 40 ? f.name : "";
        }
        public static (double x, double z) StartPose() => (StartX, RiverZ(StartX));
    }
}

// RaceMath.cs — shared geometry for the race / AI layer. Pure C#, engine-free.
// Frame (the sim's web frame, metres): the wind always blows FROM +z. A heading psi points along (cos psi, -sin psi); the signed
// true-wind angle is wrap(psi + 90 deg); the boat is on starboard tack (wind on the starboard side, TackSide +1) while cos(psi) >= 0,
// i.e. while it heads toward +x. Facing upwind (+z) port is +x and starboard is -x.
using System;
using System.Runtime.CompilerServices;

namespace FoilLab.Sim
{
    public static class RaceMath
    {
        public const double D2R = Math.PI / 180, R2D = 180 / Math.PI, KT = 0.514444;

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static double Lerp(double a, double b, double t) => a + (b - a) * t;
        public static double Approach(double v, double target, double maxStep) => v + Clamp(target - v, -maxStep, maxStep);
        public static double WrapPi(double a) { while (a > Math.PI) a -= 2 * Math.PI; while (a < -Math.PI) a += 2 * Math.PI; return a; }
        public static double Sign(double v) => v < 0 ? -1 : 1;

        /// <summary>True wind angle of a heading, degrees 0..180.</summary>
        public static double TwaDeg(double psi) => Math.Abs(WrapPi(psi + Math.PI / 2)) * R2D;
        /// <summary>+1 starboard tack (wind on the starboard side), -1 port tack.</summary>
        public static int TackOf(double psi) => Math.Cos(psi) >= 0 ? 1 : -1;
        /// <summary>FoilSim.PsiForTwa without the shift term: the heading that sails a TWA on a tack.</summary>
        public static double PsiFor(double twaDeg, int side) => side < 0 ? Math.PI - (twaDeg - 90) * D2R : (twaDeg - 90) * D2R;
        public static void Dir(double psi, out double dx, out double dz) { dx = Math.Cos(psi); dz = -Math.Sin(psi); }

        /// <summary>Signed distance of (x, z) from a point along the boat's starboard side (+ = to starboard).</summary>
        public static double Starboard(double psi, double rx, double rz) => rx * Math.Sin(psi) + rz * Math.Cos(psi);
        public static double Ahead(double psi, double rx, double rz) => rx * Math.Cos(psi) - rz * Math.Sin(psi);

        /// <summary>Do segments p->q and a->b cross? t is the fraction along p->q.</summary>
        public static bool SegCross(double px, double pz, double qx, double qz, double ax, double az, double bx, double bz, out double t)
        {
            double rx = qx - px, rz = qz - pz, sx = bx - ax, sz = bz - az, den = rx * sz - rz * sx; t = 0;
            if (Math.Abs(den) < 1e-12) return false;
            double u = ((ax - px) * sz - (az - pz) * sx) / den, v = ((ax - px) * rz - (az - pz) * rx) / den;
            t = u; return u >= 0 && u <= 1 && v >= 0 && v <= 1;
        }

        /// <summary>The player's Full-assist trimmer table (ManualHelm.ManualTrim): main / jib sheet % for a true wind angle.</summary>
        static readonly double[] TrimTwa = { 40, 60, 75, 90, 105, 120, 140, 160, 180 };
        static readonly double[] TrimMain = { 92, 86, 84, 80, 74, 64, 50, 38, 28 };
        static readonly double[] TrimJib = { 92, 86, 84, 80, 74, 62, 46, 34, 24 };
        public static void Trim(double twa, out double main, out double jib)
        {
            double a = Clamp(twa, TrimTwa[0], 180);
            for (int i = 1; i < TrimTwa.Length; i++)
                if (a <= TrimTwa[i]) { double t = (a - TrimTwa[i - 1]) / (TrimTwa[i] - TrimTwa[i - 1]); main = Lerp(TrimMain[i - 1], TrimMain[i], t); jib = Lerp(TrimJib[i - 1], TrimJib[i], t); return; }
            main = TrimMain[TrimMain.Length - 1]; jib = TrimJib[TrimJib.Length - 1];
        }
    }

    /// <summary>Allocation-free xorshift RNG so every AI decision is deterministic for a seed.</summary>
    public struct RaceRng
    {
        uint _s;
        public RaceRng(uint seed) { _s = seed == 0 ? 0x9E3779B9u : seed; }
        public uint NextU() { uint x = _s; x ^= x << 13; x ^= x >> 17; x ^= x << 5; return _s = x; }
        public double Next() => (NextU() & 0xFFFFFF) / (double)0x1000000;
        public double Range(double a, double b) => a + (b - a) * Next();
        /// <summary>Roughly N(0,1) (sum of four uniforms).</summary>
        public double Gauss() => (Next() + Next() + Next() + Next() - 2) * 1.7320508;
    }
}

// PolylineFollow.cs — follow a polyline in the web frame (x, z metres): progress along it, cross-track distance and the
// heading to steer for a look-ahead point. Pure C#. Heading convention is the sim's: forward = (cos psi, -sin psi), so psi
// grows as the bow turns to port.
using System;

namespace FoilLab.Sim
{
    public sealed class PolylineFollow
    {
        readonly double[] _x, _z, _s;   // points and the distance along the line to each
        public double Length => _s[_s.Length - 1];
        /// <summary>Distance along the line of the closest point found so far (never moves back).</summary>
        public double Progress { get; private set; }
        /// <summary>Signed distance off the line at the last Update, metres (+ = to port of the line's direction).</summary>
        public double CrossTrack { get; private set; }

        public PolylineFollow(double[] x, double[] z)
        {
            if (x == null || z == null || x.Length != z.Length || x.Length < 2) throw new ArgumentException("a polyline needs two or more points");
            _x = (double[])x.Clone(); _z = (double[])z.Clone(); _s = new double[x.Length];
            for (int i = 1; i < x.Length; i++) _s[i] = _s[i - 1] + Math.Sqrt(Sq(x[i] - x[i - 1]) + Sq(z[i] - z[i - 1]));
        }

        static double Sq(double v) => v * v;

        public void Restart() { Progress = 0; CrossTrack = 0; }

        /// <summary>The point at distance s along the line (clamped to its ends; past the end it runs on straight).</summary>
        public void PointAt(double s, out double x, out double z)
        {
            int n = _s.Length, i = 1;
            while (i < n - 1 && _s[i] < s) i++;
            double seg = _s[i] - _s[i - 1], u = seg > 1e-9 ? (s - _s[i - 1]) / seg : 0;
            if (u < 0) u = 0;
            x = _x[i - 1] + (_x[i] - _x[i - 1]) * u; z = _z[i - 1] + (_z[i] - _z[i - 1]) * u;
        }

        /// <summary>psi of the line's direction at distance s.</summary>
        public double PsiAt(double s)
        {
            int n = _s.Length, i = 1;
            while (i < n - 1 && _s[i] < s) i++;
            return -Math.Atan2(_z[i] - _z[i - 1], _x[i] - _x[i - 1]);
        }

        /// <summary>Note the boat at (px, pz) and return the psi to steer for the point `lookahead` metres further along the line.</summary>
        public double Update(double px, double pz, double lookahead)
        {
            double best = double.MaxValue, bestS = Progress, cross = 0;
            for (int i = 1; i < _s.Length; i++)
            {
                if (_s[i] < Progress - 1) continue;   // never behind the progress so far
                double dx = _x[i] - _x[i - 1], dz = _z[i] - _z[i - 1], len2 = dx * dx + dz * dz;
                if (len2 < 1e-12) continue;
                double u = ((px - _x[i - 1]) * dx + (pz - _z[i - 1]) * dz) / len2;
                u = u < 0 ? 0 : u > 1 ? 1 : u;
                double cx = _x[i - 1] + dx * u, cz = _z[i - 1] + dz * u, d2 = Sq(px - cx) + Sq(pz - cz);
                if (d2 < best)
                {
                    best = d2; bestS = _s[i - 1] + Math.Sqrt(len2) * u;
                    cross = (dx * (pz - _z[i - 1]) - dz * (px - _x[i - 1])) / Math.Sqrt(len2);   // web z points "down" the map: negative is to port
                }
            }
            if (bestS > Progress) Progress = bestS;
            CrossTrack = -cross;
            PointAt(Progress + lookahead, out double lx, out double lz);
            double ex = lx - px, ez = lz - pz;
            if (ex * ex + ez * ez < 1e-6) return PsiAt(Progress);
            return -Math.Atan2(ez, ex);
        }

        /// <summary>a - b wrapped to (-pi, pi].</summary>
        public static double Wrap(double a)
        {
            a %= 2 * Math.PI;
            if (a > Math.PI) a -= 2 * Math.PI; else if (a <= -Math.PI) a += 2 * Math.PI;
            return a;
        }
    }
}

// JibRig.cs — HobieSails' jib (boat.js jibPoint / updateJib / updateRoll and the jib's sail dynamics) for any rig: the same critically damped
// sheet spring, camber, luff flutter, the chord that collapses toward the luff as it furls, and the furled roll that grows on the stay. The
// corners are given in the boat frame (+x bow, +y up, +z starboard), so class boats whose jib corners come from their baked model get the
// Hobie 14's furl animation. Pure C# (engine-free); the view puts the arrays on screen. HobieSails itself is untouched (its golden parity stays).
using System;

namespace FoilLab.Sim
{
    public struct JibInput
    {
        public double T, Dt;                 // s
        public int CrewSide;                 // 1 starboard, -1 port
        public double Tws, Aws;              // m/s
        public double MainAngle, JibAngle;   // rad
        public double JibLoad, JibLuff, JibFurl;
    }

    public sealed class JibRig
    {
        public const int Rows = 13, Cols = 9, RollRows = 20, RollSides = 10;
        const double CamBase = 0.120, CamTrimK = 0.024, CamWindK = 0.016, CamPosHard = 0.38, CamPosEased = 0.44;
        const double KT = 0.514444, D2R = Math.PI / 180, ByLeeHold = 1.5, HobieLuff = 5.2357;

        sealed class Sheet { public double Angle, Vel, Load = 0.5, Luff, LuffV, Lee = 1, LeeS = 1, Twist = 0.12, Furl = 1, T, Depth = 0.1, P = 0.82, Trim; public bool Init; }
        readonly Sheet _j = new Sheet();

        readonly double[] _t, _h, _c;                 // tack, head, clew
        readonly double _luff, _size;                 // luff length, m; size relative to the Hobie 14's jib (flutter and roll scale with it)
        double _awsS = -1, _gust, _sdByLee, _shake, _slack; int _sdSide;
        double _rollLastF = double.NaN; bool _rollWound;

        public readonly float[] Pos, Normal, Coord, RollPos, RollNormal;
        public readonly int[] Index, RollIndex;
        public bool Visible { get; private set; } = true;
        public double Pressure, Flutter;
        public double LuffLength => _luff;

        public JibRig(double[] tack, double[] head, double[] clew)
        {
            _t = (double[])tack.Clone(); _h = (double[])head.Clone(); _c = (double[])clew.Clone();
            double dx = _h[0] - _t[0], dy = _h[1] - _t[1], dz = _h[2] - _t[2]; _luff = Math.Sqrt(dx * dx + dy * dy + dz * dz); _size = Math.Max(1, _luff / HobieLuff);
            Pos = new float[Rows * Cols * 3]; Normal = new float[Pos.Length]; Coord = new float[Rows * Cols * 2];
            for (int r = 0, o = 0; r < Rows; r++) for (int c = 0; c < Cols; c++) { Coord[o++] = (float)c / (Cols - 1); Coord[o++] = (float)r / (Rows - 1); }
            Index = new int[(Rows - 1) * (Cols - 1) * 6]; int p = 0;
            for (int r = 0; r < Rows - 1; r++) for (int c = 0; c < Cols - 1; c++)
            {
                int a = r * Cols + c, b = a + 1, d = a + Cols, e = d + 1;
                Index[p++] = a; Index[p++] = d; Index[p++] = b; Index[p++] = b; Index[p++] = d; Index[p++] = e;
            }
            RollPos = new float[(RollRows * RollSides + 1) * 3]; RollNormal = new float[RollPos.Length];
            var ri = new System.Collections.Generic.List<int>();
            for (int r = 0; r < RollRows - 1; r++) for (int k = 0; k < RollSides; k++)
            {
                int a = r * RollSides + k, b = r * RollSides + (k + 1) % RollSides, c = (r + 1) * RollSides + (k + 1) % RollSides, d = (r + 1) * RollSides + k;
                ri.Add(a); ri.Add(b); ri.Add(c); ri.Add(a); ri.Add(c); ri.Add(d);
            }
            int tip = RollRows * RollSides;
            for (int k = 0; k < RollSides; k++) { ri.Add((RollRows - 1) * RollSides + k); ri.Add((RollRows - 1) * RollSides + (k + 1) % RollSides); ri.Add(tip); }
            RollIndex = ri.ToArray();
        }

        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        static double Smooth01(double t) { t = Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
        static double CamberShape(double f, double p) => Math.Sin(Math.PI * Math.Pow(f, p));
        static double LuffPin(double f) { double t = Math.Min(Math.Max(f / 0.15, 0), 1); return t * t * (3 - 2 * t); }
        static double DrP(double pos) => Math.Log(0.5) / Math.Log(Clamp(pos, 0.25, 0.6));
        static double[] Lerp(double[] a, double[] b, double t) => new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t };

        static void ChaseAngle(Sheet P, double target, double dt)
        {
            if (!(dt > 0) || !P.Init) { P.Angle = target; P.Vel = 0; P.Init = true; return; }
            int n = (int)Math.Max(1, Math.Ceiling(dt * 240)); double h = dt / n, w = 10;
            for (int i = 0; i < n; i++) { P.Vel = Clamp(P.Vel + (w * w * (target - P.Angle) - 2 * w * P.Vel) * h, -4.5, 4.5); P.Angle += P.Vel * h; }
        }

        /// <summary>One frame: the sheet spring, camber and luff state, the cloth surface (Pos / Normal) and, when the furl changed, the roll.</summary>
        public void Update(in JibInput s)
        {
            double dt = Clamp(double.IsFinite(s.Dt) ? s.Dt : 1 / 60.0, 0, 0.1), t = double.IsFinite(s.T) ? s.T : 0;
            int windSide = s.CrewSide < 0 ? -1 : 1;
            _shake = SailShake.Amount(s.Tws); _slack = SailShake.Slack(s.Tws);
            double twsKt = s.Tws / KT, aws = s.Aws > 0 ? s.Aws : twsKt * KT;
            if (_awsS < 0 || !(dt > 0)) _awsS = aws; else _awsS += (aws - _awsS) * (1 - Math.Exp(-dt / 2.5));
            _gust = Clamp((aws - _awsS) / Math.Max(_awsS, 0.5), -0.3, 0.3);
            double awsKt = aws / KT, windK = Clamp((twsKt - 6) / 12, 0, 1), k = dt > 0 ? 1 - Math.Exp(-dt / 0.35) : 1;
            int tackLee = -windSide;
            if (windSide != _sdSide) { _sdSide = windSide; _sdByLee = 0; }
            int physSide = Math.Abs(s.MainAngle) > 1e-3 ? Math.Sign(s.MainAngle) : tackLee;
            _sdByLee = physSide == tackLee || !(dt > 0) ? 0 : _sdByLee + dt;
            int showSide = _sdByLee > ByLeeHold ? physSide : tackLee;
            var P = _j;
            double jibT = Clamp(Math.Abs(s.JibAngle) * showSide, -1.3, 1.3);
            ChaseAngle(P, jibT, dt);
            double a = P.Angle, lt = Math.Abs(a) > 0.06 ? Math.Sign(a) : Math.Abs(a) > 1e-4 ? a / 0.06 : showSide;
            if (!(dt > 0)) P.LeeS = lt; else P.LeeS += Clamp(lt - P.LeeS, -6 * dt, 6 * dt);
            P.Lee = P.LeeS < 0 ? -1 : 1;
            P.Load = Clamp(s.JibLoad, 0, 1); P.Luff = Clamp(s.JibLuff, 0, 1); P.LuffV = Math.Max(P.Luff, 0.6 * (1 - Math.Abs(P.LeeS)));
            double trim = Clamp(1 - (Math.Abs(jibT) - 7 * D2R) / (76 * D2R), 0, 1);
            double depth = CamBase - CamTrimK * trim - CamWindK * windK;
            double fill = (0.55 + 0.45 * Smooth01(P.Load * 2.5)) * (0.35 + 0.65 * Smooth01(awsKt / 5));
            double breath = 1 + 0.35 * _gust + 0.025 * Math.Sin((t + 1.9) * 0.83 + 1.7 * Math.Sin((t + 1.9) * 0.29)) * (0.4 + 0.6 * windK);
            P.Depth += (depth * fill * breath - P.Depth) * k;
            P.P = DrP(CamPosHard + (CamPosEased - CamPosHard) * (1 - trim)); P.Trim = trim;
            double awsK = Clamp(_awsS / KT / 14, 0.15, 1.2);
            Pressure = Clamp((0.3 + 0.7 * P.Load) * awsK * (1 + 1.5 * _gust), 0, 1.2); Flutter = Clamp((0.2 + 0.8 * P.LuffV) * awsK, 0, 1);
            P.Furl = Clamp(double.IsFinite(s.JibFurl) ? s.JibFurl : 1, 0, 1);
            P.Twist = 0.07 + 0.18 * (1 - P.Load) + 0.06 * P.LuffV; P.T = t;

            Visible = P.Furl > 0.02;
            if (Visible)
            {
                int o = 0;
                for (int r = 0; r < Rows; r++) for (int c = 0; c < Cols; c++)
                {
                    Point((double)r / (Rows - 1), (double)c / (Cols - 1), out var x, out var y, out var z);
                    Pos[o++] = (float)x; Pos[o++] = (float)y; Pos[o++] = (float)z;
                }
                HobieSails.NormalsInPlace(Pos, Index, Normal);
            }
            if (P.Furl != _rollLastF) UpdateRoll(P.Furl);
        }

        void Point(double v, double f, out double ox, out double oy, out double oz)
        {
            var P = _j;
            var jl = Lerp(_t, _h, v); var je = Lerp(_c, _h, v);
            double cx = je[0] - jl[0], cy = je[1] - jl[1], cz = je[2] - jl[2], chordLen = Math.Sqrt(cx * cx + cy * cy + cz * cz);
            double ax = _h[0] - _t[0], ay = _h[1] - _t[1], az = _h[2] - _t[2], al = Math.Sqrt(ax * ax + ay * ay + az * az); ax /= al; ay /= al; az /= al;
            double ang = P.Angle + P.LeeS * P.Twist * Math.Pow(v, 1.4), ca = Math.Cos(ang), sa = Math.Sin(ang);
            double kx = ay * cz - az * cy, ky = az * cx - ax * cz, kz = ax * cy - ay * cx, kd = (ax * cx + ay * cy + az * cz) * (1 - ca);
            double rx = cx * ca + kx * sa + ax * kd, ry = cy * ca + ky * sa + ay * kd, rz = cz * ca + kz * sa + az * kd;
            double nx = ay * rz - az * ry, ny = az * rx - ax * rz, nz = ax * ry - ay * rx, nl2 = nx * nx + ny * ny + nz * nz;
            if (nl2 > 1e-10) { double nl = Math.Sqrt(nl2); nx /= nl; ny /= nl; nz /= nl; }
            double F = P.Furl, cl = chordLen * F, L = P.LuffV;
            double n = P.LeeS * cl * P.Depth * (1.075 - 0.15 * v) * (1 - 0.8 * L) * CamberShape(f, P.P);
            if (L > 0.001)
            {
                double lf = Math.Pow(1 - f, 1.2);
                n += _size * L * (0.025 + 0.055 * L) * lf * Math.Sin(P.T * 14 + v * 10 - f * 5) * (0.6 + 0.4 * Math.Sin(P.T * 2.7 + v));
                n -= P.LeeS * L * cl * 0.05 * lf * lf;
            }
            n += _size * (0.004 + 0.02 * L) * Math.Pow(f, 4) * Math.Sin(P.T * 9 + v * 6);
            n += SailShake.Offset(_shake, P.T + 3.1, v, f, 0.6 * _size) + SailShake.Baggy(_slack, P.T + 1.9, v, f, 0.7 * _size, P.LeeS);
            n *= LuffPin(f);
            ox = jl[0] + rx * (f * F) + nx * n; oy = jl[1] + ry * (f * F) + ny * n; oz = jl[2] + rz * (f * F) + nz * n;
            // the clew (foot, leech end): the sheet draws the cloth into the corner, so the foot and leech curve in toward where the rope attaches
            double R = 0.2 * Math.Min(_luff, chordLen) * F, dd = Math.Sqrt(v * _luff * v * _luff + (1 - f) * cl * (1 - f) * cl);
            double w = SailShake.CornerW(dd, R);
            if (w > 0)
            {
                double rl = Math.Sqrt(rx * rx + ry * ry + rz * rz); if (rl < 1e-9) return;
                double px = rx / rl - ax, py = ry / rl - ay, pz = rz / rl - az, pl = Math.Sqrt(px * px + py * py + pz * pz); if (pl < 1e-9) return;
                double pull = SailShake.CornerPull(P.Load) * R * w * (1 - 0.5 * L) / pl;
                ox += px * pull; oy += py * pull; oz += pz * pull;
                double ripple = 0.03 * R * w * (0.3 + P.Load) * Math.Sin(dd / R * 14 - P.T * 0.4) * (1 - w * 0.5);   // radial creases fanning out from the corner
                ox += nx * ripple; oy += ny * ripple; oz += nz * ripple;
            }
        }

        void UpdateRoll(double F)
        {
            _rollLastF = F;
            double ax = _h[0] - _t[0], ay = _h[1] - _t[1], az = _h[2] - _t[2], al = Math.Sqrt(ax * ax + ay * ay + az * az); ax /= al; ay /= al; az /= al;
            // e1 = normalize(axis x z), e2 = normalize(axis x e1); a luff lying in the xy plane keeps e1 there
            double e1x = ay, e1y = -ax, e1z = 0, l1 = Math.Sqrt(e1x * e1x + e1y * e1y); if (l1 < 1e-9) { e1x = 1; e1y = 0; l1 = 1; } e1x /= l1; e1y /= l1;
            double e2x = ay * e1z - az * e1y, e2y = az * e1x - ax * e1z, e2z = ax * e1y - ay * e1x, l2 = Math.Sqrt(e2x * e2x + e2y * e2y + e2z * e2z); e2x /= l2; e2y /= l2; e2z /= l2;
            int o = 0; double spin = (1 - F) * 40;
            for (int r = 0; r < RollRows; r++)
            {
                double v = (double)r / (RollRows - 1); var jl = Lerp(_t, _h, v);
                double rad = (0.009 + (1 - F) * 0.05 * Math.Pow(1 - v, 0.85)) * _size;
                for (int k = 0; k < RollSides; k++)
                {
                    double a = 2 * Math.PI * k / RollSides + spin, c = Math.Cos(a), s = Math.Sin(a);
                    RollPos[o++] = (float)(jl[0] + (e1x * c + e2x * s) * rad); RollPos[o++] = (float)(jl[1] + (e1y * c + e2y * s) * rad); RollPos[o++] = (float)(jl[2] + (e1z * c + e2z * s) * rad);
                }
            }
            RollPos[o++] = (float)(_h[0] + ax * 0.03); RollPos[o++] = (float)(_h[1] + ay * 0.03); RollPos[o++] = (float)(_h[2] + az * 0.03);
            if (!_rollWound)
            {
                HobieSails.NormalsInPlace(RollPos, RollIndex, RollNormal);
                int vi = RollSides * 3; var at = Lerp(_t, _h, 3.0 / (RollRows - 1));
                double d = RollNormal[vi * 3] * (RollPos[vi * 3] - at[0]) + RollNormal[vi * 3 + 1] * (RollPos[vi * 3 + 1] - at[1]) + RollNormal[vi * 3 + 2] * (RollPos[vi * 3 + 2] - at[2]);
                if (d < 0) for (int i = 0; i < RollIndex.Length; i += 3) { int t = RollIndex[i + 1]; RollIndex[i + 1] = RollIndex[i + 2]; RollIndex[i + 2] = t; }
                _rollWound = true;
            }
            HobieSails.NormalsInPlace(RollPos, RollIndex, RollNormal);
        }
    }
}

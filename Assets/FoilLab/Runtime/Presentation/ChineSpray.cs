// ChineSpray.cs — sheets of water thrown off the wetted sides of a fast hull, after chine.js in Sierra Water
// (rehan, MIT; see Docs/THIRD_PARTY_NOTICES.md). Plain C#, web frame, no allocation per frame.
//
// Each hull side releases a row of parcels from stations along its forward waterline on a fixed 72 Hz clock. A released
// row keeps its world position, so the sheet curves behind the hull through a turn and a passing crest moves only the
// newest row. A parcel leaves the waterline with the outward entry speed of the water the hull is shouldering aside
// (flare times surge, plus leeway on the side that faces it), lifted further by a downward slam. It flies ballistically
// and tears into fragments within about half a second; ChineSpray.shader draws the tearing.
//
// The mesh joins neighbouring stations and consecutive release rows: row 0 is the live contact (age 0), rows 1… the
// fixed releases from newest to oldest.
using System;
using FoilLab.Sim;

namespace FoilLab
{
    public sealed class ChineSpray
    {
        // Rows span (Fixed - 1) / Hz + 1 / Hz = 0.458 s: the sheet's visible life (see LifeStretch). Opacity, energy and drop
        // counts depend on time and on the position along the hull (u), never on how many rows or columns sample them.
        public const int Hz = 72, Fixed = 33, Rows = Fixed + 1, Columns = 48, Sides = 2;
        /// <summary>Scales how fast a parcel's film thins (life per second). 0.561 turns the old 0.25 s sheet into about 0.45 s.</summary>
        public const double LifeStretch = 0.561;
        public const int PerSheet = Rows * Columns;
        const double G = 9.81;

        /// <summary>One station on a hull side, web frame. Edge: the waterline's outer edge on the sea surface. Surge, Sway,
        /// Down: the hull's velocity relative to the water there (forward, to starboard, downward; m/s). Flare: outward entry
        /// speed per unit surge, minus the change of waterline half-breadth per metre forward (positive on a narrowing bow).</summary>
        public struct Station
        {
            public V3 Edge;
            public V3 Jet; // Nonzero for a solved hull / wave intersection.
            public double ContactSpeed;
            public double Surge, Sway, Down, Flare;
            public double Exposure; // Fraction of section feeding spray, zero for callers without section data.
            public bool Wet;
        }

        /// <summary>A hull this frame. Fwd / Right: horizontal unit vectors. Bias: -1…1, positive when the starboard side
        /// sits deeper (heel), so that side throws more.</summary>
        public struct Hull
        {
            public bool Wet;
            public V3 Fwd, Right;
            public double Bias;
        }

        struct Parcel
        {
            public V3 P, Fwd, Out;
            public double Ahead, Lift, Spread, Alpha, Rate, IdX, IdY;
        }

        public readonly int MaxHulls;
        readonly Parcel[] _fixed, _live;
        readonly double[] _rowTime;
        readonly long[] _latest;
        readonly double[] _prevTime, _shedCarry;
        readonly Station[] _prior;
        readonly bool[] _active;

        /// <summary>Output, per sheet (hull * 2 + side, side 0 port) and vertex (row * Columns + column). Positions in the
        /// web frame. Uv0: id x, id y, v (−1 aft … 1 forward), life (0 release … 1 gone). Uv1: opacity, vertical speed (m/s),
        /// height above the release point (m), side (−1 port, 1 starboard). Root: the release point (web frame).</summary>
        public readonly V3[] Position, Root;
        public readonly double[] Uv0, Uv1;
        /// <summary>Per sheet: anything visible this frame.</summary>
        public readonly bool[] Live;

        public ChineSpray(int maxHulls)
        {
            MaxHulls = maxHulls;
            int sheets = maxHulls * Sides;
            _fixed = new Parcel[sheets * Fixed * Columns];
            _live = new Parcel[sheets * Columns];
            _rowTime = new double[sheets * Fixed];
            _latest = new long[sheets];
            _prevTime = new double[sheets];
            _shedCarry = new double[sheets];
            _prior = new Station[sheets * Columns];
            _active = new bool[sheets];
            Position = new V3[sheets * PerSheet];
            Root = new V3[sheets * PerSheet];
            Uv0 = new double[sheets * PerSheet * 4];
            Uv1 = new double[sheets * PerSheet * 4];
            Live = new bool[sheets];
        }

        /// <summary>Clears every sheet (a respawn or a jump in time).</summary>
        public void Reset()
        {
            Array.Clear(_active, 0, _active.Length);
            Array.Clear(Live, 0, Live.Length);
        }

        /// <summary>Advances one hull side to time t (s) with its stations this frame (Columns of them, aft to forward), then
        /// fills that sheet's output. gain scales opacity (0 hides).</summary>
        public void Step(double t, int hull, int side, in Hull h, Station[] now, double gain)
        {
            if (now == null || now.Length < Columns) throw new ArgumentException("Columns stations expected", nameof(now));
            int sheet = hull * Sides + (side < 0 ? 0 : 1);
            int s0 = sheet * Columns;
            if (!h.Wet || gain <= 0)
            {
                _active[sheet] = false;
                Live[sheet] = false;
                return;
            }
            long tick = (long)Math.Floor(t * Hz + 1e-7);
            double dt = t - _prevTime[sheet];
            bool fresh = !_active[sheet] || dt < 0 || dt > 0.24 || Moved(s0, now);
            if (fresh)
            {
                for (int k = 0; k < Fixed; k++) _rowTime[sheet * Fixed + k] = double.NegativeInfinity;
                Array.Copy(now, 0, _prior, s0, Columns);
                _latest[sheet] = tick;
                _active[sheet] = true;
            }
            else if (tick > _latest[sheet])
            {
                long first = Math.Max(_latest[sheet] + 1, tick - Fixed + 1);
                for (long k = first; k <= tick; k++)
                {
                    double when = (double)k / Hz;
                    double f = dt > 1e-9 ? Clamp((when - _prevTime[sheet]) / dt, 0, 1) : 1;
                    int slot = (int)(k % Fixed);
                    _rowTime[sheet * Fixed + slot] = when;
                    int b = (sheet * Fixed + slot) * Columns;
                    for (int c = 0; c < Columns; c++)
                        Release(ref _fixed[b + c], Lerp(_prior[s0 + c], now[c], f), h, c, side, when);
                }
                _latest[sheet] = tick;
            }
            for (int c = 0; c < Columns; c++) Release(ref _live[s0 + c], now[c], h, c, side, t);
            Array.Copy(now, 0, _prior, s0, Columns);
            _prevTime[sheet] = t;
            Live[sheet] = Emit(sheet, t, side, gain);
        }

        bool Moved(int s0, Station[] now)
        {
            int c = Columns / 2;
            var a = _prior[s0 + c].Edge;
            var b = now[c].Edge;
            double dx = a.x - b.x, dz = a.z - b.z;
            return dx * dx + dz * dz > 9;
        }

        static Station Lerp(in Station a, in Station b, double f)
        {
            if (!a.Wet) return b;
            if (!b.Wet) return f < 1 ? a : b;
            return new Station {
                Jet = a.Jet + (b.Jet - a.Jet) * f,
                ContactSpeed = a.ContactSpeed + (b.ContactSpeed - a.ContactSpeed) * f,
                Edge = a.Edge + (b.Edge - a.Edge) * f, Surge = a.Surge + (b.Surge - a.Surge) * f, Sway = a.Sway + (b.Sway - a.Sway) * f,
                Down = a.Down + (b.Down - a.Down) * f, Flare = a.Flare + (b.Flare - a.Flare) * f, Exposure = a.Exposure + (b.Exposure - a.Exposure) * f, Wet = true
            };
        }

        // Launch state of one parcel. chine.js tunes these for one runabout. Here the entry speed comes from the
        // section data, so the same law serves a dinghy, a skiff or a catamaran hull.
        static void Release(ref Parcel p, in Station s, in Hull h, int column, int side, double t)
        {
            double u = (double)column / (Columns - 1), v = 2 * u - 1;
            p.P = s.Edge;
            p.Fwd = h.Fwd;
            p.Out = h.Right * side;
            p.IdX = 1.37 * u + 0.316 * side;
            p.IdY = -3.62 * t + 0.431 * side;
            if (!s.Wet) { p.Alpha = 0; p.Lift = 1; p.Rate = 4.1 * LifeStretch; p.Ahead = p.Spread = 0; return; }
            double speed = Math.Max(0, s.Surge);
            double impact = Smooth(0.17, 1.35, s.Down);
            double way = Math.Max(Smooth(1.65, 5.1, speed), impact * Smooth(0.65, 2.3, speed));
            // A slender bow sends most of the film aft. Only the part that is
            // squeezing water out of the section can feed the expanding fan.
            double entry = Math.Max(0, speed * Clamp(s.Flare, 0, 0.55) + side * s.Sway);
            bool contact = V3.Dot(s.Jet, s.Jet) > 0.01;
            if (contact) entry = s.ContactSpeed;
            double shoulder = Smooth(0.03, 0.16, s.Flare) * Smooth(3.1, 7.5, speed);
            double load = Clamp(1 + 0.6 * side * h.Bias, 0.3, 1.6);
            double supply = (s.Exposure > 0 ? s.Exposure : 1) * way * Smooth(0.12, 0.85, entry + 0.5 * Math.Max(0, s.Down)) * load;
            // Grain from smooth noise on the release clock, as chine.js samples its atlas.
            double gr = Noise(p.IdX * 2.1, p.IdY * 2.1) - 0.5;
            double gg = Noise(p.IdX * 2.1 + 17.3, p.IdY * 2.1 - 4.1) - 0.5;
            double gb = Noise(p.IdX * 2.1 - 9.7, p.IdY * 2.1 + 23.9) - 0.5;
            double pulse = Math.Sin(13.76 * t + 12.9 * u + 2.59 * side) + 0.53 * Math.Sin(31.4 * t - 7.7 * u + side * 2.0);
            double pressure = 0.946 + 0.38 * gr + 0.16 * pulse + 0.33 * impact;
            double intercept = 1 - 0.295 * v * v + 0.072 * v;
            // Thicker streams hold together longer as the film between them tears.
            double fin = Math.Sin(31.64 * u + 2.39 * side + 9.43 * t + 0.87 * pulse);
            double survival = Smooth(-0.76, 0.78, 0.62 * fin + 0.47 * pulse + 1.51 * gg + 0.94 * gb);
            double lift = (0.80 * entry + (0.046 + 0.16 * shoulder) * speed + 1.28 * impact)
                * pressure * intercept * (0.84 + 0.359 * survival);
            p.Lift = Clamp(lift, 0.05, Math.Min(4.5, 0.41 * speed + 0.55 * impact));
            double spread = (0.77 * entry + (0.085 + 0.23 * shoulder) * speed + 1.15 * impact)
                * (0.91 + 0.16 * u + 0.26 * gb + 0.12 * pulse) * (1.02 + 0.338 * survival);
            p.Spread = Math.Min(spread, 0.62 * speed + impact);
            p.Ahead = (0.127 + 0.106 * u) * speed + 0.15 * pulse;
            if (contact)
            {
                // Resolve the fan into the parcel axes so the ribbon, CPU beads and GPU
                // fragments inherit the same motion. Rising faces can throw a short burst
                // even on nearly parallel sections where steady flow makes little spray.
                double bow = Smooth(0.32, 0.92, u);
                double breaking = Smooth(0.04, 0.65, entry + 0.65 * Math.Max(0, s.Down));
                supply = s.Exposure * way * breaking * (0.32 + 0.68 * bow + 0.65 * impact);
                double jetSpeed = Math.Min(6.1, (1.45 * entry + speed * bow * 0.39
                    + 1.15 * Math.Max(0, s.Down)) * pressure * (0.82 + 0.33 * survival));
                p.Ahead = 0.17 * speed + jetSpeed * Clamp(V3.Dot(s.Jet, p.Fwd), -0.4, 0.65);
                p.Spread = jetSpeed * Clamp(V3.Dot(s.Jet, p.Out), 0.2, 1);
                p.Lift = Clamp(jetSpeed * Clamp(s.Jet.y, 0.18, 1), 0.05, 4.8);
            }
            p.Alpha = supply * (0.504 + 0.022 * speed) * (1 + 0.36 * impact) * (0.685 + 0.62 * survival);
            // Faster fans thin sooner. The detached drops continue as FoilSpray.
            p.Rate = LifeStretch * Math.Max(4.1, (1.58 + 0.232 * speed + 0.76 * Math.Abs(p.Spread)) * (1 - 0.35 * survival));
        }

        // Shed from the actual moving film a few rows beyond the contact line.
        // Require both ends to remain fed so a lifted bow cannot restart an old fan.
        internal bool TryFilmEdge(int sheet, int column, out V3 start, out V3 end, out V3 velocity, out double strength)
        {
            start = end = velocity = default;
            strength = 0;
            int live = sheet * Columns + column;
            if (!Live[sheet] || _live[live].Alpha <= 0 || _live[live + 1].Alpha <= 0) return false;
            for (int row = 4; row >= 1; row--)
            {
                int vertex = sheet * PerSheet + row * Columns + column;
                int q = vertex * 4;
                if (Uv1[q] <= 0 || Uv1[q + 4] <= 0) continue;
                int slot = (int)(((_latest[sheet] - row + 1) % Fixed + Fixed) % Fixed);
                int index = (sheet * Fixed + slot) * Columns + column;
                ref var a = ref _fixed[index];
                ref var b = ref _fixed[index + 1];
                start = Position[vertex];
                end = Position[vertex + 1];
                velocity = (a.Fwd * a.Ahead + a.Out * a.Spread + b.Fwd * b.Ahead + b.Out * b.Spread) * 0.5
                    + new V3(0, 0.5 * (Uv1[q + 1] + Uv1[q + 5]), 0);
                strength = Math.Sqrt(Uv1[q] * Uv1[q + 4]);
                return true;
            }
            return false;
        }

        // Subdivide the same sheet for GPU fragments. Only neighboring wet
        // stations can feed a segment, so no emitter bridges a dry section.
        internal bool TrySegment(int sheet, int column, out V3 start, out V3 end, out V3 velocity, out double strength)
        {
            start = end = velocity = default;
            strength = 0;
            if (!Live[sheet]) return false;
            int i = sheet * Columns + column;
            ref var a = ref _live[i];
            ref var b = ref _live[i + 1];
            if (a.Alpha <= 0 || b.Alpha <= 0) return false;
            start = a.P;
            end = b.P;
            velocity = a.Fwd * (0.5 * (a.Ahead + b.Ahead)) + a.Out * (0.5 * (a.Spread + b.Spread))
                     + new V3(0, 0.5 * (a.Lift + b.Lift), 0);
            strength = Math.Sqrt(a.Alpha * b.Alpha);
            return true;
        }

        /// <summary>A drop torn from a sheet: where it is and how it moves (web frame, m and m/s), and the seconds until it is
        /// back at its release height.</summary>
        public struct Drop
        {
            public V3 P, V;
            public double Flight;
        }

        /// <summary>Drops torn from one sheet since the last frame; call after Step. The film thins as it flies and tears into
        /// ligaments (life 0.3 … 0.9, where ChineSpray.shader opens its holes); a drop leaves from a random point of that
        /// zone with the film's own velocity there and some scatter. A thicker stream sheds more. perSecond: drops tried per
        /// second (about one in seven leaves at full strength). Fills into and returns the count; no allocation.</summary>
        public int Shed(int hull, int side, double t, double dt, double perSecond, IRandom rand, Drop[] into)
        {
            int sheet = hull * Sides + (side < 0 ? 0 : 1);
            if (!Live[sheet] || into == null || rand == null || !(dt > 0) || !(perSecond > 0)) return 0;
            double want = _shedCarry[sheet] + perSecond * Math.Min(dt, 0.1);
            int tries = (int)want, n = 0;
            _shedCarry[sheet] = want - tries;
            for (int k = 0; k < tries && n < into.Length; k++)
            {
                long row = _latest[sheet] - (long)(rand.Next() * Fixed);
                int slot = (int)(((row % Fixed) + Fixed) % Fixed);
                double age = t - _rowTime[sheet * Fixed + slot];
                if (double.IsInfinity(age) || age < 0) continue;
                double cu = rand.Next() * (Columns - 1);
                int c = Math.Min((int)cu, Columns - 2);
                int b = (sheet * Fixed + slot) * Columns + c;
                ref var p = ref _fixed[b];
                ref var q = ref _fixed[b + 1];
                if (p.Alpha <= 0 || q.Alpha <= 0) continue;
                double life = Math.Max(0.5 * G * age / Math.Max(0.001, p.Lift), age * p.Rate);
                if (life < 0.3 || life > 0.9) continue;
                // Most leave as the film goes (the middle of the zone), and more from a thick stream.
                if (rand.Next() > Math.Min(1, p.Alpha) * (1 - Math.Abs(life - 0.6) / 0.3)) continue;
                var start = p.P + (q.P - p.P) * (cu - c);
                double height = Math.Max(0, age * (p.Lift - 0.5 * G * age));
                // A snapping ligament throws its ends a little faster or slower than the film, and upward.
                double ahead = p.Ahead * (0.8 + 0.4 * rand.Next()), spread = p.Spread * (0.75 + 0.5 * rand.Next());
                double up = p.Lift - G * age + p.Lift * (0.15 + 0.35 * rand.Next());
                var at = start + p.Fwd * (p.Ahead * age) + p.Out * (p.Spread * age);
                var v = p.Fwd * ahead + p.Out * spread;
                into[n++] = new Drop {
                    P = new V3(at.x, start.y + height, at.z), V = new V3(v.x, up, v.z),
                    Flight = (up + Math.Sqrt(up * up + 2 * G * height)) / G
                };
            }
            return n;
        }

        bool Emit(int sheet, double t, int side, double gain)
        {
            bool any = false;
            int o = sheet * PerSheet;
            for (int r = 0; r < Rows; r++)
            {
                double age;
                int b;
                Parcel[] src;
                if (r == 0) { age = 0; src = _live; b = sheet * Columns; }
                else
                {
                    long k = _latest[sheet] - (r - 1);
                    int slot = (int)(((k % Fixed) + Fixed) % Fixed);
                    age = t - _rowTime[sheet * Fixed + slot];
                    src = _fixed; b = (sheet * Fixed + slot) * Columns;
                }
                bool valid = !double.IsInfinity(age) && age >= 0;
                for (int c = 0; c < Columns; c++)
                {
                    int i = o + r * Columns + c;
                    // Empty history after a reset or lift-out shares the last valid
                    // edge. Otherwise a live triangle stretches to the old boat position.
                    if (!valid)
                    {
                        Position[i] = Position[i - Columns];
                        Root[i] = Root[i - Columns];
                        Array.Copy(Uv0, 4 * (i - Columns), Uv0, 4 * i, 4);
                        Array.Copy(Uv1, 4 * (i - Columns), Uv1, 4 * i, 4);
                        Uv1[4 * i] = 0;
                        continue;
                    }
                    ref var p = ref src[b + c];
                    double v = 2.0 * c / (Columns - 1) - 1;
                    double a = age;
                    double height = a * (p.Lift - 0.5 * G * a);
                    double life = Math.Max(0.5 * G * a / Math.Max(0.001, p.Lift), a * p.Rate);
                    double alpha = life < 1 ? p.Alpha * gain : 0;
                    var pos = p.P + p.Fwd * (p.Ahead * a) + p.Out * (p.Spread * a);
                    double rootSink = (0.009 + 0.005 * v * v) * (1 - Smooth(0, 0.036, a));
                    Position[i] = new V3(pos.x, p.P.y + height - rootSink, pos.z);
                    Root[i] = p.P;
                    int q = i * 4;
                    Uv0[q] = p.IdX; Uv0[q + 1] = p.IdY; Uv0[q + 2] = v; Uv0[q + 3] = Math.Min(life, 1);
                    Uv1[q] = alpha; Uv1[q + 1] = p.Lift - G * a; Uv1[q + 2] = height; Uv1[q + 3] = side < 0 ? -1 : 1;
                    any |= alpha > 0.004;
                }
            }
            return any;
        }

        static double Hash(double x, double y)
        {
            double h = Math.Sin(x * 127.1 + y * 311.7) * 43758.5453;
            return h - Math.Floor(h);
        }

        static double Noise(double x, double y)
        {
            double ix = Math.Floor(x), iy = Math.Floor(y), fx = x - ix, fy = y - iy;
            double ux = fx * fx * (3 - 2 * fx), uy = fy * fy * (3 - 2 * fy);
            double a = Hash(ix, iy), b = Hash(ix + 1, iy), c = Hash(ix, iy + 1), d = Hash(ix + 1, iy + 1);
            return a + (b - a) * ux + (c - a) * uy + (a - b - c + d) * ux * uy;
        }

        /// <summary>Uniform Catmull-Rom through p1 (t = 0) and p2 (t = 1), with p0 and p3 the neighbours; exact for straight data.</summary>
        public static double CatmullRom(double p0, double p1, double p2, double p3, double t)
        {
            double t2 = t * t, t3 = t2 * t;
            return 0.5 * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (3 * (p1 - p2) + p3 - p0) * t3);
        }

        static double Clamp(double x, double a, double b) => x < a ? a : x > b ? b : x;
        static double Smooth(double a, double b, double x) { double t = Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
    }
}

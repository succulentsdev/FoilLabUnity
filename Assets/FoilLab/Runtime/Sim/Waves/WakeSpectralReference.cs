// WakeSpectralReference.cs — CPU reference for the spectral (dispersive) wide wake field. Plain C#, no UnityEngine.
// It is the specification of FoilLabWakeSpectral.compute: the same kernels in the same order with the same index formulas,
// in float, so a GPU frame can be compared texel for texel (see Docs/WAKE_OVERHAUL_PLAN.md).
//
// Model: linear water waves on a surface carrying a pressure footprint D(x, z) (metres of equivalent draft, p/rho = g D):
//     d(eta)/dt = kappa * phi          kappa = |k| tanh(|k| h)   (|k| in deep water)
//     d(phi)/dt = -g (eta + D)         phi: surface velocity potential, m^2/s
// With H = eta + D (the "compensated height": the surface with the hull's own static dent removed) and D held for the frame,
// (H, phi) is a free oscillator per wavenumber, omega = sqrt(g kappa), so one frame is an exact rotation whatever dt is:
//     H'   = H cos(w dt) + (kappa / w) phi sin(w dt)
//     phi' = phi cos(w dt) - (g / w) H sin(w dt)
// Stored state is the raw eta (so a footprint that moves or changes takes effect next frame); published height is H.
// The footprint that forces the waves is taken at the boat's mid-frame place; the one added back for H at its end-of-frame place.
// The same inverse FFT also returns the surface's vertical velocity w = kappa phi and acceleration a = -g kappa H, both exact.
//
// Frame = Pre (window shift, footprint raster at both places, H = eta + D) -> forward FFT -> Advance -> inverse FFT -> Post (sponge, breaking loss, store).
// Texel (x, z) is array index z * N + x; its centre is at ((origin + x + 0.5) dx, (origin + z + 0.5) dx), web frame metres.
using System;
using System.Threading.Tasks;

namespace FoilLab.Sim
{
    /// <summary>One straight piece of a hull's pressure footprint, in texels relative to the window's (0, 0) corner.
    /// Across the axis the draft is Peak * (1 - (y / HalfWidth)^2)^2, which integrates to Peak * HalfWidth * 16/15 = the
    /// section's immersed area; Peak and HalfWidth vary linearly from end 0 to end 1. Cap0 / Cap1 (texels, 0 = none) round
    /// the footprint off beyond that end with the same quartic, so a transom or a stem does not end in a step.</summary>
    public struct WakeFootprintSegment
    {
        public float X0, Z0, X1, Z1;
        public float Peak0, Peak1;           // metres of draft on the axis
        public float HalfWidth0, HalfWidth1; // texels
        public float Cap0, Cap1;             // texels
    }

    /// <summary>A small round footprint (a rudder or board): Gaussian, sigma in texels, Peak in metres at the centre.</summary>
    public struct WakeFootprintPoint
    {
        public float X, Z, Sigma, Peak;
    }

    public sealed class WakeSpectralReference
    {
        public const double G = 9.81;
        /// <summary>Narrowest half-width a hull footprint is drawn at, texels: below this the grid cannot hold its shape.</summary>
        public const double MinHalfWidthTexels = 1.5;

        public readonly int N;
        public readonly double W, Dx;

        // ---- constants of the solver (none is a look constant) ----
        /// <summary>Water depth, m (infinity: deep water).</summary>
        public double Depth = double.PositiveInfinity;
        /// <summary>Seconds for a wave at the grid's Nyquist wavenumber to fall to 37 %; loss scales as (k / kNyquist)^4,
        /// so a wave eight texels long loses 0.4 % in the same time. Numerical hygiene, not physics.</summary>
        public double FilterTime = 0.5;
        /// <summary>Sponge: share of the window on each side, and the absorption rate (1/s) at the very edge (it rises as the
        /// square of the distance into the sponge). The FFT is periodic, so this is what stops a wave leaving one side from
        /// coming back in on the other.</summary>
        public double SpongeShare = 0.12, SpongeRate = 4.0;
        /// <summary>Published height is clamped to this, m (a guard, far above any real wake).</summary>
        public double HeightClamp = 2.0;
        /// <summary>Where a crest breaks (WakeWhiteWater.Breaking) the wave loses energy at the rate the white-water law says it
        /// does (BreakingLossPerPeriod per period), so the linear field cannot carry waves steeper than real water does.
        /// Measured on the Hobie at 16 kt: without it crests reach a downward acceleration of 0.87 g 10 to 40 m back.</summary>
        public bool BreakingLoss = true;

        // ---- state and outputs (length N * N) ----
        /// <summary>Raw surface height eta, m (includes the dent under the hull).</summary>
        public readonly float[] Eta;
        /// <summary>Surface velocity potential, m^2/s.</summary>
        public readonly float[] Phi;
        /// <summary>Vertical velocity of the surface, m/s, and its vertical acceleration, m/s^2.</summary>
        public readonly float[] Vel, Acc;
        /// <summary>This frame's footprint at the end-of-frame pose, m.</summary>
        public readonly float[] Draft;
        /// <summary>Compensated height H = eta + D, m: what the water renders and what the boat's physics reads.</summary>
        public readonly float[] Height;

        /// <summary>Window corner in whole texels (world web-frame corner = Origin * Dx).</summary>
        public long OriginX, OriginZ;
        public bool HasOrigin;
        bool _settle;

        readonly float[] _mid;   // the footprint at its mid-frame place (what forces the waves)
        readonly float[] _a, _b; // FFT ping-pong, 4 floats per texel: (re0, im0, re1, im1)

        public WakeSpectralReference(int n, double windowMetres)
        {
            if (n < 4 || (n & (n - 1)) != 0) throw new ArgumentException("size must be a power of two", nameof(n));
            N = n; W = windowMetres; Dx = W / n;
            Eta = new float[n * n]; Phi = new float[n * n]; Vel = new float[n * n]; Acc = new float[n * n];
            Draft = new float[n * n]; Height = new float[n * n]; _mid = new float[n * n];
            _a = new float[n * n * 4]; _b = new float[n * n * 4];
        }

        public void Clear()
        {
            Array.Clear(Eta, 0, Eta.Length); Array.Clear(Phi, 0, Phi.Length); Array.Clear(Vel, 0, Vel.Length);
            Array.Clear(Acc, 0, Acc.Length); Array.Clear(Draft, 0, Draft.Length); Array.Clear(Height, 0, Height.Length);
            HasOrigin = false; _settle = true;
        }

        /// <summary>After a clear the first Step starts the water already settled round the hull (eta = -D), so a boat that is
        /// placed or reset does not drop into flat water and throw a ring. Set false to study that drop.</summary>
        public bool SettleOnClear = true;

        // ------------------------------------------------------------------------------------------------ footprint

        /// <summary>Draft at a texel centre from the segments and points (the GPU Pre kernel's inner loop).</summary>
        public static float FootprintAt(float px, float pz, ReadOnlySpan<WakeFootprintSegment> segments, ReadOnlySpan<WakeFootprintPoint> points)
        {
            float d = 0;
            for (int i = 0; i < segments.Length; i++)
            {
                var s = segments[i];
                float ax = s.X1 - s.X0, az = s.Z1 - s.Z0;
                float len = (float)Math.Sqrt(ax * ax + az * az);
                if (!(len > 1e-5f)) continue;
                float ux = ax / len, uz = az / len;
                float rx = px - s.X0, rz = pz - s.Z0;
                float along = rx * ux + rz * uz;        // texels from end 0
                float across = -rx * uz + rz * ux;
                float t = along / len;
                float end = 1;                           // quartic roll-off past an end that has a cap
                if (t < 0)
                {
                    if (!(s.Cap0 > 0) || -along >= s.Cap0) continue;
                    float c = along / s.Cap0; c = 1 - c * c; end = c * c; t = 0;
                }
                else if (t >= 1)
                {
                    float past = along - len;
                    if (!(s.Cap1 > 0) || past >= s.Cap1) continue;
                    float c = past / s.Cap1; c = 1 - c * c; end = c * c; t = 1;
                }
                float w = s.HalfWidth0 + (s.HalfWidth1 - s.HalfWidth0) * t;
                if (!(w > 1e-5f) || Math.Abs(across) >= w) continue;
                float y = across / w;
                float q = 1 - y * y;
                d += (s.Peak0 + (s.Peak1 - s.Peak0) * t) * q * q * end;
            }
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i];
                float rx = px - p.X, rz = pz - p.Z;
                float r2 = (rx * rx + rz * rz) / (p.Sigma * p.Sigma);
                if (r2 < 9) d += p.Peak * (float)Math.Exp(-0.5 * r2);
            }
            return d;
        }

        /// <summary>One hull's sections (bow to stern, as FoilSim / WaterUniformDriver.RenderHullSections give them) as footprint
        /// segments. Returns the number written. A hull clear of the water (all areas 0) writes none. The first and last wet
        /// stations are capped. originX / originZ: the window corner in texels.</summary>
        public static int BuildHullSegments(ReadOnlySpan<HullSection> sections, double dx, long originX, long originZ, Span<WakeFootprintSegment> output)
        {
            int n = 0, first = -1, last = -1;
            for (int k = 0; k < sections.Length; k++)
                if (sections[k].Area > 1e-7 && sections[k].HalfBeam > 0) { if (first < 0) first = k; last = k; }
            if (first < 0) return 0;
            int a = Math.Max(first - 1, 0), b = Math.Min(last + 1, sections.Length - 1);
            // hump relief near hull speed: the footprint's peak falls to 45 % by Froude 0.6 (U from the wet sections' Surge, L their span)
            double uHull = 0, xLo = double.MaxValue, xHi = double.MinValue;
            for (int k = first; k <= last; k++)
            {
                if (!(sections[k].Area > 1e-7) || !(sections[k].HalfBeam > 0)) continue;
                uHull = Math.Max(uHull, Math.Abs(sections[k].Surge));
                xLo = Math.Min(xLo, sections[k].X); xHi = Math.Max(xHi, sections[k].X);
            }
            double wetLen = Math.Max(xHi - xLo, 0.5);
            float peakScale = (float)WakeWhiteWater.HumpScale(uHull, wetLen);
            float minCap = (float)Math.Max(1.0 / dx, 3.0);   // texels: max(1 m, 3 dx) so the stern ramps down
            for (int k = a; k < b && n < output.Length; k++)
            {
                var s0 = sections[k]; var s1 = sections[k + 1];
                Station(s0, dx, out float w0, out float p0);
                Station(s1, dx, out float w1, out float p1);
                p0 *= peakScale; p1 *= peakScale;
                if (p0 <= 0 && p1 <= 0) continue;
                output[n++] = new WakeFootprintSegment
                {
                    X0 = (float)(s0.X / dx - originX), Z0 = (float)(s0.Z / dx - originZ),
                    X1 = (float)(s1.X / dx - originX), Z1 = (float)(s1.Z / dx - originZ),
                    Peak0 = p0, Peak1 = p1, HalfWidth0 = w0, HalfWidth1 = w1,
                    Cap0 = k == a && p0 > 0 ? w0 : 0, Cap1 = k + 1 == b && p1 > 0 ? Math.Max(w1, minCap) : 0,
                };
            }
            return n;
        }

        static void Station(in HullSection s, double dx, out float halfWidthTexels, out float peak)
        {
            double w = Math.Max(Math.Max(s.HalfBeam, 0), MinHalfWidthTexels * dx);
            halfWidthTexels = (float)(w / dx);
            peak = s.Area > 0 ? (float)(15.0 * s.Area / (16.0 * w)) : 0;   // so that the integral across is the area
        }

        /// <summary>A rudder or board as a round footprint of the volume that makes its waves: chord x thickness x the depth
        /// that still reaches the surface, (1 - exp(-k0 d)) / k0 with k0 = g / U^2 (a source at depth z drives the surface
        /// by exp(-k0 z)). It is tiny next to a hull, which is right: a blade's visible wake is white water, not waves.</summary>
        public static double AppendageVolume(double chord, double thickness, double immersedDepth, double speed)
        {
            if (!(immersedDepth > 0) || !(chord > 0) || !(thickness > 0)) return 0;
            double k0 = G / Math.Max(speed * speed, 0.05);
            return chord * thickness * (1 - Math.Exp(-k0 * immersedDepth)) / k0;
        }

        public static WakeFootprintPoint Point(double x, double z, double volume, double dx, long originX, long originZ, double sigmaTexels = 1.25)
        {
            double sigma = sigmaTexels * dx;
            return new WakeFootprintPoint
            {
                X = (float)(x / dx - originX), Z = (float)(z / dx - originZ), Sigma = (float)sigmaTexels,
                Peak = (float)(volume / (2 * Math.PI * sigma * sigma)),
            };
        }

        // ------------------------------------------------------------------------------------------------ frame

        /// <summary>One frame. originX / originZ: the window corner in whole texels this frame (the field's content is carried
        /// across by the difference from last frame; texels it exposes are calm). dt in seconds, any size: the step is exact
        /// for the waves, only the footprint is held still for the frame. segments / points: the footprint at the END of the
        /// frame (where the boat is drawn). leadX / leadZ: how far the boat moved this frame, texels; the waves are forced by
        /// the footprint half that far back (its mid-frame place), which makes the wake independent of the frame rate
        /// (measured: 120 Hz against 20 Hz at 9 kt differ 12 % without it, 1 % with it).</summary>
        public void Step(double dt, long originX, long originZ, ReadOnlySpan<WakeFootprintSegment> segments, ReadOnlySpan<WakeFootprintPoint> points,
            double leadX = 0, double leadZ = 0)
        {
            int n = N;
            long shx = HasOrigin ? originX - OriginX : 0, shz = HasOrigin ? originZ - OriginZ : 0;
            OriginX = originX; OriginZ = originZ; HasOrigin = true;
            bool settle = _settle && SettleOnClear; _settle = false;

            // Pre: shift, raster the footprint, build Z = (eta + D) + i phi. (Spans cannot be captured by the lambda.)
            var segs = segments.ToArray(); var pts = points.ToArray();
            float[] eta = Eta, phi = Phi, draft = Draft, mid = _mid, A = _a, B = _b;
            float hx = (float)(0.5 * leadX), hz = (float)(0.5 * leadZ);
            bool lead = hx != 0 || hz != 0;
            Bounds(segs, pts, hx, hz, out float bx0, out float bz0, out float bx1, out float bz1);
            Parallel.For(0, n, z =>
            {
                for (int x = 0; x < n; x++)
                {
                    long sx = x + shx, sz = z + shz;
                    float e = 0, p = 0;
                    if (sx >= 0 && sz >= 0 && sx < n && sz < n) { int si = (int)(sz * n + sx); e = eta[si]; p = phi[si]; }
                    float d = 0, dm = 0;
                    if (x + 0.5f >= bx0 && z + 0.5f >= bz0 && x + 0.5f <= bx1 && z + 0.5f <= bz1)
                    {
                        d = FootprintAt(x + 0.5f, z + 0.5f, segs, pts);
                        dm = lead ? FootprintAt(x + 0.5f + hx, z + 0.5f + hz, segs, pts) : d;
                    }
                    if (settle) { e = -dm; p = 0; }
                    int i = z * n + x, o = i * 4;
                    draft[i] = d; mid[i] = dm;
                    A[o] = e + dm; A[o + 1] = p; A[o + 2] = 0; A[o + 3] = 0;
                }
            });

            float[] spec = Fft(A, B, n, false);
            float[] other = ReferenceEquals(spec, A) ? B : A;
            Advance(spec, other, dt);
            float[] field = Fft(other, spec, n, true);

            // Post: 1 / N^2, sponge, store raw eta, publish H.
            float inv = 1f / ((float)n * n);
            double sponge = Math.Max(SpongeShare * n, 1), rate = SpongeRate * dt;
            float clamp = (float)HeightClamp;
            float[] vel = Vel, acc = Acc, height = Height;
            bool breaking = BreakingLoss;
            double omegaMax = WakeWhiteWater.MaxOmega(Dx);
            Parallel.For(0, n, z =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = z * n + x, o = i * 4;
                    float h = field[o] * inv, p = field[o + 1] * inv, w = field[o + 2] * inv, a = field[o + 3] * inv;
                    double ex = Math.Min(x + 0.5, n - (x + 0.5)), ez = Math.Min(z + 0.5, n - (z + 0.5));
                    double sg = Math.Max(0, 1 - Math.Min(ex, ez) / sponge);
                    float keep = (float)Math.Exp(-rate * sg * sg);
                    h *= keep; p *= keep; w *= keep; a *= keep;
                    if (breaking)
                    {
                        float lose = (float)WakeWhiteWater.BreakingKeep(h, a, dt, omegaMax);
                        h *= lose; p *= lose;
                    }
                    if (float.IsNaN(h) || float.IsInfinity(h) || float.IsNaN(p) || float.IsInfinity(p)) { h = 0; p = 0; w = 0; a = 0; }
                    float raw = h - mid[i];
                    h = Math.Max(-clamp, Math.Min(clamp, raw + draft[i]));
                    eta[i] = raw; phi[i] = p; vel[i] = w; acc[i] = a; height[i] = h;
                }
            });
        }

        /// <summary>The texel box that holds every footprint at both its end-of-frame and mid-frame places (the compute's
        /// _FootBounds): outside it the draft is 0 and the Pre kernel skips the footprint loop.</summary>
        public static void Bounds(ReadOnlySpan<WakeFootprintSegment> segments, ReadOnlySpan<WakeFootprintPoint> points, float halfLeadX, float halfLeadZ,
            out float x0, out float z0, out float x1, out float z1)
        {
            x0 = z0 = float.MaxValue; x1 = z1 = float.MinValue;
            for (int i = 0; i < segments.Length; i++)
            {
                var s = segments[i];
                float r = Math.Max(Math.Max(s.HalfWidth0, s.HalfWidth1), Math.Max(s.Cap0, s.Cap1)) + 1;
                x0 = Math.Min(x0, Math.Min(s.X0, s.X1) - r); x1 = Math.Max(x1, Math.Max(s.X0, s.X1) + r);
                z0 = Math.Min(z0, Math.Min(s.Z0, s.Z1) - r); z1 = Math.Max(z1, Math.Max(s.Z0, s.Z1) + r);
            }
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i];
                float r = 3 * p.Sigma + 1;
                x0 = Math.Min(x0, p.X - r); x1 = Math.Max(x1, p.X + r); z0 = Math.Min(z0, p.Z - r); z1 = Math.Max(z1, p.Z + r);
            }
            // the mid-frame footprint is read at p + halfLead, so it covers the box moved by -halfLead
            x0 -= Math.Max(halfLeadX, 0); x1 -= Math.Min(halfLeadX, 0); z0 -= Math.Max(halfLeadZ, 0); z1 -= Math.Min(halfLeadZ, 0);
        }

        /// <summary>The per-wavenumber step. src: spectrum of (eta + D) + i phi in channels 0, 1. dst channels 0, 1: the advanced
        /// spectrum; channels 2, 3: spectrum of w + i a (vertical velocity and acceleration).</summary>
        void Advance(float[] src, float[] dst, double dt)
        {
            int n = N, half = n / 2;
            double dk = 2 * Math.PI / W, kNyq = Math.PI / Dx, depth = Depth, tau = Math.Max(FilterTime, 1e-3);
            Parallel.For(0, n, iy =>
            {
                for (int ix = 0; ix < n; ix++)
                {
                    int o = (iy * n + ix) * 4;
                    if ((ix == 0 && iy == 0) || ix == half || iy == half)
                    {   // the mean (no restoring force: it would drift) and the Nyquist row and column (no -k partner)
                        dst[o] = dst[o + 1] = dst[o + 2] = dst[o + 3] = 0;
                        continue;
                    }
                    int m = (((n - iy) % n) * n + ((n - ix) % n)) * 4;
                    double zr = src[o], zi = src[o + 1], mr = src[m], mi = src[m + 1];
                    // H^ = (Z(k) + conj Z(-k)) / 2,  phi^ = (Z(k) - conj Z(-k)) / (2i)
                    double hr = 0.5 * (zr + mr), hi = 0.5 * (zi - mi);
                    double pr = 0.5 * (zi + mi), pi = -0.5 * (zr - mr);
                    double kx = dk * (ix < half ? ix : ix - n), kz = dk * (iy < half ? iy : iy - n);
                    double k = Math.Sqrt(kx * kx + kz * kz);
                    double kappa = double.IsInfinity(depth) ? k : k * Math.Tanh(k * depth);
                    double om = Math.Sqrt(G * kappa);
                    double c = Math.Cos(om * dt), s = Math.Sin(om * dt);
                    double r = k / kNyq; r *= r;
                    double keep = Math.Exp(-dt / tau * r * r);
                    double a1 = kappa / om * s, a2 = G / om * s;
                    double nhr = (hr * c + a1 * pr) * keep, nhi = (hi * c + a1 * pi) * keep;
                    double npr = (pr * c - a2 * hr) * keep, npi = (pi * c - a2 * hi) * keep;
                    // Z' = H' + i phi'
                    dst[o] = (float)(nhr - npi); dst[o + 1] = (float)(nhi + npr);
                    // w^ = kappa phi',  a^ = -g kappa H';  packed as w^ + i a^
                    double wr = kappa * npr, wi = kappa * npi, ar = -G * kappa * nhr, ai = -G * kappa * nhi;
                    dst[o + 2] = (float)(wr - ai); dst[o + 3] = (float)(wi + ar);
                }
            });
        }

        // ------------------------------------------------------------------------------------------------ FFT

        /// <summary>2D FFT of two complex channels (4 floats per texel), rows then columns, unnormalised, natural order in and
        /// out (Stockham autosort: no bit reversal). Ping-pongs between a and b starting from a; returns whichever holds the
        /// result. One call to <see cref="FftPass"/> is one GPU dispatch.</summary>
        public static float[] Fft(float[] a, float[] b, int n, bool inverse)
        {
            float[] src = a, dst = b;
            for (int axis = 0; axis < 2; axis++)
                for (int m = 1; m < n; m <<= 1)
                {
                    FftPass(src, dst, n, m, axis == 1, inverse);
                    (src, dst) = (dst, src);
                }
            return src;
        }

        /// <summary>One radix-2 pass along x (columns false) or z. m: half the block size this pass builds (1, 2, 4 … N/2).
        /// For output index i on the axis: q = i / (2m), j = i % (2m), e = q m + (j % m), o = e + N/2,
        /// out[i] = in[e] + exp(-/+ 2 pi i j / (2m)) in[o]   (minus forward, plus inverse).</summary>
        public static void FftPass(float[] src, float[] dst, int n, int m, bool columns, bool inverse)
        {
            int span = 2 * m, halfN = n / 2;
            double sign = inverse ? 1 : -1;
            var tc = new float[n]; var ts = new float[n]; var te = new int[n];
            for (int i = 0; i < n; i++)
            {
                int q = i / span, j = i % span;
                te[i] = q * m + (j % m);
                double ang = sign * 2 * Math.PI * j / span;
                tc[i] = (float)Math.Cos(ang); ts[i] = (float)Math.Sin(ang);
            }
            Parallel.For(0, n, line =>
            {
                for (int i = 0; i < n; i++)
                {
                    int e = te[i], o = e + halfN;
                    float c = tc[i], s = ts[i];
                    int ie, io, id;
                    if (columns) { ie = (e * n + line) * 4; io = (o * n + line) * 4; id = (i * n + line) * 4; }
                    else { ie = (line * n + e) * 4; io = (line * n + o) * 4; id = (line * n + i) * 4; }
                    float br = src[io], bi = src[io + 1], dr = src[io + 2], di = src[io + 3];
                    dst[id] = src[ie] + c * br - s * bi;
                    dst[id + 1] = src[ie + 1] + c * bi + s * br;
                    dst[id + 2] = src[ie + 2] + c * dr - s * di;
                    dst[id + 3] = src[ie + 3] + c * di + s * dr;
                }
            });
        }

        /// <summary>Bilinear sample of a field at web-frame metres (0 outside the window).</summary>
        public double Sample(float[] field, double x, double z)
        {
            double u = x / Dx - OriginX - 0.5, v = z / Dx - OriginZ - 0.5;
            if (!(u >= 0 && v >= 0 && u < N - 1 && v < N - 1)) return 0;
            int i = (int)u, j = (int)v, k = j * N + i;
            double a = u - i, b = v - j;
            return ((1 - a) * field[k] + a * field[k + 1]) * (1 - b) + ((1 - a) * field[k + N] + a * field[k + N + 1]) * b;
        }
    }

    /// <summary>The white-water laws of the physical wake, as pure functions (FoilLabWakeSpectral.compute's Foam kernel and
    /// the C# that feeds it use these). Everything that makes foam is first turned into dissipated energy per square metre
    /// of water, J/m^2; one constant (<see cref="FoamPerJoule"/>) turns that into foam. SI units throughout.</summary>
    public static class WakeWhiteWater
    {
        public const double G = 9.81, Rho = 1000;

        // ---- look constants: the only ones in the physical wake. Tune against the photos, all three speeds at once. ----
        /// <summary>Foam (0..1 coverage) per J/m^2 dissipated. 0.012 makes a 9 kt Hobie rudder trail (about 170 J/m^2) solid white.</summary>
        public const double FoamPerJoule = 0.007;   // was 0.005: slightly more per joule now that FoamLife is shorter (trail must still read at speed)
        /// <summary>Bubbles (the pale lane) per J/m^2.</summary>
        public const double BubblesPerJoule = 0.02;
        /// <summary>Agitation (drives the trail's spreading) per J/m^2.</summary>
        public const double AgitationPerJoule = 0.02;
        /// <summary>Lifetimes, s (time to 37 %): surface foam, bubbles, youth, agitation.</summary>
        public const double FoamLife = 2.0, BubbleLife = 6.0, YouthLife = 4.0, AgitationLife = 5.0;   // FoamLife was 4.0: slow speed too dense, the foam trail should clear in 1-2 boat lengths; agitation lasts longer so trails keep fanning outward astern
        /// <summary>Foam diffusivity at full agitation, m^2/s: two Hobie trails 2.3 m apart merge about 15 m back at 9 kt.</summary>
        public const double SpreadDiffusivity = 0.15;   // was 0.25: spread thinned the slow-speed foam too much into a dense sheet; still fans out with age
        /// <summary>Share of a breaking wave's energy lost per period. 0.75 is Duncan's steady spilling breaker (loss
        /// b rho c^5 / g per metre of crest, b = 0.03) for a crest of steepness 0.4 breaking over a quarter wavelength:
        /// beta = 4 b / steepness^2. Measured b runs 0.01 to 0.07, so this is known to a factor of two either way.</summary>
        public const double BreakingLossPerPeriod = 0.75;
        /// <summary>Foam laid per second that reads as fresh (youth 1).</summary>
        public const double YouthRate = 0.5;
        /// <summary>Local-fluid foam (FoilLabLocalFluid's A channel) to wide-field foam.</summary>
        public const double LocalHandoff = 0.3;   // was 1.0: local-fluid foam made slow speeds too dense
        /// <summary>Share of a hull's skin-friction power (HullFrictionPower) that stirs the surface: laid as bubbles and agitation,
        /// none as foam. A wet hull's boundary layer rolls up behind the stern as a turbulent, lightly aerated lane about a beam
        /// wide (the pale, rough strip behind each hull in the medium-speed photos), not as white water.</summary>
        public const double HullWakeShare = 0.25;

        // ---- physical constants ----
        /// <summary>Downward acceleration of a crest where breaking starts and where it is full, as shares of g
        /// (for a single wave -a / g is its steepness a k; the Stokes limit is 0.44).</summary>
        public const double BreakOnset = 0.3, BreakFull = 0.5;
        /// <summary>Depth Froude numbers U / sqrt(g d) over which a surface-piercing blade starts to ventilate.</summary>
        public const double VentLo = 1.0, VentHi = 2.5;
        /// <summary>Transom Froude numbers U / sqrt(g T) over which a transom runs dry.</summary>
        public const double TransomDryLo = 2.0, TransomDryHi = 3.0;
        public const double BladeDrag = 0.5;
        /// <summary>Spray off a blade: launch speed as a share of boat speed, elevation and sideways angle, degrees.</summary>
        public const double SprayLaunchShare = 0.5, SprayElevationDeg = 25, SpraySideDeg = 30;
        /// <summary>Explicit diffusion stays stable while K dt / dx^2 is under 0.25; the kernel clamps to this.</summary>
        public const double MaxDiffusionNumber = 0.2;
        /// <summary>Kinematic viscosity of sea water at 15 C, m^2/s.</summary>
        public const double KinematicViscosity = 1.19e-6;

        static double Smooth(double a, double b, double x) { double t = Math.Max(0, Math.Min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t); }

        /// <summary>Hull length for the foam speed gate, m (Hobie 16 waterline).</summary>
        public const double HullLength = 5.0;
        /// <summary>0 below hull Froude 0.5 (~6 kt), 1 above 0.9 (~13 kt): slow speed keeps the clear wake, fast gets churn.</summary>
        public static double SpeedGate(double u) => Smooth(0.5, 0.9, u / Math.Sqrt(G * HullLength));
        /// <summary>Footprint peak scale, 1 -> 0.45 over hull Froude 0.35..0.6 (the hump's amplitude near hull speed).</summary>
        public static double HumpScale(double u, double wetLength) => 1 - 0.55 * Smooth(0.35, 0.6, u / Math.Sqrt(G * wetLength));
        public static double LocalHandoffAt(double u) => LocalHandoff + (1 - LocalHandoff) * SpeedGate(u);   // 0.3 -> 1.0
        public static double FoamLifeAt(double u) => FoamLife * (1 + SpeedGate(u));                         // 2 s -> 4 s

        /// <summary>0..1: how hard the surface is breaking, from its vertical acceleration (m/s^2, negative at a crest)
        /// and compensated height (only a raised surface breaks).</summary>
        public static double Breaking(double height, double acceleration) =>
            height > 0 ? Smooth(BreakOnset * G, BreakFull * G, -acceleration) : 0;

        /// <summary>The highest frequency a grid of texel dx carries, rad/s (deep water, wavelength 2 dx).</summary>
        public static double MaxOmega(double dx) => Math.Sqrt(G * Math.PI / dx);

        /// <summary>The breaking wave's local frequency, rad/s: sqrt(-a / H) (a = -omega^2 H for one wave), never above
        /// what the grid carries (a short wave riding low on a long one has a small H and would read far too high).</summary>
        public static double LocalOmega(double height, double acceleration, double maxOmega) =>
            Math.Min(Math.Sqrt(Math.Max(-acceleration, 0) / Math.Max(height, 1e-3)), maxOmega);

        /// <summary>W/m^2 lost where the surface breaks. The wave's energy per area at a crest is rho g H^2;
        /// a breaker loses BreakingLossPerPeriod of it per period.</summary>
        public static double BreakingPower(double height, double acceleration, double maxOmega = 20)
        {
            double b = Breaking(height, acceleration);
            if (!(b > 0)) return 0;
            return b * BreakingLossPerPeriod * Rho * G * height * height * LocalOmega(height, acceleration, maxOmega) / (2 * Math.PI);
        }

        /// <summary>What a breaking crest's height and potential are multiplied by over dt: energy falls by
        /// BreakingLossPerPeriod per period, so amplitude by half that.</summary>
        public static double BreakingKeep(double height, double acceleration, double dt, double maxOmega)
        {
            double b = Breaking(height, acceleration);
            if (!(b > 0)) return 1;
            return Math.Exp(-b * 0.5 * BreakingLossPerPeriod * LocalOmega(height, acceleration, maxOmega) / (2 * Math.PI) * dt);
        }

        /// <summary>0..1 ventilation of a blade immersed to depth d at speed U.</summary>
        public static double Ventilation(double speed, double immersedDepth) =>
            immersedDepth > 1e-3 ? Smooth(VentLo, VentHi, speed / Math.Sqrt(G * immersedDepth)) : 0;

        /// <summary>W dissipated at the surface by a blade (thickness tau, immersed depth d): 1/2 rho Cd (tau d) U^3, times its ventilation.</summary>
        public static double BladePower(double speed, double thickness, double immersedDepth) =>
            0.5 * Rho * BladeDrag * thickness * Math.Max(immersedDepth, 0) * speed * speed * speed * Ventilation(speed, immersedDepth);

        /// <summary>Half-width, m, of the band a blade's spray lands in: the sideways part of a ballistic range v0^2 sin(2 alpha) / g.</summary>
        public static double SprayHalfWidth(double speed)
        {
            double v0 = SprayLaunchShare * speed, d2r = Math.PI / 180;
            return v0 * v0 * Math.Sin(2 * SprayElevationDeg * d2r) * Math.Sin(SpraySideDeg * d2r) / G;
        }

        /// <summary>0..1: the transom runs dry (clean separation, a hollow that collapses into white water) rather than wet (a dead-water eddy that only aerates).</summary>
        public static double TransomDry(double speed, double transomDraft) =>
            transomDraft > 1e-3 ? Smooth(TransomDryLo, TransomDryHi, speed / Math.Sqrt(G * transomDraft)) : 0;

        /// <summary>W dissipated behind an immersed transom of half-beam b and draft T: the hydrostatic force missing from a dry
        /// transom, 1/2 rho g T^2 (2b) x 2/3 for a rounded section, times speed.</summary>
        public static double TransomPower(double speed, double halfBeam, double transomDraft)
        {
            if (!(transomDraft > 0) || !(halfBeam > 0)) return 0;
            return 0.5 * Rho * G * transomDraft * transomDraft * 2 * halfBeam * (2.0 / 3.0) * speed;
        }

        /// <summary>W dissipated in a hull's turbulent skin-friction wake: the ITTC-57 friction drag times speed,
        /// 1/2 rho Cf S U^3 with Cf = 0.075 / (log10 Re - 2)^2, Re = U L / nu (floored at 1e5). wetLength m, wettedArea m^2.</summary>
        public static double HullFrictionPower(double speed, double wetLength, double wettedArea)
        {
            if (!(speed > 0) || !(wetLength > 0) || !(wettedArea > 0)) return 0;
            double lg = Math.Log10(Math.Max(speed * wetLength / KinematicViscosity, 1e5)) - 2;
            return 0.5 * Rho * 0.075 / (lg * lg) * wettedArea * speed * speed * speed;
        }

        /// <summary>J/m^2 laid on the water by a source of power P (W) moving at U (m/s) and spreading over a band of the given half-width.</summary>
        public static double EnergyPerArea(double power, double speed, double halfWidth) =>
            power / (Math.Max(speed, 0.3) * 2 * Math.Max(halfWidth, 1e-3));

        /// <summary>What a deposit blob's centre gains this frame, J/m^2, for a source of power P (W). The blob is quartic along
        /// (half-length, m) and across (half-width, m): (1 - s^2)^2 (1 - y^2)^2, whose area integral is (16/15)^2 x half-length x
        /// half-width, so the blob lays P dt in all. Centre it on the source's mid-frame place and give it a half-length of
        /// at least the distance moved this frame and at least 1.5 texels, so successive blobs overlap into an even trail;
        /// a point the trail passes over then collects P / (U x 2 half-width) on average across the band.</summary>
        public static double BlobCentreEnergy(double power, double dt, double halfLength, double halfWidth) =>
            power * dt / ((16.0 / 15.0) * (16.0 / 15.0) * Math.Max(halfLength, 1e-3) * Math.Max(halfWidth, 1e-3));

        /// <summary>The diffusion number K dt / dx^2 the Foam kernel uses for agitation 0..1, clamped stable.</summary>
        public static double DiffusionNumber(double agitation, double dt, double dx) =>
            Math.Min(SpreadDiffusivity * Math.Max(0, Math.Min(1, agitation)) * dt / (dx * dx), MaxDiffusionNumber);
    }
}

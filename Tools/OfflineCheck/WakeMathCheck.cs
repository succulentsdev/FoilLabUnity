// WakeMathCheck.cs — offline numeric checks of the spectral wake's CPU reference (FoilLab.Sim.WakeSpectralReference).
// Run: powershell -File Tools\OfflineCheck\check-wakemath.ps1 [-Only fft,mode,...] [-Quick]
// Each check prints what it measured and PASS / FAIL; exit code 1 if any fails.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using FoilLab.Sim;

static class WakeMathCheck
{
    const double G = 9.81;
    static int _fail;
    static bool _quick, _nine;

    static void Report(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name + ": " + detail);
        if (!ok) _fail++;
    }

    static int Main(string[] args)
    {
        var only = new HashSet<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "-quick") _quick = true;
            else if (args[i] == "-nine") _nine = true;
            else if (args[i] == "-only" && i + 1 < args.Length) foreach (var s in args[++i].Split(',')) only.Add(s.Trim());
        }
        var all = new (string, Action)[]
        {
            ("fft", Fft), ("mode", Mode), ("footprint", Footprint), ("static", Static), ("kelvin", Kelvin),
            ("hobie", Hobie), ("bounded", Bounded), ("hold", Hold), ("laws", Laws),
        };
        foreach (var (name, run) in all)
        {
            if (only.Count > 0 && !only.Contains(name)) continue;
            var sw = Stopwatch.StartNew();
            Console.WriteLine("---- " + name);
            run();
            Console.WriteLine("      (" + sw.Elapsed.TotalSeconds.ToString("0.0") + " s)");
        }
        Console.WriteLine(_fail == 0 ? "ALL PASS" : _fail + " FAILED");
        return _fail == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------------------------------------ FFT against a naive DFT
    static void Fft()
    {
        int n = 32;
        var rng = new Random(7);
        var a = new float[n * n * 4]; var b = new float[n * n * 4];
        for (int i = 0; i < a.Length; i++) a[i] = (float)(rng.NextDouble() * 2 - 1);
        var input = (float[])a.Clone();
        var f = WakeSpectralReference.Fft(a, b, n, false);
        double worst = 0, scale = 0;
        for (int ch = 0; ch < 2; ch++)
            for (int ky = 0; ky < n; ky++)
                for (int kx = 0; kx < n; kx++)
                {
                    double re = 0, im = 0;
                    for (int y = 0; y < n; y++)
                        for (int x = 0; x < n; x++)
                        {
                            double ang = -2 * Math.PI * (kx * x + ky * y) / n;
                            double c = Math.Cos(ang), s = Math.Sin(ang);
                            double vr = input[(y * n + x) * 4 + ch * 2], vi = input[(y * n + x) * 4 + ch * 2 + 1];
                            re += vr * c - vi * s; im += vr * s + vi * c;
                        }
                    int o = (ky * n + kx) * 4 + ch * 2;
                    worst = Math.Max(worst, Math.Max(Math.Abs(f[o] - re), Math.Abs(f[o + 1] - im)));
                    scale = Math.Max(scale, Math.Sqrt(re * re + im * im));
                }
        Report("forward FFT vs naive DFT (32x32, 2 channels)", worst / scale < 1e-4, "max error / max |X| = " + (worst / scale).ToString("e2"));

        // round trip at the real size
        n = 1024;
        a = new float[n * n * 4]; b = new float[n * n * 4];
        for (int i = 0; i < a.Length; i++) a[i] = (float)(rng.NextDouble() * 2 - 1);
        input = (float[])a.Clone();
        f = WakeSpectralReference.Fft(a, b, n, false);
        var g = WakeSpectralReference.Fft(f, ReferenceEquals(f, a) ? b : a, n, true);
        worst = 0;
        double inv = 1.0 / ((double)n * n);
        for (int i = 0; i < input.Length; i++) worst = Math.Max(worst, Math.Abs(g[i] * inv - input[i]));
        Report("inverse(forward(x)) = x at 1024x1024, float", worst < 1e-4, "max error = " + worst.ToString("e2") + " on values of order 1");
    }

    // ------------------------------------------------------------------------------------------------ one mode: period and filter
    static void Mode()
    {
        int n = 128; double w = 15;
        foreach (var (mx, mz, depth) in new[] { (3, 0, double.PositiveInfinity), (5, 7, double.PositiveInfinity), (20, 0, double.PositiveInfinity), (3, 0, 0.5) })
        {
            var f = new WakeSpectralReference(n, w) { SpongeShare = 0, SpongeRate = 0, Depth = depth, SettleOnClear = false };
            f.Clear();
            const double amp0 = 0.005;   // steepness under 0.05: far from breaking, so only the filter takes anything
            double kx = 2 * Math.PI * mx / w, kz = 2 * Math.PI * mz / w, k = Math.Sqrt(kx * kx + kz * kz);
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    f.Eta[z * n + x] = (float)(amp0 * Math.Cos(kx * (x + 0.5) * f.Dx + kz * (z + 0.5) * f.Dx));
            double kappa = double.IsInfinity(depth) ? k : k * Math.Tanh(k * depth);
            double period = 2 * Math.PI / Math.Sqrt(G * kappa);
            // uneven frame times; project onto the mode each step and time its zero crossings
            var rng = new Random(3);
            double t = 0, prev = amp0, firstUp = double.NaN, lastUp = double.NaN; int ups = 0;
            double ampEnd = 0, meanMax = 0;
            while (t < 6 * period)
            {
                double dt = 1.0 / 240 + rng.NextDouble() / 120;
                f.Step(dt, 0, 0, default, default);
                t += dt;
                double c = 0, s = 0, mean = 0;
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                    {
                        double ph = kx * (x + 0.5) * f.Dx + kz * (z + 0.5) * f.Dx, h = f.Height[z * n + x];
                        c += h * Math.Cos(ph); s += h * Math.Sin(ph); mean += h;
                    }
                c *= 2.0 / (n * n); s *= 2.0 / (n * n);
                meanMax = Math.Max(meanMax, Math.Abs(mean / (n * n)));
                // standing wave: c(t) = A cos(omega t); upward zero crossing of c
                if (prev < 0 && c >= 0)
                {
                    double tc = t - dt * c / (c - prev);
                    if (double.IsNaN(firstUp)) firstUp = tc;
                    else ups++;
                    lastUp = tc;
                }
                prev = c;
                ampEnd = Math.Sqrt(c * c + s * s);
            }
            double measured = (lastUp - firstUp) / ups;
            double r = k / (Math.PI / f.Dx);
            double expectAmp = amp0 * Math.Exp(-t / f.FilterTime * r * r * r * r);
            string tag = "mode (" + mx + "," + mz + ")" + (double.IsInfinity(depth) ? "" : " depth " + depth + " m") + ", wavelength " + (2 * Math.PI / k).ToString("0.00") + " m";
            Report(tag + " period", Math.Abs(measured / period - 1) < 0.005,
                "measured " + measured.ToString("0.0000") + " s, theory " + period.ToString("0.0000") + " s (" + ((measured / period - 1) * 100).ToString("+0.00;-0.00") + " %)");
            Report(tag + " amplitude after " + t.ToString("0.0") + " s", Math.Abs(ampEnd / expectAmp - 1) < 0.01,
                "kept " + (ampEnd / amp0 * 100).ToString("0.00") + " %, filter predicts " + (expectAmp / amp0 * 100).ToString("0.00") + " %; max |mean height| " + meanMax.ToString("e1") + " m");
        }
    }

    // ------------------------------------------------------------------------------------------------ hulls
    /// <summary>33 sections of a slender hull, bow at (bowX, z), pointing along +x. Area = aMax sin(pi s), half-beam = bMax sqrt(sin(pi s)).</summary>
    static HullSection[] Hull(double bowX, double z, double length, double bMax, double aMax, int count = 33)
    {
        var s = new HullSection[count];
        for (int k = 0; k < count; k++)
        {
            double u = (double)k / (count - 1), sh = Math.Sin(Math.PI * u);
            s[k] = new HullSection { X = bowX - u * length, Z = z, HalfBeam = bMax * Math.Sqrt(Math.Max(sh, 0)), Area = aMax * Math.Max(sh, 0), Spacing = length / (count - 1) };
        }
        return s;
    }
    static double HullVolume(double length, double aMax) => aMax * length * 2 / Math.PI;

    static void Footprint()
    {
        // The rastered footprint must hold the hull's displaced volume, wherever the hull sits on the grid and whichever way it points.
        foreach (int n in new[] { 512, 1024 })
        {
            double w = 120, dx = w / n, len = 4.9, aMax = 0.034, vol = HullVolume(len, aMax);
            double lo = 1e9, hi = -1e9;
            var seg = new WakeFootprintSegment[40];
            for (int trial = 0; trial < 24; trial++)
            {
                double ang = trial * 0.37, off = trial * 0.0431;
                var hull = Hull(0, 0, len, 0.15, aMax);
                for (int k = 0; k < hull.Length; k++)
                {
                    double u = -hull[k].X;
                    hull[k].X = 60 + off + u * Math.Cos(ang); hull[k].Z = 60 + off * 0.7 + u * Math.Sin(ang);
                }
                int c = WakeSpectralReference.BuildHullSegments(hull, dx, 0, 0, seg);
                double sum = 0;
                int x0 = (int)(50 / dx), x1 = (int)(70 / dx);
                for (int z = x0; z < x1; z++)
                    for (int x = x0; x < x1; x++)
                        sum += WakeSpectralReference.FootprintAt(x + 0.5f, z + 0.5f, new ReadOnlySpan<WakeFootprintSegment>(seg, 0, c), default);
                sum *= dx * dx;
                lo = Math.Min(lo, sum / vol); hi = Math.Max(hi, sum / vol);
            }
            Report("footprint volume / hull volume, N = " + n, lo > 0.95 && hi < 1.08,
                "min " + lo.ToString("0.000") + ", max " + hi.ToString("0.000") + " over 24 positions and headings (hull " + vol.ToString("0.000") + " m^3; end caps add a little)");
        }
        var p = WakeSpectralReference.Point(60, 60, 0.0026, 120.0 / 1024, 0, 0);
        double ps = 0;
        for (int z = 480; z < 544; z++) for (int x = 480; x < 544; x++) ps += WakeSpectralReference.FootprintAt(x + 0.5f, z + 0.5f, default, new[] { p });
        ps *= (120.0 / 1024) * (120.0 / 1024);
        Report("point footprint volume", Math.Abs(ps / 0.0026 - 1) < 0.03, (ps / 0.0026).ToString("0.000") + " of the volume asked (cut at 3 sigma)");
        double v = WakeSpectralReference.AppendageVolume(0.22, 0.03, 0.45, 4.63);
        Console.WriteLine("      Hobie rudder at 9 kt: wave-making volume " + v.ToString("0.0000") + " m^3 (a hull: about 0.1 m^3)");
    }

    // ------------------------------------------------------------------------------------------------ static compensation
    static void Static()
    {
        int n = 256; double w = 30, dx = w / n;
        var seg = new WakeFootprintSegment[40];
        var hull = Hull(17.5, 15, 4.9, 0.15, 0.034);
        int c = WakeSpectralReference.BuildHullSegments(hull, dx, 0, 0, seg);
        var segs = new ReadOnlySpan<WakeFootprintSegment>(seg, 0, c);

        var f = new WakeSpectralReference(n, w);
        f.Clear();
        double worst = 0, dMax = 0;
        for (int i = 0; i < 120; i++)
        {
            f.Step(1.0 / 60, 0, 0, segs, default);
            for (int k = 0; k < n * n; k++) { worst = Math.Max(worst, Math.Abs(f.Height[k])); dMax = Math.Max(dMax, f.Draft[k]); }
        }
        Report("hull at rest, started settled", worst < 1e-4 * dMax + 1e-6, "max |height| " + worst.ToString("e2") + " m over 2 s (footprint peak " + dMax.ToString("0.000") + " m): no splash, no dent");

        f = new WakeSpectralReference(n, w) { SettleOnClear = false };
        f.Clear();
        double first = 0, late = 0;
        for (int i = 0; i < 60 * 40; i++)
        {
            f.Step(1.0 / 60, 0, 0, segs, default);
            double m = 0;
            for (int k = 0; k < n * n; k++) m = Math.Max(m, Math.Abs(f.Height[k]));
            if (i == 0) first = m;
            if (i >= 60 * 35) late = Math.Max(late, m);
        }
        Report("hull dropped into flat water", late < 0.03 * dMax,
            "first frame height " + first.ToString("0.000") + " m (the dropped hull's mound), 35-40 s later max " + late.ToString("0.0000") + " m = " + (late / dMax * 100).ToString("0.0") + " % of the draft: the ring leaves and the dent is compensated");
    }

    // ------------------------------------------------------------------------------------------------ steady runs
    sealed class Run
    {
        public WakeSpectralReference F;
        public double BoatX, BoatZ, U;
        public double H(double behind, double side) => F.Sample(F.Height, BoatX - behind, BoatZ + side);
        public double A(double behind, double side) => F.Sample(F.Acc, BoatX - behind, BoatZ + side);
    }

    /// <summary>Tow hulls along +x at U for the given time; the window follows a quarter behind, as the game's does.
    /// hullZ: each hull's offset to the side; bow sits bowAhead in front of the boat point.</summary>
    static Run Tow(int n, double w, double u, double seconds, double dt, double[] hullZ, double length, double bMax, double aMax,
        double bowAhead, bool rudders = false, Action<Run, double> eachStep = null, bool lead = true)
    {
        var f = new WakeSpectralReference(n, w);
        f.Clear();
        double dx = f.Dx;
        var seg = new WakeFootprintSegment[40 * hullZ.Length];
        var pts = new WakeFootprintPoint[hullZ.Length];
        var run = new Run { F = f, U = u, BoatZ = 1000.3 };
        double t = 0, x = 5000.17;
        while (t < seconds)
        {
            t += dt; x += u * dt;
            long ox = (long)Math.Floor((x - w / 4 - w / 2) / dx + 0.5), oz = (long)Math.Floor((run.BoatZ - w / 2) / dx + 0.5);
            int c = 0, np = 0;
            for (int h = 0; h < hullZ.Length; h++)
            {
                var hull = Hull(x + bowAhead, run.BoatZ + hullZ[h], length, bMax, aMax);
                c += WakeSpectralReference.BuildHullSegments(hull, dx, ox, oz, new Span<WakeFootprintSegment>(seg, c, seg.Length - c));
                if (rudders)
                    pts[np++] = WakeSpectralReference.Point(x + bowAhead - length - 0.25, run.BoatZ + hullZ[h],
                        WakeSpectralReference.AppendageVolume(0.22, 0.03, 0.45, u), dx, ox, oz);
            }
            f.Step(dt, ox, oz, new ReadOnlySpan<WakeFootprintSegment>(seg, 0, c), new ReadOnlySpan<WakeFootprintPoint>(pts, 0, np), lead ? u * dt / dx : 0, 0);
            run.BoatX = x;
            eachStep?.Invoke(run, t);
        }
        return run;
    }

    /// <summary>Crest positions (metres behind the boat) of the height along a line at the given side offset.</summary>
    static List<double> Crests(Run r, double from, double to, double side)
    {
        var list = new List<double>();
        double step = r.F.Dx * 0.5;
        double a = r.H(from, side), b = r.H(from + step, side);
        for (double s = from + 2 * step; s < to; s += step)
        {
            double c = r.H(s, side);
            if (b > a && b >= c && b > 0)
            {   // parabola through the three samples
                double den = a - 2 * b + c;
                list.Add(s - step + (den != 0 ? 0.5 * step * (a - c) / den : 0));
            }
            a = b; b = c;
        }
        return list;
    }

    /// <summary>Crests of the transverse waves alone: the height averaged across +/- halfBand of the centreline (which cancels the
    /// short diverging waves the two hulls cross there) and over smooth metres along it.</summary>
    static List<double> TransverseCrests(Run r, double from, double to, double halfBand, double smooth)
    {
        double step = r.F.Dx;
        var raw = new List<double>();
        for (double s = from; s < to; s += step)
        {
            double m = 0; int c = 0;
            for (double y = -halfBand; y <= halfBand; y += step) { m += r.H(s, y); c++; }
            raw.Add(m / c);
        }
        int k = Math.Max(1, (int)(smooth / step / 2));
        var sm = new double[raw.Count];
        for (int i = 0; i < raw.Count; i++)
        {
            double m = 0; int c = 0;
            for (int j = Math.Max(0, i - k); j <= Math.Min(raw.Count - 1, i + k); j++) { m += raw[j]; c++; }
            sm[i] = m / c;
        }
        var list = new List<double>();
        for (int i = k + 1; i < sm.Length - k - 1; i++)
            if (sm[i] > 0 && sm[i] > sm[i - 1] && sm[i] >= sm[i + 1])
            {
                double den = sm[i - 1] - 2 * sm[i] + sm[i + 1];
                list.Add(from + (i + (den != 0 ? 0.5 * (sm[i - 1] - sm[i + 1]) / den : 0)) * step);
            }
        return list;
    }

    /// <summary>Angle (degrees) of the line the largest waves lie on, by least squares over stations behind the boat:
    /// at each station the side offset of the largest |height| within a wavelength fore and aft, looking between 8 and 30 degrees.</summary>
    static double ArmAngle(Run r, double from, double to, double lambda, out double edgeAngle, out double armHeight)
    {
        double dx = r.F.Dx;
        var xs = new List<double>(); var peak = new List<double>(); var edge = new List<double>();
        armHeight = 0;
        for (double s = from; s <= to; s += lambda * 0.25)
        {
            double best = 0, bestY = 0;
            double yLo = s * Math.Tan(8 * Math.PI / 180), yHi = s * Math.Tan(30 * Math.PI / 180);
            var env = new List<(double y, double e)>();
            for (double y = yLo; y <= yHi; y += dx * 0.5)
            {
                double e = 0;
                for (double q = -lambda * 0.5; q <= lambda * 0.5; q += dx * 0.5) e = Math.Max(e, Math.Abs(r.H(s + q, y)));
                env.Add((y, e));
                if (e > best) { best = e; bestY = y; }
            }
            double ey = bestY;
            for (int i = env.Count - 1; i >= 0; i--) if (env[i].e >= 0.5 * best) { ey = env[i].y; break; }
            xs.Add(s); peak.Add(bestY); edge.Add(ey);
            armHeight = Math.Max(armHeight, best);
        }
        edgeAngle = Math.Atan(Slope(xs, edge)) * 180 / Math.PI;
        return Math.Atan(Slope(xs, peak)) * 180 / Math.PI;
    }

    static double Slope(List<double> x, List<double> y)
    {
        double mx = 0, my = 0; int n = x.Count;
        for (int i = 0; i < n; i++) { mx += x[i]; my += y[i]; }
        mx /= n; my /= n;
        double a = 0, b = 0;
        for (int i = 0; i < n; i++) { a += (x[i] - mx) * (y[i] - my); b += (x[i] - mx) * (x[i] - mx); }
        return a / b;
    }

    static double MeanSpacing(List<double> c) => c.Count >= 2 ? (c[c.Count - 1] - c[0]) / (c.Count - 1) : double.NaN;

    static void Kelvin()
    {
        // Classic Kelvin wake: one 5 m hull at 2.5 m/s, length Froude number 0.36. Window 60 m at the 1024 grid's texel.
        double u = 2.5, len = 5, lambda = 2 * Math.PI * u * u / G;
        foreach (double dt in _quick ? new[] { 1.0 / 30 } : new[] { 1.0 / 30, 1.0 / 60 })
        {
            double meanMax = 0;
            var r = Tow(512, 60, u, 34, dt, new[] { 0.0 }, len, 0.15, 0.034, 2.5, false, (run, t) =>
            {
                if (((int)(t / dt)) % 60 != 0) return;
                double m = 0; var h = run.F.Height; for (int i = 0; i < h.Length; i++) m += h[i];
                meanMax = Math.Max(meanMax, Math.Abs(m / h.Length));
            });
            string tag = "Kelvin, U 2.5 m/s, Fr 0.36, dt 1/" + Math.Round(1 / dt);
            var crests = Crests(r, 8, 36, 0);
            double sp = MeanSpacing(crests);
            Report(tag + " transverse wavelength", Math.Abs(sp / lambda - 1) < 0.05,
                "measured " + sp.ToString("0.000") + " m over " + crests.Count + " crests, theory 2 pi U^2 / g = " + lambda.ToString("0.000") + " m (" + ((sp / lambda - 1) * 100).ToString("+0.0;-0.0") + " %)");
            double arm = ArmAngle(r, 10, 34, lambda, out double edge, out double armH);
            Report(tag + " arm angle", Math.Abs(arm - 19.47) < 1.5,
                "largest waves lie along " + arm.ToString("0.0") + " deg (Kelvin 19.5), half-height outer edge " + edge.ToString("0.0") + " deg, arm height " + (armH * 100).ToString("0.0") + " cm");
            Report(tag + " mean height", meanMax < 1e-4, "max |mean| " + meanMax.ToString("e1") + " m");
            Console.WriteLine("      centreline crest height 10-30 m back: " + (MaxAbs(r, 10, 30, 0, 0) * 100).ToString("0.00") + " cm");
        }
    }

    static double MaxAbs(Run r, double from, double to, double sideLo, double sideHi)
    {
        double m = 0, dx = r.F.Dx;
        for (double s = from; s <= to; s += dx * 0.5)
            for (double y = sideLo; y <= sideHi; y += dx * 0.5) m = Math.Max(m, Math.Abs(r.H(s, y)));
        return m;
    }
    static double MaxDown(Run r, double from, double to, double sideLo, double sideHi)
    {
        double m = 0, dx = r.F.Dx;
        for (double s = from; s <= to; s += dx * 0.5)
            for (double y = sideLo; y <= sideHi; y += dx * 0.5) if (r.H(s, y) > 0) m = Math.Max(m, -r.A(s, y));
        return m;
    }

    static void Hobie()
    {
        // The Hobie 16 at 9 kt: two 4.9 m hulls 2.3 m apart, 0.104 m^3 each, rudders behind. Length Froude number 0.67.
        double len = 4.9;
        Func<double, double> lambda0 = v => 2 * Math.PI * v * v / G;
        var cases = _quick ? new[] { (512, 120.0, 9.0) } : new[] { (1024, 120.0, 9.0), (512, 120.0, 9.0), (1024, 120.0, 5.0), (1024, 120.0, 16.0) };
        if (_nine) cases = new[] { (1024, 120.0, 9.0) };
        foreach (var (n, w, kt) in cases)
        {
            double u = kt * 0.5144, lam = lambda0(u);
            double seconds = Math.Min(2 * 80 / u, 40);
            double slope = 0;
            var r = Tow(n, w, u, seconds, 1.0 / 30, new[] { -1.15, 1.15 }, len, 0.15, 0.034, 2.45, true);
            {   // steepest surface in the far wake (what the water's normals will see)
                double d = r.F.Dx;
                for (double s = 10; s <= 40; s += d) for (double y = -15; y <= 15; y += d)
                    slope = Math.Max(slope, Math.Max(Math.Abs(r.H(s + d, y) - r.H(s - d, y)), Math.Abs(r.H(s, y + d) - r.H(s, y - d))) / (2 * d));
            }
            string tag = "Hobie " + kt + " kt, N " + n;
            Console.WriteLine("      " + tag + ": Fr " + (u / Math.Sqrt(G * len)).ToString("0.00") + ", lambda0 " + lam.ToString("0.0") + " m, texel " + (w / n * 100).ToString("0.0") + " cm");
            var crests = TransverseCrests(r, 8, Math.Min(72, 0.5 * u * seconds - 4), 2.5, Math.Min(lam / 5, 2.5));
            double sp = MeanSpacing(crests);
            if (crests.Count >= 3 && lam < 25)
                Report(tag + " transverse wavelength", Math.Abs(sp / lam - 1) < 0.05, "measured " + sp.ToString("0.00") + " m over " + crests.Count + " crests, theory " + lam.ToString("0.00") + " m");
            else Console.WriteLine("      transverse crests in the window: " + crests.Count + " (too few to time)");
            double arm = ArmAngle(r, 12, 60, Math.Min(lam, 8), out double edge, out double armH);
            Console.WriteLine("      arm of largest waves " + arm.ToString("0.0") + " deg, outer half-height edge " + edge.ToString("0.0") + " deg, arm height " + (armH * 100).ToString("0.0") + " cm");
            Console.WriteLine("      height: beside the hulls (within 1 m) " + (MaxAbs(r, -2.45, 2.45, -2.2, 2.2) * 100).ToString("0.0") + " cm, 0-3 m behind the sterns " +
                (MaxAbs(r, 2.45, 5.45, -2.2, 2.2) * 100).ToString("0.0") + " cm, 10-40 m back " + (MaxAbs(r, 10, 40, -15, 15) * 100).ToString("0.0") + " cm");
            double aHull = MaxDown(r, -2.45, 2.45, -2.2, 2.2), aStern = MaxDown(r, 2.45, 5.45, -2.2, 2.2), aFar = MaxDown(r, 10, 40, -15, 15);
            Console.WriteLine("      crest downward acceleration / g: beside the hulls " + (aHull / G).ToString("0.00") + ", 0-3 m behind the sterns " + (aStern / G).ToString("0.00") +
                ", 10-40 m back " + (aFar / G).ToString("0.00") + "   (breaking starts at " + WakeWhiteWater.BreakOnset + ")");
            // breaking area and power
            double area = 0, power = 0, dx = r.F.Dx;
            for (int i = 0; i < r.F.Height.Length; i++)
            {
                double b = WakeWhiteWater.Breaking(r.F.Height[i], r.F.Acc[i]);
                if (b > 0) { area += b * dx * dx; power += WakeWhiteWater.BreakingPower(r.F.Height[i], r.F.Acc[i], WakeWhiteWater.MaxOmega(dx)) * dx * dx; }
            }
            Console.WriteLine("      steepest slope 10-40 m back: " + slope.ToString("0.00"));
            Console.WriteLine("      breaking: " + area.ToString("0.00") + " m^2 of surface, " + power.ToString("0") + " W by the breaking law");
            // wave resistance from the energy the hulls feed the field: compare the far wake's energy per metre of track
            double e = 0; int cnt = 0;
            for (double s = 20; s < 20 + lam && s < 70; s += dx)
            {
                for (double y = -30; y <= 30; y += dx) { double h = r.H(s, y); e += h * h * dx; }
                cnt++;
            }
            e = e / Math.Max(cnt, 1) * 1000 * G;   // potential + kinetic = rho g <h^2> per area, integrated across: J per metre of track
            Console.WriteLine("      wake energy 20 m back: " + e.ToString("0") + " J per metre of track = wave drag about " + e.ToString("0") + " N (both hulls)");
            Report(tag + " finite and under 0.6 m", MaxAbs(r, -3, 60, -20, 20) < 0.6, "max |height| " + (MaxAbs(r, -3, 60, -20, 20) * 100).ToString("0.0") + " cm");
        }
    }

    // ------------------------------------------------------------------------------------------------ 120 s bounded
    static void Bounded()
    {
        double early = 0, late = 0, all = 0; bool finite = true;
        var rng = new Random(11);
        // uneven frames from 1/144 to 1/20 s
        var f = new WakeSpectralReference(256, 30);
        f.Clear();
        var seg = new WakeFootprintSegment[80];
        double t = 0, x = 300.1, u = 4.63;
        while (t < 120)
        {
            double dt = 1.0 / 144 + rng.NextDouble() * (1.0 / 20 - 1.0 / 144);
            t += dt; x += u * dt;
            long ox = (long)Math.Floor((x - 7.5 - 15) / f.Dx + 0.5), oz = (long)Math.Floor((100.0 - 15) / f.Dx + 0.5);
            int c = WakeSpectralReference.BuildHullSegments(Hull(x + 2.45, 100 - 1.15, 4.9, 0.15, 0.034), f.Dx, ox, oz, seg);
            c += WakeSpectralReference.BuildHullSegments(Hull(x + 2.45, 100 + 1.15, 4.9, 0.15, 0.034), f.Dx, ox, oz, new Span<WakeFootprintSegment>(seg, c, seg.Length - c));
            f.Step(dt, ox, oz, new ReadOnlySpan<WakeFootprintSegment>(seg, 0, c), default);
            double m = 0;
            for (int i = 0; i < f.Height.Length; i += 3) { float h = f.Height[i]; if (float.IsNaN(h) || float.IsInfinity(h)) finite = false; m = Math.Max(m, Math.Abs(h)); }
            all = Math.Max(all, m);
            if (t > 20 && t < 40) early = Math.Max(early, m);
            if (t > 100) late = Math.Max(late, m);
        }
        Report("120 s at 9 kt, frame times 1/144 to 1/20 s, 30 m window", finite && all < 0.6 && late < early * 1.15,
            "max |height| " + (all * 100).ToString("0.0") + " cm; 20-40 s " + (early * 100).ToString("0.0") + " cm, 100-120 s " + (late * 100).ToString("0.0") + " cm (no growth)");
    }

    // ------------------------------------------------------------------------------------------------ what holding the footprint for a frame costs
    static void Hold()
    {
        // The same wake at 120 and 20 frames a second: the far wake should not depend on the frame rate.
        double u = 4.63;
        double[] result = new double[2]; double scale = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            bool lead = pass == 0;
            var a = Tow(256, 30, u, 12, 1.0 / 120, new[] { 0.0 }, 4.9, 0.15, 0.034, 2.45, false, null, lead);
            var b = Tow(256, 30, u, 12, 1.0 / 20, new[] { 0.0 }, 4.9, 0.15, 0.034, 2.45, false, null, lead);
            double diff = 0;
            for (double s = 4; s < 14; s += a.F.Dx)
                for (double y = -5; y <= 5; y += a.F.Dx)
                {
                    double ha = a.H(s, y), hb = b.H(s, y);
                    diff = Math.Max(diff, Math.Abs(ha - hb)); scale = Math.Max(scale, Math.Abs(ha));
                }
            result[pass] = diff;
        }
        Report("frame rate independence (120 Hz vs 20 Hz at 9 kt), forced at the mid-frame place", result[0] / scale < 0.03,
            "max difference " + (result[0] * 100).ToString("0.00") + " cm on a wake of " + (scale * 100).ToString("0.00") + " cm (" + (result[0] / scale * 100).ToString("0.0") + " %)");
        Console.WriteLine("      forced at the end-of-frame place instead: " + (result[1] * 100).ToString("0.00") + " cm (" + (result[1] / scale * 100).ToString("0.0") + " %)");
        // near the hull the published height must not show a dent or bump from the two places differing
        var near = Tow(256, 30, u, 6, 1.0 / 20, new[] { 0.0 }, 4.9, 0.15, 0.034, 2.45);
        var fine = Tow(256, 30, u, 6, 1.0 / 120, new[] { 0.0 }, 4.9, 0.15, 0.034, 2.45);
        double nd = 0;
        for (double s = -3; s < 3; s += near.F.Dx)
            for (double y = -1; y <= 1; y += near.F.Dx) nd = Math.Max(nd, Math.Abs(near.H(s, y) - fine.H(s, y)));
        Console.WriteLine("      height round the hull, 20 Hz against 120 Hz: differs by at most " + (nd * 100).ToString("0.00") + " cm");
    }

    // ------------------------------------------------------------------------------------------------ white-water numbers
    static void Laws()
    {
        double u = 4.63;
        double fn = u / Math.Sqrt(G * 0.45);
        double p = WakeWhiteWater.BladePower(u, 0.03, 0.45), yw = WakeWhiteWater.SprayHalfWidth(u);
        double e = WakeWhiteWater.EnergyPerArea(p, u, yw);
        Console.WriteLine("      rudder, 9 kt: depth Froude " + fn.ToString("0.00") + ", ventilation " + WakeWhiteWater.Ventilation(u, 0.45).ToString("0.00") +
            ", power " + p.ToString("0") + " W, spray half-width " + yw.ToString("0.00") + " m, " + e.ToString("0") + " J/m^2 -> foam " + (e * WakeWhiteWater.FoamPerJoule).ToString("0.00"));
        Report("rudder spray half-width at 9 kt", Math.Abs(yw - 0.209) < 0.01, yw.ToString("0.000") + " m (hand value 0.209)");
        double tp = WakeWhiteWater.TransomPower(u, 0.08, 0.15), te = WakeWhiteWater.EnergyPerArea(tp, u, 0.15);
        Console.WriteLine("      transom (half-beam 0.08, draft 0.15), 9 kt: Froude " + (u / Math.Sqrt(G * 0.15)).ToString("0.0") + ", dry " + WakeWhiteWater.TransomDry(u, 0.15).ToString("0.00") +
            ", power " + tp.ToString("0") + " W, " + te.ToString("0") + " J/m^2 -> foam " + (te * WakeWhiteWater.FoamPerJoule).ToString("0.00"));
        foreach (double kt in new[] { 3.0, 6, 9, 13, 16 })
        {
            double v = kt * 0.5144;
            Console.WriteLine("      " + kt + " kt: rudder vent " + WakeWhiteWater.Ventilation(v, 0.45).ToString("0.00") + ", power " + WakeWhiteWater.BladePower(v, 0.03, 0.45).ToString("0") +
                " W, band +/-" + WakeWhiteWater.SprayHalfWidth(v).ToString("0.00") + " m, foam " +
                (WakeWhiteWater.EnergyPerArea(WakeWhiteWater.BladePower(v, 0.03, 0.45), v, Math.Max(WakeWhiteWater.SprayHalfWidth(v), 0.06)) * WakeWhiteWater.FoamPerJoule).ToString("0.00") +
                "; transom dry " + WakeWhiteWater.TransomDry(v, 0.15).ToString("0.00") + ", foam " +
                (WakeWhiteWater.EnergyPerArea(WakeWhiteWater.TransomPower(v, 0.08, 0.15), v, 0.15) * WakeWhiteWater.FoamPerJoule * WakeWhiteWater.TransomDry(v, 0.15)).ToString("0.00"));
        }
        // a 10 cm wave of steepness 0.4
        double k = 4, amp = 0.1, acc = -G * k * amp;
        Console.WriteLine("      breaking wave, 10 cm high, steepness 0.4: " + WakeWhiteWater.BreakingPower(amp, acc).ToString("0.0") + " W/m^2 at the crest");
        foreach (var (n, fps) in new[] { (1024, 60.0), (1024, 30.0), (512, 60.0), (512, 30.0) })
        {
            double dx = 120.0 / n, raw = WakeWhiteWater.SpreadDiffusivity / fps / (dx * dx);
            Console.WriteLine("      diffusion number at full agitation, N " + n + ", " + fps + " fps: " + raw.ToString("0.000") + (raw > WakeWhiteWater.MaxDiffusionNumber ? " -> clamped to " + WakeWhiteWater.MaxDiffusionNumber : " (stable, limit 0.25)"));
        }
        Report("diffusion number never above the stable limit", WakeWhiteWater.DiffusionNumber(1, 1.0 / 20, 120.0 / 1024) <= 0.2 + 1e-12, "clamp holds at 20 fps on the 1024 grid");
        // trail spreading: sigma^2 = sigma0^2 + 2 K0 tauA (1 - exp(-t / tauA))
        double k0 = WakeWhiteWater.SpreadDiffusivity, ta = WakeWhiteWater.AgitationLife;
        foreach (double back in new[] { 5.0, 15, 30 })
        {
            double t = back / u, sig = Math.Sqrt(0.15 * 0.15 + 2 * k0 * ta * (1 - Math.Exp(-t / ta)));
            Console.WriteLine("      trail " + back + " m back at 9 kt (" + t.ToString("0.0") + " s): visible half-width about " + (2 * sig).ToString("0.00") + " m (hulls are 1.15 m off the centreline), foam left " +
                (Math.Exp(-t / WakeWhiteWater.FoamLife) * 100).ToString("0") + " %, bubbles " + (Math.Exp(-t / WakeWhiteWater.BubbleLife) * 100).ToString("0") + " %");
        }
    }
}

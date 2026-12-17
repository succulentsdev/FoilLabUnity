// WakeSpectralReferenceTests.cs — the spectral wake's CPU reference (the specification of FoilLabWakeSpectral.compute):
// the FFT against a naive DFT, dispersion, the hull footprint's volume, static compensation, the Kelvin wake's wavelength
// and arm angle, and the white-water laws' hand-checked numbers. The larger runs (1024 grid, Hobie at 5 / 9 / 16 kt, 120 s)
// are in Tools/OfflineCheck/WakeMathCheck.cs.
using System;
using System.Collections.Generic;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class WakeSpectralReferenceTests
    {
        const double G = 9.81;

        static HullSection[] Hull(double bowX, double z, double length = 4.9, double bMax = 0.15, double aMax = 0.034, int count = 33)
        {
            var s = new HullSection[count];
            for (int k = 0; k < count; k++)
            {
                double u = (double)k / (count - 1), sh = Math.Max(Math.Sin(Math.PI * u), 0);
                s[k] = new HullSection { X = bowX - u * length, Z = z, HalfBeam = bMax * Math.Sqrt(sh), Area = aMax * sh, Spacing = length / (count - 1) };
            }
            return s;
        }

        [Test]
        public void FftMatchesNaiveDft()
        {
            int n = 16;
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
                                double ang = -2 * Math.PI * (kx * x + ky * y) / n, c = Math.Cos(ang), s = Math.Sin(ang);
                                double vr = input[(y * n + x) * 4 + ch * 2], vi = input[(y * n + x) * 4 + ch * 2 + 1];
                                re += vr * c - vi * s; im += vr * s + vi * c;
                            }
                        int o = (ky * n + kx) * 4 + ch * 2;
                        worst = Math.Max(worst, Math.Max(Math.Abs(f[o] - re), Math.Abs(f[o + 1] - im)));
                        scale = Math.Max(scale, Math.Sqrt(re * re + im * im));
                    }
            Assert.Less(worst / scale, 1e-4);
            // and back
            var g = WakeSpectralReference.Fft(f, ReferenceEquals(f, a) ? b : a, n, true);
            for (int i = 0; i < input.Length; i++) Assert.AreEqual(input[i], g[i] / (n * n), 1e-5);
        }

        [TestCase(3, 0, double.PositiveInfinity)]
        [TestCase(5, 7, double.PositiveInfinity)]
        [TestCase(3, 0, 0.5)]
        public void ModeOscillatesAtItsOwnFrequency(int mx, int mz, double depth)
        {
            int n = 64; double w = 15;
            const double A = 0.005;   // steepness under 0.02: far from breaking, so only the filter takes anything
            var f = new WakeSpectralReference(n, w) { SpongeShare = 0, SpongeRate = 0, Depth = depth, SettleOnClear = false };
            f.Clear();
            double kx = 2 * Math.PI * mx / w, kz = 2 * Math.PI * mz / w, k = Math.Sqrt(kx * kx + kz * kz);
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    f.Eta[z * n + x] = (float)(A * Math.Cos(kx * (x + 0.5) * f.Dx + kz * (z + 0.5) * f.Dx));
            double kappa = double.IsInfinity(depth) ? k : k * Math.Tanh(k * depth);
            double omega = Math.Sqrt(G * kappa);
            var rng = new Random(3);
            double t = 0;
            for (int step = 0; step < 200; step++)
            {
                double dt = 1.0 / 240 + rng.NextDouble() / 30;   // uneven frames, up to 1/27 s
                f.Step(dt, 0, 0, default, default);
                t += dt;
            }
            // a standing wave: eta = A cos(omega t) cos(k.x), w = -A omega sin(omega t) cos(k.x), a = -omega^2 eta
            double c = 0, cw = 0, ca = 0, mean = 0;
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    double ph = Math.Cos(kx * (x + 0.5) * f.Dx + kz * (z + 0.5) * f.Dx);
                    c += f.Height[z * n + x] * ph; cw += f.Vel[z * n + x] * ph; ca += f.Acc[z * n + x] * ph; mean += f.Height[z * n + x];
                }
            double norm = 2.0 / (n * n);
            c *= norm; cw *= norm; ca *= norm;
            double r = k / (Math.PI / f.Dx), keep = Math.Exp(-t / f.FilterTime * r * r * r * r);
            Assert.AreEqual(A * keep * Math.Cos(omega * t), c, 2e-3 * A, "height");
            Assert.AreEqual(-A * keep * omega * Math.Sin(omega * t), cw, 2e-2 * A, "vertical velocity");
            Assert.AreEqual(-omega * omega * c, ca, 0.2 * A, "vertical acceleration");
            Assert.AreEqual(0, mean / (n * n), 1e-6, "mean height");
        }

        [Test]
        public void SteepWaveIsWornDownGentleWaveIsNot()
        {
            // 0.94 m wave, 9 cm high: steepness 0.6, breaking. The same wave 1 cm high must keep its height.
            int n = 64; double w = 7.5;
            double[] kept = new double[2];
            for (int pass = 0; pass < 2; pass++)
            {
                double amp = pass == 0 ? 0.09 : 0.01, k = 2 * Math.PI * 8 / w;
                var f = new WakeSpectralReference(n, w) { SpongeShare = 0, SpongeRate = 0, SettleOnClear = false };
                f.Clear();
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++) f.Eta[z * n + x] = (float)(amp * Math.Cos(k * (x + 0.5) * f.Dx));
                double start = 0, peak = 0;
                for (int j = 0; j < n * n; j++) start = Math.Max(start, Math.Abs(f.Eta[j]));   // texel centres miss the crest by a little
                for (int i = 0; i < 240; i++)
                {
                    f.Step(1.0 / 60, 0, 0, default, default);
                    if (i >= 180) for (int j = 0; j < n * n; j++) peak = Math.Max(peak, Math.Abs(f.Height[j]));
                }
                kept[pass] = peak / start;
            }
            Assert.Less(kept[0], 0.85, "the breaking wave lost height in 4 s (it settles near the onset steepness, about 0.47 of 0.6)");
            Assert.Greater(kept[0], 0.3, "but was not wiped out: the loss is a rate");
            Assert.Greater(kept[1], 0.95, "the gentle wave kept its height");
        }

        [Test]
        public void FootprintHoldsTheHullsVolumeAtAnyPlaceAndHeading()
        {
            double dx = 120.0 / 1024, len = 4.9, aMax = 0.034, vol = aMax * len * 2 / Math.PI;
            var seg = new WakeFootprintSegment[40];
            for (int trial = 0; trial < 8; trial++)
            {
                double ang = trial * 0.81, off = trial * 0.0431;
                var hull = Hull(0, 0);
                for (int k = 0; k < hull.Length; k++)
                {
                    double u = -hull[k].X;
                    hull[k].X = 10 + off + u * Math.Cos(ang); hull[k].Z = 10 + off * 0.7 + u * Math.Sin(ang);
                }
                int c = WakeSpectralReference.BuildHullSegments(hull, dx, 0, 0, seg);
                double sum = 0;
                int n = (int)(20 / dx);
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                        sum += WakeSpectralReference.FootprintAt(x + 0.5f, z + 0.5f, new ReadOnlySpan<WakeFootprintSegment>(seg, 0, c), default);
                Assert.AreEqual(1.0, sum * dx * dx / vol, 0.03, "trial " + trial);
            }
        }

        [Test]
        public void HullClearOfTheWaterHasNoFootprint()
        {
            var hull = Hull(0, 0);
            for (int k = 0; k < hull.Length; k++) hull[k].Area = 0;
            Assert.Zero(WakeSpectralReference.BuildHullSegments(hull, 0.117, 0, 0, new WakeFootprintSegment[40]));
        }

        [Test]
        public void HullAtRestLeavesTheHeightFlat()
        {
            int n = 128; double w = 15, dx = w / n;
            var seg = new WakeFootprintSegment[40];
            int c = WakeSpectralReference.BuildHullSegments(Hull(10, 7.5), dx, 0, 0, seg);
            var f = new WakeSpectralReference(n, w);
            f.Clear();
            double worst = 0, draft = 0;
            for (int i = 0; i < 60; i++)
            {
                f.Step(1.0 / 60, 0, 0, new ReadOnlySpan<WakeFootprintSegment>(seg, 0, c), default);
                for (int k = 0; k < n * n; k++) { worst = Math.Max(worst, Math.Abs(f.Height[k])); draft = Math.Max(draft, f.Draft[k]); }
            }
            Assert.Greater(draft, 0.1);
            Assert.Less(worst, 1e-5, "the compensated height shows neither the hull's dent nor a splash");
        }

        sealed class Tow
        {
            public WakeSpectralReference F; public double X, Z;
            public double H(double behind, double side) => F.Sample(F.Height, X - behind, Z + side);
        }

        static Tow Run(int n, double w, double u, double seconds, double dt, bool lead = true)
        {
            var f = new WakeSpectralReference(n, w);
            f.Clear();
            var seg = new WakeFootprintSegment[40];
            var r = new Tow { F = f, Z = 1000.3, X = 5000.17 };
            for (double t = 0; t < seconds; t += dt)
            {
                r.X += u * dt;
                long ox = (long)Math.Floor((r.X - w / 4 - w / 2) / f.Dx + 0.5), oz = (long)Math.Floor((r.Z - w / 2) / f.Dx + 0.5);
                int c = WakeSpectralReference.BuildHullSegments(Hull(r.X + 2.45, r.Z), f.Dx, ox, oz, seg);
                f.Step(dt, ox, oz, new ReadOnlySpan<WakeFootprintSegment>(seg, 0, c), default, lead ? u * dt / f.Dx : 0, 0);
            }
            return r;
        }

        [Test]
        public void MovingHullMakesAKelvinWake()
        {
            // 4.9 m hull at 2.5 m/s (length Froude number 0.36): transverse waves 2 pi U^2 / g = 4.0 m long, arms at 19.5 degrees.
            // 60 m window at the 512 grid's texel, 15 frames a second (the step is exact for any frame time).
            double u = 2.5, lambda = 2 * Math.PI * u * u / G;
            var r = Run(256, 60, u, 34, 1.0 / 15);
            // transverse wavelength from crests on the centreline
            var crests = new List<double>();
            double step = r.F.Dx * 0.5, a = r.H(8, 0), b = r.H(8 + step, 0);
            for (double s = 8 + 2 * step; s < 36; s += step)
            {
                double c = r.H(s, 0);
                if (b > a && b >= c && b > 0) { double den = a - 2 * b + c; crests.Add(s - step + (den != 0 ? 0.5 * step * (a - c) / den : 0)); }
                a = b; b = c;
            }
            Assert.GreaterOrEqual(crests.Count, 4);
            Assert.AreEqual(lambda, (crests[crests.Count - 1] - crests[0]) / (crests.Count - 1), 0.05 * lambda, "transverse wavelength");
            // arm angle: the side offset of the largest waves grows as tan(19.47 deg) with distance back
            double sx = 0, sy = 0, sxx = 0, sxy = 0; int cnt = 0;
            for (double s = 10; s <= 34; s += lambda * 0.25)
            {
                double best = 0, bestY = 0;
                for (double y = s * Math.Tan(8 * Math.PI / 180); y <= s * Math.Tan(30 * Math.PI / 180); y += step)
                {
                    double e = 0;
                    for (double q = -lambda * 0.5; q <= lambda * 0.5; q += step) e = Math.Max(e, Math.Abs(r.H(s + q, y)));
                    if (e > best) { best = e; bestY = y; }
                }
                sx += s; sy += bestY; sxx += s * s; sxy += s * bestY; cnt++;
            }
            double slope = (cnt * sxy - sx * sy) / (cnt * sxx - sx * sx);
            Assert.AreEqual(19.47, Math.Atan(slope) * 180 / Math.PI, 1.5, "arm angle");
            // nothing ahead of the boat
            Assert.Less(Math.Abs(r.H(-8, 0)), 1e-3);
        }

        [Test]
        public void WakeDoesNotDependOnTheFrameRate()
        {
            var fine = Run(128, 15, 4.63, 5, 1.0 / 120);
            var coarse = Run(128, 15, 4.63, 5, 1.0 / 20);
            double diff = 0, scale = 0;
            for (double s = 3.5; s < 7; s += fine.F.Dx)
                for (double y = -3; y <= 3; y += fine.F.Dx)
                {
                    diff = Math.Max(diff, Math.Abs(fine.H(s, y) - coarse.H(s, y)));
                    scale = Math.Max(scale, Math.Abs(fine.H(s, y)));
                }
            Assert.Greater(scale, 0.01);
            Assert.Less(diff / scale, 0.05);
        }

        [Test]
        public void WhiteWaterLawsMatchTheirHandValues()
        {
            double u = 9 * 0.5144;
            // rudder: depth Froude number 4.63 / sqrt(9.81 * 0.45) = 2.2
            Assert.AreEqual(0.209, WakeWhiteWater.SprayHalfWidth(u), 0.005);
            Assert.AreEqual(0, WakeWhiteWater.Ventilation(1.5, 0.45), 1e-9, "a slow blade does not ventilate");
            Assert.AreEqual(1, WakeWhiteWater.Ventilation(8, 0.45), 1e-9);
            Assert.AreEqual(0.5 * 1000 * 0.5 * 0.03 * 0.45 * u * u * u * WakeWhiteWater.Ventilation(u, 0.45), WakeWhiteWater.BladePower(u, 0.03, 0.45), 1e-6);
            Assert.Zero(WakeWhiteWater.BladePower(u, 0.03, 0));
            // transom: 1/2 rho g T^2 (2b) (2/3) U
            Assert.AreEqual(0.5 * 1000 * G * 0.15 * 0.15 * 0.16 * (2.0 / 3.0) * u, WakeWhiteWater.TransomPower(u, 0.08, 0.15), 1e-6);
            Assert.AreEqual(1, WakeWhiteWater.TransomDry(u, 0.15), 1e-9);
            Assert.AreEqual(0, WakeWhiteWater.TransomDry(1.5, 0.15), 1e-9);
            // breaking: nothing below 0.3 g, nothing in a trough, full by 0.5 g
            Assert.Zero(WakeWhiteWater.Breaking(0.1, -0.29 * G));
            Assert.Zero(WakeWhiteWater.Breaking(-0.1, -0.6 * G));
            Assert.AreEqual(1, WakeWhiteWater.Breaking(0.1, -0.5 * G), 1e-9);
            Assert.Greater(WakeWhiteWater.BreakingPower(0.1, -0.4 * G), 0);
            // a breaking crest loses 75 % of its energy a period: amplitude keeps exp(-0.375) over one period at full strength
            double om = Math.Sqrt(0.5 * G / 0.1);
            Assert.AreEqual(Math.Exp(-0.5 * WakeWhiteWater.BreakingLossPerPeriod), WakeWhiteWater.BreakingKeep(0.1, -0.5 * G, 2 * Math.PI / om, 100), 1e-9);
            Assert.AreEqual(1, WakeWhiteWater.BreakingKeep(0.1, -0.2 * G, 1, 100), 1e-12, "no loss below the onset");
            Assert.AreEqual(WakeWhiteWater.MaxOmega(0.117), WakeWhiteWater.LocalOmega(1e-4, -5, WakeWhiteWater.MaxOmega(0.117)), 1e-9, "capped at what the grid carries");
            // spreading stays stable on every grid and frame rate
            foreach (int n in new[] { 512, 1024 })
                foreach (double fps in new[] { 20.0, 30, 60, 144 })
                    Assert.LessOrEqual(WakeWhiteWater.DiffusionNumber(1, 1 / fps, 120.0 / n), 0.2 + 1e-12);
            // a blob trail: a point on the centreline collects the centre gain x (16/15) half-length / (U dt) as the blobs pass,
            // and the mean across the band is P / (U x 2 half-width)
            double p = 300, dt = 1.0 / 60, hl = 0.3, hw = 0.21;
            double centreLine = WakeWhiteWater.BlobCentreEnergy(p, dt, hl, hw) * (16.0 / 15.0) * hl / (u * dt);
            Assert.AreEqual(WakeWhiteWater.EnergyPerArea(p, u, hw), centreLine * (16.0 / 15.0) / 2, 1e-6);
            // a rudder's wave-making volume is tiny next to a hull's
            Assert.Less(WakeSpectralReference.AppendageVolume(0.22, 0.03, 0.45, u), 0.004);
        }
    }
}

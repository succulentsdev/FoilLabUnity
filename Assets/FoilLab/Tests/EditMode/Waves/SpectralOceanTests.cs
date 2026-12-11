// SpectralOceanTests.cs — the FFT ocean's core (Phase 1, pure C#): the transform against a direct DFT, Hs against the growth
// law and swell targets for every regime at 10 / 20 / 30 kt, the inverse map, async = sync bit for bit, zero allocation,
// vertical velocity = ∂η/∂t, the detail cascade leaving the ridden surface alone, and WaveModel's switch.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class SpectralOceanTests
    {
        static readonly SeaRegime[] Regimes = { SeaRegime.Lake, SeaRegime.Bay, SeaRegime.Ocean };

        static SeaConditions Cond(SeaRegime r, double kt) => new SeaConditions
        {
            WindMs = kt * SimMath.KT, FetchM = r == SeaRegime.Ocean ? 300000 : r == SeaRegime.Bay ? 15000 : 8000,
            DepthM = r == SeaRegime.Ocean ? 200 : r == SeaRegime.Bay ? 20 : 30,
        };

        static SpectralOcean Make(SeaRegime r, double kt, bool sync = true)
        {
            var o = new SpectralOcean(SeaStateParams.For(r), sync);
            o.Rebuild(Cond(r, kt), -Math.PI / 2);
            return o;
        }

        [Test]
        public void Fft_MatchesADirectInverseDft()
        {
            const int n = 8;
            var rnd = new Random(3);
            var re = new float[n * n]; var im = new float[n * n];
            for (int i = 0; i < n * n; i++) { re[i] = (float)(rnd.NextDouble() - 0.5); im[i] = (float)(rnd.NextDouble() - 0.5); }
            var r0 = (float[])re.Clone(); var i0 = (float[])im.Clone();
            new Fft2D(n).Inverse(re, im);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    double sr = 0, si = 0;
                    for (int v = 0; v < n; v++)
                        for (int u = 0; u < n; u++)
                        {
                            double a = 2 * Math.PI * (u * x + v * y) / n, c = Math.Cos(a), s = Math.Sin(a);
                            sr += r0[v * n + u] * c - i0[v * n + u] * s; si += r0[v * n + u] * s + i0[v * n + u] * c;
                        }
                    Assert.That(re[y * n + x], Is.EqualTo(sr).Within(1e-4)); Assert.That(im[y * n + x], Is.EqualTo(si).Within(1e-4));
                }
        }

        /// <summary>The spectrum's Hs is the targets' (growth law ⊕ swell), and the synthesized surface has it: 4σ of the height
        /// over random points and times within 8 % (sampling noise only: the field's variance is the target exactly), for every regime and wind.</summary>
        [Test]
        public void Hs_FollowsTheTargets_AndTheSurfaceHasIt()
        {
            foreach (var r in Regimes)
            foreach (double kt in new[] { 10.0, 20, 30 })
            {
                var p = SeaStateParams.For(r);
                var o = Make(r, kt);
                var c = Cond(r, kt);
                double hw = SeaSpectrum.WindSeaHs(c.WindMs, c.FetchM), hs = p.SwellSlots > 0 ? p.SwellHs : 0;
                double target = Math.Sqrt(hw * hw + hs * hs);
                Assert.That(o.HsTotal, Is.EqualTo(target).Within(0.03 * target), $"{r} {kt} kt spectrum Hs");
                var rnd = new Random(11);
                double s2 = 0, mean = 0; int cnt = 0;
                double l0 = o.Cascades[0].L;
                for (int k = 0; k < 12; k++)
                {
                    double t = 5 + k * 7.3;
                    for (int i = 0; i < 400; i++)
                    {
                        o.Displace(rnd.NextDouble() * l0, rnd.NextDouble() * l0, t, out _, out double y, out _);
                        s2 += y * y; mean += y; cnt++;
                    }
                }
                mean /= cnt;
                double hsGrid = 4 * Math.Sqrt(s2 / cnt - mean * mean);
                TestContext.WriteLine($"{r,-6}{kt,3} kt  target Hs {target:F2} m  spectrum {o.HsTotal:F2} m  surface {hsGrid:F2} m  chop {o.Spectrum.Chop:F2}");
                Assert.That(hsGrid, Is.EqualTo(target).Within(0.08 * target), $"{r} {kt} kt surface Hs");
                o.Dispose();
            }
        }

        [Test]
        public void RiddenPoint_InvertsTheDisplacement()
        {
            foreach (var r in Regimes)
            {
                var o = Make(r, 22);
                for (int i = 0; i < 200; i++)
                {
                    double x = 3 + 5.7 * i, z = -200 + 3.1 * i, t = 10 + i * 0.05;
                    o.Sample(x, z, t, out var s);
                    o.Displace(s.SourceX, s.SourceZ, t, out double ox, out double oy, out double oz);
                    Assert.That(s.SourceX + ox, Is.EqualTo(x).Within(1e-3), $"{r} x");
                    Assert.That(s.SourceZ + oz, Is.EqualTo(z).Within(1e-3), $"{r} z");
                    Assert.That(s.Height, Is.EqualTo(oy).Within(1e-9));
                    Assert.That(o.HeightAt(x, z, t), Is.EqualTo(s.Height).Within(1e-12));
                    Assert.That(s.Normal.y, Is.GreaterThan(0.3));
                }
                o.Dispose();
            }
        }

        /// <summary>The background thread changes nothing: the same query stream, with a wind change in the middle, gives the
        /// same numbers bit for bit as the synchronous ocean.</summary>
        [Test]
        public void AsyncWorker_IsBitIdenticalToSynchronous()
        {
            var a = Make(SeaRegime.Bay, 16, sync: true);
            var b = Make(SeaRegime.Bay, 16, sync: false);
            for (int i = 0; i < 600; i++)
            {
                double t = 2 + i / 120.0, x = 10 + 0.3 * i, z = -5 + 0.2 * i;
                if (i == 200) { a.Rebuild(Cond(SeaRegime.Bay, 22), -Math.PI / 2 + 0.3); b.Rebuild(Cond(SeaRegime.Bay, 22), -Math.PI / 2 + 0.3); }
                a.Sample(x, z, t, out var sa); b.Sample(x, z, t, out var sb);
                Assert.That(sb.Height, Is.EqualTo(sa.Height), $"height at step {i}");
                Assert.That(sb.OrbitalVelocity.x, Is.EqualTo(sa.OrbitalVelocity.x), $"velocity at step {i}");
            }
            Assert.That(b.HsTotal, Is.EqualTo(a.HsTotal));
            a.Dispose(); b.Dispose();
        }

        [Test]
        public void Queries_GridSteps_AndRebuilds_AllocateNothing([Values(true, false)] bool sync)
        {
            var o = Make(SeaRegime.Ocean, 18, sync);
            // warm-up: first waits, first rebuild, every code path once (the runtime's one-time thread-wait setup allocates)
            for (int i = 0; i < 240; i++)
            {
                if (i == 100) o.Rebuild(Cond(SeaRegime.Ocean, 17), -Math.PI / 2);
                o.Sample(1 + i * 0.01, 2, 2 + i / 120.0, out _); o.VelocityAt(1, -0.5, 2, 2 + i / 120.0, out _, out _, out _);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            double acc = 0;
            for (int i = 0; i < 3000; i++)
            {
                double t = 4 + i / 120.0;
                if (i % 400 == 0) o.Rebuild(Cond(SeaRegime.Ocean, 18 + i / 200.0), -Math.PI / 2);
                o.Sample(5 + i * 0.01, -i * 0.02, t, out var s); acc += s.Height;
                o.VelocityAt(i * 0.01, -0.8, 3, t, out double vx, out _, out _); acc += vx;
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0), $"allocated {after - before} bytes");
            Assert.That(double.IsNaN(acc), Is.False);
            o.Dispose();
        }

        /// <summary>The vertical velocity field is ∂η/∂t at the undisplaced point: against the height's change over one grid step
        /// (where the blend is linear), within 10 % rms for every regime.</summary>
        [Test]
        public void VerticalVelocity_IsTheHeightsRateOfChange()
        {
            foreach (var r in Regimes)
            {
                var o = Make(r, 20);
                double err = 0, mag = 0;
                double n0 = 300, t0 = n0 * SpectralOcean.Step, t1 = t0 + SpectralOcean.Step;
                for (int i = 0; i < 300; i++)
                {
                    double x = 1 + 3.3 * i, z = 2 + 1.7 * i;
                    o.Displace(x, z, t0, out _, out double y0, out _);
                    o.Displace(x, z, t1, out _, out double y1, out _);
                    double d = (y1 - y0) / SpectralOcean.Step;
                    o.VelocityAt(x, 0, z, t0, out _, out double w0, out _);
                    o.VelocityAt(x, 0, z, t1, out _, out double w1, out _);
                    double w = 0.5 * (w0 + w1);
                    err += (w - d) * (w - d); mag += d * d;
                }
                double rel = Math.Sqrt(err / Math.Max(mag, 1e-12));
                TestContext.WriteLine($"{r}: rms |w − ∂η/∂t| / rms ∂η/∂t = {rel:F3}");
                Assert.That(rel, Is.LessThan(0.10), r.ToString());
                o.Dispose();
            }
        }

        [Test]
        public void OrbitalVelocity_DecaysWithDepth()
        {
            var o = Make(SeaRegime.Lake, 20);
            double e0 = 0, e1 = 0, e3 = 0;
            for (int i = 0; i < 300; i++)
            {
                double x = 1 + 2.1 * i, z = 3 + 0.9 * i, t = 7 + i * 0.01;
                o.VelocityAt(x, 0, z, t, out double a, out double b, out double c); e0 += a * a + b * b + c * c;
                o.VelocityAt(x, -OceanCascade.VelDepth, z, t, out a, out b, out c); e1 += a * a + b * b + c * c;
                o.VelocityAt(x, -3, z, t, out a, out b, out c); e3 += a * a + b * b + c * c;
            }
            Assert.That(e1, Is.LessThan(e0)); Assert.That(e3, Is.LessThan(e1));
            o.Dispose();
        }

        [Test]
        public void DetailCascade_LeavesTheRiddenSurfaceAlone()
        {
            var a = Make(SeaRegime.Bay, 18);
            var b = new SpectralOcean(SeaStateParams.For(SeaRegime.Bay), true) { DetailEnabled = false };
            b.Rebuild(Cond(SeaRegime.Bay, 18), -Math.PI / 2);
            for (int i = 0; i < 100; i++)
            {
                double x = 4 * i, z = -2 * i, t = 1 + 0.1 * i;
                Assert.That(b.HeightAt(x, z, t), Is.EqualTo(a.HeightAt(x, z, t)));
            }
            a.Dispose(); b.Dispose();
        }

        [Test]
        public void WaveModel_SpectralSwitch_RidesTheOcean_AndOffRestoresSeaField()
        {
            var w = new WaveModel(WaveSpectrum.Sea);
            w.SetSeaState(SeaStateParams.Bay());
            w.SetSea(Cond(SeaRegime.Bay, 18));
            double g = w.HeightAt(12, 7, 30);
            w.SetSpectral(true, synchronous: true);
            Assert.That(w.Ocean, Is.Not.Null);
            Assert.That(w.HeightAt(12, 7, 30), Is.EqualTo(w.Ocean.HeightAt(12, 7, 30)));
            Assert.That(w.Hs(), Is.EqualTo(w.Ocean.HsTotal));
            w.SetSpectral(false);
            Assert.That(w.Ocean, Is.Null);
            Assert.That(w.HeightAt(12, 7, 30), Is.EqualTo(g));
        }
    }
}

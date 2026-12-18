// SpectralOceanTests.cs — the FFT ocean's core (Phase 1, pure C#): the transform against a direct DFT, Hs against the growth
// law and swell targets for every regime at 10 / 20 / 30 kt, the inverse map, async = sync bit for bit, zero allocation,
// vertical velocity = ∂η/∂t, the detail cascade leaving the ridden surface alone, and WaveModel's switch.
using System;
using System.Reflection;
using System.Threading;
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

        [TestCase(false)]
        [TestCase(true)]
        public void WaveModel_SpectralOff_JoinsTheWorker(bool sampleFirst)
        {
            var w = new WaveModel(WaveSpectrum.Sea);
            try
            {
                w.SetSpectral(true);
                using var ocean = w.Ocean;
                var worker = (Thread)typeof(SpectralOcean).GetField("_worker", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ocean);
                Assert.That(worker.IsAlive, Is.True);
                if (sampleFirst) ocean.HeightAt(12, 7, 30);

                w.SetSpectral(false);

                Assert.That(worker.IsAlive, Is.False);
                Assert.That(w.Ocean, Is.Null);
            }
            finally
            {
                w.SetSpectral(false);
            }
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

        static float HalfToFloat(ushort h)
        {
            int sign = (h >> 15) & 1, exp = (h >> 10) & 0x1f, mant = h & 0x3ff;
            double v = exp == 0 ? mant / 1024.0 * Math.Pow(2, -14) : exp == 31 ? double.PositiveInfinity : (1 + mant / 1024.0) * Math.Pow(2, exp - 15);
            return (float)(sign == 1 ? -v : v);
        }

        [Test]
        public void Half_RoundsToNearest()
        {
            foreach (float v in new[] { 0f, 1f, -2.5f, 0.1f, 1e-5f, 3e-7f, 65504f, -0.333333f, 1234.567f })
            {
                float back = HalfToFloat(SpectralOcean.Half(v));
                float tol = Math.Max(Math.Abs(v) * 0.0005f, 6e-8f);
                Assert.That(back, Is.EqualTo(v).Within(tol), $"{v}");
            }
            Assert.That(float.IsPositiveInfinity(HalfToFloat(SpectralOcean.Half(1e6f))), Is.True);
        }

        /// <summary>FoilLabFft.hlsl in float on the CPU: FL_FftFactors (open water) + FL_FftDisp over the packed grids and the
        /// FillGpu uniforms, at a mesh origin far from 0, blended between textures holding grids n and n+1. The displaced point's
        /// CPU height must match within 2 cm: the packing, the uniform layout, the origin wrap and the blend are what the GPU
        /// draws (GerstnerGpuParityTests runs the real shader in Unity).</summary>
        [TestCase(SeaRegime.Lake, 20)]
        [TestCase(SeaRegime.Bay, 25)]
        [TestCase(SeaRegime.Ocean, 30)]
        public void GpuMirror_PackedGridsAndUniforms_MatchTheCpuQuery(SeaRegime r, double kt)
        {
            using var o = new SpectralOcean(SeaStateParams.For(r), true);
            o.Rebuild(Cond(r, kt), -Math.PI / 2 + 0.3);
            var cfg = new float[SpectralOcean.GpuFloats];
            var d = new float[2][][];
            var nrm = new ushort[SpectralOcean.MipChainLength(128, 4)];
            var rnd = new Random(9);
            double worst = 0;
            foreach (double t in new[] { 1.0, 333.37, 7201.9 })
            {
                double ox = 5123.5 + t, oz = -2210.25 - t;
                long nA = SpectralOcean.GridIndex(t, out float w);
                for (int g = 0; g < 2; g++)
                {
                    d[g] = new float[2][];
                    for (int c = 0; c < 2; c++) { d[g][c] = new float[128 * 128 * 4]; o.PackGrid(nA + g, c, d[g][c], nrm); }
                }
                o.FillGpu(nA, ox, oz, cfg);
                // FL_FftFactors, open water: a = 1, hs = ref depth
                float refD = cfg[3], cap = cfg[2] * refD;
                var f = new float[2];
                for (int c = 0; c < 2; c++)
                    f[c] = (float)Math.Min(SimMath.Clamp(SeaSpectrum.Shoaling(cfg[16 + 4 * c], refD) * cfg[17 + 4 * c], 0, 2), cap);
                for (int i = 0; i < 300; i++)
                {
                    float lx = (float)(rnd.NextDouble() * 600 - 300), lz = (float)(rnd.NextDouble() * 600 - 300);
                    float dx = 0, dy = 0, dz = 0;
                    for (int c = 0; c < 2; c++)
                    {
                        int o4 = 4 + 4 * c, n = (int)cfg[o4 + 3], msk = n - 1;
                        float gx = lx * cfg[o4] + cfg[o4 + 1], gz = lz * cfg[o4] + cfg[o4 + 2];
                        float fx0 = (float)Math.Floor(gx), fz0 = (float)Math.Floor(gz), fx = gx - fx0, fz = gz - fz0;
                        int i0 = (int)fx0 & msk, j0 = (int)fz0 & msk, i1 = (i0 + 1) & msk, j1 = (j0 + 1) & msk;
                        for (int k = 0; k < 3; k++)
                        {
                            float L(int ii, int jj) { float a = d[0][c][(jj * n + ii) * 4 + k], b = d[1][c][(jj * n + ii) * 4 + k]; return a + (b - a) * w; }
                            float r0 = L(i0, j0) + (L(i1, j0) - L(i0, j0)) * fx, r1 = L(i0, j1) + (L(i1, j1) - L(i0, j1)) * fx;
                            float v = f[c] * (r0 + (r1 - r0) * fz);
                            if (k == 0) dx += v; else if (k == 1) dy += v; else dz += v;
                        }
                    }
                    double X = ox + lx + dx, Z = oz + lz + dz;
                    double h = o.HeightAt(X, Z, t);
                    worst = Math.Max(worst, Math.Abs(h - dy));
                }
            }
            TestContext.WriteLine($"{r} {kt} kt: worst |cpu − gpu mirror| {worst * 100:F3} cm");
            Assert.That(worst, Is.LessThan(0.02));
        }

        [Test]
        public void PackGrid_NormalMips_AreTheBoxAverages()
        {
            using var o = new SpectralOcean(SeaStateParams.For(SeaRegime.Bay), true);
            o.Rebuild(Cond(SeaRegime.Bay, 20), 0);
            var d = new float[128 * 128 * 4];
            var nrm = new ushort[SpectralOcean.MipChainLength(128, 4)];
            o.PackGrid(30, 1, d, nrm);
            var det = new ushort[SpectralOcean.MipChainLength(64, 2)];
            o.PackGrid(30, 2, d, det);
            // level 1 texel (3, 5) = mean of level 0's 2×2 block; the last level = the mean of all (slopes average to ~0)
            int l1 = SpectralOcean.MipOffset(128, 4, 1);
            for (int k = 0; k < 4; k++)
            {
                float m = 0;
                for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++) m += HalfToFloat(nrm[((10 + dy) * 128 + 6 + dx) * 4 + k]);
                Assert.That(HalfToFloat(nrm[l1 + (5 * 64 + 3) * 4 + k]), Is.EqualTo(m / 4).Within(2e-3 + Math.Abs(m) * 2e-3));
            }
            int top = SpectralOcean.MipOffset(128, 4, 7);
            Assert.That(top + 4, Is.EqualTo(nrm.Length));
            Assert.That(Math.Abs(HalfToFloat(nrm[top])), Is.LessThan(1e-3), "mean x slope");
            Assert.That(SpectralOcean.MipOffset(64, 2, 6) + 2, Is.EqualTo(det.Length));
            float sMax = 0; for (int i = 0; i < 64 * 64 * 2; i++) sMax = Math.Max(sMax, Math.Abs(HalfToFloat(det[i])));
            Assert.That(sMax, Is.GreaterThan(0.01), "the detail cascade carries slopes");
        }

        /// <summary>LEAN moments: the coarsest mip of (Sx², Sz²) is the cascade's whole slope variance, which is the analytic Σk²a²/2 the
        /// spectrum reports (so mip(S²) − mip(S)² is the footprint variance the shader reads), for all five cascades.</summary>
        [TestCase(SeaRegime.Lake, 15)]
        [TestCase(SeaRegime.Ocean, 20)]
        public void SlopeMoments_TopMip_MatchTheSpectrumSlopeVariance(SeaRegime r, double kt)
        {
            var o = Make(r, kt);
            Assert.That(o.Cascades.Length, Is.EqualTo(5));
            var mom = new ushort[SpectralOcean.MipChainLength(128, 4)];
            for (int c = 0; c < o.Cascades.Length; c++)
            {
                int n = o.Cascades[c].N, lv = 0; for (int s = n; s > 1; s >>= 1) lv++; int top = SpectralOcean.MipOffset(n, 4, lv);
                o.PackMoments(100, c, mom);
                double v = HalfToFloat(mom[top]) + HalfToFloat(mom[top + 1]);
                double expect = o.Spectrum.SlopeVar[c];
                Assert.That(v, Is.EqualTo(expect).Within(0.2 * expect + 1e-5), $"{r} cascade {c}");
            }
            o.Dispose();
        }
    }
}

// SeaSpectrumTests.cs — WaveSpectrum.Sea and WaveModel.SampleWave on the CPU: the spectrum responds to wind, fetch and
// depth as JONSWAP / TMA say, dispersion carries the depth term, steepness stays capped, the physics view leaves out the
// visual-only chop, SampleWave inverts the displacement, its analytic normal matches the height field, and the query
// allocates nothing.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class SeaSpectrumTests
    {
        static WaveModel Sea(double windKt, double fetchKm = 10, double depth = 40)
        {
            var w = new WaveModel(WaveSpectrum.Sea);
            w.SetSea(SeaConditions.Lake(windKt * SimMath.KT, -Math.PI / 2, fetchKm * 1000, depth));
            for (int i = 0; i < 400; i++) w.Update(1.0 / 60, windKt * SimMath.KT, -Math.PI / 2);
            return w;
        }

        static double SumKHa(WaveModel w)
        {
            var ax = new double[14]; var az = new double[14]; var ak = new double[14]; var aom = new double[14];
            var ba = new double[14]; var bha = new double[14]; var bph = new double[14]; var blam = new double[14];
            w.FillUniforms(ax, az, ak, aom, ba, bha, bph, blam);
            double s = 0; for (int i = 0; i < 14; i++) s += ak[i] * bha[i];
            return s;
        }

        [Test]
        public void Wavelengths_SpanPhysicsAndVisualBands()
        {
            Assert.That(SeaSpectrum.Lam[0], Is.EqualTo(90).Within(1e-9));
            Assert.That(SeaSpectrum.Lam[SeaSpectrum.PhysN - 1], Is.EqualTo(2.2).Within(1e-9));
            for (int i = 1; i < SeaSpectrum.N; i++) Assert.That(SeaSpectrum.Lam[i], Is.LessThan(SeaSpectrum.Lam[i - 1]));
        }

        [Test]
        public void Height_GrowsWithWindAndFetch_ShrinksInShallowWater()
        {
            Assert.That(Sea(20).Hs(), Is.GreaterThan(Sea(10).Hs() * 1.5));
            Assert.That(Sea(18, 40).Hs(), Is.GreaterThan(Sea(18, 4).Hs()));
            Assert.That(Sea(30, 100, 3).Hs(), Is.LessThan(Sea(30, 100, 200).Hs()));
            // a 12 kt, 8 km lake: a realistic chop of a few decimetres, not an ocean
            double hs = Sea(12, 8).Hs();
            Assert.That(hs, Is.InRange(0.08, 0.6), $"Hs {hs:F3}");
        }

        [Test]
        public void Dispersion_HasTheDepthTerm()
        {
            double k = 2 * Math.PI / 40, h = 4;
            Assert.That(SeaSpectrum.Omega(k, h), Is.EqualTo(Math.Sqrt(SimMath.G * k * Math.Tanh(k * h))).Within(1e-12));
            Assert.That(SeaSpectrum.Omega(k, 5000), Is.EqualTo(Math.Sqrt(SimMath.G * k)).Within(1e-9));
        }

        [Test]
        public void Steepness_IsCapped()
        {
            foreach (double kt in new[] { 10.0, 25, 45, 70 })
                Assert.That(SumKHa(Sea(kt, 200, 100)), Is.LessThanOrEqualTo(SeaSpectrum.MaxKH + 1e-9), $"{kt} kt");
        }

        [Test]
        public void PhysicsView_ExcludesVisualChop()
        {
            var w = Sea(18);
            double maxDiff = 0;
            for (int i = 0; i < 200; i++)
            {
                double x = i * 0.37, z = -i * 0.21;
                w.SampleWave(x, z, 3, false, out var vis);
                w.SetPhysFilterScale(0);   // the hull's spatial filter off: only the visual-only slots differ
                w.SampleWave(x, z, 3, true, out var phys);
                w.SetPhysFilterScale(1);
                maxDiff = Math.Max(maxDiff, Math.Abs(vis.Height - phys.Height));
            }
            Assert.That(maxDiff, Is.GreaterThan(1e-4), "visual chop should show in the drawn surface only");
            Assert.That(maxDiff, Is.LessThan(0.1), "visual chop is small");
        }

        [Test]
        public void SampleWave_InvertsTheDisplacement_AndNormalMatchesHeightField()
        {
            var w = Sea(22, 20, 60);
            for (int i = 0; i < 300; i++)
            {
                double x = 13.7 * Math.Sin(i * 0.7) + i * 0.11, z = 9.1 * Math.Cos(i * 1.3) - i * 0.05, t = i * 0.13;
                w.SampleWave(x, z, t, false, out var s);
                w.Disp(s.SourceX, s.SourceZ, t, false, out double ox, out double oy, out double oz);
                Assert.That(s.SourceX + ox, Is.EqualTo(x).Within(1e-4), "x residual");
                Assert.That(s.SourceZ + oz, Is.EqualTo(z).Within(1e-4), "z residual");
                Assert.That(s.Height, Is.EqualTo(oy).Within(1e-9));
                const double e = 0.02;
                w.SampleWave(x + e, z, t, false, out var px); w.SampleWave(x - e, z, t, false, out var mx);
                w.SampleWave(x, z + e, t, false, out var pz); w.SampleWave(x, z - e, t, false, out var mz);
                double gx = (px.Height - mx.Height) / (2 * e), gz = (pz.Height - mz.Height) / (2 * e), il = 1 / Math.Sqrt(gx * gx + 1 + gz * gz);
                if (s.CrestFactor < 0.5)
                {
                    Assert.That(s.Normal.x, Is.EqualTo(-gx * il).Within(0.02));
                    Assert.That(s.Normal.y, Is.EqualTo(il).Within(0.02));
                    Assert.That(s.Normal.z, Is.EqualTo(-gz * il).Within(0.02));
                }
                Assert.That(s.CrestFactor, Is.InRange(0.0, 1.0));
                Assert.That(double.IsNaN(s.OrbitalVelocity.x) || double.IsNaN(s.OrbitalVelocity.y), Is.False);
            }
        }

        [Test]
        public void SampleWave_AllocatesNothing()
        {
            var w = Sea(16);
            w.SetShelter(ShelterGrid.Open(64, -100, -100, 200.0 / 64, 20));
            w.SampleWave(1, 2, 3, true, out _);
            long before = GC.GetAllocatedBytesForCurrentThread();
            double acc = 0;
            for (int i = 0; i < 20000; i++) { w.SampleWave(i * 0.01, -i * 0.02, i * 0.001, (i & 1) == 0, out var s); acc += s.Height; }
            for (int i = 0; i < 2000; i++) w.Update(1.0 / 120, 16 * SimMath.KT, -Math.PI / 2 + i * 1e-4);
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0), $"allocated {after - before} bytes");
            Assert.That(double.IsNaN(acc), Is.False);
        }

        [Test]
        public void ShelterGrid_LeeShoreIsCalm_WindwardShoreIsNot()
        {
            // land on the west half; wind blowing toward +x (from the land) -> the water next to the land is in its lee
            var g = new ShelterGrid(64, 0, 0, 10, 32);
            for (int j = 0; j < 64; j++) for (int i = 0; i < 64; i++) g.Depth[j * 64 + i] = i < 32 ? 0f : 20f;
            g.ComputeFetch(1000);
            g.Rebuild(0, true);                      // toward +x: from the west, off the land
            double lee = g.Attenuation(335, 320);
            g.Rebuild(Math.PI, true);                // toward -x: onshore wind, full fetch from the east
            double windward = g.Attenuation(335, 320);
            Assert.That(lee, Is.LessThan(0.35));
            Assert.That(windward, Is.GreaterThan(0.6));
            Assert.That(g.Attenuation(100, 300), Is.EqualTo(0).Within(1e-9), "land");
            Assert.That(g.Attenuation(-50, 300), Is.EqualTo(1).Within(1e-9), "off the grid = open water");
        }
    }
}

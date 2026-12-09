// WaveProfileSyncTests.cs — the water shader and the boat must read one sea. The shader evaluates the Gerstner sum from the
// uniforms WaveModel.FillUniforms exports; the boat samples WaveModel.HeightAt. After a profile's amplitude, wavelength and
// mode are applied, the two must agree, deep-water dispersion must hold, and the default length scale must change nothing.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class WaveProfileSyncTests
    {
        const int NW = WaveModel.NW;

        static WaveModel Sea(double amp, double lenScale, WaveMode mode)
        {
            var w = new WaveModel(WaveSpectrum.Jonswap, mode);
            w.SetAmpScale(amp); w.SetLengthScale(lenScale); w.SetMode(mode);
            for (int i = 0; i < 1200; i++) w.Update(1.0 / 120, 14 * SimMath.KT, -Math.PI / 2);
            return w;
        }

        // the shader's waveDisp, written from the uniform arrays only (phys = false: the drawn surface)
        static double ShaderHeight(WaveModel w, double x, double z, double t)
        {
            var ax = new double[NW]; var az = new double[NW]; var ak = new double[NW]; var aom = new double[NW];
            var ba = new double[NW]; var bha = new double[NW]; var bph = new double[NW]; var blam = new double[NW];
            w.FillUniforms(ax, az, ak, aom, ba, bha, bph, blam);
            double f = 1;
            double px = x, pz = z, oy = 0;
            for (int it = 0; it < 4; it++)
            {
                double dx = 0, dz = 0; oy = 0;
                for (int i = 0; i < NW; i++)
                {
                    if (ba[i] <= 1e-5) continue;
                    double th = ak[i] * (ax[i] * px + az[i] * pz) - aom[i] * t + bph[i];
                    double s = Math.Sin(th), c = Math.Cos(th);
                    dx -= bha[i] * ax[i] * s; dz -= bha[i] * az[i] * s; oy += ba[i] * c;
                }
                if (it < 3) { px = x - dx * f; pz = z - dz * f; }
            }
            return oy * f;
        }

        [TestCase(0.5, 0.6, WaveMode.Chop)]
        [TestCase(1.0, 1.2, WaveMode.Chop)]
        [TestCase(2.0, 2.0, WaveMode.Calm)]
        public void UniformsDescribeTheSameSurfaceTheBoatSamples(double amp, double len, WaveMode mode)
        {
            var w = Sea(amp, len, mode);
            double t = 12.34;
            foreach (var (x, z) in new[] { (0.0, 0.0), (37.5, -12.25), (-210.0, 88.0), (5.5, 600.0) })
                Assert.AreEqual(w.HeightAt(x, z, t, false), ShaderHeight(w, x, z, t), 1e-9, $"x={x} z={z}");
        }

        [TestCase(0.5)]
        [TestCase(2.0)]
        public void LengthScaleKeepsDeepWaterDispersion(double len)
        {
            var w = Sea(1, len, WaveMode.Chop);
            var ax = new double[NW]; var az = new double[NW]; var ak = new double[NW]; var aom = new double[NW];
            var ba = new double[NW]; var bha = new double[NW]; var bph = new double[NW]; var blam = new double[NW];
            w.FillUniforms(ax, az, ak, aom, ba, bha, bph, blam);
            for (int i = 0; i < NW; i++)
            {
                Assert.AreEqual(2 * Math.PI, ak[i] * blam[i], 1e-9, "k * lambda");
                Assert.AreEqual(Math.Sqrt(SimMath.G * ak[i]), aom[i], 1e-9, "omega = sqrt(g k)");
            }
        }

        [Test]
        public void DefaultLengthScaleIsBitIdentical()
        {
            var a = new WaveModel(WaveSpectrum.Jonswap, WaveMode.Chop);
            var b = new WaveModel(WaveSpectrum.Jonswap, WaveMode.Chop);
            b.SetLengthScale(2); b.SetLengthScale(1);   // away and back must restore the shipped values exactly
            for (int i = 0; i < 300; i++) { a.Update(1.0 / 120); b.Update(1.0 / 120); }
            Assert.AreEqual(a.HeightAt(10, 20, 3, true), b.HeightAt(10, 20, 3, true));
            Assert.AreEqual(a.HeightAt(-40, 5, 3, false), b.HeightAt(-40, 5, 3, false));
        }

        [Test]
        public void LengthScaleChangesTheSeaAndAmplitudeScalesIt()
        {
            var shortSea = Sea(1, 0.5, WaveMode.Chop); var longSea = Sea(1, 2.0, WaveMode.Chop);
            Assert.AreNotEqual(shortSea.HeightAt(10, 20, 3), longSea.HeightAt(10, 20, 3));
            var low = Sea(0.5, 1, WaveMode.Chop); var high = Sea(2, 1, WaveMode.Chop);
            Assert.Greater(high.Crest(), low.Crest());
        }
    }
}

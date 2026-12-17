// WaveAccelerationTests.cs — IWaveField.AccelerationAt, the sea's pressure gradient the hull surfs on: it is the time rate of
// the orbital velocity, it fades with depth, and a Realism hull riding it stays finite with both surge and sway pushes.
using System;
using NUnit.Framework;
using FoilLab.Sim;

namespace FoilLab.Tests
{
    public class WaveAccelerationTests
    {
        static WaveModel Chop()
        {
            var w = new WaveModel(WaveSpectrum.Jonswap, WaveMode.Chop);
            w.Update(0.1, 15 * SimMath.KT, -Math.PI / 2);
            return w;
        }

        static WaveModel Sea()
        {
            var w = new WaveModel();
            w.SetSea(SeaConditions.Lake(18 * SimMath.KT, -Math.PI / 2, 10000, 8));   // finite depth: cosh / sinh profiles
            return w;
        }

        [Test]
        public void AccelerationIsTheTimeRateOfTheOrbitalVelocity() => CheckRate(Chop());

        [Test]
        public void SeaFieldAccelerationIsTheTimeRateOfTheOrbitalVelocity() => CheckRate(Sea());

        static void CheckRate(WaveModel w)
        {
            const double h = 1e-4;
            double peak = 0;
            for (int i = 0; i < 40; i++)
            {
                double x = 3.7 * i, z = -2.1 * i, y = -0.05 * (i % 8), t = 1.3 + 0.37 * i;
                w.AccelerationAt(x, y, z, t, true, out double ax, out double ay, out double az);
                w.VelocityAt(x, y, z, t + h, true, out double px, out double py, out double pz);
                w.VelocityAt(x, y, z, t - h, true, out double mx, out double my, out double mz);
                double tol = 1e-5 + 1e-4 * SimMath.Hypot(ax, ay, az);
                Assert.AreEqual((px - mx) / (2 * h), ax, tol, "x at sample " + i);
                Assert.AreEqual((py - my) / (2 * h), ay, tol, "y at sample " + i);
                Assert.AreEqual((pz - mz) / (2 * h), az, tol, "z at sample " + i);
                peak = Math.Max(peak, Math.Abs(ax) + Math.Abs(az));
            }
            Assert.Greater(peak, 0.05, "the chop should push the water around");
        }

        [Test]
        public void PressureGradientFadesWithDepth()
        {
            var w = Chop();
            double s0 = 0, s1 = 0, s3 = 0;
            for (int i = 0; i < 200; i++)
            {
                double x = 1.9 * i, z = 0.7 * i, t = 0.11 * i;
                w.AccelerationAt(x, 0, z, t, true, out double a0, out _, out double c0);
                w.AccelerationAt(x, -1, z, t, true, out double a1, out _, out double c1);
                w.AccelerationAt(x, -3, z, t, true, out double a3, out _, out double c3);
                s0 += a0 * a0 + c0 * c0; s1 += a1 * a1 + c1 * c1; s3 += a3 * a3 + c3 * c3;
            }
            Assert.Less(s1, 0.8 * s0, "1 m down the push is weaker");
            Assert.Less(s3, 0.5 * s1, "3 m down weaker still");
        }

        [Test]
        public void RealismHullSurfsChopWithoutBlowingUp()
        {
            var w = Chop();
            var c = new SimControls { Tws = 15, Twa = 150, MainSheet = 60, JibSheet = 60, JibFurl = 1 };
            var sim = new FoilSim("ilca", c, w);
            sim.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 3, Model = PhysicsModel.Realism });
            double maxU = 0;
            for (int i = 0; i < 60 * 30; i++)
            {
                sim.Advance(1.0 / 60);
                Assert.IsTrue(!double.IsNaN(sim.St.U) && !double.IsInfinity(sim.St.U), "speed finite at step " + i);
                maxU = Math.Max(maxU, Math.Abs(sim.St.U));
            }
            Assert.Less(maxU, 15, "a dinghy downwind in chop stays under 15 m/s");
            Assert.Greater(maxU, 1, "and still sails");
        }
    }
}

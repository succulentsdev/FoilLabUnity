using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class RenderWaterContactTests
    {
        static readonly V3 Camera = new V3(-6, 3, 0);

        // Analytic height and velocity separate the render time from the fixed step in the fixtures.
        sealed class RisingSea : IWaveField
        {
            public bool PhysicsSync => true;
            public void SetPhysLength(double length) { }
            public double HeightAt(double x, double z, double t, bool phys) => 0.02 * x + t;
            public void VelocityAt(double x, double y, double z, double t, bool phys, out double vx, out double vy, out double vz)
            {
                vx = 1; vy = 0; vz = 0;
            }
            public void AccelerationAt(double x, double y, double z, double t, bool phys, out double ax, out double ay, out double az)
            {
                ax = 0; ay = 0; az = 0;
            }
            public void SampleWave(double x, double z, double t, bool phys, out WaveSample sample)
            {
                sample = new WaveSample { Height = HeightAt(x, z, t, phys), Normal = new V3(0, 1, 0), OrbitalVelocity = new V3(1, 0, 0) };
            }
        }

        [Test]
        public void BakedBowTracksTheRenderSurfaceAndPoseWithoutMotionHistory()
        {
            var sea = new RisingSea();
            var sim = new FoilSim("ilca", waves: sea);
            var driver = new WaterUniformDriver();
            sim.Out.U = 4;
            var first = RenderWaterPose.FromOutput(new SimOutput { Ride = -0.04 });
            driver.Update(sim, null, Camera, 0, first);
            var a = driver.Hulls[0];
            var second = RenderWaterPose.FromOutput(new SimOutput { Ride = -0.04, Px = 0.1 });
            driver.Update(sim, null, Camera, 0.025, second);
            var b = driver.Hulls[0];
            Assert.IsTrue(a.Wet && b.Wet && a.ModelWaterline && b.ModelWaterline);
            Assert.That(b.Bow.x, Is.GreaterThan(a.Bow.x + 0.1));
            Assert.That(b.BowContactResidual, Is.EqualTo(0).Within(0.001));
            Assert.That(b.Bow.y, Is.EqualTo(sea.HeightAt(b.Bow.x, b.Bow.z, 0.025, false)).Within(1e-8));
            Assert.That(b.Side(-1).EntryRelativeVelocity.x, Is.EqualTo(3).Within(0.01));
        }

        [Test]
        public void LiftOutCutsFreshHullEmissionAndReentryUsesTheNewPose()
        {
            var sim = new FoilSim("hobie");
            var driver = new WaterUniformDriver { WakeOn = true };
            sim.Out.U = 4;
            var wet = RenderWaterPose.FromOutput(new SimOutput { Ride = -0.14 });
            driver.Update(sim, null, Camera, 0, wet);
            Assert.IsTrue(driver.Hulls[0].Wet);

            var dry = RenderWaterPose.FromOutput(new SimOutput { Ride = 3, Px = 5 });
            driver.Update(sim, null, Camera, 0.01, dry);
            for (int i = 0; i < driver.HullFxCount; i++)
            {
                Assert.IsFalse(driver.Hulls[i].Wet);
                Assert.Zero(driver.Hulls[i].Entry.Run);
                Assert.Zero(driver.Hulls[i].AttachedPressureFraction);
            }
            foreach (var station in driver.RenderHullSections) Assert.Zero(station.Area);
            for (int i = 0; i < driver.WakeCount; i++)
                Assert.That(driver.WakeSources[i].Id >> 24, Is.Not.EqualTo(2).And.Not.EqualTo(5));

            var landed = RenderWaterPose.FromOutput(new SimOutput { Ride = -0.14, Px = 7 });
            driver.Update(sim, null, Camera, 0.02, landed);
            Assert.IsTrue(driver.Hulls[0].Wet);
            Assert.That(driver.Hulls[0].Bow.x, Is.GreaterThan(7));
        }

        [Test]
        public void RaisedCorsairAmasUseTheirInstalledHeight()
        {
            var sim = new FoilSim("corsairF27");
            var driver = new WaterUniformDriver();
            var pose = RenderWaterPose.FromOutput(new SimOutput { Ride = -0.03 });
            driver.Update(sim, null, Camera, 0, pose);
            Assert.That(driver.HullFxCount, Is.EqualTo(3));
            Assert.IsTrue(driver.Hulls[0].Wet);
            Assert.IsFalse(driver.Hulls[1].Wet);
            Assert.IsFalse(driver.Hulls[2].Wet);
        }
    }
}

using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class BowTelemetryTests
    {
        static SimOutput Run(string id, double tws, int seconds)
        {
            var c = new SimControls { Tws = tws, Twa = 100, MainSheet = 60, JibSheet = 60, JibFurl = 1 };
            var s = new FoilSim(id, c, null);
            s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 3, Model = PhysicsModel.Realism });
            SimOutput o = null;
            for (int i = 0; i < 60 * seconds; i++) o = s.Advance(1.0 / 60);
            return o;
        }

        [Test] public void DisplacementHullIsWetWithBowImmersion()
        {
            var o = Run("hobie16", 12, 40);
            Assert.Greater(o.BowImmersion, 0.05); Assert.Greater(o.HullWettedLength, 1.0);
            Assert.Less(o.AirFlowX, 0, "apparent wind carries the air aft");
        }

        [Test] public void FoilingBoatHasNoHullWaveAndKeepsStrutSpray()
        {
            var o = Run("ac75", 22, 40);
            Assert.AreEqual(1.0, o.Flight, 1e-6); Assert.AreEqual(0.0, o.HullWettedLength, 1e-6);
            Assert.AreEqual(0.0, o.SlamIntensity, 1e-6); Assert.Greater(o.FoilStrutImmersion, 0.1); Assert.Greater(o.FoilStrutSpeed, 10);
        }

        static void AssertGated(SimOutput o)
        {
            for (int i = 0; i < o.HullCount; i++)
            {
                var h = o.Hulls[i];
                Assert.AreEqual(h.Wet, h.Immersion > 0, $"hull {i}: Wet follows Immersion");
                if (!h.Wet) Assert.AreEqual(0.0, h.Immersion, 0.0, $"hull {i}: a dry hull reads exactly 0");
                else Assert.Greater(h.BowLocal.x, h.SternLocal.x, $"hull {i}: entry forward of exit");
            }
        }

        [Test] public void CatEmitsOnePerHullAndTheLeewardHullIsWet()
        {
            var o = Run("hobie16", 12, 40);
            Assert.AreEqual(2, o.HullCount);
            Assert.Less(o.Hulls[0].CentreZ, 0); Assert.Greater(o.Hulls[1].CentreZ, 0);
            AssertGated(o);
            Assert.IsTrue(o.Hulls[0].Wet || o.Hulls[1].Wet, "a sailing displacement cat has a hull in the water");
            for (int i = 0; i < 2; i++) if (o.Hulls[i].Wet) Assert.Greater(o.Hulls[i].Speed, 1.0);
        }

        [Test] public void FoilingBoatHullsReadZeroImmersion()
        {
            var o = Run("ac75", 22, 40);
            Assert.AreEqual(1, o.HullCount);
            AssertGated(o);
            Assert.IsFalse(o.Hulls[0].Wet); Assert.AreEqual(0.0, o.Hulls[0].Immersion, 0.0);
        }

        [Test] public void TrimaranHasMainHullAndTwoAmas()
        {
            var o = Run("corsairF27", 12, 30);
            Assert.AreEqual(3, o.HullCount);
            Assert.IsFalse(o.Hulls[0].Ama); Assert.IsTrue(o.Hulls[1].Ama); Assert.IsTrue(o.Hulls[2].Ama);
            Assert.Less(o.Hulls[1].CentreZ, 0); Assert.Greater(o.Hulls[2].CentreZ, 0);
            Assert.Greater(o.Hulls[1].Sharpness, o.Hulls[0].Sharpness, "an ama bow is finer than the main hull's");
            AssertGated(o);
            Assert.IsTrue(o.Hulls[0].Wet, "the main hull floats");
        }

        [Test] public void MonohullEmitsOneBluntHull()
        {
            var o = Run("ilca", 12, 30);
            Assert.AreEqual(1, o.HullCount);
            AssertGated(o);
            Assert.IsTrue(o.Hulls[0].Wet); Assert.Less(o.Hulls[0].Sharpness, 0.3);
        }
    }
}

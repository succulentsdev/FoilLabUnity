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
    }
}

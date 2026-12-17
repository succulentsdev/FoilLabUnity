// HullCamberTests.cs — the Hobie 16's asymmetric hulls (HydroParams.HullCamberDeg): curved outboard, flat inboard, so the
// loaded leeward hull's strut lifts toward leeward at zero leeway and she makes a little more leeway than with symmetric hulls.
using System;
using NUnit.Framework;
using FoilLab.Sim;

namespace FoilLab.Tests
{
    public class HullCamberTests
    {
        static void Upwind(double camberDeg, out double leeway, out double speed)
        {
            var c = new SimControls { Tws = 12, Twa = 45, MainSheet = 90, JibSheet = 90, JibFurl = 1 };
            var sim = new FoilSim("hobie16", c, null);
            sim.Boat.Hydro.HullCamberDeg = camberDeg;
            sim.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 3, Model = PhysicsModel.Realism });
            leeway = 0; speed = 0; int n = 0;
            for (int i = 0; i < 60 * 60; i++)
            {
                sim.Advance(1.0 / 60);
                Assert.IsFalse(double.IsNaN(sim.Out.LeewayDeg), "leeway finite");
                if (i >= 60 * 30) { leeway += sim.Out.LeewayDeg; speed += sim.Out.SpeedKt; n++; }
            }
            leeway /= n; speed /= n;
        }

        [Test]
        public void Hobie16CarriesItsMeasuredCamber() => Assert.AreEqual(0.7, BoatClasses.Create("hobie16").Hydro.HullCamberDeg, 1e-9);

        [Test]
        public void OutboardCamberCostsLeewayUpwind()
        {
            Upwind(0, out double lee0, out double u0);
            Upwind(0.7, out double lee1, out double u1);
            Console.WriteLine($"symmetric: leeway {lee0:F2} deg, {u0:F2} kt   cambered: leeway {lee1:F2} deg, {u1:F2} kt");
            Assert.Greater(lee0, 0.3, "she makes leeway upwind");
            Assert.Greater(lee1, lee0 + 0.1, "camber toward leeward adds leeway");
            Assert.Less(lee1, lee0 + 1.5, "but only a little");
        }
    }
}

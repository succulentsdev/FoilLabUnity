// CurrentTests.cs — the surface current (FoilSim.CurrentX/Z, SeaConditions.CurrentX/Z): zero changes nothing, wind against
// tide steepens the sea and wind with tide lays it down, a becalmed boat drifts with the water, and the wake field's
// content drifts with it in whole texels. Pure C#.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class CurrentTests
    {
        const double H = 1.0 / 120;

        static SeaField Sea(double cx, double cz, double toward)
        {
            var f = new SeaField(SeaStateParams.Bay());
            f.Rebuild(new SeaConditions { WindMs = 18 * SimMath.KT, FetchM = 15000, DepthM = 20, CurrentX = cx, CurrentZ = cz }, toward);
            return f;
        }

        [Test]
        public void WindAgainstTide_SteepensTheSea_WindWithTide_LaysItDown()
        {
            double toward = -Math.PI / 2, u = 1.5;   // wind toward −z
            var calm = Sea(0, 0, toward);
            var against = Sea(0, +u, toward);         // current toward +z, into the wind
            var with = Sea(0, -u, toward);
            Assert.That(against.HsWind, Is.GreaterThan(calm.HsWind * 1.05), "wind against tide");
            Assert.That(with.HsWind, Is.LessThan(calm.HsWind * 0.97), "wind with tide");
            for (int s = 0; s < against.Displaced; s++)
                Assert.That(against.A[s], Is.LessThanOrEqualTo(against.Lam[s] / 14 + 1e-12), "steepness cap holds");
        }

        [Test]
        public void ZeroCurrent_IsBitIdentical()
        {
            var a = Sea(0, 0, 0.3);
            var b = new SeaField(SeaStateParams.Bay());
            b.Rebuild(new SeaConditions { WindMs = 18 * SimMath.KT, FetchM = 15000, DepthM = 20 }, 0.3);
            for (int s = 0; s < a.Count; s++) { Assert.That(a.A[s], Is.EqualTo(b.A[s])); Assert.That(a.Ha[s], Is.EqualTo(b.Ha[s])); }
        }

        [Test]
        public void BecalmedBoat_DriftsWithTheCurrent([Values(PhysicsModel.Legacy, PhysicsModel.Realism)] PhysicsModel model)
        {
            var c = new SimControls { Tws = 0.01, Twa = 90, MainSheet = 0, JibSheet = 0 };
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Model = model });
            s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 0 });
            s.CurrentX = 1.0; s.CurrentZ = -0.5;
            double x0 = s.St.Px, z0 = s.St.Pz;
            for (int i = 0; i < 20 * 120; i++) s.Step(H);
            double vx = (s.St.Px - x0) / 20, vz = (s.St.Pz - z0) / 20;
            // the rig's windage in the apparent wind the drift makes holds her back a little (~15 %)
            Assert.That(vx, Is.EqualTo(1.0).Within(0.25), "drift x over the ground");
            Assert.That(vz, Is.EqualTo(-0.5).Within(0.25), "drift z over the ground");
        }
    }
}

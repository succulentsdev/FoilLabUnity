// HullWaterlineTests.cs — the wake emitter's model-baked waterlines (HullWaterlines.cs, Tools/HullWaterlineBake):
// every class up to the IMOCA has one, the tables are sane, they reach the emitter, and they leave the boat's handling alone.
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class HullWaterlineTests
    {
        static readonly string[] Baked = { "hobie", "ilca", "49er", "hobie16", "nacra17", "skiff18", "persico69f", "corsairF27", "ac40", "ac50", "f50", "imoca", "moth", "ac72" };
        static readonly string[] NotBaked = { "gitana17", "ac75", "jclass" };

        [Test] public void EveryClassUpToTheImocaHasAModelTable()
        {
            foreach (var id in Baked) Assert.IsNotNull(HullWaterlines.Find(id, false), id);
            foreach (var id in NotBaked) Assert.IsNull(HullWaterlines.Find(id, false), id);
            Assert.IsNotNull(HullWaterlines.Find("corsairF27", true));
            Assert.IsNull(HullWaterlines.Find("imoca", true));
        }

        [Test] public void AreaGrowsWithDepthAndBreadthStaysOnTheHull()
        {
            foreach (var id in Baked)
            {
                var t = HullWaterlines.Find(id, false);
                Assert.Less(t.KeelY, 0.01, id);
                Assert.Greater(t.MaxHalfBreadth, 0.1, id);
                for (int i = 1; i < 10; i++)
                {
                    double x = t.X0 + (t.X1 - t.X0) * i / 10, last = 0;
                    for (int j = 0; j <= 20; j++)
                    {
                        double y = t.BottomY(x) + (t.TopY - t.KeelY) * j / 20;
                        double a = t.Area(x, y);
                        Assert.GreaterOrEqual(a, last - 1e-6, $"{id} x {x:F2} y {y:F2}");
                        Assert.LessOrEqual(t.HalfBreadth(x, y), t.MaxHalfBreadth + 1e-6, id);
                        last = a;
                    }
                }
                Assert.AreEqual(0, t.HalfBreadth(t.X1 + 0.5, t.TopY), id);
            }
        }

        [Test] public void CorsairWakeHullMatchesItsModel()
        {
            var o = Run("corsairF27", true);
            Assert.That(o.Hulls[0].HalfBeam, Is.InRange(0.9, 1.3));      // the section law's fallback drew 2.6 m
            Assert.That(o.Hulls[0].MidBeam, Is.InRange(0.4, 0.7));
            Assert.That(o.Hulls[1].HalfBeam, Is.InRange(0.2, 0.3));
        }

        [Test] public void ModelWaterlinesLeaveHandlingAlone()
        {
            foreach (var id in Baked)
            {
                var a = Run(id, false).Sim.St;
                var b = Run(id, true).Sim.St;
                Assert.AreEqual(a.U, b.U, id); Assert.AreEqual(a.Yc, b.Yc, id); Assert.AreEqual(a.Th, b.Th, id);
                Assert.AreEqual(a.Ph, b.Ph, id); Assert.AreEqual(a.Psi, b.Psi, id); Assert.AreEqual(a.Vy, b.Vy, id);
                Assert.AreEqual(a.Px, b.Px, id); Assert.AreEqual(a.Pz, b.Pz, id);
            }
        }

        sealed class Result { public FoilSim Sim; public HullEmitter[] Hulls; }

        static Result Run(string id, bool tables)
        {
            bool was = HullWaterlines.Enabled;
            HullWaterlines.Enabled = tables;
            try
            {
                var sim = new FoilSim(id, new SimControls(), null);
                sim.Reset(new ResetOptions { U0 = 3, Model = PhysicsModel.Realism });
                SimOutput o = null;
                for (int i = 0; i < 360; i++) o = sim.Advance(1.0 / 120);
                var hulls = new HullEmitter[o.HullCount];
                for (int h = 0; h < hulls.Length; h++) hulls[h] = o.Hulls[h];
                return new Result { Sim = sim, Hulls = hulls };
            }
            finally { HullWaterlines.Enabled = was; }
        }
    }
}

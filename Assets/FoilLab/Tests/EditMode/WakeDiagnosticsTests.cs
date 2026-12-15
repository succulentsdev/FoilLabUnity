// WakeDiagnosticsTests.cs — the hull wake's diagnostic gains (WakeDiagnostics.cs) start neutral and each scales its own source only.
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class WakeDiagnosticsTests
    {
        [Test] public void DefaultsChangeNothing()
        {
            Assert.IsTrue(new WakeDiagnostics().Neutral);
            Assert.IsFalse(new WakeDiagnostics().log);
        }

        [Test] public void PlannerGainsScaleOnlyTheirOwnSource()
        {
            var sim = new FoilSim("corsairF27", new SimControls(), null);
            sim.Reset(new ResetOptions { U0 = 4, Model = PhysicsModel.Realism });
            var d = new WaterUniformDriver();
            for (int i = 0; i < 240; i++) { sim.Advance(1.0 / 120); d.Update(sim, null, new V3(0, 5, -20)); }
            var p = new WakeWavePlanner(false);
            var a = new WakeImpulse[256]; var b = new WakeImpulse[256];
            int na = p.BuildImpulses(d.Hulls, d.HullFxCount, d.WakeSources, d.WakeCount, a);
            Assert.Greater(p.MoundImpulses, 0);
            Assert.Greater(p.FlankImpulses, 0);
            p.BowMoundGain = 0; p.AcrossAccelGain = 0.5;
            int nb = p.BuildImpulses(d.Hulls, d.HullFxCount, d.WakeSources, d.WakeCount, b);
            Assert.AreEqual(na, nb);
            for (int i = 0; i < na; i++)
            {
                bool mound = i < p.MoundImpulses, flank = !mound && i < p.MoundImpulses + p.FlankImpulses;
                Assert.AreEqual(mound ? 0 : a[i].Accel, b[i].Accel, 1e-12, "accel " + i);
                Assert.AreEqual(flank ? 0.5 * a[i].AcrossAccel : a[i].AcrossAccel, b[i].AcrossAccel, 1e-12, "across " + i);
                Assert.AreEqual(a[i].Foam, b[i].Foam, "foam " + i);
                Assert.AreEqual(a[i].Bub, b[i].Bub, "bubbles " + i);
                Assert.AreEqual(a[i].X, b[i].X, "position " + i);
            }
        }
    }
}

// CatWaveDragTests.cs — Realism.PerHullWave: each cat hull pays wave drag at its own live load (Rr ∝ Δ^1.5), so a boat
// flying a hull carries more wave drag than the same boat with both hulls down, and sailing level is unchanged.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class CatWaveDragTests
    {
        const double H = 1.0 / 120.0;

        [Test]
        public void HullWaveLoad_IsSqrtOfLoad_Capped()
        {
            Assert.AreEqual(1.0, FoilSim.HullWaveLoad(1), 1e-12);
            Assert.AreEqual(Math.Sqrt(2), FoilSim.HullWaveLoad(2), 1e-12);
            Assert.AreEqual(0.0, FoilSim.HullWaveLoad(0), 1e-12);
            Assert.AreEqual(Math.Sqrt(3), FoilSim.HullWaveLoad(10), 1e-12);
        }

        [Test]
        public void Hobie16_HasPerHullWave() => Assert.IsTrue(BoatClasses.Create("hobie16").Realism.PerHullWave);

        struct Avg { public double Kt, Heel, Resid, Fric; public bool Capsized; }

        static Avg Reach(double tws, bool perHull, double crewKg = 80)
        {
            var c = new SimControls { Tws = tws, Twa = 100, MainSheet = 75, JibSheet = 75, CrewMode = CrewMode.Trapeze, CrewX = -0.8, SmallCatRealistic = true, CrewMassOverride = crewKg };
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 4, Model = PhysicsModel.Realism });
            s.Boat.Realism.PerHullWave = perHull; s.Boat.Realism.HullInterference = 0;   // interference has its own tests (CatInterferenceTests)
            var cm = new CatamaranCrewModel();
            cm.Reset(s.Boat, 1, CrewMode.Trapeze, -0.85);
            var a = new Avg(); int nAvg = 0, n = (int)(40 / H);
            for (int i = 0; i < n; i++)
            {
                cm.Step(s.Boat, s.St.TackSide, new CatamaranCrewCommand { AutoCrossOnTack = true }, H);
                s.DirectCrew = cm.ToDirectCrewInput(s.Boat);
                s.Step(H);
                if (i * H < 20) continue;   // the last 20 s
                a.Kt += s.Out.SpeedKt; a.Heel += s.St.Ph * SimMath.R2D; a.Resid += s.Out.ResidDrag; a.Fric += s.Out.FrictionDrag; nAvg++;
                a.Capsized |= s.Out.Capsized;
            }
            a.Kt /= nAvg; a.Heel /= nAvg; a.Resid /= nAvg; a.Fric /= nAvg;
            return a;
        }

        [Test]
        public void Hobie16_LightAirLevel_Unchanged_FlyingHull_CostsWaveDrag()
        {
            foreach (var tws in new[] { 6.0, 10.0, 13.0 })   // fixed sheets, no easing: past ~15 kt this harness overpowers her either way
            {
                var off = Reach(tws, false); var on = Reach(tws, true);
                Console.WriteLine($"H16 {tws,4:0} kt  off: {off.Kt,5:0.00} kt heel {off.Heel,6:0.0}° resid {off.Resid,6:0.0} N fric {off.Fric,6:0.0} N"
                    + $"  | on: {on.Kt,5:0.00} kt heel {on.Heel,6:0.0}° resid {on.Resid,6:0.0} N fric {on.Fric,6:0.0} N");
                Assert.IsFalse(on.Capsized, $"{tws} kt capsized");
                if (tws <= 6) Assert.AreEqual(off.Kt, on.Kt, 0.1, $"{tws} kt: both hulls down, same speed");
                else Assert.LessOrEqual(on.Kt, off.Kt + 0.1, $"{tws} kt: per-hull wave drag is never cheaper");
                if (tws >= 13) Assert.Greater(on.Resid, 1.1 * off.Resid, $"{tws} kt: windward hull flying, the loaded lee hull makes more wave drag");
            }
        }
    }
}

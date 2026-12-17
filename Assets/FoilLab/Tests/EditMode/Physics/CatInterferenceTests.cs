// CatInterferenceTests.cs — Realism.HullInterference: Insel/Molland catamaran wave-interference factor τ(Fn, s/L), faded out when a hull flies.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class CatInterferenceTests
    {
        const double H = 1.0 / 120.0;

        [Test]
        public void Tau_PeaksInHumpRegion_ZeroAtHighFn()
        {
            double best = -1, bestFn = 0;
            for (double fn = 0.1; fn <= 1.2; fn += 0.01) { double t = FoilSim.InterferenceFactor(fn, 0.4); if (t > best) { best = t; bestFn = fn; } }
            Assert.That(bestFn, Is.InRange(0.38, 0.52));
            Assert.That(best, Is.InRange(0.2, 0.5));
            Assert.That(Math.Abs(FoilSim.InterferenceFactor(1.0, 0.4)), Is.LessThan(0.02));
            Assert.That(Math.Abs(FoilSim.InterferenceFactor(0.1, 0.4)), Is.LessThan(0.02));
            Assert.That(FoilSim.InterferenceFactor(0.78, 0.4), Is.LessThan(0).And.GreaterThan(-0.15));
        }

        [Test]
        public void Tau_LargerForCloserHulls()
        {
            double a = FoilSim.InterferenceFactor(0.45, 0.2), b = FoilSim.InterferenceFactor(0.45, 0.3), c = FoilSim.InterferenceFactor(0.45, 0.4), d = FoilSim.InterferenceFactor(0.45, 0.5);
            Assert.Greater(a, b); Assert.Greater(b, c); Assert.Greater(c, d); Assert.Greater(d, 0);
        }

        [Test]
        public void Weight_ZeroWhenOneHullFlies_OneWhenEqual()
        {
            Assert.AreEqual(0, FoilSim.InterferenceWeight(5000, 0), 1e-12);
            Assert.AreEqual(0, FoilSim.InterferenceWeight(0, 0), 1e-12);
            Assert.AreEqual(1, FoilSim.InterferenceWeight(3000, 3000), 1e-12);
            Assert.That(FoilSim.InterferenceWeight(3000, 1500), Is.InRange(0.1, 0.9));
        }

        [Test]
        public void Hobie16_Interference_On_ParamDefaultOffElsewhere()
        {
            Assert.AreEqual(1.0, BoatClasses.Create("hobie16").Realism.HullInterference);
            Assert.AreEqual(0.0, new RealismParams().HullInterference);
        }

        struct Avg { public double Kt, Resid; public bool Capsized; }

        static Avg Run(double tws, double twa, double interf)
        {
            var c = new SimControls { Tws = tws, Twa = twa, MainSheet = twa < 80 ? 70 : 75, JibSheet = twa < 80 ? 70 : 75, CrewMode = CrewMode.Trapeze, CrewX = -0.8, SmallCatRealistic = true, CrewMassOverride = 80 };
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 4, Model = PhysicsModel.Realism });
            s.Boat.Realism.HullInterference = interf;
            var cm = new CatamaranCrewModel(); cm.Reset(s.Boat, 1, CrewMode.Trapeze, -0.85);
            var a = new Avg(); int nAvg = 0, n = (int)(40 / H);
            for (int i = 0; i < n; i++)
            {
                cm.Step(s.Boat, s.St.TackSide, new CatamaranCrewCommand { AutoCrossOnTack = true }, H);
                s.DirectCrew = cm.ToDirectCrewInput(s.Boat);
                s.Step(H);
                if (i * H < 20) continue;
                a.Kt += s.Out.SpeedKt; a.Resid += s.Out.ResidDrag; nAvg++; a.Capsized |= s.Out.Capsized;
            }
            a.Kt /= nAvg; a.Resid /= nAvg;
            return a;
        }

        [Test]
        public void Hobie16_BothHullsDown_PaysInterference_Slightly()
        {
            var off = Run(6, 100, 0); var on = Run(6, 100, 1);
            Console.WriteLine($"6 kt TWS: off {off.Kt:0.00} kt resid {off.Resid:0.0} N | on {on.Kt:0.00} kt resid {on.Resid:0.0} N");
            Assert.Greater(on.Resid, off.Resid * 1.03);
            Assert.LessOrEqual(on.Kt, off.Kt + 0.02);
            Assert.Less(on.Kt, off.Kt + 0.02);
        }

        [Test]
        public void Hobie16_SpeedTable()
        {
            foreach (var twa in new[] { 50.0, 110.0 })
                foreach (var tws in new[] { 6.0, 8.0, 10.0, 12.0, 16.0 })
                {
                    var off = Run(tws, twa, 0); var on = Run(tws, twa, 1);
                    Console.WriteLine($"TWA {twa,3:0} TWS {tws,3:0}: off {off.Kt,5:0.00} kt resid {off.Resid,6:0.0} | on {on.Kt,5:0.00} kt resid {on.Resid,6:0.0}{(on.Capsized ? " CAPSIZED" : "")}");
                    Assert.IsFalse(on.Capsized);
                }
        }
    }
}

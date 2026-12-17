// RudderLoadTests.cs — the Hobie 16's tiller load (hinge moment of the plain rudder blades), the trail angle a released tiller
// drifts to, and ventilation of the plain blades (Rudder.VentAlphaDeg). Pure C#, headless FoilSim at 1/120 s.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class RudderLoadTests
    {
        const double H = 1.0 / 120.0;

        static FoilSim Make(double tws, double twa, double sheet)
        {
            var c = new SimControls { Tws = tws, Twa = twa, MainSheet = sheet, JibSheet = sheet, CrewMode = CrewMode.Trapeze, CrewX = -0.3, SmallCatRealistic = true, CrewMassOverride = 80, TwoUp = TwoUp.Always };
            return new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 3, Model = PhysicsModel.Realism });
        }

        struct Avg { public double Kt, Force, Hinge, Delta, Trail, Heel, Twa, TwaMin, TwaMax; public int VentSteps, N; public bool Capsized; }

        // run `secs`, averaging the last `avgFrom` seconds
        static Avg Run(FoilSim s, double secs, double avgFrom, Action<double> each = null)
        {
            var a = new Avg { TwaMin = 999, TwaMax = -999 };
            for (int i = 0; i < (int)(secs / H); i++)
            {
                double t = i * H; each?.Invoke(t);
                s.Step(H);
                a.Capsized |= s.Out.Capsized;
                if (t < avgFrom) continue;
                var o = s.Out;
                a.Kt += o.SpeedKt; a.Force += Math.Abs(o.TillerForceN); a.Hinge += Math.Abs(o.RudderHingeNm); a.Delta += o.RudderDeg;
                a.Trail += double.IsNaN(o.RudderTrailDeg) ? 0 : o.RudderTrailDeg; a.Heel += -s.St.Ph * s.St.TackSide * SimMath.R2D; a.Twa += o.TwaTrue;
                a.TwaMin = Math.Min(a.TwaMin, o.TwaTrue); a.TwaMax = Math.Max(a.TwaMax, o.TwaTrue);
                if (o.VentRudder[0] || o.VentRudder[1]) a.VentSteps++;
                a.N++;
            }
            double n = Math.Max(1, a.N);
            a.Kt /= n; a.Force /= n; a.Hinge /= n; a.Delta /= n; a.Trail /= n; a.Heel /= n; a.Twa /= n;
            return a;
        }

        [Test]
        public void TillerLoad_GrowsWithBreeze_AndIsHelmSized()
        {
            double prev = -1;
            foreach (var (tws, twa, sheet) in new[] { (8.0, 50.0, 90.0), (12.0, 50.0, 90.0), (18.0, 50.0, 85.0), (12.0, 90.0, 75.0), (18.0, 90.0, 70.0) })
            {
                var a = Run(Make(tws, twa, sheet), 50, 30);
                Console.WriteLine($"H16 {tws,4:0} kt TWA {twa,3:0}: {a.Kt,5:0.00} kt heel {a.Heel,5:0.0}° twa {a.Twa,5:0.0} helm {a.Delta,5:0.00}° trail {a.Trail,6:0.00}° hinge {a.Hinge,5:0.0} Nm tiller {a.Force,5:0.0} N ({a.Force / 9.81,4:0.0} kgf) vent {a.VentSteps}");
                Assert.IsFalse(a.Capsized);
                Assert.Less(a.Force, 120, "tiller load is a few kg at the extension, not a wrestling match");
                if (twa == 50) { Assert.Greater(a.Force, prev, $"{tws} kt: load grows with the breeze"); prev = a.Force; }
            }
        }

        [Test]
        public void ReleasedTiller_TrailsToWindward_RoundsHerUp()
        {
            var s = Make(12, 50, 90);
            Run(s, 30, 99);
            double twa0 = s.Out.TwaTrue, trail0 = s.Out.RudderTrailDeg, d0 = s.Out.RudderDeg;
            // hold the tiller where it is vs let it trail to its zero-moment angle (what a released tiller does)
            var hold = Make(12, 50, 90); Run(hold, 30, 99);
            hold.Ctl.Helm = HelmMode.Rudder; hold.Ctl.Rudder = d0;
            var a = Run(hold, 8, 7, null);
            s.Ctl.Helm = HelmMode.Rudder;
            var b = Run(s, 8, 7, t => s.Ctl.Rudder = double.IsNaN(s.Out.RudderTrailDeg) ? s.Out.RudderDeg : s.Out.RudderTrailDeg);
            Console.WriteLine($"start TWA {twa0:0.0} helm {d0:0.00} trail {trail0:0.00}; held {a.Twa:0.0} twa; trailing {b.Twa:0.0} twa, tiller now {s.Out.RudderDeg:0.00}");
            Assert.IsFalse(double.IsNaN(trail0));
            Assert.Less(b.Twa, a.Twa - 2, "a trailing tiller lets her round up (TWA falls) vs a held one");
        }

        [Test]
        public void PlainBlade_VentilatesAtHighAlpha_AndReattaches()
        {
            var s = Make(12, 50, 90);
            Run(s, 25, 99);
            s.Ctl.Helm = HelmMode.Rudder;
            bool vented = false; double maxK = 0;
            Run(s, 4, 99, t => { s.Ctl.Rudder = 30; vented |= s.Out.VentRudder[0] || s.Out.VentRudder[1]; maxK = Math.Max(maxK, Math.Max(s.St.VentRud[0].K, s.St.VentRud[1].K)); });
            Console.WriteLine($"hard over: vented {vented} maxK {maxK:0.00}, tiller {s.Out.RudderDeg:0.0}");
            Assert.IsTrue(vented, "a blade at high incidence near the surface ventilates");
            Run(s, 6, 99, t => s.Ctl.Rudder = 0);
            Console.WriteLine($"centred: vent {s.Out.VentRudder[0]}/{s.Out.VentRudder[1]}");
            Assert.IsFalse(s.Out.VentRudder[0] || s.Out.VentRudder[1], "reattaches at low alpha");
        }

        [Test]
        public void Upwind12kt_StillHoldsCourse()
        {
            var a = Run(Make(12, 50, 90), 60, 25);
            Console.WriteLine($"12 kt TWA 50: {a.Kt:0.00} kt twa {a.Twa:0.0} [{a.TwaMin:0.0}..{a.TwaMax:0.0}] helm {a.Delta:0.00}° vent {a.VentSteps}");
            Assert.IsFalse(a.Capsized);
            Assert.AreEqual(50, a.Twa, 6);
            Assert.Less(a.TwaMax - a.TwaMin, 12);
            Assert.Less(a.VentSteps, a.N / 10, "steady upwind helm does not ventilate");
        }
    }
}

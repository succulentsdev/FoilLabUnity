// Hobie16HighSpeedTests.cs — the H16 at speed, runnable offline (no UnityEngine): dynamic hull lift trims her a little bow-up
// past the hump instead of driving her bow down, so she reaches hard in 15–20 kt without pitchpoling (the Realism gate
// BeachCatSailsHardReaching, here with the realistic small-cat hull and the two-up weight both on and off).
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class Hobie16HighSpeedTests
    {
        const double H = 1.0 / 120;
        static readonly double[][] TT =
        {
            new double[] { 40, 92, 92 }, new double[] { 60, 86, 86 }, new double[] { 75, 84, 84 }, new double[] { 90, 80, 80 }, new double[] { 105, 74, 74 },
            new double[] { 120, 64, 62 }, new double[] { 140, 50, 46 }, new double[] { 160, 38, 34 }, new double[] { 180, 28, 24 },
        };
        static (double m, double j) TrimForTT(double twa)
        {
            double a = Math.Min(Math.Max(twa, 40), 180);
            for (int i = 1; i < TT.Length; i++)
                if (a <= TT[i][0]) { var p = TT[i - 1]; var q = TT[i]; double t = (a - p[0]) / (q[0] - p[0]); return (p[1] + (q[1] - p[1]) * t, p[2] + (q[2] - p[2]) * t); }
            return (28, 24);
        }
        static double ClampN(double v, double a, double b) => v < a ? a : v > b ? b : v;
        static void AutoTrim(FoilSim sim, double power = 1)
        {
            double tw = sim.Out.TwaTrue;
            var (om, oj) = TrimForTT(tw);
            if (tw < 35) om = 20 + (om - 20) * Math.Max(0, (tw - 20) / 15);
            double r = 60 * H;
            sim.SetControls(new ControlPatch { MainSheet = sim.Ctl.MainSheet + ClampN(6 + (om - 6) * power - sim.Ctl.MainSheet, -r, r), JibSheet = sim.Ctl.JibSheet + ClampN(6 + (oj - 6) * power - sim.Ctl.JibSheet, -r, r) });
        }

        [Test]
        public void Towed_SquatsThenRises_AndTrimsBowUpAtSpeed()
        {
            double Trim(double kt, out double ride)
            {
                var c = new SimControls { Tws = 0.01, Twa = 90, MainSheet = 0, JibSheet = 0, CrewMode = CrewMode.Tramp, CrewX = 0, SmallCatRealistic = true, CrewMassOverride = 80, TwoUp = TwoUp.Always };
                var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = kt * SimMath.KT, Model = PhysicsModel.Realism });
                double p = 0, r = 0; int n = 0;
                for (int i = 0; i < 20 / H; i++)
                {
                    s.St.U = kt * SimMath.KT; s.St.W = 0; s.St.R = 0; s.St.Ph = 0; s.St.P = 0;
                    s.Step(H);
                    if (i * H < 12) continue;
                    p += s.Out.Pitch; r += s.Out.Ride; n++;
                }
                ride = r / n; return p / n * SimMath.R2D;
            }
            double t0 = Trim(0, out double r0), t8 = Trim(8, out double r8), t20 = Trim(20, out double r20);
            Console.WriteLine($"towed: rest {t0:0.00}° {r0:0.000} m | 8 kt {t8:0.00}° {r8:0.000} m | 20 kt {t20:0.00}° {r20:0.000} m");
            Assert.Less(r8, r0 - 0.02, "she squats past the hump");
            Assert.Greater(r20, r8 + 0.03, "and rises again at speed");
            Assert.Greater(t20, t0 - 0.5, "no bow-down trim at speed");
        }

        [TestCase(TwoUp.Auto, false)]
        [TestCase(TwoUp.Auto, true)]
        [TestCase(TwoUp.Off, false)]
        [TestCase(TwoUp.Off, true)]
        public void ReachesHardWithoutPitchpoling(TwoUp twoUp, bool realistic)
        {
            // in 20 kt the crew sit right aft (CrewX -1), as real H16 sailors do; further forward, solo, she trips on her bow spray and pitchpoles
            foreach (var (tws, twa) in new[] { (15.0, 90.0), (15.0, 120.0), (20.0, 90.0), (20.0, 120.0) })
            {
                var c = new SimControls { Tws = tws, Twa = twa, MainSheet = 80, JibSheet = 80, CrewMode = CrewMode.Trapeze, CrewX = tws >= 18 ? -1 : -0.8, Foil = FoilType.J, TwoUp = twoUp, SmallCatRealistic = realistic, CrewMassOverride = realistic ? 80 : (double?)null };
                var s = new FoilSim("hobie16", c, null, new ResetOptions { Model = PhysicsModel.Realism });
                s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 4 });
                double minP = 0;
                for (int i = 0; i < 40 / H; i++) { s.Step(H); AutoTrim(s); if (i * H > 10) minP = Math.Min(minP, s.Out.Pitch); }
                Console.WriteLine($"{twoUp} realistic {realistic} {tws} kt / {twa}°: {s.Out.SpeedKt:0.0} kt, min pitch {minP * SimMath.R2D:0.0}°, capsized {s.Out.Capsized}");
                Assert.IsFalse(s.Out.Capsized, $"{tws} kt / {twa}°: capsized");
                Assert.Greater(s.Out.SpeedKt, 12, $"{tws} kt / {twa}°: speed");
                Assert.Greater(minP * SimMath.R2D, tws < 18 ? -12 : -18, $"{tws} kt / {twa}°: bow down");
            }
        }

        [Test]
        public void MainFetchesUpOnTheShroud_WhenFullyEasedDownwind()
        {
            double Main(double sheet)
            {
                var c = new SimControls { Tws = 18, Twa = 150, MainSheet = sheet, JibSheet = sheet, CrewMode = CrewMode.Trapeze, SmallCatRealistic = true, CrewMassOverride = 80, TwoUp = TwoUp.Auto };
                var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 4, Model = PhysicsModel.Realism });
                for (int i = 0; i < 20 / (1.0 / 120); i++) s.Step(1.0 / 120);
                return Math.Abs(s.Out.MainAngle) * SimMath.R2D;
            }
            double eased = Main(0), part = Main(25);
            Console.WriteLine($"18 kt / 150°: main at sheet 0 % {eased:0.0}°, 25 % {part:0.0}°");
            Assert.AreEqual(72, eased, 0.5, "fully eased, the main stops on the leeward shroud");
            Assert.Less(part, 68, "with some sheet on, the sheet holds it short of the shroud");
        }

        [TestCase(15.0, 135.0, 40.0, 12.0)]
        [TestCase(10.0, 120.0, 55.0, 8.5)]
        public void BroadReach_MakesChartSpeed(double tws, double twa, double main, double minKt)
        {   // empirical H16 chart (2-up, flat water): broad reach 10 kt → 8.5–10.5, 15 kt → 12–14
            var c = new SimControls { Tws = tws, Twa = twa, MainSheet = main, JibSheet = twa > 125 ? 40 : 70, CrewMode = CrewMode.Hike, CrewX = 0.8, SmallCatRealistic = true, CrewMassOverride = 80, TwoUp = TwoUp.Auto };
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 4, Model = PhysicsModel.Realism });
            double kt = 0; int n = 0;
            for (int i = 0; i < 45 * 120; i++) { s.Step(1.0 / 120); if (i > 25 * 120) { kt += s.Out.SpeedKt; n++; } }
            Console.WriteLine($"{tws} kt / {twa}°: {kt / n:0.0} kt");
            Assert.IsFalse(s.Out.Capsized);
            Assert.Greater(kt / n, minKt);
        }
    }
}

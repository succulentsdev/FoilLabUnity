// WhiteWaterTests.cs — white water from breaking power (WhiteWater, WakeWavePlanner.WhiteWater): calm at a walk, the old foam at
// Froude 0.5, more and softly limited above it, a churned stern wash at speed over a faint aerated one when slow, and no change
// to any stamp's push.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class WhiteWaterTests
    {
        const double L = 4.2;   // about a Hobie 14's wet length

        static double SpeedAt(double froude, double length = L) => froude * Math.Sqrt(9.81 * length);

        static WaterUniformDriver.HullFx Hull(double froude, double immersion = 0.15, double length = L) => new WaterUniformDriver.HullFx
        {
            Bow = new V3(length / 2, 0, 0), Stern = new V3(-length / 2, 0, 0), Fwd = new V3(1, 0, 0), Right = new V3(0, 0, 1),
            Immersion = immersion, Speed = SpeedAt(froude, length), HullSpeed = SpeedAt(0.4, length), HalfBeam = 0.2, Length = length,
            ShoulderBeam = 0.15, MidBeam = 0.2, ExitBeam = 0.16, SectionArea = 0.06, Wet = true,
        };

        [Test]
        public void PowerIsCalmWhenSlowOneAtFroudeHalfAndGrowsFast()
        {
            Assert.Zero(WhiteWater.Power(SpeedAt(0.15), L, 0.15), "no breaking at a walk");
            Assert.Less(WhiteWater.Power(SpeedAt(0.3), L, 0.15), 0.03, "about 2 % at Fr 0.3");
            Assert.AreEqual(1, WhiteWater.Power(SpeedAt(0.5), L, 0.15), 1e-12);
            double prev = 0;
            for (double fr = 0.2; fr <= 1.5; fr += 0.05)
            {
                double p = WhiteWater.Power(SpeedAt(fr), L, 0.15);
                Assert.GreaterOrEqual(p, prev, $"rises with speed (Fr {fr:0.00})");
                prev = p;
            }
            Assert.Greater(WhiteWater.Power(SpeedAt(0.8), L, 0.15), 4, "Fr 0.8: about four times the Fr 0.5 power");
            Assert.Zero(WhiteWater.Power(0, L, 0.15));
            Assert.Zero(WhiteWater.Power(SpeedAt(0.8), L, 0), "dry hull");
        }

        [Test]
        public void VisibleKeepsTheOldAmountAtOneAndLevelsOff()
        {
            Assert.AreEqual(0.4, WhiteWater.Visible(0.4), 1e-12);
            Assert.AreEqual(1, WhiteWater.Visible(1), 1e-12);
            Assert.Greater(WhiteWater.Visible(2), 1.5);
            Assert.Less(WhiteWater.Visible(1000), WhiteWater.Cap + 1e-9);
            Assert.Zero(WhiteWater.Visible(double.NaN));
        }

        [Test]
        public void SkimmingHullMakesLessFoamThanADeepOne()
        {
            var p = new WakeWavePlanner(false);
            var o = new WakeImpulse[32];
            p.BuildImpulses(new[] { Hull(0.9, 0.02) }, 1, Array.Empty<WakeSource>(), 0, o);
            double skim = o[p.MoundImpulses].Foam;
            p.BuildImpulses(new[] { Hull(0.9, 0.15) }, 1, Array.Empty<WakeSource>(), 0, o);
            Assert.Less(skim, 0.1 * o[p.MoundImpulses].Foam, "a hull lifting clear tapers its white water");
        }

        [Test]
        public void FlankFoamFollowsBreakingPowerAndPushIsUntouched()
        {
            var oldP = new WakeWavePlanner(false) { WhiteWater = 0 };
            var newP = new WakeWavePlanner(false) { WhiteWater = 1 };
            var a = new WakeImpulse[32];
            var b = new WakeImpulse[32];
            double slowWash = 0;
            foreach (double fr in new[] { 0.2, 0.3, 0.5, 0.9 })
            {
                var hull = new[] { Hull(fr) };
                int na = oldP.BuildImpulses(hull, 1, Array.Empty<WakeSource>(), 0, a);
                int nb = newP.BuildImpulses(hull, 1, Array.Empty<WakeSource>(), 0, b);
                int flank = oldP.MoundImpulses + oldP.FlankImpulses;
                Assert.AreEqual(flank, newP.MoundImpulses + newP.FlankImpulses);
                Assert.AreEqual(na, flank, "the old law has no stern wash");
                for (int i = 0; i < flank; i++)
                {
                    Assert.AreEqual(a[i].Accel, b[i].Accel, 1e-12, "same mound push");
                    Assert.AreEqual(a[i].AcrossAccel, b[i].AcrossAccel, 1e-12, "same flank push");
                }
                int s = newP.MoundImpulses;   // first flank stamp: the bow shoulder
                if (fr <= 0.3) Assert.Less(b[s].Foam, 0.2 * a[s].Foam, $"calm at Fr {fr}");
                if (fr == 0.5) Assert.AreEqual(a[s].Foam, b[s].Foam, 1e-9, "the old amount at Fr 0.5");
                if (fr == 0.9) Assert.Greater(b[s].Foam, 1.4 * a[s].Foam, "more fast");
                for (int i = flank; i < nb; i++)
                {
                    Assert.Zero(b[i].Accel, "the stern wash pushes nothing");
                    Assert.Zero(b[i].AcrossAccel);
                    Assert.Greater(b[i].Bub, b[i].Foam, "mostly bubbles: the turquoise wash");
                }
                Assert.AreEqual(1, newP.SternImpulses, $"a wash behind the stern at Fr {fr}");
                if (fr == 0.2) slowWash = b[flank].Bub;
                if (fr == 0.9) Assert.Greater(b[flank].Bub, 3 * slowWash, "the slow wash is faint next to the fast churn");
            }
        }

        [Test]
        public void SlowWashFadesInFromACrawlAndFloorsTheTrails()
        {
            Assert.Zero(WhiteWater.SlowWash(0.05), "none at a crawl");
            Assert.AreEqual(WhiteWater.SlowFloor, WhiteWater.SlowWash(0.22), 1e-12);
            Assert.AreEqual(WhiteWater.SlowFloor, WhiteWater.SlowWash(0.9), 1e-12, "a floor, not a peak");
            // a Hobie 16 (5 m wet) at 3 kt: Fr 0.22, no breaking power, but the trails still get the floor
            var h = Hull(1.543 / Math.Sqrt(9.81 * 5.04), 0.15, 5.04);
            Assert.Zero(WhiteWater.Power(h.Speed, 5.04, 0.15));
            Assert.AreEqual(WhiteWater.SlowFloor, WhiteWater.BoatVisible(new[] { h }, 1), 0.01);
            Assert.AreEqual(1, WhiteWater.BoatVisible(new[] { Hull(0.5) }, 1), 1e-9, "Fr 0.5 unchanged");
            var still = Hull(0.5); still.Speed = 0;
            Assert.Zero(WhiteWater.BoatVisible(new[] { still }, 1));
        }

        [Test]
        public void SternWashNeedsAnExitSection()
        {
            var p = new WakeWavePlanner(false);
            var hull = Hull(0.9);
            hull.ExitBeam = 0;
            var o = new WakeImpulse[32];
            p.BuildImpulses(new[] { hull }, 1, Array.Empty<WakeSource>(), 0, o);
            Assert.AreEqual(0, p.SternImpulses);
        }

        [Test]
        public void LocalFoamGainIsOneAtFroudeHalfAndNoChangeWhenOff()
        {
            Assert.AreEqual(1, WhiteWater.LocalFoamGain(new[] { Hull(0.2) }, 1, 0), 1e-12, "off: no change");
            Assert.Less(WhiteWater.LocalFoamGain(new[] { Hull(0.2) }, 1, 1), 0.01);
            Assert.AreEqual(1, WhiteWater.LocalFoamGain(new[] { Hull(0.5) }, 1, 1), 1e-9);
            Assert.LessOrEqual(WhiteWater.LocalFoamGain(new[] { Hull(1.5, 0.4) }, 1, 1), WhiteWater.Cap);
            var dry = Hull(0.9); dry.Wet = false;
            Assert.AreEqual(0, WhiteWater.LocalFoamGain(new[] { dry }, 1, 1), 1e-12, "no wet hull: no new compression foam either");
        }
    }
}

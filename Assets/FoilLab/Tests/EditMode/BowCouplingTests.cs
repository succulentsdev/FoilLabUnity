// BowCouplingTests.cs — the bow wave's waterline coupling (BowCoupling): it eases out when a hull lifts clear, passes a
// steady bow through untouched, spikes on a crest slam and settles, ignores a slow bow settling into a swell, and allocates
// nothing per frame.
using NUnit.Framework;
using FoilLab.Sim;

namespace FoilLab.Tests
{
    public class BowCouplingTests
    {
        const double Dt = 1.0 / 60;

        static HullEmitter Wet(double depth, double surge) => new HullEmitter
        {
            Wet = true, Immersion = 0.2, EntryDepth = depth, BowSurge = surge, Speed = surge, BowLocal = new V3(2, -0.1, 0),
        };

        static WaterUniformDriver.BowEntry Entry() => new WaterUniformDriver.BowEntry
        {
            Run = 1.2, Beam = 0.2, Spread = 0.2, Width = 0.3, Port = 0.1, Starboard = 0.1,
        };

        // One frame: sim step and render step together.
        static (WaterUniformDriver.BowEntry e, double strength, double pierce) Frame(BowCoupling c, HullEmitter s, ref double t, bool live = true)
        {
            t += Dt;
            var e = live ? Entry() : default;
            double strength = live ? 0.8 : 0, pierce = live ? 1 : 0;
            var bl = s.BowLocal;
            c.Step(0, s, t, Dt, 0, ref e, ref strength, ref bl, ref pierce);
            return (e, strength, pierce);
        }

        [Test]
        public void SteadyBowPassesThroughUnchanged()
        {
            var c = new BowCoupling(1);
            double t = 0;
            (WaterUniformDriver.BowEntry e, double strength, double pierce) f = default;
            for (int i = 0; i < 120; i++) f = Frame(c, Wet(0.15, 5), ref t);
            Assert.AreEqual(1, c.Fade(0), 1e-4);
            Assert.AreEqual(0, c.Slam(0), 1e-9);
            Assert.AreEqual(0.1, f.e.Port, 1e-5);
            Assert.AreEqual(0.8, f.strength, 1e-4);
        }

        [Test]
        public void LiftOutEbbsInsteadOfVanishing()
        {
            var c = new BowCoupling(1);
            double t = 0;
            for (int i = 0; i < 120; i++) Frame(c, Wet(0.15, 5), ref t);
            var dry = new HullEmitter { Wet = false, BowLocal = new V3(2.4, 0.1, 0) };
            double prev = 0.1;
            int frames = 0;
            while (frames < 300)
            {
                var f = Frame(c, dry, ref t, live: false);
                frames++;
                if (c.Fade(0) <= 0) { Assert.Zero(f.e.Run, "once faded out there is no bow wave"); break; }
                Assert.Greater(f.e.Run, 0, "the last wet shape is held while fading");
                Assert.LessOrEqual(f.e.Port, prev + 1e-12, "it only ebbs");
                Assert.Less(prev - f.e.Port, 0.1 * 0.2, "no frame drops more than a fifth of the shoulder");
                Assert.AreEqual(1, f.pierce, 1e-12, "the stem keeps its last pierce while the shoulder fades");
                prev = f.e.Port;
            }
            Assert.Less(frames * Dt, 1.5, "gone within a second and a half");
            Assert.Greater(frames, 6, "not dropped in one frame");
        }

        [Test]
        public void CrestSlamSpikesThenSettles()
        {
            var c = new BowCoupling(1);
            double t = 0;
            for (int i = 0; i < 60; i++) Frame(c, Wet(0.05, 5), ref t);
            var f = Frame(c, Wet(0.30, 5), ref t);   // the entry buries 0.25 m in one frame driving in at 5 m/s
            Assert.Greater(c.Slam(0), 0.9);
            Assert.Greater(f.e.Port, 0.1 * 1.6, "the shoulder lifts for the slam");
            for (int i = 0; i < 60; i++) Frame(c, Wet(0.30, 5), ref t);
            Assert.Less(c.Slam(0), 0.05, "settled after a second");
        }

        [Test]
        public void SlowSettleIsNoSlam()
        {
            var c = new BowCoupling(1);
            double t = 0;
            for (int i = 0; i < 60; i++) Frame(c, Wet(0.05, 0.6), ref t);
            Frame(c, Wet(0.30, 0.6), ref t);
            Assert.Less(c.Slam(0), 0.01);
        }

        [Test]
        public void SimSlamCountsOnlyWhileTheBowIsIn()
        {
            var c = new BowCoupling(1);
            var e = Entry(); double strength = 0.8, pierce = 1; var bl = new V3(2, 0, 0);
            c.Step(0, Wet(0.15, 5), 0.01, Dt, 1, ref e, ref strength, ref bl, ref pierce);
            Assert.Greater(c.Slam(0), 0.9);
            var d = new BowCoupling(1);
            var dry = new HullEmitter { Wet = false };
            e = default;
            d.Step(0, dry, 0.01, Dt, 1, ref e, ref strength, ref bl, ref pierce);
            Assert.Zero(d.Slam(0));
        }

        [Test]
        public void StepDoesNotAllocate()
        {
            var c = new BowCoupling(4);
            double t = 0;
            for (int i = 0; i < 30; i++) Frame(c, Wet(0.15, 5), ref t);
            var s = Wet(0.2, 5);
            long worst = 0;
            for (int i = 0; i < 200; i++)
            {
                t += Dt;
                var e = Entry(); double strength = 0.8, pierce = 1; var bl = s.BowLocal;
                long before = System.GC.GetAllocatedBytesForCurrentThread();
                c.Step(0, s, t, Dt, 0.3, ref e, ref strength, ref bl, ref pierce);
                long used = System.GC.GetAllocatedBytesForCurrentThread() - before;
                if (used > worst) worst = used;
            }
            Assert.Zero(worst);
        }
    }
}

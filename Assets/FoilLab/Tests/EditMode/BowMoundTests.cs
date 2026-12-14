// BowMoundTests.cs — the bow mound and amidships trough stamped into the wave-equation wake (BowMound): at steady speed
// they match the simulator's own hull dipole exactly (the V is unchanged), they ebb with the bow wave when a hull lifts
// clear, a crest slam heaps the mound (not the trough), and building them allocates nothing.
using System;
using NUnit.Framework;
using FoilLab.Sim;

namespace FoilLab.Tests
{
    public class BowMoundTests
    {
        static WaterUniformDriver.HullFx Hull(bool wet = true, double fade = 1, double slam = 0) => new WaterUniformDriver.HullFx
        {
            Bow = new V3(10, 0, 4), Stern = new V3(4, 0, 4), Fwd = new V3(1, 0, 0), Right = new V3(0, 0, 1),
            Immersion = wet ? 0.2 : 0, Speed = wet ? 6 : 0, Length = 6.2, HalfBeam = 0.4, Wet = wet, Fade = fade, Slam = slam,
        };

        [Test]
        public void SteadyHullMatchesTheSimulatorsOwnDipole()
        {
            var hulls = new[] { Hull() };
            var mine = new WakeImpulse[4];
            var theirs = new WakeImpulse[4];
            int n = new BowMound(3).Build(hulls, 1, 1.3, 0.15, mine);
            var planner = new WakeWavePlanner(false) { HullGain = 1.3, HullOsc = 0.15 };
            int m = planner.BuildImpulses(hulls, 1, Array.Empty<WakeSource>(), 0, theirs);
            Assert.AreEqual(2, n);
            Assert.AreEqual(m, n);
            for (int i = 0; i < n; i++)
            {
                Assert.AreEqual(theirs[i].X, mine[i].X, 1e-12);
                Assert.AreEqual(theirs[i].Z, mine[i].Z, 1e-12);
                Assert.AreEqual(theirs[i].RAlong, mine[i].RAlong, 1e-12);
                Assert.AreEqual(theirs[i].RAcross, mine[i].RAcross, 1e-12);
                Assert.AreEqual(theirs[i].Accel, mine[i].Accel, 1e-12);
                Assert.AreEqual(theirs[i].Foam, mine[i].Foam, 1e-12);
                Assert.AreEqual(theirs[i].Bub, mine[i].Bub, 1e-12);
                Assert.AreEqual(theirs[i].Osc, mine[i].Osc, 1e-12);
                Assert.AreEqual(theirs[i].OscRate, mine[i].OscRate, 1e-12);
            }
            Assert.Greater(mine[0].Accel, 0, "the bow heaps the water up");
            Assert.Less(mine[1].Accel, 0, "the trough presses it down");
        }

        [Test]
        public void LiftedHullEbbsWithTheBowWave()
        {
            var mound = new BowMound(3);
            var buf = new WakeImpulse[4];
            mound.Build(new[] { Hull() }, 1, 1, 0.15, buf);
            double wet = buf[0].Accel;
            int n = mound.Build(new[] { Hull(wet: false, fade: 0.5) }, 1, 1, 0.15, buf);
            Assert.AreEqual(2, n);
            Assert.AreEqual(0.5 * wet, buf[0].Accel, 1e-9 * wet);
            Assert.Zero(mound.Build(new[] { Hull(wet: false, fade: 0) }, 1, 1, 0.15, buf), "faded out: no stamp");
            Assert.Zero(mound.Build(new[] { Hull(wet: false, fade: 0.5) }, 1, 1, 0.15, buf), "and nothing comes back after");
        }

        [Test]
        public void SlamHeapsTheMoundNotTheTrough()
        {
            var calm = new WakeImpulse[4];
            var slam = new WakeImpulse[4];
            new BowMound(3).Build(new[] { Hull() }, 1, 1, 0.15, calm);
            new BowMound(3).Build(new[] { Hull(slam: 1) }, 1, 1, 0.15, slam);
            Assert.AreEqual(1.6 * calm[0].Accel, slam[0].Accel, 1e-9);
            Assert.AreEqual(calm[1].Accel, slam[1].Accel, 1e-12);
        }

        [Test]
        public void BuildDoesNotAllocate()
        {
            var mound = new BowMound(3);
            var hulls = new[] { Hull(), Hull(), Hull(wet: false, fade: 0.4) };
            var buf = new WakeImpulse[6];
            mound.Build(hulls, 3, 1, 0.15, buf);
            long worst = 0;
            for (int i = 0; i < 100; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                mound.Build(hulls, 3, 1, 0.15, buf);
                long used = GC.GetAllocatedBytesForCurrentThread() - before;
                if (used > worst) worst = used;
            }
            Assert.Zero(worst);
        }
    }
}

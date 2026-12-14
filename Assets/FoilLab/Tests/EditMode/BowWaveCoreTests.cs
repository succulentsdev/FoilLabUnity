// BowWaveCoreTests.cs — the CPU half of the layered bow wave (BowWaveCore): the sheet keeps the height formula it had before
// the rewrite, spray and foam scale with speed and spike on a slam, nothing is thrown by a dry or flown hull or with the camera
// under water, the rings wrap, the soak wets fast and dries slowly, runs are deterministic, and a frame
// allocates nothing.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class BowWaveCoreTests
    {
        const double Dt = 1.0 / 60;

        static BowHull Hull(double speed, double immersion = 0.12, bool wet = true, double x = 0)
        {
            return new BowHull
            {
                Bow = new V3(x, 0, 0), Fwd = new V3(1, 0, 0), Right = new V3(0, 0, 1),
                Immersion = immersion, Speed = speed, HullSpeed = 4.5, HalfBeam = 0.6, Sharpness = 0.3, Length = 9,
                Live = true, Wet = wet,
            };
        }

        static BowWaveCore Run(BowHull h, double seconds, out double t, uint seed = 7, bool hidden = false, BowWaveCore core = null, double t0 = 0)
        {
            core = core ?? new BowWaveCore(new Mulberry32(seed));
            var hulls = new BowHull[BowWaveCore.MaxHulls];
            t = t0;
            int n = (int)Math.Round(seconds / Dt);
            for (int i = 0; i < n; i++)
            {
                t += Dt;
                var e = h; e.Bow = new V3(h.Bow.x + h.Speed * (t - t0), 0, 0);
                hulls[0] = e;
                core.Step(Dt, t, hulls, 1, hidden);
            }
            return core;
        }

        [Test]
        public void SheetHeightFormulaIsUnchanged()
        {
            // the pre-rewrite BowSheetView target: 0.4 · U²/2g · immersion · Froude smoothstep · fineness · size, capped at 0.1 L
            var h = Hull(4.0);
            double g = 9.81, head = 16.0 / (2 * g);
            double immK = Math.Min(1.5, 0.12 / (0.04 * 9 + 0.05));
            double x = Math.Clamp((4.0 / 4.5 - 0.25) / 0.65, 0, 1), fr = x * x * (3 - 2 * x);
            double expect = Math.Min(0.4 * head * immK * fr * (1 - 0.4 * 0.3) * Math.Sqrt(9 / 4.3), 0.9);
            Assert.That(BowWaveCore.TargetHeight(h, 1), Is.EqualTo(expect).Within(1e-12));
            Assert.That(BowWaveCore.TargetHeight(Hull(4.0, wet: false), 1), Is.EqualTo(0));
            var dead = h; dead.Live = false;
            Assert.That(BowWaveCore.TargetHeight(dead, 1), Is.EqualTo(0));
        }

        [Test]
        public void SheetEasesTowardTarget()
        {
            var core = Run(Hull(4.0), 2.0, out _);
            Assert.That(core.H[0], Is.EqualTo(BowWaveCore.TargetHeight(Hull(4.0), 1)).Within(0.01));
            Assert.That(core.Amp[0], Is.GreaterThan(0.95));
            Assert.That(core.Wing(0, 1).Valid && core.Wing(0, -1).Valid, Is.True);
        }

        [Test]
        public void SprayAndFoamScaleWithSpeed()
        {
            var slow = Run(Hull(2.2), 3.0, out _);
            var fast = Run(Hull(4.4), 3.0, out _);
            Assert.That(fast.Drops.Emitted, Is.GreaterThan(slow.Drops.Emitted * 2));
            Assert.That(fast.Foam.Emitted, Is.GreaterThan(slow.Foam.Emitted));
            Assert.That(fast.Mist.Emitted, Is.GreaterThan(slow.Mist.Emitted));
            Assert.That(fast.Drops.Emitted, Is.GreaterThan(500));
        }

        [Test]
        public void NothingThrownWhenDryFlownOrUnderWater()
        {
            foreach (var core in new[] { Run(Hull(4.4, wet: false), 2, out _), Run(Hull(4.4, immersion: 0), 2, out _), Run(Hull(4.4), 2, out _, hidden: true) })
            {
                Assert.That(core.Drops.Emitted + core.Foam.Emitted + core.Mist.Emitted, Is.EqualTo(0));
                Assert.That(core.Soak[0], Is.LessThan(1e-6));
                Assert.That(core.Wing(0, 1).Valid, Is.False);
            }
        }

        [Test]
        public void SlamSpikesTheSpray()
        {
            // steady, then the bow drives 0.25 m deeper in 0.15 s (into a swell)
            var a = Run(Hull(4.4), 2.0, out double t, seed: 3);
            var b = Run(Hull(4.4), 2.0, out _, seed: 3);
            int a0 = a.Drops.Emitted, b0 = b.Drops.Emitted;
            var hulls = new BowHull[BowWaveCore.MaxHulls];
            double tb = t;
            for (int i = 0; i < 18; i++)
            {
                t += Dt; tb += Dt;
                var e = Hull(4.4); e.Bow = new V3(4.4 * t, 0, 0);
                hulls[0] = e; a.Step(Dt, t, hulls, 1, false);
                var s = Hull(4.4, immersion: 0.12 + Math.Min(0.25, 0.25 * (i + 1) / 9.0)); s.Bow = e.Bow;
                hulls[0] = s; b.Step(Dt, tb, hulls, 1, false);
            }
            Assert.That(b.Slam[0], Is.GreaterThan(0.5));
            Assert.That(a.Slam[0], Is.LessThan(1e-6));
            Assert.That(b.Drops.Emitted - b0, Is.GreaterThan(1.5 * (a.Drops.Emitted - a0)));
        }

        [Test]
        public void SprayInheritsPartOfTheHullVelocity()
        {
            var core = Run(Hull(4.4), 1.0, out _);
            var r = core.Drops;
            double sum = 0; int n = 0;
            for (int i = 0; i < r.Max; i++)
            {
                if (r.P[i * 4] < 0) continue;
                sum += r.Vel[i * 3]; n++;
            }
            Assert.That(n, Is.GreaterThan(100));
            double mean = sum / n / 4.4;   // forward velocity kept, as a fraction of the boat's
            Assert.That(mean, Is.InRange(0.35, 0.75));
        }

        [Test]
        public void SoakWetsFastAndDriesSlowly()
        {
            var core = Run(Hull(4.4), 0.6, out double t);
            Assert.That(core.Soak[0], Is.GreaterThan(0.5));
            Assert.That(core.SoakHeight[0], Is.GreaterThan(0.08));
            Assert.That(core.SoakLength[0], Is.GreaterThan(0.3));
            double wet = core.Soak[0];
            Run(Hull(0.0, wet: false), 1.0, out _, core: core, t0: t);
            Assert.That(core.Soak[0], Is.InRange(wet * 0.6, wet * 0.95));   // ~4 s to dry
        }

        [Test]
        public void RingsWrapAndTrackDirtySlots()
        {
            var r = new BowParticleRing(8);
            for (int i = 0; i < 11; i++) r.Emit(new V3(i, 0, 0), new V3(0, 0, 0), i * 0.1, 0.5, 0.1, 0.5, 0, 0, 0, 0);
            Assert.That(r.Pos[0], Is.EqualTo(8f));   // the ninth overwrote slot 0
            Assert.That(r.DirtyLo, Is.EqualTo(0)); Assert.That(r.DirtyHi, Is.EqualTo(7));
            Assert.That(r.LiveAt(1.05), Is.EqualTo(5));   // births 0.6 … 1.0 still within 0.5 s
        }

        [Test]
        public void Deterministic()
        {
            var a = Run(Hull(4.4), 1.5, out _, seed: 11);
            var b = Run(Hull(4.4), 1.5, out _, seed: 11);
            Assert.That(a.Drops.Emitted, Is.EqualTo(b.Drops.Emitted));
            Assert.That(a.Foam.Pos, Is.EqualTo(b.Foam.Pos));
            Assert.That(a.Drops.Vel, Is.EqualTo(b.Drops.Vel));
        }

        [Test]
        public void CrestFoamBreaksInBursts()
        {
            // the noise gate along the bow and in time: emission per frame varies, rather than a steady wall
            var core = new BowWaveCore(new Mulberry32(5));
            var hulls = new BowHull[BowWaveCore.MaxHulls];
            double t = 0; int prev = 0, min = int.MaxValue, max = 0;
            for (int i = 0; i < 600; i++)
            {
                t += Dt; var e = Hull(4.4); e.Bow = new V3(4.4 * t, 0, 0); hulls[0] = e;
                core.Step(Dt, t, hulls, 1, false);
                if (i < 120) { prev = core.Foam.Emitted; continue; }
                if (i % 15 == 14) { int d = core.Foam.Emitted - prev; prev = core.Foam.Emitted; min = Math.Min(min, d); max = Math.Max(max, d); }
            }
            Assert.That(max, Is.GreaterThan(0));
            Assert.That(max, Is.GreaterThan(min * 2 + 1));
        }

        [Test]
        public void StepDoesNotAllocate()
        {
            var core = Run(Hull(4.4), 1.0, out double t);
            var hulls = new BowHull[BowWaveCore.MaxHulls];
            hulls[0] = Hull(4.4); hulls[1] = Hull(4.0, x: 0, immersion: 0.1);
            core.Step(Dt, t + Dt, hulls, 2, false);
            // Measured around each call, so the test's own loop (which the
            // runtime may recompile mid-run) never counts against Step.
            long bytes = 0;
            for (int i = 0; i < 300; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                core.Step(Dt, t + (i + 2) * Dt, hulls, 2, false);
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }
            Assert.That(bytes, Is.EqualTo(0));
        }
    }
}

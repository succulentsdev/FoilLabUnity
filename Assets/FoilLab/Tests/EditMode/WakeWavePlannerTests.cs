// WakeWavePlannerTests.cs — the CPU half of the wave-equation wake: stability (Courant ≤ 0.5), the whole-texel window,
// the hull dipoles (none for a hull clear of the water) and the point sources taken from the driver.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class WakeWavePlannerTests
    {
        static WaterUniformDriver.HullFx Hull(double x, double z, double immersion, bool wet = true, double speed = 8) => new WaterUniformDriver.HullFx
        {
            Bow = new V3(x + 5, 0, z), Stern = new V3(x - 5, 0, z), Fwd = new V3(1, 0, 0), Right = new V3(0, 0, 1),
            Immersion = immersion, Speed = speed, HullSpeed = 4, HalfBeam = 1.5, Sharpness = 0.3, Length = 10, Wet = wet,
        };

        [Test]
        public void ShearTracksWetSectionsAndStopsAtLiftOff()
        {
            var p = new WakeWavePlanner(false);
            var hull = Hull(0, 0, 0.2);
            hull.MidBeam = 0.6;
            var output = new WakeImpulse[32];
            int n = p.BuildImpulses(new[] { hull }, 1, Array.Empty<WakeSource>(), 0, output);
            Assert.AreEqual(4, n);
            Assert.AreEqual(1.2, Math.Abs(output[2].Z - output[3].Z), 1e-6);
            Assert.Greater(output[2].Foam, 0);
            Assert.Zero(output[1].Bub);
            // The test hull points along +X, so the transverse axis of the aft-facing stamps is -Z.
            Assert.Less(output[2].AcrossAccel * output[2].Z, 0);
            Assert.AreEqual(-output[2].AcrossAccel, output[3].AcrossAccel);
            p.Plan(WakeWavePlanner.DT, 0, 0, 2, output.AsSpan(0, n));
            Assert.AreEqual(output[2].AcrossAccel * WakeWavePlanner.DT * WakeWavePlanner.DT,
                p.Stamps[2 * 12 + 7], 1e-9);
            hull.Wet = false;
            hull.Fade = 1;
            Assert.Zero(p.BuildImpulses(new[] { hull }, 1, Array.Empty<WakeSource>(), 0, output));
        }

        [Test]
        public void WakeSamplingPreservesSignAcrossGridShiftsAndRejectsBadData()
        {
            var wake = new FoilLab.Sim.WakeSurface(8);
            wake.WriteBuffer[36] = 1;
            wake.Publish(0, 0, 1, 0, 1);
            Assert.That(wake.Sample(4.5, 4.5, 0.05), Is.InRange(0.2, 0.22));
            wake.WriteBuffer[35] = -1;
            wake.Publish(1, 0, 1, 0.05, 1);
            Assert.AreEqual(0, wake.Sample(4.5, 4.5, 0.075), 1e-6);
            Assert.Less(wake.Sample(4.5, 4.5, 0.11), 0);
            Assert.Zero(wake.Sample(4.5, 4.5, 0.4));
            wake.WriteBuffer[36] = float.NaN;
            wake.Publish(0, 0, 1, 0.5, 1);
            Assert.Zero(wake.Sample(4.5, 4.5, 0.6));
        }

        [Test]
        public void WindowIs120MetresOf512Texels()
        {
            var p = new WakeWavePlanner(small: false);
            Assert.AreEqual(512, p.N);
            Assert.AreEqual(120.0, p.W, 1e-12);
            Assert.AreEqual(120.0 / 512, p.Dx, 1e-12);
        }

        [Test]
        public void CourantNumberNeverPassesHalf()
        {
            var p = new WakeWavePlanner(small: false);
            foreach (double c in new[] { 0.0, 1, 4, 10, 30, 100 })
            {
                p.Plan(1 / 60.0, 0, 0, c, ReadOnlySpan<WakeImpulse>.Empty);
                Assert.LessOrEqual(Math.Sqrt(p.C2), WakeWavePlanner.MaxCourant + 1e-12, "c = " + c);
                Assert.Greater(p.C2, 0);
            }
            p.Plan(1 / 60.0, 0, 0, 4, ReadOnlySpan<WakeImpulse>.Empty);
            Assert.AreEqual(4.0, p.WaveSpeed, 1e-12, "a slow wave is used as given");
        }

        [Test]
        public void WindowMovesInWholeTexelsAndClearsOnAJump()
        {
            var p = new WakeWavePlanner(small: false);
            p.Plan(1 / 60.0, 10, 20, 3, ReadOnlySpan<WakeImpulse>.Empty);
            Assert.IsTrue(p.ClearPending, "first frame starts from calm water");
            p.ClearPending = false;
            double ox = p.OriginX, oz = p.OriginZ;
            Assert.AreEqual(Math.Round(ox / p.Dx), ox / p.Dx, 1e-9);
            p.Plan(1 / 60.0, 10 + 3.4 * p.Dx, 20 - 1.2 * p.Dx, 3, ReadOnlySpan<WakeImpulse>.Empty);
            Assert.AreEqual(3, p.ShiftX);
            Assert.AreEqual(-1, p.ShiftZ);
            Assert.AreEqual(ox + 3 * p.Dx, p.OriginX, 1e-9);
            Assert.AreEqual(oz - p.Dx, p.OriginZ, 1e-9);
            Assert.GreaterOrEqual(p.Substeps, 1, "a window move always runs a substep");
            Assert.IsFalse(p.ClearPending);
            p.Plan(1 / 60.0, 10 + 500, 20, 3, ReadOnlySpan<WakeImpulse>.Empty);
            Assert.IsTrue(p.ClearPending, "a jump past half the window starts again");
            Assert.AreEqual(0, p.ShiftX);
        }

        [Test]
        public void SubstepsAreFixedAt90HzAndCapped()
        {
            var p = new WakeWavePlanner(small: false);
            int total = 0;
            for (int i = 0; i < 60; i++) { p.Plan(1 / 60.0, 0, 0, 3, ReadOnlySpan<WakeImpulse>.Empty); total += p.Substeps; }
            Assert.AreEqual(90, total, 1);
            p.Plan(1.0, 0, 0, 3, ReadOnlySpan<WakeImpulse>.Empty);
            Assert.AreEqual(WakeWavePlanner.MaxSubsteps, p.Substeps, "a long frame does not stall");
        }

        [Test]
        public void WetHullIsABalancedDipoleAndADryHullMakesNothing()
        {
            var p = new WakeWavePlanner(small: false);
            var hulls = new[] { Hull(0, 0, 0.3), Hull(0, 4, 0.0), Hull(0, -4, 0.3, wet: false) };
            var outp = new WakeImpulse[WakeWavePlanner.MaxStamps];
            int n = p.BuildImpulses(hulls, hulls.Length, Array.Empty<WakeSource>(), 0, outp);
            Assert.AreEqual(2, n, "only the wet hull stamps");
            Assert.Greater(outp[0].Accel, 0, "the water heaps up at the bow");
            Assert.Less(outp[1].Accel, 0, "and drops behind it");
            Assert.AreEqual(0, outp[0].Accel + outp[1].Accel, 1e-12, "no net push: the wake leaves the mean level alone");
            Assert.Greater(outp[0].X, outp[1].X, "crest ahead of the trough");
            Assert.AreEqual(0, outp[0].Z, 1e-12);
        }

        [Test]
        public void ImpulseGrowsWithImmersionAndStopsWhenTheHullLifts()
        {
            var p = new WakeWavePlanner(small: false);
            var outp = new WakeImpulse[WakeWavePlanner.MaxStamps];
            double prev = 0;
            foreach (double imm in new[] { 0.02, 0.06, 0.12 })
            {
                Assert.AreEqual(2, p.BuildImpulses(new[] { Hull(0, 0, imm) }, 1, Array.Empty<WakeSource>(), 0, outp));
                Assert.Greater(outp[0].Accel, prev);
                prev = outp[0].Accel;
            }
            Assert.AreEqual(0, p.BuildImpulses(new[] { Hull(0, 0, 0) }, 1, Array.Empty<WakeSource>(), 0, outp));
        }

        [Test]
        public void DriverHullStandInsAreDroppedAndFoilSourcesKept()
        {
            var p = new WakeWavePlanner(small: false);
            var src = new[]
            {
                new WakeSource { Id = (5 << 24) | 1, X = 1, Z = 0, R = 0.3, Push = -20, Foam = 1, Bub = 1 },   // bow-wave crest
                new WakeSource { Id = (2 << 24) | 1, X = 2, Z = 0, R = 0.3, Push = 10, Foam = 1, Bub = 1 },    // hull contact
                new WakeSource { Id = (1 << 24) | 7, X = 3, Z = 1, R = 0.17, Push = 24, Foam = 13, Bub = 12, Osc = 0.65 }, // strut
            };
            var outp = new WakeImpulse[WakeWavePlanner.MaxStamps];
            int n = p.BuildImpulses(Array.Empty<WaterUniformDriver.HullFx>(), 0, src, src.Length, outp);
            Assert.AreEqual(1, n);
            Assert.AreEqual(3, outp[0].X, 1e-12);
            Assert.AreEqual(-24, outp[0].Accel, 1e-12, "the driver's push presses the surface down");
        }

        [Test]
        public void StampsAreInWindowTexelsAndKeepTheirTotalPush()
        {
            var p = new WakeWavePlanner(small: false);
            var imp = new[] { new WakeImpulse { X = 0, Z = 0, DirX = 1, RAlong = 0.1, RAcross = 0.1, Accel = 10 } };
            p.Plan(2.5 * WakeWavePlanner.DT, 0, 0, 3, imp);
            Assert.AreEqual(2, p.Substeps);
            int b = (1 * WakeWavePlanner.MaxStamps) * WakeWavePlanner.Vec4PerStamp * 4;   // last substep, stamp 0
            Assert.AreEqual(-p.OriginX / p.Dx, p.Stamps[b], 1e-3);
            Assert.AreEqual(-p.OriginZ / p.Dx, p.Stamps[b + 1], 1e-3);
            Assert.AreEqual(1.2, p.Stamps[b + 2], 1e-6, "narrower than the grid: widened to 1.2 texels");
            double area = Math.Pow(Math.Max(0.1 / p.Dx, 0.3), 2) / (1.2 * 1.2);
            Assert.AreEqual(10 * area * WakeWavePlanner.DT * WakeWavePlanner.DT, p.Stamps[b + 6], 1e-9);
        }

        [Test]
        public void PlanningAllocatesNothingOnceWarm()
        {
            var p = new WakeWavePlanner(small: false);
            var hulls = new[] { Hull(0, 0, 0.3), Hull(0, 4, 0.3) };
            for (int i = 0; i < hulls.Length; i++)
            {
                hulls[i].ShoulderBeam = 0.35;
                hulls[i].MidBeam = 0.6;
                hulls[i].ExitBeam = 0.45;
            }
            var src = new[] { new WakeSource { Id = (1 << 24) | 7, X = 3, Z = 1, R = 0.17, Push = 24, Foam = 13, Bub = 12 } };
            var outp = new WakeImpulse[WakeWavePlanner.MaxStamps];
            double x = 0;
            void Frame()
            {
                x += 0.15;
                int n = p.BuildImpulses(hulls, hulls.Length, src, src.Length, outp);
                p.Plan(1 / 60.0, x, 0, 3, new ReadOnlySpan<WakeImpulse>(outp, 0, n));
            }
            for (int i = 0; i < 10; i++) Frame();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) Frame();
            // Capture before NUnit boxes the expected value.
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocated, "bytes allocated by 200 warm frames");
        }
    }
}

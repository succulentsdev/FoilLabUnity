using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    /// <summary>FoilSim.Moor: lines hold a tied boat near her slip without blowing up, fenders stop a hull at the dock, an empty
    /// Mooring leaves the step bit for bit, and the mooring forces allocate nothing.</summary>
    public class MooringTests
    {
        const double H = 1.0 / FoilSim.Hz;

        static FoilSim Make(string cls, PhysicsModel model, double twa, double u0)
        {
            var c = new SimControls { Tws = 10, Twa = twa, MainSheet = 0, JibSheet = 0, JibFurl = 0, Helm = HelmMode.Rudder, Rudder = 0 };
            return new FoilSim(cls, c, null, new ResetOptions { Model = model, U0 = u0, Px = 0, Pz = 0 });
        }

        static void WorldOf(FoilSim s, double x, double z, out double wx, out double wz)
        {
            double c = Math.Cos(s.St.Psi), n = Math.Sin(s.St.Psi);
            wx = s.St.Px + x * c + z * n; wz = s.St.Pz - x * n + z * c;
        }

        static void TiedHoldsHerInTheSlip(string cls, PhysicsModel model, double twa = 90)
        {
            var s = Make(cls, model, twa, 0);
            double L = s.Boat.Hull.Length, hb = s.Boat.Hull.BeamOverall * 0.5;
            // cleats on a dock 2.5 m off her starboard side, abreast of the bow and the stern
            WorldOf(s, 0.45 * L, hb + 2.5, out double bx, out double bz);
            WorldOf(s, -0.45 * L, hb + 2.5, out double sx, out double sz);
            s.Moor.Tie(0, new V3(0.45 * L, 0.4, hb * 0.6), bx, 0.6, bz, 3.5, 2.0);
            s.Moor.Tie(1, new V3(-0.45 * L, 0.4, hb * 0.6), sx, 0.6, sz, 3.5, 2.0);
            double x0 = s.St.Px, z0 = s.St.Pz, maxT = 0, maxD = 0;
            for (int i = 0; i < FoilSim.Hz * 60; i++)
            {
                var o = s.Step(H);
                Assert.That(double.IsNaN(o.Px + o.Pz + o.Roll + o.Pitch), Is.False, $"{cls}/{model} finite at step {i}");
                maxT = Math.Max(maxT, Math.Max(s.Moor.Lines[0].Tension, s.Moor.Lines[1].Tension));
                maxD = Math.Max(maxD, Math.Sqrt((s.St.Px - x0) * (s.St.Px - x0) + (s.St.Pz - z0) * (s.St.Pz - z0)));
            }
            Assert.That(maxD, Is.LessThan(6), $"{cls}/{model}: she stays in the slip (drift {maxD:F2} m)");
            Assert.That(maxT, Is.GreaterThan(0), $"{cls}/{model}: the lines came taut");
            Assert.That(s.Moor.Lines[0].Length, Is.LessThan(2.8), $"{cls}/{model}: hauled in from 3.5 m slack");
            Assert.That(s.Out.Capsized, Is.False, $"{cls}/{model}: upright");
            Assert.That(Math.Abs(s.Out.SpeedKt), Is.LessThan(1.5), $"{cls}/{model}: at rest after a minute");
        }

        [Test] public void TiedF27Legacy() => TiedHoldsHerInTheSlip("corsairF27", PhysicsModel.Legacy);   // (Legacy rolls an eased Hobie 16 over from rest, tied or not)
        [Test] public void TiedHobie16Realism() => TiedHoldsHerInTheSlip("hobie16", PhysicsModel.Realism);
        [Test] public void TiedF27Realism() => TiedHoldsHerInTheSlip("corsairF27", PhysicsModel.Realism);

        static void FenderStopsTheBow(string cls, PhysicsModel model)
        {
            var s = Make(cls, model, 170, 1.5);   // eased right out, running: she drifts on into the dock
            double L = s.Boat.Hull.Length;
            WorldOf(s, 0.5 * L + 3.0 + 0.5, 0, out double cx, out double cz);   // a 1 m wide walkway 3 m ahead of the bow, square across her
            double ux = -Math.Sin(s.St.Psi), uz = -Math.Cos(s.St.Psi);   // along the walkway = her beam direction
            s.Moor.AddFender(cx, cz, ux, uz, 200, 0.5);   // long enough that sliding along it never runs off the end
            double fx = Math.Cos(s.St.Psi), fz = -Math.Sin(s.St.Psi);   // her forward direction (web world)
            double minGap = double.MaxValue; bool touched = false;
            for (int i = 0; i < FoilSim.Hz * 30; i++)
            {
                var o = s.Step(H);
                Assert.That(double.IsNaN(o.Px + o.Pz), Is.False);
                WorldOf(s, 0.5 * L, 0, out double bx, out double bz);
                double gap = (cx - bx) * fx + (cz - bz) * fz - 0.5;   // bow to the walkway's near face
                minGap = Math.Min(minGap, gap);
                touched |= s.Moor.Touching > 0;
            }
            Assert.That(touched, Is.True, $"{cls}/{model}: reached the dock");
            Assert.That(minGap, Is.GreaterThan(-0.35), $"{cls}/{model}: the bow stays out of the dock (min gap {minGap:F2} m)");
        }

        [Test] public void FenderHobie16Legacy() => FenderStopsTheBow("hobie16", PhysicsModel.Legacy);
        [Test] public void FenderHobie16Realism() => FenderStopsTheBow("hobie16", PhysicsModel.Realism);
        [Test] public void FenderF27Realism() => FenderStopsTheBow("corsairF27", PhysicsModel.Realism);

        [Test]
        public void EmptyMooringIsBitIdentical()
        {
            var a = Make("hobie16", PhysicsModel.Realism, 100, 3);
            var b = Make("hobie16", PhysicsModel.Realism, 100, 3);
            b.Moor.Tie(0, new V3(1, 0, 0), 5, 0, 5, 1, 1); b.Moor.UntieAll();
            b.Moor.AddFender(1000, 1000, 1, 0, 1, 1); b.Moor.ClearFenders();
            for (int i = 0; i < 600; i++)
            {
                var oa = a.Step(H); var ob = b.Step(H);
                Assert.That(ob.Px, Is.EqualTo(oa.Px)); Assert.That(ob.Pz, Is.EqualTo(oa.Pz)); Assert.That(ob.Roll, Is.EqualTo(oa.Roll));
            }
        }

        [Test]
        public void MooringAllocatesNothing()
        {
            var s = Make("hobie16", PhysicsModel.Realism, 90, 0);
            s.Moor.Tie(0, new V3(2, 0.4, 0.5), 3, 0.6, 3, 2, 1);
            s.Moor.Tie(1, new V3(-2, 0.4, 0.5), -3, 0.6, 3, 2, 1);
            for (int k = 0; k < 6; k++) s.Moor.AddFender(k * 4, 3, 1, 0, 2, 0.5);
            for (int i = 0; i < 240; i++) s.Step(H);   // warm up
            var t = new FoilSim("hobie16", s.Ctl, null, new ResetOptions { Model = PhysicsModel.Realism, U0 = 0 });
            for (int i = 0; i < 240; i++) t.Step(H);
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 600; i++) t.Step(H);
            long plain = GC.GetAllocatedBytesForCurrentThread() - b0;
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 600; i++) s.Step(H);
            long moored = GC.GetAllocatedBytesForCurrentThread() - b1;
            Assert.That(moored, Is.LessThanOrEqualTo(plain), $"moored step allocates no more than a free one ({moored} vs {plain} bytes / 600 steps)");
        }
    }
}

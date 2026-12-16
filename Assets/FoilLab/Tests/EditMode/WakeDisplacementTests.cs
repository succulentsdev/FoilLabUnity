// WakeDisplacementTests.cs: the wake's hulls displace what the boat weighs (FoilSim.MatchDisplacement), and the wide wake's
// hull pushes follow that displacement (BowMound.DisplacementLoad, WakeWavePlanner.DisplacementBudget).
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class WakeDisplacementTests
    {
        static readonly string[] Small = { "hobie", "ilca", "49er", "hobie16", "nacra17", "skiff18", "persico69f", "corsairF27" };

        static FoilSim Sail(string id, double fr, int steps, Action<FoilSim> each = null)
        {
            var sim = new FoilSim(id, new SimControls(), null);
            double u = fr * Math.Sqrt(9.81 * sim.Boat.Hull.Length * 0.9);
            sim.Reset(new ResetOptions { U0 = u, Model = PhysicsModel.Realism });
            for (int i = 0; i < steps; i++) { sim.Advance(1.0 / 120); sim.St.U = u; each?.Invoke(sim); }
            return sim;
        }

        static double EmittedVolume(SimOutput o)
        {
            double v = 0;
            for (int h = 0; h < o.HullCount; h++)
                for (int k = 0; k < FoilSim.SectionCount; k++)
                {
                    var s = o.HullSections[h * FoilSim.SectionCount + k];
                    v += s.Area * s.Spacing;
                }
            return v;
        }

        [Test] public void WakeHullsDisplaceWhatTheBuoyancyCarries()
        {
            bool was = HullWaterlines.Enabled;
            try
            {
                HullWaterlines.Enabled = true;
                foreach (var id in Small)
                {
                    var o = Sail(id, 0.5, 480).Out;
                    double carried = o.Buoy / (SimMath.RHO_WATER * 9.81);
                    Assert.Greater(carried, 0, id);
                    if (o.HullVolumeScale > FoilSim.MinVolumeScale && o.HullVolumeScale < FoilSim.MaxVolumeScale)
                        Assert.AreEqual(carried, EmittedVolume(o), 1e-6 * Math.Max(1, carried), id);
                }
            }
            finally { HullWaterlines.Enabled = was; }
        }

        [Test] public void MatchingTheVolumeLeavesHandlingAlone()
        {
            // the match only rescales emitter output: two runs, one reading the emitters every step, stay identical
            var a = Sail("49er", 0.5, 360);
            double sink = 0;
            var b = Sail("49er", 0.5, 360, s => sink += EmittedVolume(s.Out));
            Assert.AreEqual(a.St.U, b.St.U); Assert.AreEqual(a.St.Yc, b.St.Yc); Assert.AreEqual(a.St.Th, b.St.Th);
            Assert.AreEqual(a.St.Ph, b.St.Ph); Assert.AreEqual(a.St.Px, b.St.Px); Assert.AreEqual(a.St.Pz, b.St.Pz);
            Assert.Greater(sink, 0);
        }

        static WaterUniformDriver.HullFx Hull(double area, double halfBeam) => new WaterUniformDriver.HullFx
        {
            Bow = new V3(0, 0, 0), Stern = new V3(-4.6, 0, 0), Fwd = new V3(1, 0, 0), Right = new V3(0, 0, 1),
            ShoulderBeam = 0.8 * halfBeam, MidBeam = halfBeam, ExitBeam = 0.7 * halfBeam, HalfBeam = halfBeam,
            Immersion = 0.25, Speed = 3, HullSpeed = 2.7, Length = 4.6, Wet = true, Fade = 1, SectionArea = area,
        };

        static (double mound, double flank) Push(WakeWavePlanner p, WaterUniformDriver.HullFx h)
        {
            var hulls = new[] { h }; var imp = new WakeImpulse[16];
            p.BuildImpulses(hulls, 1, Array.Empty<WakeSource>(), 0, imp);
            double m = 0, f = 0;
            for (int i = 0; i < p.MoundImpulses; i++) m += Math.Abs(imp[i].Accel) * imp[i].RAlong * imp[i].RAcross;
            for (int i = p.MoundImpulses; i < p.MoundImpulses + p.FlankImpulses; i++) f += Math.Abs(imp[i].AcrossAccel) * imp[i].RAlong * imp[i].RAcross;
            return (m, f);
        }

        [Test] public void BudgetPushFollowsTheDisplacedSection()
        {
            var p = new WakeWavePlanner(false);
            var one = Push(p, Hull(0.05, 0.5)); var two = Push(p, Hull(0.10, 0.5));
            Assert.AreEqual(2 * one.mound, two.mound, 1e-9 * two.mound);
            Assert.AreEqual(2 * one.flank, two.flank, 1e-9 * two.flank);
            // the old laws read the beam, not the section
            p.DisplacementBudget = 0;
            var oldOne = Push(p, Hull(0.05, 0.5)); var oldTwo = Push(p, Hull(0.10, 0.5));
            Assert.AreEqual(oldOne.mound, oldTwo.mound, 1e-12);
            Assert.AreEqual(oldOne.flank, oldTwo.flank, 1e-12);
        }

        [Test] public void AWideHullGetsNoBiggerFarWakeForItsBeam()
        {
            // the field answers flank pushes about beam^0.87, so the budget pushes a wide hull less for the same section
            var p = new WakeWavePlanner(false);
            var slim = Push(p, Hull(0.08, 0.17)); var wide = Push(p, Hull(0.08, 0.85));
            Assert.Less(wide.flank, slim.flank);
            Assert.AreEqual(Math.Pow(0.85 / 0.17, -WakeWavePlanner.FlankBeamExp), wide.flank / slim.flank, 0.05);
        }

        [Test] public void AttachedFlowLeavesOneResidualBudgetForWideHullPressure()
        {
            var p = new WakeWavePlanner(false);
            var hull = Hull(0.08, 0.42);
            var full = Push(p, hull);
            hull.AttachedPressureFraction = BowMound.AttachedFlowFraction(3, 0.5, hull.Immersion, 1);
            hull.Slam = 1;
            double residual = 1 - hull.AttachedPressureFraction;
            var shared = Push(p, hull);
            Assert.That(hull.AttachedPressureFraction, Is.InRange(0.01, BowMound.MaxAttachedPressureFraction));
            Assert.AreEqual(0, BowMound.AttachedFlowFraction(3, 0.5, 0, 1));
            Assert.AreEqual(full.mound * residual, shared.mound, 1e-12);
            Assert.AreEqual(full.flank * residual, shared.flank, 1e-12);

            var stamps = new WakeImpulse[16];
            p.BuildImpulses(new[] { hull }, 1, Array.Empty<WakeSource>(), 0, stamps);
            Assert.Greater(stamps[0].Accel, 0);
            Assert.Less(stamps[1].Accel, 0);
            Assert.That(stamps[1].X, Is.InRange(hull.Stern.x, hull.Stern.x + 0.2 * hull.Length));
            Assert.AreEqual(0, stamps[0].Accel * stamps[0].RAlong * stamps[0].RAcross
                + stamps[1].Accel * stamps[1].RAlong * stamps[1].RAcross, 1e-12);
        }

        [Test] public void NoSectionKeepsTheOldLaw()
        {
            var p = new WakeWavePlanner(false); var q = new WakeWavePlanner(false) { DisplacementBudget = 0 };
            var a = Push(p, Hull(0, 0.5)); var b = Push(q, Hull(0, 0.5));
            Assert.AreEqual(b.mound, a.mound, 1e-12); Assert.AreEqual(b.flank, a.flank, 1e-12);
        }
    }
}

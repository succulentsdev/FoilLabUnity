// CrewReactionTests.cs — the crew's reaction on the hull (FoilSim.CrewReaction.cs): moving a crew mass across the boat shoves the hull back.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class CrewReactionTests
    {
        const double H = 1.0 / 120.0;
        const double Cap = 1.5 * 9.81 * (80 + 70) * 1.001;   // N, both crew members at the push-off cap (player 80 kg override, ghost 70)

        static FoilSim Make(double k, double crewKg = 80)
        {
            var c = new SimControls { Tws = 10, Twa = 90, MainSheet = 60, JibSheet = 60, CrewMode = CrewMode.Hike, SmallCatRealistic = true, CrewMassOverride = crewKg, TwoUp = TwoUp.Always };
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 3, Model = PhysicsModel.Realism });
            s.Boat.Crew.ReactionK = k;
            s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 3, Model = PhysicsModel.Realism });
            return s;
        }

        static DirectCrewInput At(double z) => new DirectCrewInput { Active = true, X = -0.5, Y = 1.1, Z = z, Lever = Math.Abs(z), Side = 1, Mode = CrewMode.Hike };

        [Test]
        public void ClassDefaults()
        {
            Assert.AreEqual(1, BoatClasses.Create("hobie16").Crew.ReactionK, 1e-9);
            Assert.AreEqual(0, BoatClasses.Create("nacra17").Crew.ReactionK, 1e-9);
        }

        [Test]
        public void StaticCrew_NoReaction()
        {
            var s = Make(1);
            s.DirectCrew = At(1.4);
            for (int i = 0; i < 6 * 120; i++) s.Step(H);   // let the crew settle onto the target and the boat settle
            double peak = 0;
            for (int i = 0; i < 3 * 120; i++) { s.Step(H); peak = Math.Max(peak, Math.Abs(s.Out.CrewReactX) + Math.Abs(s.Out.CrewReactY) + Math.Abs(s.Out.CrewReactZ)); }
            Console.WriteLine($"static crew: peak reaction {peak:0.000} N");
            Assert.Less(peak, 1.0);
        }

        [Test]
        public void ResetAndFirstSteps_NoSpike()
        {
            var s = Make(1);
            s.DirectCrew = At(1.4);
            for (int i = 0; i < 3 * 120; i++) s.Step(H);
            s.DirectCrew = At(-1.4);
            s.Reset(new ResetOptions { Controls = ControlPatch.From(s.Ctl), U0 = 3, Model = PhysicsModel.Realism });   // crew snaps to the new place at Reset
            double peak = 0;
            for (int i = 0; i < 3; i++) { s.Step(H); peak = Math.Max(peak, Math.Abs(s.Out.CrewReactZ)); }
            Console.WriteLine($"first 3 steps after Reset: peak {peak:0.0} N");
            Assert.Less(peak, 5.0);
            s.Boat.Crew.ReactionK = 0;
            for (int i = 0; i < 30; i++) { s.Step(H); Assert.AreEqual(0, s.Out.CrewReactZ, 1e-12, "K = 0: off"); }
        }

        // A fast step out to windward (z +0.8 -> +2.0 over ~0.5 s), with and without the reaction.

        [Test]
        public void StepOutToWindward_PushesHullBackAndRollsHerToLeeward()
        {
            // record the trajectories for both runs and compare the first 1.5 s of the move
            var tr = new double[2][][];
            double peakF = 0;
            for (int run = 0; run < 2; run++)
            {
                var s = Make(run);
                s.DirectCrew = At(0.8);
                for (int i = 0; i < 6 * 120; i++) s.Step(H);
                double side = s.St.TackSide;
                tr[run] = new double[2][] { new double[240], new double[240] };
                for (int i = 0; i < 240; i++)
                {
                    double t = i * H, u = Math.Min(1, t / 0.5), z = 0.8 + 1.2 * (0.5 - 0.5 * Math.Cos(Math.PI * u));
                    s.DirectCrew = At(z); s.Step(H);
                    tr[run][0][i] = s.St.W * side;            // + : sway to windward
                    tr[run][1][i] = -s.St.Ph * side * SimMath.R2D;   // + : heel to leeward, deg
                    if (run == 1) peakF = Math.Max(peakF, Math.Sqrt(s.Out.CrewReactX * s.Out.CrewReactX + s.Out.CrewReactY * s.Out.CrewReactY + s.Out.CrewReactZ * s.Out.CrewReactZ));
                }
            }
            double dWmin = 0, dHmax = -1e9, dHmin = 1e9;
            for (int i = 0; i < 240; i++)
            {
                dWmin = Math.Min(dWmin, tr[1][0][i] - tr[0][0][i]);
                dHmax = Math.Max(dHmax, tr[1][1][i] - tr[0][1][i]); dHmin = Math.Min(dHmin, tr[1][1][i] - tr[0][1][i]);
            }
            Console.WriteLine($"step-out to windward: peak reaction {peakF:0} N | extra sway to leeward {-dWmin:0.000} m/s | extra heel to leeward max {dHmax:0.00} deg min {dHmin:0.00} deg");
            Assert.Greater(peakF, 20, "a real push");
            Assert.LessOrEqual(peakF, Cap);
            Assert.Less(dWmin, -0.005, "the hull is shoved to leeward");
            Assert.Greater(dHmax, Math.Abs(dHmin) * 0.5, "with a brief roll to leeward");
        }

        [Test]
        public void TackWithCrewCrossing_StaysFiniteAndBounded()
        {
            var c = new SimControls { Tws = 12, Twa = 45, Yaw = YawMode.Classic, MainSheet = 50, JibSheet = 50, CrewMode = CrewMode.Trapeze, CrewX = -0.8, SmallCatRealistic = true, CrewMassOverride = 80, TwoUp = TwoUp.Always };
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 5, Model = PhysicsModel.Realism });
            var cm = new CatamaranCrewModel(); cm.Reset(s.Boat, 1, CrewMode.Trapeze, -0.85);
            double fmax = 0, rollMax = 0;
            for (int i = 0; i < 40 * 120; i++)
            {
                if (i == 12 * 120) s.SetTackSide(-1);
                cm.Step(s.Boat, s.St.TackSide, new CatamaranCrewCommand { AutoCrossOnTack = true }, H);
                s.DirectCrew = cm.ToDirectCrewInput(s.Boat);
                s.Step(H);
                double f = Math.Sqrt(s.Out.CrewReactX * s.Out.CrewReactX + s.Out.CrewReactY * s.Out.CrewReactY + s.Out.CrewReactZ * s.Out.CrewReactZ);
                fmax = Math.Max(fmax, f); rollMax = Math.Max(rollMax, Math.Abs(s.St.Ph) * SimMath.R2D);
                Assert.IsFalse(double.IsNaN(f) || double.IsInfinity(f) || double.IsNaN(s.St.Ph));
            }
            Console.WriteLine($"tack with crew crossing: peak crew reaction {fmax:0} N, peak |roll| {rollMax:0.0} deg, final side {s.St.TackSide}");
            Assert.LessOrEqual(fmax, Cap);
            Assert.Less(rollMax, 60);
            Assert.AreEqual(-1, s.St.TackSide, "she tacked and the crew crossed");
        }
    }
}

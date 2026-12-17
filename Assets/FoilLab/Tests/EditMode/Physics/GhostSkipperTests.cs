// GhostSkipperTests.cs — the Hobie 16's unseen second sailor (Mass.Ghost): two-up weight and righting moment with one player.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class GhostSkipperTests
    {
        const double H = 1.0 / 120.0;

        [Test]
        public void Hobie16_CarriesA70kgGhost_InTheMassSplit()
        {
            var b = BoatClasses.Create("hobie16");
            Assert.AreEqual(70, b.Mass.Ghost, 1e-9);
            Assert.AreEqual(145, b.Mass.DryMass, 1e-9, "dry boat unchanged");
            SmallCatBuoyancy.ApplyTo(b, null, 80);
            Assert.AreEqual(145 + 80 + 70, b.Mass.Total, 1e-9, "realistic mode: dry + player + ghost");
            Assert.AreEqual(80, b.Mass.Crew, 1e-9, "Mass.Crew stays the player's own weight (the crew-mass slider)");
        }

        [Test]
        public void Target_FollowsPlayerStance_AndWire()
        {
            var b = BoatClasses.Create("hobie16");
            Assert.AreEqual(b.Crew.LeverTramp, GhostSkipper.Target(b, 1, CrewMode.Tramp, 0, 0, 5).z, 1e-9);
            Assert.AreEqual(-b.Crew.LeverHike, GhostSkipper.Target(b, -1, CrewMode.Hike, 0, 0, 5).z, 1e-9);
            Assert.AreEqual(b.Crew.LeverHike, GhostSkipper.Target(b, 1, CrewMode.Trapeze, 0, 0, 5).z, 1e-9, "player on the wire, ghost hikes");
            Assert.AreEqual(b.Crew.LeverTrapeze, GhostSkipper.Target(b, 1, CrewMode.Trapeze, 1, 0, 5).z, 1e-9, "overpowered: both on the wire");
            Assert.Less(GhostSkipper.Target(b, 1, CrewMode.Hike, 0, 15, 5).lever, b.Crew.LeverHike, "heeled onto the crew: the ghost comes in");
            Assert.AreEqual(b.Crew.GhostX, GhostSkipper.Target(b, 1, CrewMode.Hike, 0, 0, 5).x, 1e-9);
            double t = 0; for (int i = 0; i < 600; i++) t = GhostSkipper.StepTrap(t, 12, true, H);
            Assert.Greater(t, 0.95, "out on the wire when the windward hull is well up");
            for (int i = 0; i < 600; i++) t = GhostSkipper.StepTrap(t, 3, true, H);
            Assert.Greater(t, 0.95, "hysteresis: stays out between TrapOffDeg and TrapOnDeg");
            for (int i = 0; i < 600; i++) t = GhostSkipper.StepTrap(t, 3, false, H);
            Assert.Less(t, 0.05, "player off the wire: the ghost comes in");
        }

        struct Run { public double Kt, HeelLee, Trap, GhostZ; public bool Capsized; }

        static Run Reach(double tws, TwoUp twoUp, double crewKg = 80)
        {
            var c = new SimControls { Tws = tws, Twa = 100, MainSheet = 75, JibSheet = 75, CrewMode = CrewMode.Trapeze, CrewX = -0.8, SmallCatRealistic = true, CrewMassOverride = crewKg, TwoUp = twoUp };
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 4, Model = PhysicsModel.Realism });
            var cm = new CatamaranCrewModel();
            cm.Reset(s.Boat, 1, CrewMode.Trapeze, -0.85);
            var r = new Run(); int n = 0;
            for (int i = 0; i < (int)(40 / H); i++)
            {
                cm.Step(s.Boat, s.St.TackSide, new CatamaranCrewCommand { AutoCrossOnTack = true }, H);
                s.DirectCrew = cm.ToDirectCrewInput(s.Boat);
                s.Step(H);
                r.Capsized |= s.Out.Capsized;
                if (i * H < 20) continue;
                r.Kt += s.Out.SpeedKt; r.HeelLee += -s.St.Ph * s.St.TackSide * SimMath.R2D; r.Trap += s.Out.GhostTrap; r.GhostZ += s.Out.GhostZ; n++;
            }
            r.Kt /= n; r.HeelLee /= n; r.Trap /= n; r.GhostZ /= n;
            return r;
        }

        [Test]
        public void Hobie16_TwoUpGhost_HoldsHerDownInABreeze()
        {
            foreach (var tws in new[] { 8.0, 13.0, 16.0, 18.0 })   // fixed sheets, no easing: by 20 kt she overpowers either way
            {
                var solo = Reach(tws, TwoUp.Off); var ghost = Reach(tws, TwoUp.Always); var heavy = Reach(tws, TwoUp.Off, 150); var auto = Reach(tws, TwoUp.Auto);
                Console.WriteLine($"H16 {tws,4:0} kt  solo 80: {solo.Kt,5:0.00} kt heel {solo.HeelLee,5:0.0}° cap {solo.Capsized,-5}"
                    + $" | ghost 80+70: {ghost.Kt,5:0.00} kt heel {ghost.HeelLee,5:0.0}° wire {ghost.Trap:0.00} z {ghost.GhostZ:0.00} cap {ghost.Capsized,-5}"
                    + $" | one 150: {heavy.Kt,5:0.00} kt heel {heavy.HeelLee,5:0.0}° cap {heavy.Capsized}"
                    + $" | auto: {auto.Kt,5:0.00} kt heel {auto.HeelLee,5:0.0}° cap {auto.Capsized}");
                Assert.IsFalse(auto.Capsized, $"{tws} kt: auto two-up stays up");
                if (tws <= 8) Assert.AreEqual(solo.Kt, auto.Kt, 0.05, $"{tws} kt: auto floats as light as solo");
                Assert.IsFalse(ghost.Capsized, $"{tws} kt: two-up she stays up");
                if (tws >= 13 && !solo.Capsized) Assert.Less(ghost.HeelLee, solo.HeelLee + 0.5, $"{tws} kt: the ghost's weight to windward holds her flatter");
                if (tws >= 18) Assert.Greater(ghost.Kt, solo.Kt, $"{tws} kt: two-up righting moment carries more power");
                Assert.IsTrue(ghost.GhostZ * 1 > 0, $"{tws} kt: the ghost is on the player's (windward) side");
            }
        }

        [Test]
        public void Ghost_CrossesWithThePlayer()
        {
            var c = new SimControls { Tws = 10, Twa = 100, MainSheet = 60, JibSheet = 60, CrewMode = CrewMode.Hike, SmallCatRealistic = true, CrewMassOverride = 80 };
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 3, Model = PhysicsModel.Realism });
            for (int i = 0; i < 240; i++) s.Step(H);
            double z0 = s.Out.GhostZ;
            var d = new DirectCrewInput { Active = true, X = -0.5, Y = 1.1, Z = -Math.Sign(z0) * 1.4, Lever = 1.4, Side = -Math.Sign(z0), Mode = CrewMode.Hike };
            s.DirectCrew = d;
            for (int i = 0; i < 360; i++) s.Step(H);
            Assert.AreEqual(-Math.Sign(z0), Math.Sign(s.Out.GhostZ), $"ghost followed the player across ({z0:0.00} -> {s.Out.GhostZ:0.00})");
        }
    
        [Test]
        public void LightAir_GhostCrewsForwardAndToLeeward()
        {
            var b = BoatClasses.Create("hobie16");
            var drift = GhostSkipper.Target(b, 1, CrewMode.Tramp, 0, 0, 5, 1, 0, 5, 1, 0);
            Assert.AreEqual(b.Crew.GhostXFwd.Value, drift.x, 1e-9, "a drifter: forward by the shrouds");
            Assert.Less(drift.z, 0, "and on the leeward side (starboard tack's windward is +z)");
            var heeled = GhostSkipper.Target(b, 1, CrewMode.Tramp, 0, 0, 5, 1, 0, 5, 1, 6);
            Assert.Greater(heeled.z, drift.z + 0.3, "once she has her lee heel, back up toward windward");
            var breeze = GhostSkipper.Target(b, 1, CrewMode.Tramp, 0, 0, 5, 1, 0, 13, 1, 0);
            Assert.AreEqual(b.Crew.GhostX, breeze.x, 1e-9, "13 kt: no light-air crew work");
            Assert.Greater(breeze.z, 0);
            Assert.AreEqual(0, GhostSkipper.LightShare(BoatClasses.Create("nacra17").Crew, 3), 1e-9, "no ghost crew work on other classes");

            // sailing it: two-up in 6 kt on a reach she floats her transoms and is no slower than with the ghost aft to windward
            double Kt(bool light, out double stern)
            {
                var c = new SimControls { Tws = 6, Twa = 90, MainSheet = 55, JibSheet = 55, CrewMode = CrewMode.Tramp, CrewX = 0, SmallCatRealistic = true, CrewMassOverride = 80, TwoUp = TwoUp.Always };
                var s = new FoilSim("hobie16", c, null, new ResetOptions { Model = PhysicsModel.Realism });
                if (!light) s.Boat.Crew.GhostXFwd = null;
                s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 2 });
                double kt = 0, st = 0; int n = 0;
                for (int i = 0; i < 60 / H; i++) { s.Step(H); if (i * H > 30) { kt += s.Out.SpeedKt; st += s.Out.SternImmersion; n++; } }
                stern = st / n; return kt / n;
            }
            double fwd = Kt(true, out double sFwd), aft = Kt(false, out double sAft);
            Console.WriteLine($"6 kt reach two-up: ghost forward/leeward {fwd:0.00} kt stern {sFwd:0.00} m | aft/windward {aft:0.00} kt stern {sAft:0.00} m");
            Assert.Less(sFwd, sAft, "the transoms come up");
            Assert.GreaterOrEqual(fwd, aft, "and she is no slower");
        }

        [Test]
        public void MassTarget_FadesWithWind()
        {
            Assert.AreEqual(0, GhostSkipper.MassTarget(70, TwoUp.Auto, 6), 1e-9);
            Assert.AreEqual(35, GhostSkipper.MassTarget(70, TwoUp.Auto, 11), 1e-9);
            Assert.AreEqual(70, GhostSkipper.MassTarget(70, TwoUp.Auto, 18), 1e-9);
            Assert.AreEqual(0, GhostSkipper.MassTarget(70, TwoUp.Off, 18), 1e-9);
            Assert.AreEqual(70, GhostSkipper.MassTarget(70, TwoUp.Always, 4), 1e-9);
            Assert.AreEqual(0, GhostSkipper.MassTarget(0, TwoUp.Always, 18), 1e-9, "no ghost on a solo class");
        }

        [Test]
        public void Auto_WeightComesOnSlowlyAsTheWindBuilds_DryBoatUnchanged()
        {
            var c = new SimControls { Tws = 6, Twa = 100, MainSheet = 60, JibSheet = 60, CrewMode = CrewMode.Hike, SmallCatRealistic = true, CrewMassOverride = 80, TwoUp = TwoUp.Auto };
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 3, Model = PhysicsModel.Realism });
            for (int i = 0; i < 120; i++) s.Step(H);
            Assert.AreEqual(0, s.Out.GhostKg, 1e-6, "6 kt: solo weight");
            Assert.AreEqual(225, s.Boat.Mass.Total, 1e-6, "dry 145 + player 80");
            s.Ctl.Tws = 18;
            for (int i = 0; i < 240; i++) s.Step(H);
            double at2 = s.Out.GhostKg;
            for (int i = 0; i < 120 * 40; i++) s.Step(H);
            Console.WriteLine($"ghost 2 s after the breeze fills: {at2:0.0} kg; 42 s: {s.Out.GhostKg:0.0} kg");
            Assert.Less(at2, 15, "a sudden breeze does not drop 70 kg on her at once");
            Assert.Greater(s.Out.GhostKg, 65, "settled breeze: full two-up weight");
            Assert.AreEqual(145, s.Boat.Mass.DryMass, 1e-6, "the dry boat never changes");
            Assert.AreEqual(80, s.Boat.Mass.Crew, 1e-6, "nor the player");
        }
    }
}

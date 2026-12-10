// SmallCatPhysicsTests.cs — EditMode tests for Phase 2 (Realistic Small-Catamaran Buoyancy & Immersion)
// and Phase 3 (Interactive CatamaranCrewModel & Trapeze System), verifying draft vs crew mass, fore/aft pitch trim,
// outboard righting moment progression, hydrodynamic squat/transom drag, zero allocs, and non-regression on larger classes.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class SmallCatPhysicsTests
    {
        const double H = 1.0 / 120.0;
        static readonly string[] SmallCats = { "hobie", "hobie16", "nacra17" };

        static FoilSim MakeSmallCat(string id, double? crewMassKg = null, PhysicsModel model = PhysicsModel.Realism)
        {
            var c = new SimControls
            {
                Tws = 0.01,
                Twa = 90,
                MainSheet = 0,
                JibSheet = 0,
                Foil = FoilType.J,
                CrewMode = CrewMode.Tramp,
                CrewX = 0.0,
                SmallCatRealistic = true,
                CrewMassOverride = crewMassKg,
            };
            var sim = new FoilSim(id, c, null, new ResetOptions { U0 = 0, Model = model, Controls = ControlPatch.From(c) });
            return sim;
        }

        static void RunSteps(FoilSim s, double seconds)
        {
            int n = (int)Math.Round(seconds / H);
            for (int i = 0; i < n; i++) s.Step(H);
        }

        [TestCaseSource(nameof(SmallCats))]
        public void ShiftingCrewOutboardIncreasesRightingMoment(string id)
        {
            var sim = MakeSmallCat(id, 140.0);
            var crew = new CatamaranCrewModel();
            crew.Reset(sim.Boat, 1, CrewMode.Tramp, 0.0);

            double MeasureRightingTorque(CatamaranCrewStance stance, double wireExt)
            {
                crew.SetStance(stance, 1);
                crew.SetNormalizedPosition(0.0, 1.0, wireExt);
                for (int i = 0; i < 60; i++) crew.Step(sim.Boat, 1, new CatamaranCrewCommand(), 1.0 / 60.0);
                sim.DirectCrew = crew.ToDirectCrewInput(sim.Boat);

                // Pin upright / slight leeward heel so hull hydrostatic GZ stays constant across comparisons
                double leePh = -5.0 * SimMath.D2R;
                for (int i = 0; i < 240; i++)
                {
                    sim.St.Ph = leePh; sim.St.P = 0; sim.St.U = 0; sim.St.W = 0; sim.St.R = 0;
                    sim.Step(H);
                }
                return sim.Out.Mroll * sim.St.TackSide;
            }

            crew.SetNormalizedPosition(0.0, 0.0, 0.0);
            for (int i = 0; i < 60; i++) crew.Step(sim.Boat, 1, new CatamaranCrewCommand(), 1.0 / 60.0);
            double rmCenter = MeasureRightingTorque(CatamaranCrewStance.OnTrampoline, 0.0);
            // Measure explicit centerline on-tramp vs hiking vs crouched trapeze vs extended trapeze
            crew.SetStance(CatamaranCrewStance.OnTrampoline, 1);
            crew.SetNormalizedPosition(0.0, 0.25, 0.0);
            for (int i = 0; i < 80; i++) crew.Step(sim.Boat, 1, default, 1.0 / 60.0);
            sim.DirectCrew = crew.ToDirectCrewInput(sim.Boat);
            for (int i = 0; i < 240; i++) { sim.St.Ph = -5.0 * SimMath.D2R; sim.St.P = 0; sim.St.U = 0; sim.St.W = 0; sim.Step(H); }
            double rmTramp = sim.Out.Mroll;

            double rmHike = MeasureRightingTorque(CatamaranCrewStance.Hiking, 0.0);
            double rmTrapCrouch = MeasureRightingTorque(CatamaranCrewStance.Trapeze, 0.0);
            double rmTrapFull = MeasureRightingTorque(CatamaranCrewStance.Trapeze, 1.0);

            Assert.Greater(rmHike, rmTramp + 200.0, $"{id}: Hiking must generate higher righting torque than sitting inboard on trampoline ({rmHike:0} vs {rmTramp:0})");
            Assert.Greater(rmTrapCrouch, rmHike + 50.0, $"{id}: Crouched on trapeze rail must exceed hiking ({rmTrapCrouch:0} vs {rmHike:0})");
            Assert.Greater(rmTrapFull, rmTrapCrouch + 400.0, $"{id}: Extended trapeze wire must generate maximum righting torque ({rmTrapFull:0} vs {rmTrapCrouch:0})");
        }

        [TestCaseSource(nameof(SmallCats))]
        public void ShiftingCrewForeAftChangesStaticPitchTrimAndTransomImmersion(string id)
        {
            var aftSim = MakeSmallCat(id, 145.0);
            var fwdSim = MakeSmallCat(id, 145.0);

            var crewAft = new CatamaranCrewModel();
            crewAft.Reset(aftSim.Boat, 1, CrewMode.Tramp, -1.0);
            crewAft.SetNormalizedPosition(-1.0, 0.0, 0.0);
            for (int i = 0; i < 120; i++) crewAft.Step(aftSim.Boat, 1, default, 1.0 / 60.0);
            aftSim.DirectCrew = crewAft.ToDirectCrewInput(aftSim.Boat);

            var crewFwd = new CatamaranCrewModel();
            crewFwd.Reset(fwdSim.Boat, 1, CrewMode.Tramp, +1.0);
            crewFwd.SetNormalizedPosition(+1.0, 0.0, 0.0);
            for (int i = 0; i < 120; i++) crewFwd.Step(fwdSim.Boat, 1, default, 1.0 / 60.0);
            fwdSim.DirectCrew = crewFwd.ToDirectCrewInput(fwdSim.Boat);

            RunSteps(aftSim, 10.0);
            RunSteps(fwdSim, 10.0);

            // In FoilSim +Pitch is bow UP (+theta): weight aft lifts bow (+Pitch) & sinks stern; weight forward dips bow (-Pitch) & deepens bow
            Assert.Greater(aftSim.Out.Pitch, fwdSim.Out.Pitch + 0.02, $"{id}: Weight aft must trim bow significantly higher than weight forward");
            Assert.Greater(aftSim.Out.SternImmersion, aftSim.Out.BowImmersion, $"{id}: Weight aft must sink transoms deeper than bow");
            Assert.Greater(fwdSim.Out.BowImmersion, aftSim.Out.BowImmersion, $"{id}: Weight forward must press bows deeper");
        }

        [TestCaseSource(nameof(SmallCats))]
        public void AddingCrewMassIncreasesStaticHullDraft(string id)
        {
            var s0 = MakeSmallCat(id, crewMassKg: 0.0);
            var s75 = MakeSmallCat(id, crewMassKg: 75.0);
            var s150 = MakeSmallCat(id, crewMassKg: 150.0);

            RunSteps(s0, 12.0);
            RunSteps(s75, 12.0);
            RunSteps(s150, 12.0);

            double draft0 = -s0.Out.Ride;
            double draft75 = -s75.Out.Ride;
            double draft150 = -s150.Out.Ride;

            Assert.AreEqual(0.0, s0.Boat.Mass.Crew, 1e-6);
            Assert.AreEqual(75.0, s75.Boat.Mass.Crew, 1e-6);
            Assert.AreEqual(150.0, s150.Boat.Mass.Crew, 1e-6);

            Assert.Greater(draft75, draft0 + 0.04, $"{id}: 75 kg crew must sink hulls deeper than empty boat ({draft75:0.000} vs {draft0:0.000})");
            Assert.Greater(draft150, draft75 + 0.04, $"{id}: 150 kg crew must sink hulls deeper than 75 kg crew ({draft150:0.000} vs {draft75:0.000})");
            Assert.AreEqual(1.0, s150.Out.Buoy / (s150.Boat.Mass.Total * 9.81), 0.03, $"{id}: Buoyancy must balance true total mass (dry + crew)");
        }

        [Test]
        public void Hobie16RealisticSitsDeeperAndSailsSteadyWithLoadedTransomImmersion()
        {
            var leg = new FoilSim("hobie16", new SimControls { Tws = 0.01, CrewMode = CrewMode.Tramp }, null, new ResetOptions { Model = PhysicsModel.Legacy });
            RunSteps(leg, 12.0);

            var realRest = MakeSmallCat("hobie16", crewMassKg: 145.0);
            RunSteps(realRest, 12.0);

            Assert.Greater(-realRest.Out.Ride, 0.30, "Realistic loaded Hobie 16 sits significantly deeper than 0.30 m");
            Assert.Greater(-realRest.Out.Ride, -leg.Out.Ride + 0.10, "Realistic loaded Hobie 16 sits deeper than legacy float height");

            // At speed (13 kt reach, crew aft on trapeze), stern settles deeply into wake without corky dynamic lift or capsize
            var reachCtl = new SimControls
            {
                Tws = 13.0, Twa = 105.0, MainSheet = 75.0, JibSheet = 75.0,
                CrewMode = CrewMode.Trapeze, CrewX = -0.8, SmallCatRealistic = true, CrewMassOverride = 145.0,
            };
            var sailSim = new FoilSim("hobie16", reachCtl, null, new ResetOptions { Controls = ControlPatch.From(reachCtl), U0 = 4.0, Model = PhysicsModel.Realism });
            var cm = new CatamaranCrewModel();
            cm.Reset(sailSim.Boat, 1, CrewMode.Trapeze, -0.85);

            for (int i = 0; i < (int)(20.0 / H); i++)
            {
                cm.Step(sailSim.Boat, sailSim.St.TackSide, new CatamaranCrewCommand { AutoCrossOnTack = true }, H);
                sailSim.DirectCrew = cm.ToDirectCrewInput(sailSim.Boat);
                sailSim.Step(H);
            }

            Assert.IsFalse(sailSim.Out.Capsized, "Loaded Hobie 16 sails stably in 13 kt reach on trapeze");
            Assert.Greater(sailSim.Out.SpeedKt, 7.5, "Loaded Hobie 16 planes/reaches cleanly in 13 kt breeze");
            Assert.Greater(sailSim.Out.SternImmersion, 0.25, "Stern settles deeply at speed cleanly near deck/transom");
            Assert.IsTrue(sailSim.Out.SmallCatRealisticActive);
        }

        [Test]
        public void CatamaranCrewModelSupportsTrapezeRailWalkSmoothCrossAndZeroStepAllocs()
        {
            var boat = BoatClasses.Create("hobie16");
            SmallCatBuoyancy.ApplyTo(boat);
            var cm = new CatamaranCrewModel();
            cm.Reset(boat, 1, CrewMode.Tramp, 0.0);

            // Free 2D movement across trampoline bounds (-1 port to +1 stbd)
            for (int i = 0; i < 120; i++)
                cm.Step(boat, 1, new CatamaranCrewCommand { LateralInput = -1.0, ForeAftInput = +0.5 }, 1.0 / 60.0);
            Assert.Less(cm.Pos.z, -0.5, "Must cross centerline freely to port side of trampoline");

            // Hook onto trapeze with T, then walk aft along rail WHILE hooked on trapeze
            cm.Step(boat, 1, new CatamaranCrewCommand { ToggleTrapeze = true }, 1.0 / 60.0);
            Assert.AreEqual(CatamaranCrewStance.Trapeze, cm.Stance);
            double xBeforeWalk = cm.ForeAftNorm;
            for (int i = 0; i < 90; i++)
                cm.Step(boat, 1, new CatamaranCrewCommand { ForeAftInput = -1.0 }, 1.0 / 60.0);
            Assert.AreEqual(CatamaranCrewStance.Trapeze, cm.Stance, "Walking aft must keep crew hooked on trapeze wire");
            Assert.Less(cm.ForeAftNorm, xBeforeWalk - 0.5, "Crew must walk aft along outer rail while trapezed");
            Assert.Greater(cm.WireBlend, 0.8);

            // Tack auto-cross: unhooks from trapeze smoothly, crosses to new starboard tack, re-engages without spikes
            cm.Step(boat, -1, new CatamaranCrewCommand { AutoCrossOnTack = true }, 1.0 / 60.0);
            double prevZ = cm.Pos.z;
            for (int i = 0; i < 150; i++)
            {
                cm.Step(boat, 1, new CatamaranCrewCommand { AutoCrossOnTack = true }, 1.0 / 60.0);
                Assert.Less(Math.Abs(cm.Pos.z - prevZ) / (1.0 / 60.0), 3.0, "Tack cross velocity must stay physically bounded");
                prevZ = cm.Pos.z;
                Assert.IsFalse(double.IsNaN(cm.Pos.x + cm.Pos.y + cm.Pos.z));
            }
            Assert.Greater(cm.Pos.z, 1.0, "Should reach windward starboard trapeze after tack cross");

            // Verify zero heap allocations inside FoilSim.Step when DirectCrew & SmallCatRealistic are active
            var ctl = new SimControls { Tws = 12, Twa = 100, SmallCatRealistic = true };
            var sim = new FoilSim("hobie16", ctl, null, new ResetOptions { U0 = 3, Model = PhysicsModel.Realism });
            for (int i = 0; i < 60; i++)
            {
                cm.Step(sim.Boat, sim.St.TackSide, new CatamaranCrewCommand { AutoCrossOnTack = true }, H);
                sim.DirectCrew = cm.ToDirectCrewInput(sim.Boat);
                sim.Step(H);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 240; i++)
            {
                cm.Step(sim.Boat, sim.St.TackSide, new CatamaranCrewCommand { AutoCrossOnTack = true }, H);
                sim.DirectCrew = cm.ToDirectCrewInput(sim.Boat);
                sim.Step(H);
            }
            long allocs = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocs, $"Step loop must allocate zero bytes, allocated {allocs}");
        }

        [Test]
        public void LargerAndNonSmallCatClassesRemainBitIdentical()
        {
            foreach (var id in new[] { "ilca", "49er", "ac40", "ac75", "imoca", "jclass" })
            {
                Assert.IsFalse(SmallCatBuoyancy.IsSmallCat(id), id);
                var cOff = new SimControls { Tws = 14, Twa = 95, SmallCatRealistic = false };
                var cOn = new SimControls { Tws = 14, Twa = 95, SmallCatRealistic = true };

                var a = new FoilSim(id, cOff, null, new ResetOptions { U0 = 4, Model = PhysicsModel.Realism });
                var b = new FoilSim(id, cOn, null, new ResetOptions { U0 = 4, Model = PhysicsModel.Realism });

                var tm = new TuningMultipliers { SmallCatRealisticMode = true };
                tm.ApplyTo(b.Boat, null);
                b.SyncSmallCatConfig();

                RunSteps(a, 5.0);
                RunSteps(b, 5.0);

                Assert.IsFalse(b.Out.SmallCatRealisticActive, id);
                Assert.AreEqual(a.Out.Ride, b.Out.Ride, 0.0, $"{id}: Ride changed unexpectedly");
                Assert.AreEqual(a.Out.Pitch, b.Out.Pitch, 0.0, $"{id}: Pitch changed unexpectedly");
                Assert.AreEqual(a.Out.Roll, b.Out.Roll, 0.0, $"{id}: Roll changed unexpectedly");
                Assert.AreEqual(a.Out.Px, b.Out.Px, 0.0, $"{id}: Px changed unexpectedly");
            }
        }
    }
}

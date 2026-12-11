// HullFoilPhase3Tests.cs — Phase 3 of the water + 6DOF spec, on PhysicsModel.Realism:
//   • hydrostatic drop: every class dropped into calm water settles, floats on its weight and stops moving;
//   • tow / take-off sweep: foiling classes towed at fixed speeds in no wind, steady ride / flight / drag written to
//     Logs/tow-sweep.csv; they must stay down at low speed and fly by the top of the sweep;
//   • NaN fuzzing: random controls, kicks and seas never put a non-finite number in the state, and a poisoned state is
//     rolled back by the step guard (NumericFault event) instead of propagating;
//   • the Phase 2 pieces: grounding against a baked seabed, the event buffer, the lift lag, the scheduled flap PID, zero GC.
using System;
using System.Globalization;
using System.IO;
using System.Text;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class HullFoilPhase3Tests
    {
        const double H = 1.0 / 120;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        static SimControls Calm() => new SimControls { Tws = 0.01, Twa = 90, Foil = FoilType.J, CrewMode = CrewMode.Tramp };

        static FoilSim Make(string id, SimControls c, double u0, IWaveField waves = null)
        {
            var s = new FoilSim(id, c, waves, new ResetOptions { Model = PhysicsModel.Realism });
            s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = u0 });
            return s;
        }

        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        static void AssertFinite(FoilSim s, string what)
        {
            var st = s.St; var o = s.Out;
            foreach (var v in new[] { st.U, st.W, st.Yc, st.Vy, st.Th, st.Q, st.Ph, st.P, st.R, st.Psi, st.Px, st.Pz, o.Ride, o.LiftVert, o.FoilDrag, o.Buoy })
                Assert.That(Finite(v), what);
        }

        static int CountEvents(FoilSim s, SimEventKind k)
        {
            int n = 0; for (int i = 0; i < s.Events.Count; i++) if (s.Events[i].Kind == k) n++;
            return n;
        }

        // ------------------------------------------------------------------ hydrostatic drop
        [TestCaseSource(typeof(BoatClasses), nameof(BoatClasses.Ids))]
        public void Drop_SettlesAndFloatsOnItsWeight(string id)
        {
            var s = Make(id, Calm(), 0);
            s.St.Yc += 0.4;                                 // dropped from 40 cm above its settled height
            double early = 0, late = 0, yEnd = 0;
            var ys = new double[(int)(40 / H)];
            for (int i = 0; i < ys.Length; i++) { s.Step(H); ys[i] = s.St.Yc; AssertFinite(s, $"{id} step {i}"); }
            yEnd = ys[ys.Length - 1];
            for (int i = 0; i < (int)(5 / H); i++) early = Math.Max(early, Math.Abs(ys[i] - yEnd));
            for (int i = (int)(30 / H); i < (int)(35 / H); i++) late = Math.Max(late, Math.Abs(ys[i] - yEnd));
            double w = s.Boat.Mass.Total * SimMath.G;
            TestContext.WriteLine($"{id}: buoy/weight {s.Out.Buoy / w:F3}, early {early:F3} m, late {late:F4} m, Vy {s.St.Vy:F4}, roll {s.St.Ph * SimMath.R2D:F1}°");
            Assert.That(Math.Abs(s.St.Vy), Is.LessThan(0.02), "still heaving after 40 s");
            Assert.That(late, Is.LessThan(Math.Max(0.01, 0.1 * early)), "heave did not decay");
            Assert.That(s.Out.Buoy / w, Is.EqualTo(1).Within(0.05), "does not float on its weight");
            Assert.That(s.Out.Capsized, Is.False);
        }

        // ------------------------------------------------------------------ tow / take-off sweep
        static readonly object[] Foilers =
        {
            // a sail-less tow is well posed for boats that fly level on two foils; a single canted foil (AC75) or J-foil cat
            // (Nacra 17) needs the rig's heel and side force to fly, so those are sailed in PhysicsGatesTests instead
            new object[] { "ac50", 36.0 }, new object[] { "persico69f", 30.0 },
        };

        [TestCaseSource(nameof(Foilers))]
        public void TowSweep_StaysDownSlow_FliesFast(string id, double topKt)
        {
            var c = Calm(); c.AutoRake = true; c.Rake = 4;   // crew on the tramp: no sail to hold a trapezing crew up
            var sb = new StringBuilder();
            double firstFlyKt = double.NaN, lowLift = 0, topLift = 0;
            for (double kt = 4; kt <= topKt + 1e-9; kt += 2)
            {
                double u = kt * SimMath.KT;
                var s = Make(id, c, u);
                double ride = 0, flight = 0, lift = 0, fd = 0, wd = 0, ff = 0, flap = 0, pitch = 0; int n = 0;
                for (int i = 0; i < 14 / H; i++)
                {
                    s.St.U = u;                                    // towed: surge held, every other degree of freedom free
                    s.Step(H);
                    AssertFinite(s, $"{id} {kt} kt");
                    if (i * H < 10) continue;
                    var o = s.Out; n++;
                    ride += o.Ride; flight += o.Flight; lift += o.LiftPct; fd += o.FoilDrag; wd += o.WaveDrag; ff += o.FrictionDrag; flap += o.Flap; pitch += o.Pitch;
                }
                ride /= n; flight /= n; lift /= n; fd /= n; wd /= n; ff /= n; flap /= n; pitch /= n;
                sb.AppendLine(string.Join(",", id, kt.ToString(Inv), ride.ToString("F4", Inv), flight.ToString("F3", Inv), lift.ToString("F1", Inv),
                    fd.ToString("F1", Inv), wd.ToString("F1", Inv), ff.ToString("F1", Inv), (fd + wd + ff).ToString("F1", Inv),
                    (flap * SimMath.R2D).ToString("F2", Inv), (pitch * SimMath.R2D).ToString("F2", Inv)));
                if (kt <= 4) lowLift = Math.Max(lowLift, lift);
                if (lift > 80 && double.IsNaN(firstFlyKt)) firstFlyKt = kt;
                topLift = lift;
            }
            string dir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Logs"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"tow-sweep-{id}.csv");
            File.WriteAllText(path, "class,kt,ride_m,flight,lift_pct,foil_drag_N,wave_drag_N,friction_N,total_drag_N,flap_deg,pitch_deg\n" + sb);
            TestContext.WriteLine($"{id}: takes off at {firstFlyKt} kt; CSV {path}\n{sb}");
            // foil-borne = the foils carry > 80 % of her weight (a cat's leeward hull may still kiss the water in a tow: no sail heel)
            Assert.That(lowLift, Is.LessThan(50), "foil-borne at walking pace");
            Assert.That(topLift, Is.GreaterThan(80), $"not foil-borne at {topKt} kt");
        }

        /// <summary>The same tow, flying, through each sea state (the boat rides SeaField's one surface, the one the water draws):
        /// a 15 kt wind's sea on the Lake, Bay and Ocean regimes, open water. Written to Logs/tow-sweep-waves-&lt;class&gt;.csv; the
        /// figures are the baseline in Docs/HDRP_WATER_AND_6DOF.md.</summary>
        [TestCase("ac50", 30.0)]
        [TestCase("persico69f", 26.0)]
        public void TowSweep_InEachSeaState(string id, double towKt)
        {
            var c = Calm(); c.AutoRake = true; c.Rake = 4;
            var sb = new StringBuilder();
            foreach (var r in new[] { SeaRegime.Lake, SeaRegime.Bay, SeaRegime.Ocean })
            foreach (double windKt in new[] { 8.0, 15.0 })
            {
                var waves = FoilLab.Tests.SeaSpectrumTests.Make(r, windKt);
                double u = towKt * SimMath.KT;
                var s = Make(id, c, u, waves);
                double ride = 0, flight = 0, lift = 0, fd = 0, pitchRms = 0, heaveRms = 0, minLift = 1e9; int n = 0;
                for (int i = 0; i < 40 / H; i++)
                {
                    s.St.U = u;
                    waves.Update(H, windKt * SimMath.KT, -Math.PI / 2);
                    s.Step(H);
                    AssertFinite(s, $"{id} {r} {windKt} kt");
                    if (i * H < 10) continue;
                    var o = s.Out; n++;
                    ride += o.Ride; flight += o.Flight; lift += o.LiftPct; fd += o.FoilDrag; pitchRms += o.Pitch * o.Pitch; heaveRms += s.St.Vy * s.St.Vy;
                    minLift = Math.Min(minLift, o.LiftPct);
                }
                ride /= n; flight /= n; lift /= n; fd /= n; pitchRms = Math.Sqrt(pitchRms / n); heaveRms = Math.Sqrt(heaveRms / n);
                sb.AppendLine(string.Join(",", id, r.ToString(), windKt.ToString(Inv), towKt.ToString(Inv), waves.Hs().ToString("F2", Inv), ride.ToString("F3", Inv), flight.ToString("F3", Inv),
                    lift.ToString("F1", Inv), minLift.ToString("F1", Inv), fd.ToString("F1", Inv), (pitchRms * SimMath.R2D).ToString("F2", Inv), heaveRms.ToString("F3", Inv)));
                Assert.That(s.Out.Capsized, Is.False, $"{id} {r} {windKt} kt capsized");
            }
            string dir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Logs"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"tow-sweep-waves-{id}.csv");
            File.WriteAllText(path, "class,sea,wind_kt,tow_kt,hs_m,ride_m,flight,lift_pct,min_lift_pct,foil_drag_N,pitch_rms_deg,heave_rms_ms\n" + sb);
            TestContext.WriteLine($"{id} towed at {towKt} kt through the sea states; CSV {path}\n{sb}");
        }

        // ------------------------------------------------------------------ NaN fuzzing
        [TestCaseSource(typeof(BoatClasses), nameof(BoatClasses.Ids))]
        public void Fuzz_RandomControlsAndKicks_StayFinite(string id)
        {
            var rnd = new Random(id.GetHashCode() ^ 0x5eed);
            for (int run = 0; run < 3; run++)
            {
                var waves = new WaveModel(WaveSpectrum.Sea);
                double wind = rnd.NextDouble() * 35;
                waves.SetSea(SeaConditions.Lake(wind * SimMath.KT, -Math.PI / 2, 2000 + rnd.NextDouble() * 50000, 5 + rnd.NextDouble() * 100));
                var s = Make(id, new SimControls { Tws = wind, Twa = 30 + rnd.NextDouble() * 150, MainSheet = 80, JibSheet = 80, Foil = FoilType.J, CrewMode = CrewMode.Trapeze, AutoRake = true, Rake = 4 }, rnd.NextDouble() * 12, waves);
                for (int i = 0; i < 10 / H; i++)
                {
                    if (i % 60 == 0)
                        s.SetControls(new ControlPatch
                        {
                            Tws = rnd.NextDouble() * 40, Twa = rnd.NextDouble() * 180, MainSheet = rnd.NextDouble() * 100, JibSheet = rnd.NextDouble() * 100,
                            Rake = rnd.NextDouble() * 7, CrewX = rnd.NextDouble() * 2 - 1, Rudder = rnd.NextDouble() * 2 - 1, AutoRake = rnd.Next(2) == 0,
                            Foil = (FoilType)rnd.Next(4), CrewMode = (CrewMode)rnd.Next(3),
                        });
                    if (i % 150 == 75)
                    {   // violent kicks: a broach, a slam, a pitch-pole start
                        s.St.P += (rnd.NextDouble() * 2 - 1) * 3; s.St.Q += (rnd.NextDouble() * 2 - 1) * 2;
                        s.St.Vy += (rnd.NextDouble() * 2 - 1) * 6; s.St.R += (rnd.NextDouble() * 2 - 1) * 2;
                    }
                    waves.Update(H, s.Ctl.Tws * SimMath.KT, -Math.PI / 2);
                    s.Step(H);
                    AssertFinite(s, $"{id} run {run} step {i}");
                }
            }
        }

        [TestCase("hobie")]
        [TestCase("ac75")]
        [TestCase("imoca")]
        public void Guard_RollsBackAPoisonedState(string id)
        {
            var s = Make(id, new SimControls { Tws = 15, Twa = 100, MainSheet = 80, JibSheet = 80, Foil = FoilType.J, CrewMode = CrewMode.Trapeze }, 5);
            for (int i = 0; i < 240; i++) s.Step(H);
            foreach (Action<SimState> poison in new Action<SimState>[] { st => st.P = double.NaN, st => st.U = double.PositiveInfinity, st => st.Th = double.NaN, st => st.Vy = 1e9 })
            {
                s.Events.Clear();
                poison(s.St);
                s.Step(H);
                AssertFinite(s, id);
                Assert.That(CountEvents(s, SimEventKind.NumericFault), Is.EqualTo(1));
                for (int i = 0; i < 240; i++) { s.Step(H); AssertFinite(s, id); }
            }
        }

        // ------------------------------------------------------------------ Phase 2 pieces
        [Test]
        public void Grounding_HoldsTheBoatOnAShallowBed_AndReportsIt()
        {
            var deep = Make("ilca", Calm(), 0);
            var shoal = Make("ilca", Calm(), 0);
            shoal.Seabed = ShelterGrid.Open(32, -200, -200, 400.0 / 32, 0.35);   // 35 cm of water: the board digs in
            for (int i = 0; i < 20 / H; i++) { deep.Step(H); shoal.Step(H); AssertFinite(shoal, "shoal"); }
            TestContext.WriteLine($"ride deep {deep.Out.Ride:F3} shoal {shoal.Out.Ride:F3}");
            Assert.That(CountEvents(shoal, SimEventKind.Grounding), Is.GreaterThanOrEqualTo(1));
            Assert.That(CountEvents(deep, SimEventKind.Grounding), Is.EqualTo(0));
            Assert.That(shoal.Out.Ride, Is.GreaterThan(deep.Out.Ride + 0.05), "the bed should hold her up");
            Assert.That(Math.Abs(shoal.St.Vy), Is.LessThan(0.05));
        }

        [Test]
        public void Events_SplashOnDrop_CapsizeOnKnockdown()
        {
            var s = Make("hobie", Calm(), 0);
            s.St.Yc += 1.0;
            for (int i = 0; i < 3 / H; i++) s.Step(H);
            Assert.That(CountEvents(s, SimEventKind.Splash), Is.GreaterThanOrEqualTo(1), "no splash from a 1 m drop");
            s.Events.Clear();
            s.St.Ph = 95 * SimMath.D2R;
            s.Step(H);
            Assert.That(CountEvents(s, SimEventKind.Capsize), Is.EqualTo(1));
        }

        [Test]
        public void LiftLag_IsWithinTheSpecWindow()
        {
            Assert.That(LiftingSurface.LagTau(0.15, 15), Is.EqualTo(0.03).Within(1e-12));
            Assert.That(LiftingSurface.Wagner(1, 0), Is.EqualTo(0.5).Within(1e-12), "half of a step arrives at once");
            Assert.That(LiftingSurface.LagTau(0.6, 3), Is.EqualTo(0.08).Within(1e-12));
            double cl = 0; for (int i = 0; i < 12; i++) cl = LiftingSurface.Lag(cl, 1, H, 0.05);   // 100 ms at τ = 50 ms
            Assert.That(cl, Is.EqualTo(1 - Math.Exp(-0.1 / 0.05)).Within(1e-9));
            double v = LiftingSurface.Ventilated(1.2, 1.0, 1, out double cdMul);
            Assert.That(v, Is.EqualTo(0.4).Within(1e-12)); Assert.That(cdMul, Is.EqualTo(3).Within(1e-12));
        }

        [Test]
        public void RideHeightPid_SchedulesSlewLimitsAndDoesNotWindUp()
        {
            Assert.That(RideHeightPid.Schedule(4 * 1000, 1000), Is.EqualTo(0.4).Within(1e-12));   // 2× the tuned speed: gains / 4, clamped
            Assert.That(RideHeightPid.Schedule(1000, 1000), Is.EqualTo(1).Within(1e-12));
            double flap = 0, integ = 0;
            flap = RideHeightPid.Step(1, 0, 0, 1, 0, 0, 0.2, 30 * SimMath.D2R, 0.001, 1, H, false, flap, ref integ);
            Assert.That(flap, Is.EqualTo(30 * SimMath.D2R * H).Within(1e-12), "slew limit");
            // held at the limit for 5 s by a large error: the integrator must not run away past the limit
            for (int i = 0; i < 5 / H; i++) flap = RideHeightPid.Step(1, 0, 0, 1, 2, 0, 0.2, 1, 0.05, 1, H, true, flap, ref integ);
            Assert.That(flap, Is.EqualTo(0.2).Within(1e-9));
            Assert.That(integ, Is.LessThanOrEqualTo(0.2 + 1e-9));
            // error reverses: the flap leaves the limit at once (no wind-up to unwind)
            double before = flap;
            for (int i = 0; i < 12; i++) flap = RideHeightPid.Step(-0.5, 0, 0, 1, 2, 0, 0.2, 1, 0.05, 1, H, true, flap, ref integ);
            Assert.That(flap, Is.LessThan(before - 0.05));
        }

        [Test]
        public void RealismStep_WithSeaSeabedAndEvents_AllocatesNothing()
        {
            var waves = new WaveModel(WaveSpectrum.Sea);
            waves.SetSea(SeaConditions.Lake(18 * SimMath.KT, -Math.PI / 2, 10000, 30));
            var g = ShelterGrid.Open(64, -400, -400, 800.0 / 64, 30);
            waves.SetShelter(g);
            var s = Make("ac75", new SimControls { Tws = 18, Twa = 100, MainSheet = 80, JibSheet = 80, Foil = FoilType.J, CrewMode = CrewMode.Trapeze, AutoRake = true, Rake = 4 }, 12, waves);
            s.Seabed = g;
            for (int i = 0; i < 600; i++) { waves.Update(H, 18 * SimMath.KT, -Math.PI / 2); s.Step(H); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1200; i++) { waves.Update(H, 18 * SimMath.KT, -Math.PI / 2); s.Step(H); if (s.Events.Count > 40) s.Events.Clear(); }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0), $"allocated {after - before} bytes in 10 s of Realism steps");
        }
    }
}

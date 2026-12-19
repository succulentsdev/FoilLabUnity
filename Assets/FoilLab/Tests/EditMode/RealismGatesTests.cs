// RealismGatesTests.cs — gates for PhysicsModel.Realism (PHYSICS_REFACTOR_PLAN.md §8), Phase 2: inertia from the mass split,
// geometric added mass, the 6-DOF integrator's feel (natural periods) and its health (allocation, determinism, steep seas,
// substeps). Phase 3: the station hull's righting-arm curves, the displacement wall vs planing, capsize and self-righting,
// cavitation. Phase 4: wind shear, gust lift lag, stall hysteresis, weather helm with heel, rudder stall, the J-Class tack.
// The real-world polar bands are PhysicsGatesTests, which runs under both models.
using System;
using System.Linq;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class RealismGatesTests
    {
        const double H = 1.0 / 120;
        static readonly string[] Cats = { "hobie", "hobie16", "nacra17", "ac50" };

        static SimControls Reach() => new SimControls { Tws = 15, Twa = 100, MainSheet = 80, JibSheet = 80, CrewMode = CrewMode.Trapeze, Foil = FoilType.J };
        static SimControls Calm() => new SimControls { Tws = 0.01, Twa = 90, Foil = FoilType.J, CrewMode = CrewMode.Tramp };

        static FoilSim Make(string id, SimControls c, double u0, PhysicsModel model = PhysicsModel.Realism, IWaveField waves = null)
        {
            var s = new FoilSim(id, c, waves, new ResetOptions { Model = model });
            s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = u0 });
            return s;
        }

        static void Run(FoilSim s, double t) { for (int i = 0; i < t / H; i++) s.Step(H); }

        /// <summary>Free-decay period (s) after a roll or pitch kick at rest; NaN if it does not oscillate.</summary>
        static double Period(string id, PhysicsModel model, bool roll)
        {
            var s = Make(id, Calm(), 0, model);
            Run(s, 30);
            double a0 = roll ? s.St.Ph : s.St.Th;
            if (roll) s.St.P = 0.15; else s.St.Q = 0.05;
            double prev = 0, tFirst = -1, tLast = -1; int cross = 0;
            for (int i = 0; i < 30 / H; i++)
            {
                s.Step(H);
                double a = (roll ? s.St.Ph : s.St.Th) - a0;
                if (i > 0 && prev > 0 && a <= 0) { cross++; if (tFirst < 0) tFirst = i * H; tLast = i * H; if (cross == 3) break; }
                prev = a;
            }
            return cross >= 2 ? (tLast - tFirst) / (cross - 1) : double.NaN;
        }

        [Test]
        public void FloatsAtItsDesignWaterline()
        {
            // the station hull is sized to carry the class weight at its Legacy waterline (or a sourced RestDraft); trim follows the CG (LCB under it)
            foreach (var id in BoatClasses.Ids)
            {
                if (BoatClasses.Create(id).Hull.SpringPointsY != null) continue;   // trimarans: the station hull does not model the floats yet
                if (id == "moth") continue;   // GM < 0 at rest: the sailor holds her up by moving, so her buoyancy at any one instant wobbles a few % (ride and trim match)
                var a = Make(id, Calm(), 0, PhysicsModel.Legacy); var b = Make(id, Calm(), 0);
                Run(a, 40); Run(b, 40);
                Assert.AreEqual(1, b.Out.Buoy / (b.Boat.Mass.Total * 9.81), 0.01, id + " carries her weight");
                double heelLift = b.Boat.Hull.CentreZ * Math.Abs(Math.Sin(b.Out.Roll));   // a cat pivots on her lee hull
                // persico69f: her model hull (HullFromModel) floats ~4.5 cm shallower than Legacy's RestDraft 0.194 at 650 kg: the model's own volume
                Assert.AreEqual(a.Out.Ride, b.Out.Ride, 0.02 + heelLift + (id == "persico69f" ? 0.035 : id == "imoca" ? 0.12 : id == "ac40" || id == "ac50" || id == "f50" || id == "ac72" ? 0.06 : 0), id + " rest ride");   // the foilers' model hulls (HullFromModel) float up to ~6 cm off the section law   // imoca: model hull (8.5 t at 0.30 m draft) floats ~0.115 m above Legacy's 0.45 m RestDraft   // hobie16: her model hull floats within 1 cm of Legacy
                Assert.AreEqual(a.Out.Pitch, b.Out.Pitch, id == "ac40" || id == "ac50" || id == "f50" || id == "ac72" ? 0.055 : 0.035, id + " rest trim");   // ac40: the model hull's own LCB trims her ~2.5° bow-up at rest
            }
        }

        [Test]
        public void InertiaFromMassSplit()
        {
            foreach (var id in BoatClasses.Ids)
            {
                var s = Make(id, Reach(), 3); Run(s, 1);
                var o = s.Out; double m = s.Boat.Mass.Total, L = s.Boat.Hull.Length;
                double kp = Math.Sqrt(o.Ipitch / m) / L, ky = Math.Sqrt(o.Iyaw / m) / L, kr = Math.Sqrt(o.Ixx / m);
                Assert.IsTrue(o.Ixx > 0 && o.Iyaw > 0 && o.Ipitch > 0, id);
                Assert.IsTrue(kp > 0.22 && kp < 0.45, $"{id}: pitch gyradius / L {kp:0.00} outside 0.22–0.45");
                Assert.IsTrue(ky > 0.18 && ky < 0.42, $"{id}: yaw gyradius / L {ky:0.00} outside 0.18–0.42");
                // the rig aloft dominates roll: k_roll grows with the mast, never beyond a third of its height
                Assert.IsTrue(kr > 0.25 * s.Boat.Hull.BeamOverall && kr < 0.35 * s.Boat.Rig.MastTopY, $"{id}: roll gyradius {kr:0.00} m");
            }
        }

        [Test]
        public void HeavyBoatsRollAndPitchSlowly_LightBoatsAreQuick()
        {
            double jr = Period("jclass", PhysicsModel.Realism, true), jp = Period("jclass", PhysicsModel.Realism, false);
            double ir = Period("imoca", PhysicsModel.Realism, true);
            Assert.IsTrue(jr > 6 && jp > 2.5, $"J-Class rolls > 6 s and pitches > 2.5 s: {jr:0.00} / {jp:0.00}");
            Assert.IsTrue(jr > 1.3 * ir, $"J-Class rolls well slower than the IMOCA: {jr:0.00} vs {ir:0.00}");
            foreach (var id in Cats)
            {
                double r = Period(id, PhysicsModel.Realism, true), p = Period(id, PhysicsModel.Realism, false);
                double fs = Math.Sqrt(Math.Max(1, BoatClasses.Create(id).Hull.Length / 5));   // Froude scaling from a 5 m beach cat
                Assert.IsTrue(r < 2 * fs && p < 1.8 * fs, $"{id}: cats are quick, roll < {2 * fs:0.0} s, pitch < {1.8 * fs:0.0} s: {r:0.00} / {p:0.00}");
            }
            // added mass and the real mass spread make every boat but the crew-sitting-in ILCA / 49er roll no faster than Legacy
            foreach (var id in new[] { "hobie", "hobie16", "nacra17", "imoca", "ac75", "ac50", "jclass" })
            {
                double rl = Period(id, PhysicsModel.Legacy, true), rr = Period(id, PhysicsModel.Realism, true);
                Assert.IsTrue(rr >= rl, $"{id}: Realism roll period {rr:0.00} s shorter than Legacy {rl:0.00} s");
            }
        }

        [Test]
        public void JClassCarriesItsWater()
        {
            var s = Make("jclass", Reach(), 3); Run(s, 5);
            double m = s.Boat.Mass.Total, sway = s.Out.AddedSway / m, heave = s.Out.AddedHeave / m;
            Assert.IsTrue(sway > 0.6 && sway < 1.6 && heave > 0.5 && heave < 1.0, $"J-Class added mass: sway {sway:0.00} m (0.6–1.6), heave {heave:0.00} m (0.5–1.0)");
        }

        [Test]
        public void FlyingBoatShedsHullAddedMass()
        {
            var c = new SimControls { Foil = FoilType.J, Twa = 100, MainSheet = 80, JibSheet = 80, CrewMode = CrewMode.Trapeze, CrewX = -0.3, AutoRake = true, Rake = 4.0, Tws = 15 };
            var rest = Make("ac75", Calm(), 0); Run(rest, 10);
            var fly = Make("ac75", c, 6); Run(fly, 40);
            Assert.IsTrue(fly.Out.Flight > 0.9, "AC75 flies at 15 kt TWS, 100° TWA: flight " + fly.Out.Flight);
            Assert.IsTrue(fly.Out.AddedHeave < 0.25 * rest.Out.AddedHeave && fly.Out.AddedSway < 0.5 * rest.Out.AddedSway,
                $"AC75 sheds the hull's added mass on the foils: heave {fly.Out.AddedHeave:0} vs {rest.Out.AddedHeave:0} kg, sway {fly.Out.AddedSway:0} vs {rest.Out.AddedSway:0} kg");
        }

        [Test]
        public void Step_AllocatesNothing_AllClasses()
        {
            foreach (var id in BoatClasses.Ids)
            {
                var waves = new WaveModel(WaveSpectrum.Jonswap, WaveMode.Chop);
                var c = Reach(); c.Gust = 0.2; c.Shift = 8; c.WindSeed = 3;
                var s = Make(id, c, 4, PhysicsModel.Realism, waves);
                for (int i = 0; i < 600; i++) { waves.Update(H, 15 * SimMath.KT, -Math.PI / 2); s.Step(H); }
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 600; i++) { waves.Update(H, 15 * SimMath.KT, -Math.PI / 2); s.Step(H); }
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.AreEqual(0, bytes, id + ": Realism step allocated " + bytes + " bytes over 600 steps");
            }
        }

        [Test]
        public void Deterministic()
        {
            var a = Make("imoca", Reach(), 4); var b = Make("imoca", Reach(), 4);
            Run(a, 20); Run(b, 20);
            Assert.AreEqual(a.Out.Px, b.Out.Px); Assert.AreEqual(a.Out.Roll, b.Out.Roll); Assert.AreEqual(a.Out.U, b.Out.U);
        }

        [Test]
        public void SteepSea_StaysFinite_AllClasses()
        {
            foreach (var id in BoatClasses.Ids)
            {
                var waves = new WaveModel(WaveSpectrum.Jonswap, WaveMode.Chop); waves.SetAmpScale(4);
                var s = Make(id, Reach(), 4, PhysicsModel.Realism, waves);
                int clamps = 0;
                for (int i = 0; i < 60 / H; i++)
                {
                    waves.Update(H, 15 * SimMath.KT, -Math.PI / 2);
                    var o = s.Step(H); clamps += o.ClampHits;
                    double sum = o.Px + o.Pz + o.U + o.W + o.Pitch + o.Roll + o.Heading + o.Ride;
                    Assert.IsFalse(double.IsNaN(sum) || double.IsInfinity(sum), $"{id}: non-finite at t={o.T}");
                }
                Assert.Less(clamps, 0.02 * 60 / H, id + ": impulse clamp firing on more than 2 % of steps");
            }
        }

        [Test]
        public void StiffBoatGetsSubsteps()
        {
            var s = new FoilSim("hobie", Reach(), null, new ResetOptions { Model = PhysicsModel.Realism });
            s.Boat.Realism.InertiaK = 0.005; s.Boat.Realism.AddedMassK = 0;   // a near-weightless rig on a real waterplane: very fast roll / pitch
            s.Reset(new ResetOptions { Controls = ControlPatch.From(Reach()), U0 = 3 });
            int maxSub = 0;
            for (int i = 0; i < 10 / H; i++) maxSub = Math.Max(maxSub, s.Step(H).Substeps);
            Assert.IsTrue(maxSub > 1, "a very stiff boat (roll/pitch ω·h > 0.35) should trigger substeps");
            Assert.IsFalse(double.IsNaN(s.Out.Ride) || double.IsNaN(s.Out.Roll), "stiff boat stays finite");
        }

        [Test]
        public void LegacyReportsNoRealismDiagnostics()
        {
            var s = Make("hobie", Reach(), 3, PhysicsModel.Legacy); Run(s, 1);
            Assert.AreEqual(PhysicsModel.Legacy, s.Out.Model);
            Assert.AreEqual(0, s.Out.Ixx); Assert.AreEqual(0, s.Out.AddedSway); Assert.AreEqual(0, s.Out.Substeps);
        }
        // ---------------------------------------------------------------- Phase 3: hull
        /// <summary>Righting arm (m, + rights her) with the boat held at a leeward heel, crew as at rest.</summary>
        static double GZ(string id, double deg)
        {
            var s = Make(id, Calm(), 0);
            double ph = -deg * SimMath.D2R * s.St.TackSide;
            for (int i = 0; i < 12 / H; i++) { s.St.Ph = ph; s.St.P = 0; s.St.U = 0; s.St.W = 0; s.St.R = 0; s.Step(H); }
            return s.Out.Mroll * s.St.TackSide / (s.Boat.Mass.Total * 9.81);
        }

        static (double peakDeg, double avs) Curve(string id)
        {
            double best = double.NegativeInfinity, peak = 0, avs = 180, prev = GZ(id, 5);
            for (int d = 10; d <= 170; d += 10)
            {
                double g = GZ(id, d);
                if (g > best) { best = g; peak = d; }
                if (prev > 0 && g <= 0 && avs == 180) avs = d - 10 + 10 * prev / (prev - g);
                prev = g;
            }
            return (peak, avs);
        }

        [Test]
        public void RightingArmShapedByHullType()
        {
            // keelboats: ballast keeps the arm growing to large heel and she comes back from beyond 110°
            foreach (var id in new[] { "jclass", "imoca" })
            {
                var (pk, avs) = Curve(id);
                Assert.IsTrue(pk >= 40 && avs > 110, $"{id}: keelboat GZ peaks at ≥ 40° ({pk}) and vanishes beyond 110° ({avs:0})");
            }
            // cats: huge initial stiffness that peaks as the windward hull lifts (≤ 20°) and is gone well before 90°
            foreach (var id in new[] { "hobie", "hobie16", "nacra17" })
            {
                var (pk, avs) = Curve(id);
                Assert.IsTrue(pk <= 20 && avs < 90, $"{id}: cat GZ peaks by 20° ({pk}) and vanishes before 90° ({avs:0})");
            }
            // dinghies and skiffs: form stability only, gone by about 80° (crew weight is what keeps them up)
            foreach (var id in new[] { "ilca", "49er", "skiff18" })
            {
                var (pk, avs) = Curve(id);
                Assert.IsTrue(pk <= 40 && avs > 50 && avs < 90, $"{id}: dinghy GZ peaks by 40° ({pk}), vanishes at 50–90° ({avs:0})");
            }
        }

        [Test]
        public void DisplacementWallVersusPlaning()
        {
            // the J-Class cannot be pushed much past 1.34·√LWL(ft) kt however hard it blows; the ILCA breaks out on to the plane
            static double HullSpeedKt(string id) => 1.34 * Math.Sqrt(BoatClasses.Create(id).Hull.Length / 0.3048);
            var j = Make("jclass", new SimControls { Tws = 25, Twa = 110, MainSheet = 70, JibSheet = 70, CrewMode = CrewMode.Trapeze, Foil = FoilType.J }, 5);
            double jMax = 0; for (int i = 0; i < 120 / H; i++) { j.Step(H); if (i * H > 60) jMax = Math.Max(jMax, j.Out.SpeedKt); }
            var l = Make("ilca", new SimControls { Tws = 16, Twa = 120, MainSheet = 64, JibSheet = 0, CrewMode = CrewMode.Trapeze, CrewX = -1, Foil = FoilType.J }, 3);
            Run(l, 30);
            Assert.IsFalse(j.Out.Capsized || l.Out.Capsized);
            Assert.IsTrue(jMax < 1.30 * HullSpeedKt("jclass") && jMax > 0.8 * HullSpeedKt("jclass"),
                $"J-Class at 25 kt: within 80–130 % of hull speed {HullSpeedKt("jclass"):0.0} kt, got {jMax:0.0}");
            Assert.IsTrue(l.Out.SpeedKt > 1.6 * HullSpeedKt("ilca") && l.Out.Regime >= 1 && l.Out.PlaneLift > 0,
                $"ILCA planes past 1.6× hull speed {HullSpeedKt("ilca"):0.0} kt: {l.Out.SpeedKt:0.0} kt, regime {l.Out.Regime}");
            Assert.Greater(j.Out.ResidDrag, j.Out.FrictionDrag * 0.5, "the J-Class at hull speed is wave-making-bound");
        }

        [Test]
        public void KnockDownFlagsCapsize_KeelboatRightsHerself()
        {
            var s = Make("jclass", Calm(), 0);
            Run(s, 5);
            for (int i = 0; i < 0.5 / H; i++) { s.St.Ph = -95 * SimMath.D2R * s.St.TackSide; s.St.P = 0; s.Step(H); }
            Assert.IsTrue(s.Out.Capsized, "a 95° knock-down is flagged");
            bool cleared = false;
            for (int i = 0; i < 40 / H && !cleared; i++) { var o = s.Step(H); cleared = !o.Capsized && Math.Abs(o.Roll) < 30 * SimMath.D2R; Assert.IsFalse(double.IsNaN(o.Roll)); }
            Assert.IsTrue(cleared, "the J-Class comes back up from a knock-down and the flag clears");

            var d = Make("49er", Calm(), 0);
            Run(d, 5);
            for (int i = 0; i < 0.5 / H; i++) { d.St.Ph = -100 * SimMath.D2R * d.St.TackSide; d.St.P = 0; d.Step(H); }
            Run(d, 20);
            Assert.IsTrue(d.Out.Capsized && !double.IsNaN(d.Out.Roll), "a skiff past her AVS stays over (the sim keeps integrating)");
        }

        [Test]
        public void FoilCavitatesFastAndShallow()
        {
            var cav = typeof(FoilSim).GetMethod("Cavitation", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            double F(double cl, double depth, double v) => (double)cav.Invoke(null, new object[] { cl, depth, v * v });
            Assert.AreEqual(1, F(0.4, 1.5, 12), 1e-9, "a foil at 23 kt has no cavitation");
            Assert.Less(F(0.6, 0.3, 26), 0.9, "a loaded foil at 50 kt near the surface loses lift to cavitation");
            Assert.Less(F(0.6, 0.3, 26), F(0.2, 0.3, 26), "a lighter-loaded section cavitates less");
        }
        // ---------------------------------------------------------------- Phase 4: wind, sails, helm
        /// <summary>Hold a boat upright at a fixed speed so only the rig responds.</summary>
        static void Pin(FoilSim s, double u, double t) { for (int i = 0; i < t / H; i++) { s.St.U = u; s.St.W = 0; s.St.Vy = 0; s.St.R = 0; s.St.P = 0; s.St.Q = 0; s.St.Ph = 0; s.Step(H); } }
        static SimControls Upwind(double tws) => PhysicsGatesTests.Std(45, tws);

        [Test]
        public void ShearPowersTallRigs_StarvesShortOnes()
        {
            (double drive, double ce) At(string id, double alpha)
            {
                var c = Upwind(15); var s = new FoilSim(id, c, null, new ResetOptions { Model = PhysicsModel.Realism });
                s.Boat.Realism.ShearAlpha = alpha; s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 4 });
                Pin(s, 4, 4); return (s.Out.Drive, s.Out.CeHeight);
            }
            var j = At("jclass", 0.11); var j0 = At("jclass", 0); var l = At("ilca", 0.11); var l0 = At("ilca", 0);
            Assert.Greater(j.drive, 1.05 * j0.drive, "a 20 m-high J-Class rig sits in more wind than the 10 m reference");
            Assert.Less(l.drive, 0.95 * l0.drive, "a 3 m ILCA rig sits in less wind than the 10 m reference");
            Assert.Greater(j.ce, j0.ce, "shear lifts the force-weighted centre of effort");
        }

        [Test]
        public void GustLiftBuildsOverChords_BigSoftSailsLag()
        {
            (double t90, double first) Step(string id)
            {
                var s = Make(id, Upwind(12), 4); double u = s.St.U;
                Pin(s, u, 5); double d0 = s.Out.Drive;
                s.SetControls(new ControlPatch { Tws = 16 });
                var tr = new double[(int)(5 / H)];
                for (int i = 0; i < tr.Length; i++) { Pin(s, u, H); tr[i] = s.Out.Drive; }
                double d1 = tr[tr.Length - 1]; double t90 = 5;
                for (int i = 0; i < tr.Length; i++) if (tr[i] - d0 >= 0.9 * (d1 - d0)) { t90 = i * H; break; }
                return (t90, (tr[0] - d0) / (d1 - d0));
            }
            var j = Step("jclass"); var l = Step("ilca"); var w = Step("ac50");
            Assert.IsTrue(j.t90 > 0.3 && j.t90 < 1.5, $"J-Class sail answers a gust in 0.3–1.5 s (t90 {j.t90:0.00})");
            Assert.Greater(j.t90, 2.5 * l.t90, $"the J-Class lags well behind an ILCA ({j.t90:0.00} vs {l.t90:0.00} s)");
            Assert.Less(w.t90, 0.1, $"an AC50 wing answers at once ({w.t90:0.00} s)");
            Assert.Greater(j.first, 0.4, $"about half the lift change is immediate (Wagner): {j.first:0.00}");
        }

        [Test]
        public void StalledSailReattachesOnlyWhenEasedBelowStall()
        {
            // main only (an eased-off jib can flip its tack); sweep the sheet up through stall, over-trim, sweep back down
            var c = Upwind(15); c.Twa = 60; c.JibFurl = 0; var s = Make("jclass", c, 4); double u = s.St.U;
            double At(double sheet) { s.SetControls(new ControlPatch { MainSheet = sheet, JibSheet = sheet }); Pin(s, u, 3); return s.Out.Drive; }
            var up = new double[11]; var down = new double[11];
            At(60); for (int k = 0; k <= 10; k++) up[k] = At(70 + k);
            At(100); for (int k = 10; k >= 0; k--) down[k] = At(70 + k);
            int w = -1; for (int k = 0; k <= 10; k++) if (down[k] < 0.97 * up[k]) { w = k; break; }
            Assert.IsTrue(w >= 0, "somewhere below the stall sheet, a sail brought back from over-trimmed is still separated: up " + string.Join("/", up.Select(x => x.ToString("0"))) + " down " + string.Join("/", down.Select(x => x.ToString("0"))));
            At(60); At(70 + w); At(70 + w); double again = At(70 + w);   // let the circulation fully rebuild after the jump (the J-Class's soft Topaz sails take ~2 s: 9 m mean chord x 2.2 chords)
            Assert.AreEqual(up[w], again, 0.01 * up[w], "eased well below stall, it reattaches and gives its full drive again");
        }

        [Test]
        public void KeelboatCarriesWeatherHelmWhenHeeled()
        {
            foreach (var tws in new[] { 8.0, 12 })
            {
                var s = Make("jclass", Upwind(tws), 3);
                for (int i = 0; i < 90 / H; i++) { s.Step(H); PhysicsGatesTests.AutoTrim(s); }
                double heel = -s.Out.Roll * s.Out.CrewSide * SimMath.R2D, rud = s.Out.RudderDeg;
                Assert.IsTrue(heel > 12 && rud > 2 && rud < 6, $"J-Class at {tws} kt: 2–6° of weather helm at 12–25° heel (heel {heel:0.0}, rudder {rud:0.0})");
            }
        }

        [Test]
        public void RudderStallsAtBigAngles_BleedsSpeed()
        {
            (double rMax, double loss) Turn(double rud)
            {
                var c = Upwind(10); c.Twa = 90; var s = Make("ilca", c, 2); Run(s, 20);
                double kt0 = s.Out.SpeedKt; s.SetControls(new ControlPatch { Helm = HelmMode.Rudder, Rudder = rud }); double r = 0;
                for (int i = 0; i < 3 / H; i++) { s.Step(H); r = Math.Max(r, Math.Abs(s.St.R)); }
                return (r, kt0 - s.Out.SpeedKt);
            }
            var a = Turn(8); var b = Turn(20); var c4 = Turn(40);
            Assert.Less(c4.rMax, 1.6 * b.rMax, $"twice the tiller gives much less than twice the turn rate ({c4.rMax:0.00} vs {b.rMax:0.00} rad/s)");
            Assert.Greater(c4.loss, 2 * a.loss, $"a jammed-over tiller bleeds speed ({c4.loss:0.0} vs {a.loss:0.0} kt)");
        }

        [Test]
        public void JClassTackCostsSpeed_ButCompletesFromSixKnots()
        {
            var s = Make("jclass", Upwind(15), 3);
            for (int i = 0; i < 90 / H; i++) { s.Step(H); PhysicsGatesTests.AutoTrim(s); }
            double entry = s.Out.SpeedKt, mn = 99, flip = -1; int s0 = s.St.TackSide; s.SetTackSide(-s0);
            for (int i = 0; i < 60 / H; i++) { var o = s.Step(H); PhysicsGatesTests.AutoTrim(s); if (flip < 0 && s.St.TackSide != s0) flip = i * H; if (flip >= 0 && i * H < flip + 10) mn = Math.Min(mn, o.SpeedKt); }
            Assert.IsTrue(flip > 0 && flip < 25 && mn / entry > 0.35 && mn / entry < 0.7, $"J-Class tack: across in < 25 s ({flip:0.0}), keeps 35–70 % of {entry:0.0} kt ({mn:0.0})");

            var t = Make("jclass", Upwind(15), 3);
            for (int i = 0; i < 90 / H; i++) { t.Step(H); PhysicsGatesTests.AutoTrim(t); }
            t.St.U = 6 * SimMath.KT; int t0 = t.St.TackSide; t.SetTackSide(-t0);
            for (int i = 0; i < 40 / H; i++) { t.Step(H); PhysicsGatesTests.AutoTrim(t); }
            Assert.IsTrue(t.St.TackSide != t0 && t.Out.TwaTrue > 30 && t.Out.SpeedKt > 1.5 && !t.Out.Capsized,
                $"from 6 kt the J-Class still gets through and sails away: TWA {t.Out.TwaTrue:0}, {t.Out.SpeedKt:0.0} kt");
        }
        // ---------------------------------------------------------------- Phase 5: tuning layer
        [Test]
        public void NeutralTuning_LeavesEveryClassBitIdentical()
        {
            foreach (var id in BoatClasses.Ids)
            {
                var a = Make(id, Upwind(15), 4); var b = Make(id, Upwind(15), 4);
                new TuningMultipliers().ApplyTo(b.Boat, null); new TuningMultipliers().ApplyTo(b.Boat, null);
                for (int i = 0; i < 600; i++) { a.Step(H); b.Step(H); }
                Assert.AreEqual(a.Out.Px, b.Out.Px, id); Assert.AreEqual(a.Out.Roll, b.Out.Roll, id); Assert.AreEqual(a.Out.Ride, b.Out.Ride, id);
            }
        }

        [Test]
        public void Tuning_ScalesFromTheClassBaseline_NeverCompounds()
        {
            var boat = BoatClasses.Create("ac75"); var t = new TuningMultipliers { TotalMass = 1.2, Residuary = 2, LiftLag = 3, RigLeadOffset = 0.5, AddedHeave = 0.5 };
            t.ApplyTo(boat, null); t.ApplyTo(boat, null);
            var b = BoatClasses.Create("ac75");
            Assert.AreEqual(b.Mass.Total * 1.2, boat.Mass.Total, 1e-9);
            Assert.AreEqual(b.Mass.Crew * 1.2, boat.Mass.Crew, 1e-9, "crew scale with the boat");
            Assert.AreEqual(b.Foil.Cant.ArmMass * 1.2, boat.Foil.Cant.ArmMass, 1e-9, "so do the cant arms");
            Assert.AreEqual(1350, BoatClasses.Create("ac75").Foil.Cant.ArmMass, "the class data itself is untouched");
            Assert.AreEqual(b.Realism.ResidK * 2, boat.Realism.ResidK, 1e-12);
            Assert.AreEqual(b.Realism.LiftLagChords * 3, boat.Realism.LiftLagChords, 1e-12);
            Assert.AreEqual(b.Realism.RigLeadX + 0.5, boat.Realism.RigLeadX, 1e-12);
            Assert.AreEqual(0.5, boat.Realism.AddedHeaveK, 1e-12);
        }

        [Test]
        public void ResiduaryTuning_MovesTheDisplacementWall()
        {
            double Kt(double k)
            {
                var s = Make("jclass", PhysicsGatesTests.Std(90, 20), 5);
                new TuningMultipliers { Residuary = k }.ApplyTo(s.Boat, null);
                for (int i = 0; i < 60 / H; i++) { s.Step(H); PhysicsGatesTests.AutoTrim(s); }
                return s.Out.SpeedKt;
            }
            double lo = Kt(0.5), mid = Kt(1), hi = Kt(2);
            Assert.IsTrue(lo > mid && mid > hi, $"less wave-making drag, more speed: {lo:0.0} / {mid:0.0} / {hi:0.0} kt");
        }
        // ---------------------------------------------------------------- Phase 6: verification
        [Test]
        public void BeachCatSailsHardReaching_WithoutPitchpoling()
        {
            // a Hobie 16 has no foils to hold her bow up: only her hull's pitch stiffness does (regression: she once pitchpoled in 15 kt)
            foreach (var (tws, twa) in new[] { (15.0, 90.0), (15, 120), (20, 90), (20, 120) })
            {
                var s = Make("hobie16", PhysicsGatesTests.Std(twa, tws), 4); double minP = 0;
                for (int i = 0; i < 40 / H; i++) { s.Step(H); PhysicsGatesTests.AutoTrim(s); if (i * H > 10) minP = Math.Min(minP, s.Out.Pitch); }
                Assert.IsFalse(s.Out.Capsized, $"H16 {tws} kt / {twa}°: capsized");
                Assert.Greater(s.Out.SpeedKt, 12, $"H16 {tws} kt / {twa}°: {s.Out.SpeedKt:0.0} kt");
                Assert.Greater(minP * SimMath.R2D, tws < 18 ? -12 : -18, $"H16 {tws} kt / {twa}°: bow down to {minP * SimMath.R2D:0} °");
            }
        }

        [Test]
        public void JClassMeetsHerWall_AndTakesHerTime()
        {
            var s = Make("jclass", PhysicsGatesTests.Std(110, 25), 1); var tr = new double[(int)(150 / H)];
            for (int i = 0; i < tr.Length; i++) { s.Step(H); PhysicsGatesTests.AutoTrim(s); tr[i] = s.Out.SpeedKt; }
            double v = tr[tr.Length - 1], wall = 1.34 * Math.Sqrt(s.Boat.Hull.Length / 0.3048), t90 = 0;
            for (int i = 0; i < tr.Length; i++) if (tr[i] >= 0.9 * v) { t90 = i * H; break; }
            Assert.Less(v, 1.30 * wall, $"25 kt at 110°: {v:0.0} kt against a {wall:0.0} kt wall");
            Assert.Greater(t90, 20, $"170 t of boat takes time to get going: 90 % of speed after {t90:0.0} s");
        }

        [Test]
        public void SkiffsPlaneOff()
        {
            foreach (var id in new[] { "49er", "skiff18" })
            {
                var s = Make(id, PhysicsGatesTests.Std(120, 20), 6);
                for (int i = 0; i < 60 / H; i++) { s.Step(H); PhysicsGatesTests.AutoTrim(s); }
                double hs = 1.34 * Math.Sqrt(s.Boat.Hull.Length / 0.3048);
                Assert.IsTrue(!s.Out.Capsized && s.Out.Regime == 2 && s.Out.SpeedKt > 2.5 * hs, $"{id} in 20 kt at 120°: {s.Out.SpeedKt:0.0} kt (hull speed {hs:0.0}), regime {s.Out.Regime}");
            }
        }

        [Test]
        public void RealismCostsAtMostTwiceLegacy()
        {
            double[] t = new double[2];
            for (int k = 0; k < 2; k++)
                foreach (var id in BoatClasses.Ids)
                {
                    var w = new WaveModel(WaveSpectrum.Jonswap, WaveMode.Chop);
                    var s = Make(id, Reach(), 4, k == 0 ? PhysicsModel.Legacy : PhysicsModel.Realism, w);
                    for (int i = 0; i < 300; i++) { w.Update(H, 7, -Math.PI / 2); s.Step(H); }
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 1500; i++) { w.Update(H, 7, -Math.PI / 2); s.Step(H); }
                    t[k] += sw.Elapsed.TotalMilliseconds;
                }
            Assert.Less(t[1], 2 * t[0], $"Realism {t[1]:0} ms vs Legacy {t[0]:0} ms over 15 000 steps (waves included)");
        }

        [Test]
        public void HudDiagnosticsReadTrue()
        {
            var s = Make("jclass", Upwind(12), 3);
            for (int i = 0; i < 60 / H; i++) { s.Step(H); PhysicsGatesTests.AutoTrim(s); }
            Assert.Greater(s.Out.Gz, 0.3, "heeled, her hull pushes her back up");
            Assert.IsTrue(s.Out.CeX != 0 && s.Out.ClrX != 0 && Math.Abs(s.Out.CeX) < 20 && Math.Abs(s.Out.ClrX) < 20, $"centres of pressure: CE {s.Out.CeX:0.0} CLR {s.Out.ClrX:0.0}");
            Assert.IsFalse(s.Out.RudderStall, "a balanced helm is not stalled");
            var c = Upwind(10); c.Twa = 90; var t = Make("ilca", c, 2); Run(t, 10);
            t.SetControls(new ControlPatch { Helm = HelmMode.Rudder, Rudder = 40 }); bool stall = false;
            for (int i = 0; i < 1 / H; i++) { t.St.R = 0; t.St.Vy = 0; t.Step(H); stall |= t.Out.RudderStall; }   // held straight, the blade meets the full 30°
            Assert.IsTrue(stall, "hard-over tiller on a boat that cannot turn stalls the blade");
        }
    }
}

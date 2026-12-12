// DeckWalkTests.cs — EditMode tests for first-person deck walking and E-to-interact stations: every walkable class gets a deck
// you can stand on with a helm you can reach, walking stays boat-local and inside the rails, no garbage per step, the same result
// at any frame rate, you can climb from a cockpit or pod to the foredeck, the look ray picks the station in front of you, and the
// foil-cant hold reaches the sim while the default keeps every class exactly as before.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class DeckWalkTests
    {
        static readonly string[] Walkable = DeckLayouts.Walkable;
        static readonly string[] NotWalkable = { "hobie", "hobie16", "nacra17", "ilca", "49er", "skiff18", "persico69f" };

        static DeckLayout Layout(string id) => DeckLayouts.For(BoatClasses.Create(id));

        static void Run(DeckWalkModel m, DeckWalkInput i, double seconds, double dt = 1.0 / 60)
        {
            int n = (int)Math.Round(seconds / dt);
            for (int k = 0; k < n; k++) m.Step(i, dt);
        }

        // from the deck to the helm seat and back along the boat's own plan, no single floor change is bigger than a step
        [TestCase("imoca")]
        [TestCase("ac75")]
        public void DeckToHelm_HasNoStepBiggerThanStepUp(string id)
        {
            var b = BoatClasses.Create(id); var L = DeckLayouts.For(b); var h = L.Stations[L.IndexOf(DeckStationKind.Helm)];
            foreach (var (x0, z0) in new[] { (h.X + 2.5, h.Z * 0.0), (h.X - 1.0, 0.0), (h.StandX, h.StandZ) })
            {
                double prev = double.NaN;
                for (int i = 0; i <= 400; i++)
                {
                    double t = i / 400.0, x = x0 + (h.SeatX - x0) * t, z = z0 + (h.SeatZ - z0) * t;
                    if (!L.FloorAt(x, z, out double y)) { prev = double.NaN; continue; }
                    if (!double.IsNaN(prev)) Assert.LessOrEqual(Math.Abs(y - prev), L.StepUp, $"{id}: floor jumps {prev:F2} -> {y:F2} at ({x:F2}, {z:F2})");
                    prev = y;
                }
            }
        }

        [TestCaseSource(nameof(Walkable))]
        public void WalkableClass_HasDeckHelmAndStationsOnIt(string id)
        {
            var b = BoatClasses.Create(id);
            var L = DeckLayouts.For(b);
            Assert.IsNotNull(L, id);
            Assert.IsTrue(L.Inside(L.SpawnX, L.SpawnZ), $"{id}: spawn ({L.SpawnX:F2}, {L.SpawnZ:F2}) is off the deck");
            int helms = 0;
            foreach (var s in L.Stations)
            {
                Assert.IsTrue(L.FloorAt(s.X, s.Z, out double f), $"{id}: {s.Label} at ({s.X:F2}, {s.Z:F2}) has no deck under it");
                Assert.That(s.Y, Is.EqualTo(f + s.Height).Within(1e-9), $"{id}: {s.Label} height");
                if (s.Kind != DeckStationKind.Helm) continue;
                helms++;
                Assert.IsTrue(L.Inside(s.StandX, s.StandZ), $"{id}: helm stand-up spot ({s.StandX:F2}, {s.StandZ:F2}) is off the deck");
                Assert.Greater(s.SeatEyeY, 0.3, $"{id}: seated eye height");
            }
            Assert.GreaterOrEqual(helms, 1, $"{id}: no helm");
            Assert.AreEqual(b.Foil?.Cant != null, L.IndexOf(DeckStationKind.FoilCant) >= 0, $"{id}: cant station only where the class cants its foils");
            Assert.AreEqual(b.Foil?.RideCtl != null, L.IndexOf(DeckStationKind.RideHeight) >= 0, $"{id}: ride-height station only where the class has a flight controller");
            Assert.GreaterOrEqual(L.IndexOf(DeckStationKind.MainSheet), 0, $"{id}: main trim station");
            Assert.GreaterOrEqual(L.IndexOf(DeckStationKind.Autopilot), 0, $"{id}: autopilot station");
        }

        [TestCaseSource(nameof(NotWalkable))]
        public void SmallBoats_AreNotWalkable(string id)
        {
            Assert.IsFalse(DeckLayouts.IsWalkable(id));
            Assert.IsNull(Layout(id));
        }

        [TestCaseSource(nameof(Walkable))]
        public void WalkingAround_StaysInsideTheRails(string id)
        {
            var L = Layout(id);
            var m = new DeckWalkModel(L);
            // a long walk in every direction, sprinting and jumping, turning all the while
            for (int k = 0; k < 8; k++)
            {
                var i = new DeckWalkInput { Forward = 1, Strafe = k % 3 - 1, Sprint = k % 2 == 0, Jump = k % 3 == 0, LookYaw = 3 };
                for (int s = 0; s < 240; s++)
                {
                    m.Step(i, 1.0 / 60);
                    Assert.IsTrue(L.Inside(m.X, m.Z), $"{id}: walked off the deck at ({m.X:F2}, {m.Z:F2})");
                    Assert.IsTrue(double.IsFinite(m.Y) && m.Y > -2 && m.Y < 30, $"{id}: height {m.Y}");
                }
            }
            Assert.AreEqual(0, m.Respawns, $"{id}: the walker fell off and was respawned");
        }

        [Test]
        public void Rail_StopsYouAtTheDeckEdge()
        {
            var L = Layout("imoca");
            var m = new DeckWalkModel(L);
            m.Reset(0, 0, 90);   // midships, facing starboard
            Run(m, new DeckWalkInput { Forward = 1, Sprint = true }, 3);
            Assert.That(m.Z, Is.InRange(2.85 - L.RailInset - 0.2, 2.85 - L.RailInset + 1e-9), "held at the starboard rail");
            Assert.AreEqual(0, m.Vz, 1e-9, "no velocity into the rail");
            Assert.IsTrue(m.Grounded);
        }

        [Test]
        public void SnappyControl_ReachesWalkSpeedQuicklyAndStops()
        {
            var m = new DeckWalkModel(Layout("jclass"));
            m.Reset(5, 0, 0);
            Run(m, new DeckWalkInput { Forward = 1 }, 0.12);
            Assert.That(m.Vx, Is.EqualTo(m.WalkSpeed).Within(0.05), "full walking speed within ~0.1 s");
            Run(m, new DeckWalkInput(), 0.12);
            Assert.That(Math.Abs(m.Vx), Is.LessThan(0.05), "stops within ~0.1 s");
        }

        [TestCase("imoca")]
        [TestCase("ac75")]
        [TestCase("ac72")]
        [TestCase("f50")]
        [TestCase("gitana17")]
        [TestCase("corsairF27")]
        public void FromTheHelm_YouCanReachTheForedeck(string id)
        {
            var L = Layout(id);
            var m = new DeckWalkModel(L);
            double startX = m.X, mast = BoatClasses.Create(id).Rig.MastX;
            // walk forward with a jump whenever a cockpit edge, pod side or coachroof is in the way; when stuck, side-step outboard
            // to get round the mast and inboard again past it, as the bow narrows
            double best = m.X; int stuck = 0;
            for (int s = 0; s < 60 * 20 && m.X < mast + 1.5; s++)
            {
                var i = new DeckWalkInput { Forward = 1, Jump = true, Strafe = stuck > 30 ? (m.Z >= 0 ? 1 : -1) * (m.X > mast ? -1 : 1) : 0 };
                m.Step(i, 1.0 / 60);
                if (m.X > best + 0.01) { best = m.X; stuck = 0; } else stuck++;
            }
            Assert.Greater(m.X, mast + 1.5, $"{id}: from ({startX:F1}) got only to x = {m.X:F2}, z = {m.Z:F2}");
            Assert.AreEqual(0, m.Respawns);
        }

        [Test]
        public void SameWalk_AtAnyFrameRate()
        {
            var a = new DeckWalkModel(Layout("imoca")); var b = new DeckWalkModel(Layout("imoca"));
            a.Reset(2, -1, 20); b.Reset(2, -1, 20);
            var i = new DeckWalkInput { Forward = 1, Strafe = 0.3 };
            Run(a, i, 1.0, 1.0 / 30); Run(b, i, 1.0, 1.0 / 144);
            Assert.That(Math.Abs(a.X - b.X) + Math.Abs(a.Z - b.Z), Is.LessThan(0.05), $"30 fps ({a.X:F3}, {a.Z:F3}) vs 144 fps ({b.X:F3}, {b.Z:F3})");
        }

        [Test]
        public void Crouch_SlowsYouAndLowersTheEye()
        {
            var m = new DeckWalkModel(Layout("jclass"));
            m.Reset(0, 0, 0);
            double stand = m.EyeHeight;
            Run(m, new DeckWalkInput { Forward = 1, Crouch = true }, 1);
            Assert.That(m.Vx, Is.EqualTo(m.CrouchSpeed).Within(0.01));
            Assert.That(m.EyeHeight, Is.EqualTo(m.EyeCrouch).Within(1e-6));
            Assert.Less(m.EyeHeight, stand);
        }

        [Test]
        public void Jump_LeavesTheDeckAndLandsAgain()
        {
            var m = new DeckWalkModel(Layout("jclass"));
            m.Reset(0, 0, 0);
            double y0 = m.Y, peak = y0;
            m.Step(new DeckWalkInput { Jump = true }, 1.0 / 60);
            Assert.IsFalse(m.Grounded);
            for (int s = 0; s < 120; s++) { m.Step(new DeckWalkInput(), 1.0 / 60); peak = Math.Max(peak, m.Y); }
            Assert.That(peak - y0, Is.EqualTo(m.JumpHeight).Within(0.06));
            Assert.IsTrue(m.Grounded); Assert.AreEqual(y0, m.Y, 1e-9);
        }

        [Test]
        public void Mast_BlocksTheWay()
        {
            var L = Layout("jclass");
            var m = new DeckWalkModel(L);
            double mx = BoatClasses.Create("jclass").Rig.MastX;
            m.Reset(mx - 2, 0, 0);
            Run(m, new DeckWalkInput { Forward = 1 }, 2);
            Assert.Less(m.X, mx - 0.3, "walked through the mast");
        }

        [Test]
        public void Walking_AllocatesNothing()
        {
            var L = Layout("imoca");
            var m = new DeckWalkModel(L);
            var i = new DeckWalkInput { Forward = 1, Strafe = 0.5, LookYaw = 2, Jump = true };
            long least = long.MaxValue;
            for (int round = 0; round < 4; round++)   // the first rounds can carry the runtime's own tier-up allocations
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int s = 0; s < 5000; s++)
                {
                    m.Step(i, 1.0 / 60);
                    m.Look(out double dx, out double dy, out double dz);
                    DeckInteraction.Pick(L, m.X, m.EyeY, m.Z, dx, dy, dz, DeckInteraction.Reach, out _);
                }
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Assert.AreEqual(0, least, "bytes allocated by 5000 steps of walking and picking");
        }

        [Test]
        public void LookingAtTheWheel_PicksTheHelm()
        {
            var L = Layout("imoca");
            int h = L.IndexOf(DeckStationKind.Helm); var s = L.Stations[h];
            var m = new DeckWalkModel(L);
            m.Reset(s.StandX, s.StandZ, 0);
            double ex = m.X, ey = m.EyeY, ez = m.Z, dx = s.X - ex, dy = s.Y - ey, dz = s.Z - ez, n = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            int picked = DeckInteraction.Pick(L, ex, ey, ez, dx / n, dy / n, dz / n, DeckInteraction.Reach, out double dist);
            Assert.AreEqual(DeckStationKind.Helm, L.Stations[picked].Kind);
            Assert.Less(dist, DeckInteraction.Reach);
            Assert.AreEqual("[E] Take helm", DeckInteraction.Prompt(L.Stations[picked], new SimControls(), true, true, false));
            Assert.AreEqual("[E] Leave helm", DeckInteraction.Prompt(L.Stations[picked], new SimControls(), true, true, true));
            // looking straight up, or at the helm from the bow, picks nothing
            Assert.AreEqual(-1, DeckInteraction.Pick(L, ex, ey, ez, 0, 1, 0, DeckInteraction.Reach, out _));
            Assert.AreEqual(-1, DeckInteraction.Pick(L, 8, 4, 0, -1, 0, 0, DeckInteraction.Reach, out _));
        }

        [Test]
        public void StationActions_Cycle()
        {
            Assert.AreEqual(0, DeckInteraction.FurlTarget(1)); Assert.AreEqual(1, DeckInteraction.FurlTarget(0));
            Assert.AreEqual(CantHold.WindwardUp, DeckInteraction.NextCant(CantHold.Auto));
            Assert.AreEqual(CantHold.BothDown, DeckInteraction.NextCant(CantHold.WindwardUp));
            Assert.AreEqual(CantHold.Auto, DeckInteraction.NextCant(CantHold.BothDown));
            Assert.AreEqual(6, DeckInteraction.NextRide(4)); Assert.AreEqual(2, DeckInteraction.NextRide(6)); Assert.AreEqual(4, DeckInteraction.NextRide(2));
            Assert.AreEqual(100, DeckInteraction.Sheet(99, 2)); Assert.AreEqual(0, DeckInteraction.Sheet(1, -2)); Assert.AreEqual(56, DeckInteraction.Sheet(50, 2));
            Assert.AreEqual(0.4, DeckInteraction.Ramp(0.1, 1, 0.6, 0.5), 1e-12);
        }

        static FoilSim Imoca(CantHold hold)
        {
            var c = new SimControls { Tws = 0.01, Twa = 90, CantHold = hold };
            return new FoilSim("imoca", c, null, new ResetOptions { U0 = 0, Model = PhysicsModel.Realism, Controls = ControlPatch.From(c) });
        }

        [Test]
        public void CantHold_ReachesTheSim()
        {
            // at rest the cant automation keeps both foils down; holding the windward one up raises it, and both-down drops it again
            var auto = Imoca(CantHold.Auto); var up = Imoca(CantHold.WindwardUp);
            for (int s = 0; s < 120 * 12; s++) { auto.Step(1.0 / 120); up.Step(1.0 / 120); }
            int ww = up.St.TackSide > 0 ? 1 : 0;
            Assert.Less(auto.St.Cant[ww], 0.05, "auto: windward foil down at rest");
            Assert.Greater(up.St.Cant[ww], 0.95, "hold: windward foil up");
            up.SetControls(new ControlPatch { CantHold = CantHold.BothDown });
            for (int s = 0; s < 120 * 12; s++) up.Step(1.0 / 120);
            Assert.Less(up.St.Cant[ww], 0.05, "both down after the hold changes");
            Assert.IsTrue(new SimControls().SameAs(new SimControls()));
            Assert.IsFalse(new SimControls().SameAs(new SimControls { CantHold = CantHold.BothDown }));
        }
    }
}

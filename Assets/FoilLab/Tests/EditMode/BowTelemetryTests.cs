using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class BowEntryTests
    {
        static HullEmitter Sample => new HullEmitter { Wet = true, Length = 5, HalfBeam = 0.5,
            BowSurge = 3, EntryDepth = 0.2, EntryHalfBeam = 0.14, EntryArea = 0.028 };

        [Test] public void BreakerHasTwoFacesAndTurnsDownPastTheCrown()
        {
            var owner = new UnityEngine.GameObject("Breaker test");
            var view = new BowSheetView(owner.transform, UnityEngine.Shader.Find("FoilLab/BowSheet"), 0);
            var mesh = owner.GetComponentInChildren<UnityEngine.MeshFilter>().sharedMesh;
            try
            {
                var driver = new WaterUniformDriver { HullFxCount = 1 };
                driver.Hulls[0] = new WaterUniformDriver.HullFx {
                    Fwd = new V3(1,0,0), Right = new V3(0,0,1), Wet = true, Strength = 1, Speed = 7,
                    PortFilm = 0.06, StarboardFilm = 0.06, PortLaunchSpeed = 2.8, StarboardLaunchSpeed = 2.8,
                    Entry = new WaterUniformDriver.BowEntry {
                        Run = 3, Width = 0.28, Beam = 0.25, Spread = 0.16, Port = 0.15, Starboard = 0.15
                    }
                };
                view.Push(driver, null, null);
                var vertices = mesh.vertices;
                var uv = mesh.uv;
                int first = System.Array.FindIndex(uv, v => v.x >= 0.4f);
                int last = System.Array.FindIndex(uv, first, v => v.x > uv[first].x) - 1;
                int tip = (first + last) / 2;
                float crown = vertices[first].y;
                for (int i = first; i < tip; i++)
                    crown = UnityEngine.Mathf.Max(crown, vertices[i].y);
                Assert.Greater(crown, vertices[tip].y + 0.015f);
                Assert.Greater(vertices[tip].z, vertices[last].z);
                Assert.Greater(UnityEngine.Vector3.Distance(vertices[first+3], vertices[last-3]), 0.03f);
                // Cached film alone cannot keep a lifted hull drawing.
                driver.Hulls[0].Wet = false;
                view.Push(driver, null, null);
                Assert.IsFalse(owner.GetComponentInChildren<UnityEngine.MeshRenderer>().enabled);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
                UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(view.Material);
            }
        }

        [Test] public void LipFollowsTheLoadedSideBelowMeanSeaLevel()
        {
            var h = Sample;
            h.BowSway = 1;
            var fx = new WaterUniformDriver.HullFx {
                Bow = new V3(4, -0.6, 2), Fwd = new V3(1,0,0), Right = new V3(0,0,1),
                Entry = WaterUniformDriver.BowEntry.From(h, 4, 1), Speed = h.BowSurge
            };
            var port = fx.Lip(-1, 0.16, null, 0);
            var starboard = fx.Lip(1, 0.16, null, 0);
            Assert.Less(starboard.y, 0);
            Assert.Greater(starboard.y, port.y);
            Assert.AreEqual(fx.Bow.z, (port.z + starboard.z) / 2, 1e-8);
            Assert.AreEqual(fx.Bow.x - 0.16 * fx.Entry.Run, port.x, 1e-8);
            Assert.Greater(fx.Breaking(1), fx.Breaking(-1));
        }

        [Test] public void BothLipsJoinAtTheRoundedStem()
        {
            var hull = new WaterUniformDriver.HullFx {
                Bow = new V3(5, -0.2, 3), Fwd = new V3(1, 0, 0), Right = new V3(0, 0, 1),
                Entry = new WaterUniformDriver.BowEntry {
                    Run = 3, Width = 0.28, Beam = 0.25, Spread = 0.16, Port = 0.04, Starboard = 0.14
                }
            };
            var leftStem = hull.Lip(-1, 0, null, 0);
            var rightStem = hull.Lip(1, 0, null, 0);
            Assert.AreEqual(leftStem.x, rightStem.x, 1e-9);
            Assert.AreEqual(leftStem.y, rightStem.y, 1e-9);
            Assert.AreEqual(leftStem.z, rightStem.z, 1e-9);
            Assert.AreEqual(hull.Bow.z, rightStem.z, 1e-9);
            Assert.Greater(rightStem.y, hull.Bow.y);
            var leftShoulder = hull.Lip(-1, 0.16, null, 0);
            var rightShoulder = hull.Lip(1, 0.16, null, 0);
            Assert.Less(leftShoulder.z, hull.Bow.z);
            Assert.Greater(rightShoulder.z, hull.Bow.z);
            Assert.Greater(rightShoulder.y, leftShoulder.y);
        }

        [Test] public void DropletsSpanTheFrameAndStopUnderwater()
        {
            var spray = new FoilSpray(false, new Mulberry32(13), EnvLookData.SprayRate);
            var f = new V3(1,0,0);
            var r = new V3(0,0,1);
            var p = new V3(1,-0.4,2);
            void Launch(bool under, double strength)
            {
                spray.Begin(0.02, 1, 6, 0, under, f, r, f * 6);
                spray.BowWhisker(1, p + f, p, p - f, r, strength * 0.0006, 2.3, impact: 0, mistDetail: 1);
                spray.End();
            }
            Launch(true, 1);
            Launch(false, 0);
            Assert.Zero(spray.Emitted);
            Launch(false, 1);
            Assert.Greater(spray.Live, 4);
            for (int i = 0; i < spray.Live; i++)
            {
                Assert.Less(spray.Pos[3*i+1], 0);
                Assert.Greater(spray.Vel[3*i+1], 0);
                Assert.Greater(spray.Vel[3*i+2], 0);
                Assert.That(spray.Prm[4*i], Is.InRange(0.98f, 1f));
                if (i > 0) Assert.Less(spray.Prm[4*i], spray.Prm[4*i-4]);
            }
        }

        [Test] public void NoAttachedWaveWhenDryStoppedReversingOrDisabled()
        {
            var h = Sample;
            Assert.Zero(WaterUniformDriver.BowEntry.From(h, 4, 0).Run);
            h.Wet = false;
            Assert.Zero(WaterUniformDriver.BowEntry.From(h, 4, 1).Run);
            h.Wet = true;
            h.EntryDepth = 0;
            Assert.Zero(WaterUniformDriver.BowEntry.From(h, 4, 1).Run);
            h.EntryDepth = 0.2;
            foreach (double u in new[] { 0.0, -3.0 })
            {
                h.BowSurge = u;
                Assert.Zero(WaterUniformDriver.BowEntry.From(h, 4, 1).Run);
            }
        }

        [Test] public void FullnessSpeedAndLeewayChangeTheShoulders()
        {
            var h = Sample;
            var fine = WaterUniformDriver.BowEntry.From(h, 4, 1);
            Assert.AreEqual(fine.Port, fine.Starboard);
            Assert.Zero(fine.CrestOffset(0));
            h.EntryHalfBeam = 0.32;
            h.EntryArea = 0.064;
            var full = WaterUniformDriver.BowEntry.From(h, 4, 1);
            Assert.Greater(full.Port, fine.Port);
            Assert.Greater(full.CrestOffset(0.4), fine.CrestOffset(0.4));
            h.BowSurge = 6;
            h.BowSway = 1;
            var fast = WaterUniformDriver.BowEntry.From(h, 4, 1);
            Assert.Greater(fast.Run, full.Run);
            Assert.Greater(fast.Starboard, fast.Port);
            h.BowSway = -1;
            Assert.AreEqual(fast.Starboard, WaterUniformDriver.BowEntry.From(h, 4, 1).Port, 1e-8);
        }

        [TestCaseSource(typeof(BoatClasses), nameof(BoatClasses.Ids))]
        public void EveryClassHasBoundedEntryAtDisplacementSpeed(string id)
        {
            var sim = new FoilSim(id, new SimControls(), null);
            sim.Reset(new ResetOptions { U0 = 2, Model = PhysicsModel.Realism });
            var o = sim.Advance(1.0 / 60);
            bool active = false;
            for (int i = 0; i < o.HullCount; i++)
            {
                var h = o.Hulls[i];
                var e = WaterUniformDriver.BowEntry.From(h, h.BowLocal.x - h.SternLocal.x, 1);
                Assert.That(e.Run, Is.InRange(0, h.Length));
                Assert.That(e.Port, Is.InRange(0, 2 * h.EntryDepth));
                Assert.That(e.Starboard, Is.InRange(0, 2 * h.EntryDepth));
                active |= e.Port > 0 && e.Starboard > 0 && h.EntryHalfBeam > 0;
            }
            Assert.IsTrue(active);
        }
    }

    public class BowTelemetryTests
    {
        static SimOutput Run(string id, double tws, int seconds)
        {
            var c = new SimControls { Tws = tws, Twa = 100, MainSheet = 60, JibSheet = 60, JibFurl = 1 };
            var s = new FoilSim(id, c, null);
            s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 3, Model = PhysicsModel.Realism });
            SimOutput o = null;
            for (int i = 0; i < 60 * seconds; i++) o = s.Advance(1.0 / 60);
            return o;
        }

        [Test] public void DisplacementHullIsWetWithBowImmersion()
        {
            var o = Run("hobie16", 12, 40);
            Assert.Greater(o.BowImmersion, 0.05); Assert.Greater(o.HullWettedLength, 1.0);
            Assert.Less(o.AirFlowX, 0, "apparent wind carries the air aft");
        }

        [Test] public void FoilingBoatHasNoHullWaveAndKeepsStrutSpray()
        {
            var o = Run("ac75", 22, 40);
            Assert.AreEqual(1.0, o.Flight, 1e-6); Assert.AreEqual(0.0, o.HullWettedLength, 1e-6);
            Assert.AreEqual(0.0, o.SlamIntensity, 1e-6); Assert.Greater(o.FoilStrutImmersion, 0.1); Assert.Greater(o.FoilStrutSpeed, 10);
        }

        static void AssertGated(SimOutput o)
        {
            for (int i = 0; i < o.HullCount; i++)
            {
                var h = o.Hulls[i];
                Assert.AreEqual(h.Wet, h.Immersion > 0, $"hull {i}: Wet follows Immersion");
                if (!h.Wet) Assert.AreEqual(0.0, h.Immersion, 0.0, $"hull {i}: a dry hull reads exactly 0");
                else Assert.Greater(h.BowLocal.x, h.SternLocal.x, $"hull {i}: entry forward of exit");
            }
        }

        [Test] public void CatEmitsOnePerHullAndTheLeewardHullIsWet()
        {
            var o = Run("hobie16", 12, 40);
            Assert.AreEqual(2, o.HullCount);
            Assert.Less(o.Hulls[0].CentreZ, 0); Assert.Greater(o.Hulls[1].CentreZ, 0);
            AssertGated(o);
            Assert.IsTrue(o.Hulls[0].Wet || o.Hulls[1].Wet, "a sailing displacement cat has a hull in the water");
            for (int i = 0; i < 2; i++) if (o.Hulls[i].Wet) Assert.Greater(o.Hulls[i].Speed, 1.0);
        }

        [Test] public void FoilingBoatHullsReadZeroImmersion()
        {
            var o = Run("ac75", 22, 40);
            Assert.AreEqual(1, o.HullCount);
            AssertGated(o);
            Assert.IsFalse(o.Hulls[0].Wet); Assert.AreEqual(0.0, o.Hulls[0].Immersion, 0.0);
        }

        [Test] public void TrimaranHasMainHullAndTwoAmas()
        {
            var o = Run("corsairF27", 12, 30);
            Assert.AreEqual(3, o.HullCount);
            Assert.IsFalse(o.Hulls[0].Ama); Assert.IsTrue(o.Hulls[1].Ama); Assert.IsTrue(o.Hulls[2].Ama);
            Assert.Less(o.Hulls[1].CentreZ, 0); Assert.Greater(o.Hulls[2].CentreZ, 0);
            Assert.Greater(o.Hulls[1].Sharpness, o.Hulls[0].Sharpness, "an ama bow is finer than the main hull's");
            AssertGated(o);
            Assert.IsTrue(o.Hulls[0].Wet, "the main hull floats");
        }

        [Test] public void MonohullEmitsOneBluntHull()
        {
            var o = Run("ilca", 12, 30);
            Assert.AreEqual(1, o.HullCount);
            AssertGated(o);
            Assert.IsTrue(o.Hulls[0].Wet); Assert.Less(o.Hulls[0].Sharpness, 0.3);
        }
    }
}

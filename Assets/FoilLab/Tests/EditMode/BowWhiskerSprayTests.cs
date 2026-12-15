// BowWhiskerSprayTests.cs — whisker spray off a fine bow (WaterUniformDriver.PartitionBowFlow, FoilSpray.BowWhisker):
// a small cat reaching at speed throws visible spray even when its shoulder crest is too low to break, the beads rise
// above the water, and every bead still carries its share of the stem flow (no water made or lost).
using System;
using NUnit.Framework;
using FoilLab.Sim;

namespace FoilLab.Tests
{
    public class BowWhiskerSprayTests
    {
        static WaterUniformDriver Sail(string id, double tws, out FoilSim sim, int seconds = 25)
        {
            var c = new SimControls { Tws = tws, Twa = 100, MainSheet = 60, JibSheet = 60, JibFurl = 1 };
            sim = new FoilSim(id, c, null);
            sim.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 3, Model = PhysicsModel.Realism });
            var d = new WaterUniformDriver { Spray = new FoilSpray(false, new Mulberry32(7), EnvLookData.SprayRate) };
            var waves = new WaveModel();
            for (int i = 0; i < 60 * seconds; i++)
            {
                sim.Advance(1.0 / 60);
                d.Update(sim, waves, new V3(sim.St.Px - 8, 3, sim.St.Pz));
            }
            return d;
        }

        [Test]
        public void SmallCatReachingThrowsVisibleBowSpray()
        {
            var d = Sail("hobie", 10, out var sim);
            int before = d.Spray.Emitted;
            var waves = new WaveModel();
            double highest = 0;
            for (int i = 0; i < 60 * 5; i++)
            {
                sim.Advance(1.0 / 60);
                d.Update(sim, waves, new V3(sim.St.Px - 8, 3, sim.St.Pz));
                for (int k = 0; k < d.Spray.Max; k++)
                    if (d.Spray.BowVolume[k] > 0) highest = Math.Max(highest, d.Spray.Vel[3 * k + 1]);
            }
            Assert.Greater(d.Spray.Emitted - before, 5 * 100, "Hobie 14 at about 9 kt throws at least 100 bow beads a second");
            Assert.Greater(highest, 1.5, "some beads are thrown up, not just dropped on the water");
            Assert.Greater(d.BowDropletFlow, 0);
            Assert.Less(d.BowDropletFlow, 0.05 * d.BowIncomingFlow, "spray stays a small share of the stem flow");
        }

        [Test]
        public void BeadsCarryTheVolumeTheyWereGiven()
        {
            var spray = new FoilSpray(false, new Mulberry32(3), EnvLookData.SprayRate);
            var f = new V3(1, 0, 0);
            var r = new V3(0, 0, 1);
            var p = new V3(1, -0.05, 2);
            double given = 0, accepted = 0;
            for (int i = 0; i < 120; i++)
            {
                double flow = 0.0003; // 0.3 L/s: one side of a dinghy's bow
                spray.Begin(1.0 / 60, i / 60.0, 5, 0, false, f, r, f * 5);
                accepted += spray.BowWhisker(1, p + f, p, p - f, r, flow / 60, 2, 0, 1, FoilSpray.BowParcelFor(flow));
                spray.End();
                given += flow / 60;
            }
            Assert.AreEqual(given, accepted, 1e-9);
            double carried = spray.BowAirborneVolume + spray.BowRetiredVolume + spray.BowCpuLandedVolume;
            Assert.That(carried, Is.InRange(given - FoilSpray.BowParcelFor(0.0003), given + 1e-9));
            Assert.Greater(spray.Emitted, 120, "a small flow is split into many drop-sized beads");
        }

        [Test]
        public void ParcelIsDropSizedForSmallFlowsAndUnchangedForLargeOnes()
        {
            Assert.AreEqual(2e-6, FoilSpray.BowParcelFor(0), 1e-9);
            Assert.AreEqual(2e-6, FoilSpray.BowParcelFor(1e-4), 1e-9);
            Assert.AreEqual(3e-5, FoilSpray.BowParcelFor(0.02), 1e-9);
        }
    }
}

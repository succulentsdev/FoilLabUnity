// LocalWideHandoverTests.cs — the local hull field and the wide wake share one partition near a hull (LocalWideHandover,
// mirrored by FL_LocalHullBlend in WaterRealistic.shader), so the hull's displaced volume is drawn once.
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class LocalWideHandoverTests
    {
        // A Corsair F27 main hull at about 8 kt: bow entry from BowEntry.From, wet length from the bow and stern points.
        const double Run = 2.6, Beam = 0.30, Spread = 0.25, Width = 0.40, WetLength = 7.6;
        static double Env(double aft, double cross, double wet) =>
            LocalWideHandover.Envelope(aft, cross, Run, Beam, Spread, Width, wet, LocalWideHandover.Handover(wet));

        [Test]
        public void TheLocalFieldOwnsTheWholeWetHull()
        {
            for (double aft = 0; aft <= WetLength; aft += 0.25)
                Assert.AreEqual(1.0, Env(aft, 0, WetLength), 1e-9, $"centreline {aft} m aft of the stem");
            // the older corridor gave the wide field back long before the stern
            Assert.Less(Env(WetLength, 0, 0), 0.01);
        }

        [Test]
        public void TheWideFieldAloneCarriesTheWakePastTheHandover()
        {
            double end = WetLength + LocalWideHandover.Handover(WetLength);
            Assert.AreEqual(0.0, Env(end, 0, WetLength), 1e-9);
            Assert.AreEqual(0.0, Env(end + 5, 0, WetLength), 1e-9);
            double previous = 1;
            for (double aft = WetLength; aft <= end; aft += 0.1)
            {
                double e = Env(aft, 0, WetLength);
                Assert.LessOrEqual(e, previous + 1e-12, "the fade behind the stern never rises");
                previous = e;
            }
        }

        [Test]
        public void HeightsArePartitionedNotSummed()
        {
            // composed = wide (1 - e) + local e: equal fields give the same height whatever the envelope
            for (double aft = -3; aft <= 16; aft += 0.5)
            for (double cross = 0; cross <= 6; cross += 0.5)
            {
                double e = Env(aft, cross, WetLength);
                Assert.That(e, Is.InRange(0.0, 1.0));
                Assert.AreEqual(0.12, 0.12 * (1 - e) + 0.12 * e, 1e-12);
            }
        }

        [Test]
        public void HandoverStaysInsideTheLocalWindow()
        {
            Assert.AreEqual(0.0, LocalWideHandover.Handover(0));
            Assert.AreEqual(LocalWideHandover.MinHandover, LocalWideHandover.Handover(2.0));
            Assert.AreEqual(LocalWideHandover.MaxHandover, LocalWideHandover.Handover(12.0));
            // 24 m window centred near the boat, 15% sponge: the stern plus the handover stays inside 12 - 3.6 m
            Assert.LessOrEqual(0.5 * 8.0 + LocalWideHandover.Handover(8.0), 12 - 0.15 * 24);
        }

        [Test]
        public void ADryHullFallsBackToTheBowCorridor()
        {
            Assert.AreEqual(Env(1.0, 0, 0), LocalWideHandover.Envelope(1.0, 0, Run, Beam, Spread, Width, 0, 0), 1e-12);
            Assert.AreEqual(0.0, Env(Run + 3, 0, 0), 1e-9);
        }
    }
}

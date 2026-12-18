// ChineSprayTests.cs â€” the chine spray sheets (ChineSpray): a fast hull shouldering water aside throws a sheet that rises
// and falls ballistically on the outside of each side, a slow or dry hull throws nothing, the heeled-down side throws more,
// released rows stay where they were thrown when the hull turns, and stepping allocates nothing.
using System;
using NUnit.Framework;
using FoilLab.Sim;

namespace FoilLab.Tests
{
    public class ChineSprayTests
    {
        const int C = ChineSpray.Columns;

        static ChineSpray.Hull Hull(double bias = 0) => new ChineSpray.Hull {
            Wet = true, Fwd = new V3(1, 0, 0), Right = new V3(0, 0, 1), Bias = bias };

        // A hull along +x, its waterline edge 0.4 m out, moving at speed with a narrowing bow.
        static ChineSpray.Station[] Stations(int side, double speed, double x0 = 0, double sway = 0, double flare = 0.35)
        {
            var s = new ChineSpray.Station[C];
            for (int c = 0; c < C; c++)
                s[c] = new ChineSpray.Station {
                    Edge = new V3(x0 + 0.1 * c, 0, 0.4 * side), Surge = speed, Sway = sway, Down = 0, Flare = flare, Wet = true };
            return s;
        }

        static double Run(ChineSpray spray, int side, double speed, double seconds, double bias = 0, double sway = 0)
        {
            double t = 0;
            for (; t <= seconds; t += 1.0 / 90)
                spray.Step(t, 0, side, Hull(bias), Stations(side, speed, speed * t, sway), 1);
            return t;
        }

        static double Opacity(ChineSpray s, int sheet)
        {
            double sum = 0;
            for (int i = 0; i < ChineSpray.PerSheet; i++) sum += s.Uv1[(sheet * ChineSpray.PerSheet + i) * 4];
            return sum;
        }

        [Test]
        public void FastHullThrowsAnOutwardSheet()
        {
            var spray = new ChineSpray(1);
            Run(spray, 1, 7, 0.5);
            Assert.IsTrue(spray.Live[1]);
            int o = ChineSpray.PerSheet, airborne = 0;
            for (int i = 0; i < ChineSpray.PerSheet; i++)
            {
                var p = spray.Position[o + i];
                Assert.IsFalse(double.IsNaN(p.x + p.y + p.z));
                if (spray.Uv1[(o + i) * 4] <= 0) continue;
                // outboard of the waterline edge (starboard is +z), and in the air near release
                Assert.GreaterOrEqual(p.z, 0.4 - 1e-9);
                if (spray.Uv1[(o + i) * 4 + 2] > 0.02) airborne++;
            }
            Assert.Greater(airborne, 20);
        }

        [Test]
        public void SlowOrDryHullThrowsNothing()
        {
            var slow = new ChineSpray(1);
            Run(slow, 1, 0.5, 0.5);
            Assert.IsFalse(slow.Live[1]);
            var dry = new ChineSpray(1);
            var hull = Hull();
            hull.Wet = false;
            dry.Step(0, 0, 1, hull, Stations(1, 7), 1);
            Assert.IsFalse(dry.Live[1]);
        }

        [Test]
        public void HeeledDownSideThrowsMore()
        {
            var level = new ChineSpray(1);
            Run(level, 1, 6, 0.4);
            var heeled = new ChineSpray(1);
            Run(heeled, 1, 6, 0.4, bias: 0.6);
            Assert.Greater(Opacity(heeled, 1), 1.2 * Opacity(level, 1));
        }

        [Test]
        public void LeewayFeedsTheSideFacingIt()
        {
            var lee = new ChineSpray(1);
            Run(lee, 1, 6, 0.4, sway: 1.2);
            var weather = new ChineSpray(1);
            Run(weather, -1, 6, 0.4, sway: 1.2);
            Assert.Greater(Opacity(lee, 1), Opacity(weather, 0));
        }

        [Test]
        public void ReleasedRowsKeepTheirPlace()
        {
            var spray = new ChineSpray(1);
            double t = Run(spray, 1, 6, 0.3);
            // The oldest fixed row was thrown from where the hull was, not from the live contact.
            int oldest = ChineSpray.PerSheet + (ChineSpray.Rows - 1) * C;
            double rowX = spray.Root[oldest].x, liveX = spray.Root[ChineSpray.PerSheet].x;
            Assert.Less(rowX, liveX - 0.5);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UnreleasedRowsCollapseAtTheLiveEdge(bool reentering)
        {
            var spray = new ChineSpray(1);
            var hull = Hull();
            double t = 1;
            if (reentering)
            {
                t = Run(spray, 1, 8, 0.5);
                var dry = hull;
                dry.Wet = false;
                spray.Step(t, 0, 1, dry, Stations(1, 8, 8 * t), 1);
                t += 1.0 / 90;
            }

            var stations = Stations(1, 8, x0: 100);
            for (int c = 0; c < C; c++)
                stations[c].Edge += new V3(0, 1, 40);
            spray.Step(t, 0, 1, hull, stations, 1);

            Assert.IsTrue(spray.Live[1]);
            for (int i = 0; i < ChineSpray.PerSheet; i++)
            {
                int vertex = ChineSpray.PerSheet + i;
                V3 edge = stations[i % C].Edge;
                Assert.Less((spray.Root[vertex] - edge).Length, 0.001, $"Root at vertex {i}");
                Assert.Less((spray.Position[vertex] - edge).Length, 0.05, $"Position at vertex {i}");
                if (i < C) continue;
                var livePosition = spray.Position[ChineSpray.PerSheet + i % C];
                Assert.Less((spray.Position[vertex] - livePosition).Length, 0.001, $"Collapse at vertex {i}");
                Assert.AreEqual(0.0, spray.Uv1[vertex * 4], $"Opacity at vertex {i}");
            }
        }

        static (double lift, double spread) FineBowEnvelope(double speed, bool impact = false)
        {
            var spray = new ChineSpray(1);
            var hull = Hull();
            double lift = 0, spread = 0;
            for (int frame = 0; frame <= 54; frame++)
            {
                double t = frame / 90.0;
                var stations = Stations(1, speed, x0: speed * t, flare: 0.10);
                // A short wave impact loads only the middle stations on this side of the bow.
                if (impact && frame >= 18 && frame < 30)
                    for (int c = C / 2 - 2; c <= C / 2 + 2; c++)
                        stations[c].Down = 1.3;
                spray.Step(t, 0, 1, hull, stations, 1);
                int start = ChineSpray.PerSheet;
                for (int i = start; i < start + ChineSpray.PerSheet; i++)
                {
                    int q = i * 4;
                    if (spray.Uv1[q] <= 0) continue;
                    lift = Math.Max(lift, spray.Uv1[q + 2]);
                    spread = Math.Max(spread, spray.Position[i].z - spray.Root[i].z);
                }
            }
            return (lift, spread);
        }

        [Test]
        public void FineBowThrowsAHigherAndWiderSheetAtSpeed()
        {
            var slow = FineBowEnvelope(1.55);
            var medium = FineBowEnvelope(4.6);
            var fast = FineBowEnvelope(8.2);

            Assert.Less(slow.lift, 0.035);
            Assert.Less(slow.spread, 0.09);
            Assert.Greater(medium.lift, slow.lift);
            Assert.Greater(medium.spread, slow.spread);
            Assert.Greater(fast.lift, Math.Max(0.15, medium.lift));
            Assert.Greater(fast.spread, Math.Max(0.55, medium.spread));
        }

        [Test]
        public void LocalWaveImpactThrowsAHigherAndWiderSheet()
        {
            var calm = FineBowEnvelope(4.6);
            var impact = FineBowEnvelope(4.6, impact: true);

            Assert.Greater(impact.lift, calm.lift + 0.15);
            Assert.Greater(impact.spread, calm.spread + 0.15);
        }

        [Test]
        public void SheetLivesAboutHalfASecond()
        {
            var spray = new ChineSpray(1);
            Run(spray, 1, 7, 1.0);
            int o = ChineSpray.PerSheet, mid = ChineSpray.Columns / 2;
            double Life(int row) => spray.Uv0[(o + row * C + mid) * 4 + 3];
            double Alpha(int row) => spray.Uv1[(o + row * C + mid) * 4];
            // row r holds the release from (r - 1) ticks ago: about 0.26 s old at row 20 and still drawn, gone by the oldest row
            Assert.Less(Life(20), 1);
            Assert.Greater(Alpha(20), 0);
            Assert.AreEqual(1.0, Life(ChineSpray.Rows - 1), 1e-9);
            Assert.AreEqual(0.0, Alpha(ChineSpray.Rows - 1), 1e-12);
            Assert.GreaterOrEqual((ChineSpray.Rows - 1.0) / ChineSpray.Hz, 0.44);
        }

        [Test]
        public void MeshStaysWithinSixteenBitIndices()
        {
            Assert.Less(3 * ChineSpray.Sides * ChineSpray.PerSheet, 65536);
        }

        [Test]
        public void CatmullRomPassesThroughAndKeepsStraightLines()
        {
            Assert.AreEqual(2.0, ChineSpray.CatmullRom(0, 2, 5, 9, 0), 1e-12);
            Assert.AreEqual(5.0, ChineSpray.CatmullRom(0, 2, 5, 9, 1), 1e-12);
            Assert.AreEqual(2.5, ChineSpray.CatmullRom(1, 2, 3, 4, 0.5), 1e-12);
            Assert.AreEqual(2.9, ChineSpray.CatmullRom(0, 1, 2, 3, 0.9) + 1.0, 1e-12);
        }

        [Test]
        public void SteppingAllocatesNothing()
        {
            var spray = new ChineSpray(1);
            var stations = Stations(1, 7);
            var hull = Hull();
            for (int i = 0; i < 600; i++) spray.Step(i / 72.0, 0, 1, hull, stations, 1);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 600; i < 900; i++) spray.Step(i / 72.0, 0, 1, hull, stations, 1);
            long grown = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, grown);
        }
    }
}

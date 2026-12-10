// FantasyVoyageTests.cs — FantasyVoyage (voyage.js) against the web's numbers: sampled with node from src/maps/fantasy/voyage.js at web main a9cb67a.
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class FantasyVoyageTests
    {
        // x, riverZ, pathY, raftSpeed, baseY, riverCurv, crossing mist, crossing t
        static readonly double[][] Rows =
        {
            new[] { 40, 80.059339, 3.678824, 8.737149, 0, 6.442970e-3, 0.062177, 0 },
            new[] { 500, -21.638351, 0, 8, 0, -4.149339e-4, 0, 0 },
            new[] { 1000, -163.660732, -30, 8, -30, 1.961205e-3, 0, 0 },
            new[] { 2300, -15.621132, -30, 8, -30, -4.527744e-3, 0.009146, 0.131480 },
            new[] { 3500, 104.611856, -22.500009, 7.999403, -55, 9.894996e-3, 0.256376, 0.418506 },
            new[] { 3900, 345.423912, 7.536369, 8.518349, 10, -1.524946e-2, 0.499352, 0.527261 },
            new[] { 7000, 248.657699, -70, 8, -70, 3.462813e-4, 0.004320, 0.095423 },
            new[] { -500, 47.895981, -38.011653, 6.56, -55, -5.196794e-3, 0, 0 },
        };

        [Test] public void RouteMatchesTheWeb()
        {
            foreach (var r in Rows)
            {
                double x = r[0]; var c = FantasyVoyage.CrossingAt(x);
                Assert.AreEqual(r[1], FantasyVoyage.RiverZ(x), 2e-5, $"riverZ({x})");
                Assert.AreEqual(r[2], FantasyVoyage.PathY(x), 2e-5, $"pathY({x})");
                Assert.AreEqual(r[3], FantasyVoyage.RaftSpeed(x), 2e-5, $"raftSpeed({x})");
                Assert.AreEqual(r[4], FantasyVoyage.BaseY(x), 2e-5, $"baseY({x})");
                Assert.AreEqual(r[5], FantasyVoyage.RiverCurv(x), 2e-8, $"riverCurv({x})");
                Assert.AreEqual(r[6], c.mist, 2e-6, $"mist({x})");
                Assert.AreEqual(r[7], c.t, 2e-6, $"crossfade({x})");
                Assert.AreEqual(0.221556, FantasyVoyage.RaftYaw(x, 12.5), 2e-6, $"raftYaw({x})");
            }
        }

        [Test] public void ReachOffsetsChainTheChannels()
        {
            Assert.AreEqual(-116.476716, FantasyVoyage.ZOff(3), 2e-5);
            Assert.AreEqual(125.919223, FantasyVoyage.ZOff(-2), 2e-5);
            Assert.AreEqual(323.088602, FantasyVoyage.ZOff(12), 2e-5);
            // the river is continuous across every boundary
            for (int k = -3; k < 14; k++) { double xb = k * FantasyVoyage.Reach; Assert.AreEqual(FantasyVoyage.RiverZ(xb - 1e-6), FantasyVoyage.RiverZ(xb), 1e-3, $"boundary {k}"); }
        }

        [Test] public void TenBiomesAndTheirChannels()
        {
            Assert.AreEqual(10, FantasyVoyage.Order.Length);
            foreach (var id in FantasyVoyage.Order) Assert.IsNotNull(FantasyVoyage.ChannelOf(id), id);
            Assert.AreEqual(FantasyVoyage.Order[0], FantasyVoyage.IdOf(10)); Assert.AreEqual(FantasyVoyage.Order[9], FantasyVoyage.IdOf(-1));
        }
    }
}

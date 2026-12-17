using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class SprayDragTests
    {
        [Test]
        public void Spray_OnlyFastAndGrowsBowDown()
        {
            double v8 = 8 * SimMath.KT, v24 = 24 * SimMath.KT;
            double fn(double v) => v / Math.Sqrt(9.81 * 5.04);
            Assert.AreEqual(0, FoilSim.SprayDrag(v8, 0.3, fn(v8), 0, 0.1), 1e-9, "8 kt: no spray drag");
            double level = FoilSim.SprayDrag(v24, 0.3, fn(v24), 0, 0.1), down = FoilSim.SprayDrag(v24, 0.3, fn(v24), 5, 0.1);
            Console.WriteLine($"24 kt, b 0.3 m, cd 0.1: level {level:0} N, 5° bow down {down:0} N");
            Assert.Greater(level, 0);
            Assert.AreEqual(2 * level, down, 1e-6, "5° bow down doubles it");
            Assert.AreEqual(0, FoilSim.SprayDrag(v24, 0.3, fn(v24), 0, 0), 1e-9, "cd 0: off");
        }
    }
}

using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    /// <summary>Hobie 16 crew at speed: from 10 kt the player can walk back past the trampoline to the rear corner casting.</summary>
    public class CrewCornerAftTests
    {
        static double WalkAft(CatamaranCrewModel crew, BoatParams b, double kt, double secs)
        {
            var cmd = new CatamaranCrewCommand { RailLock = true, ForeAftInput = -1, BoatSpeedKt = kt };
            for (int i = 0; i < secs * 60; i++) crew.Step(b, 1, cmd, 1.0 / 60);
            return crew.Pos.x;
        }

        [Test]
        public void Hobie16_CornerOpensFromTenKnots()
        {
            var b = BoatClasses.Create("hobie16");
            var crew = new CatamaranCrewModel(); crew.Reset(b, 1);
            double slow = WalkAft(crew, b, 6, 4);
            double fast = WalkAft(crew, b, 12, 4);
            var idle = new CatamaranCrewCommand { RailLock = true, BoatSpeedKt = 6 };
            for (int i = 0; i < 6 * 60; i++) crew.Step(b, 1, idle, 1.0 / 60);
            double back = crew.Pos.x;
            Console.WriteLine($"aftmost x: 6 kt {slow:0.00} m | 12 kt {fast:0.00} m | slowed to 6 kt {back:0.00} m");
            Assert.AreEqual(-1.5, slow, 0.08, "under 10 kt the trampoline's aft edge is the limit");
            Assert.AreEqual(-1.75, fast, 0.08, "at 10 kt+ back to the corner casting");
            Assert.AreEqual(-1.5, back, 0.08, "slowing down, the crew steps back onto the trampoline");
            Assert.AreEqual(-1.0, CatamaranCrewModel.AftNormMin(b, 9), 1e-9);
            Assert.AreEqual(-1.0, CatamaranCrewModel.AftNormMin(BoatClasses.Create("nacra17"), 20), 1e-9, "only classes with a corner limit");
        }
    }
}

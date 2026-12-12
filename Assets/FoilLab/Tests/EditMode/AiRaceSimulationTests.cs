// AiRaceSimulationTests.cs — headless pure-C# AI race: two real FoilSim boats start cleanly, tack upwind, round the windward mark and finish.
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class AiRaceSimulationTests
    {
        static HeadlessRace Run(out bool finished, uint seed = 7)
        {
            var course = RaceCourse.Simple(0, 0, 300, 1, 120, 40, 90);
            var h = HeadlessRace.Create("hobie16", 2, new[] { AiSkill.Pro, AiSkill.GrandPrix }, 13, course, 45, 0, 0, seed);
            finished = h.Run(900);
            return h;
        }

        [Test]
        public void TwoBoatMatchRaceStartsTacksRoundsAndFinishes()
        {
            var h = Run(out bool done);
            Assert.IsTrue(done, "both boats finish inside 900 s of race time");
            Assert.AreEqual(0, h.Nans, "no NaN/Inf in any boat state");
            Assert.Less(h.MaxIronsSeconds, 20, "never stuck in irons");
            for (int i = 0; i < h.Dir.Count; i++)
            {
                var b = h.Dir.Boats[i];
                Assert.GreaterOrEqual(b.StartTime, 0, "boat " + i + " started after the gun (not OCS)");
                Assert.AreNotEqual(StartStatus.Ocs, b.Start, "boat " + i + " is clear of the line");
                Assert.Greater(b.Ai.Tacks, 0, "boat " + i + " tacked upwind");
                Assert.IsTrue(b.FinishTime > b.StartTime, "boat " + i + " finished");
            }
            Assert.AreNotEqual(h.Dir.Boats[0].Place, h.Dir.Boats[1].Place);
        }

        [Test]
        public void RaceIsDeterministic()
        {
            var a = Run(out _); var b = Run(out _);
            for (int i = 0; i < a.Dir.Count; i++) Assert.AreEqual(a.Dir.Boats[i].FinishTime, b.Dir.Boats[i].FinishTime, 1e-9);
        }
    }
}

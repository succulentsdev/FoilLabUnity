// R2akCourseTests.cs — r2ak.js timing: the start gate starts the clock, gates count only in order, the finish records splits and the best.
using FoilLab;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class R2akCourseTests
    {
        [Test]
        public void GatesCountInOrderAndTheFinishSetsTheBest()
        {
            var c = new R2akCourse();
            c.StartPose(out double px, out double pz);
            Assert.IsNull(c.Update(px, pz, 0, out _), "120 m short of the start: nothing yet");
            Assert.AreEqual(0, c.Next);
            StringAssert.StartsWith("R2AK — go!", c.Update(c.G[0].X, c.G[0].Z, 1, out _));
            Assert.AreEqual(1, c.Next);
            Assert.IsNull(c.Update(c.G[2].X, c.G[2].Z, 50, out _), "a gate out of order does not count");
            for (int i = 1; i < c.G.Length - 1; i++) { StringAssert.StartsWith(c.G[i].Name, c.Update(c.G[i].X, c.G[i].Z, 100 * i, out _)); Assert.AreEqual(i + 1, c.Next); }
            var fin = c.Update(c.G[4].X, c.G[4].Z, 601, out bool pb);
            Assert.IsTrue(pb); StringAssert.Contains("new best", fin);
            Assert.AreEqual(600, c.Done, 1e-9); Assert.AreEqual(600, c.Best, 1e-9); Assert.AreEqual(4, c.Splits.Count);
            StringAssert.Contains("finished 10:00", c.Hud(0, 0, 700));
        }

        [Test]
        public void GateFrameIsAcrossTheCourse()
        {
            var c = new R2akCourse();
            foreach (var g in c.G) Assert.AreEqual(1, g.AcrossX * g.AcrossX + g.AcrossZ * g.AcrossZ, 1e-9, g.Name);
            Assert.AreEqual(-2100 * 0.7, c.G[0].X, 1e-9); Assert.AreEqual(1900 * 0.7, c.G[0].Z, 1e-9);
        }
    }
}

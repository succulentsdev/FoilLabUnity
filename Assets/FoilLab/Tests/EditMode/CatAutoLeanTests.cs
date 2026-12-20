using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class CatAutoLeanTests
    {
        static CatLeanInput In(double heel, double wet, bool outKey = false, bool inKey = false)
            => new CatLeanInput { HeelLeeDeg = heel, WindwardWet01 = wet, PlayerOut = outKey, PlayerIn = inKey };

        [Test]
        public void StaysInWhileTheWindwardHullIsDown()
        {
            var l = new CatAutoLean(); l.Reset(0);
            for (int i = 0; i < 300; i++) l.Step(In(3, 1.0), 0.02, true, 0);
            Assert.AreEqual(0.0, l.Lean, 1e-9);
        }

        [Test]
        public void LeansOutSlowlyWhenTheHullFlies()
        {
            var l = new CatAutoLean(); l.Reset(0);
            for (int i = 0; i < 25; i++) l.Step(In(5, 0.0), 0.02, true, 0);   // 0.5 s
            Assert.Greater(l.Lean, 0.1); Assert.Less(l.Lean, 0.3);            // 0.4 per second: not a step
            for (int i = 0; i < 400; i++) l.Step(In(5, 0.0), 0.02, true, 0);
            Assert.Greater(l.Lean, 0.4);
        }

        [Test]
        public void PlayerLeanIsHeldAfterRelease()
        {
            var l = new CatAutoLean(); l.Reset(0);
            for (int i = 0; i < 50; i++) l.Step(In(0, 1.0, outKey: true), 0.02, true, 0);   // 1 s out
            double leaned = l.Lean; Assert.Greater(leaned, 0.4);
            for (int i = 0; i < 100; i++) l.Step(In(0, 1.0), 0.02, true, 0);                // 2 s released: held
            Assert.AreEqual(leaned, l.Lean, 1e-9);
            for (int i = 0; i < 400; i++) l.Step(In(0, 1.0), 0.02, true, 0);                // then back in
            Assert.AreEqual(0.0, l.Lean, 1e-9);
        }

        [Test]
        public void NeedRisesWithHeelAndFlyingHull()
        {
            var l = new CatAutoLean(); l.Reset(0);
            l.Step(In(0, 1.0), 0.02, true, 0); double calm = l.Need;
            l.Step(In(8, 1.0), 0.02, true, 0); double heeled = l.Need;
            l.Step(In(8, 0.0), 0.02, true, 0); double flying = l.Need;
            Assert.Less(calm, heeled); Assert.Less(heeled, flying + 1e-9); Assert.LessOrEqual(flying, 1.0);
        }

        [Test]
        public void ModelLeanRoundTrips()
        {
            var boat = BoatClasses.Create("hobie16");
            var m = new CatamaranCrewModel(); m.Reset(boat, 1, CrewMode.Hike);
            foreach (double want in new[] { 0.0, 0.3, 0.6, 0.8, 1.0 })
            {
                var cmd = new CatamaranCrewCommand { RailLock = true, UseAutoLean = true, AutoLean = want };
                for (int i = 0; i < 5; i++) m.Step(boat, 1, in cmd, 0.02);
                Assert.AreEqual(want, m.LeanLevel, 0.03, "lean " + want);
            }
        }
    }
}

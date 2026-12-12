using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    // A partly furled jib: less area, CE forward and lower, shape loss and roll drag. Fully out is unchanged.
    public class JibFurlPhysicsTests
    {
        static double Speed(string id, double furl)
        {
            var c = new SimControls { Tws = 15, Twa = 100, MainSheet = 60, JibSheet = 60, JibFurl = furl };
            var s = new FoilSim(id, c, null);
            s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 3 });
            SimOutput o = null;
            for (int i = 0; i < 60 * 30; i++) o = s.Advance(1.0 / 60);
            return o.U;
        }

        [TestCase("hobie")]
        [TestCase("ac75")]
        public void FurlingSlowsTheBoatMonotonically(string id)
        {
            double full = Speed(id, 1), half = Speed(id, 0.5), none = Speed(id, 0);
            Assert.That(full, Is.GreaterThan(half + 0.5), "half furled is slower");
            Assert.That(half, Is.GreaterThan(none), "fully furled is slowest");
        }
    }
}

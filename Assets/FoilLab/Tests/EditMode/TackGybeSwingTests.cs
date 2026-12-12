using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class TackGybeSwingTests
    {
        [Test]
        public void GybeSwingsTheBoomAcrossInUnderASecondWithoutAJump()
        {
            var c = new SimControls { Tws = 15, Twa = 150, MainSheet = 60, JibSheet = 60, JibFurl = 1 };
            var s = new FoilSim("ac75", c, null) { SmoothBoom = true };
            s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 8 });
            SimOutput o = null;
            for (int i = 0; i < 60 * 20; i++) o = s.Advance(1.0 / 60);
            double before = o.MainAngle;
            s.SetTackSide(-s.St.TackSide);
            double prev = before, maxStep = 0, swingT = 0; bool slam = false;
            for (int i = 0; i < 60 * 16; i++)
            {
                o = s.Advance(1.0 / 60);
                maxStep = System.Math.Max(maxStep, System.Math.Abs(o.MainAngle - prev)); prev = o.MainAngle;
                if (o.Maneuver == 2) swingT += 1.0 / 60;
                slam |= o.GybeSlam;
            }
            Assert.That(o.MainAngle * before, Is.LessThan(0), "ended on the other side");
            Assert.That(swingT, Is.InRange(0.3, 1.0), "swing duration");
            Assert.That(maxStep, Is.LessThan(0.25), "no one-frame flip");
            Assert.That(slam, Is.True, "the boom fetched up with a slam");
        }
    }
}

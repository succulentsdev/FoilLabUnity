using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class ActuatorTests
    {
        [Test]
        public void FullTravelTakesAboutFullTimeAndStopsSoftly()
        {
            double v = 0, vel = 0, t = 0, dt = 1.0 / 60, maxVel = 0, lastVel = 0;
            while (v < 1 && t < 10) { Actuator.Ease(ref v, ref vel, 1, dt, 2.8); t += dt; maxVel = System.Math.Max(maxVel, vel); lastVel = vel; }
            Assert.That(t, Is.InRange(2.6, 3.0), "full travel time");
            Assert.That(lastVel, Is.LessThan(0.35 * maxVel), "decelerated before the stop");
            Assert.That(v, Is.EqualTo(1).Within(1e-9));
        }

        [Test]
        public void NeverOvershootsAndReverses()
        {
            double v = 0, vel = 0, dt = 1.0 / 60;
            for (int i = 0; i < 60; i++) Actuator.Ease(ref v, ref vel, 1, dt, 2);
            for (int i = 0; i < 600; i++) { Actuator.Ease(ref v, ref vel, 0, dt, 2); Assert.That(v, Is.InRange(-1e-9, 1.2)); }
            Assert.That(v, Is.EqualTo(0).Within(1e-9));
        }
    }
}

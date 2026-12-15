using FoilLab;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class FirstPersonSailorCameraTests
    {
        [Test]
        public void AnchorsAreOrderedSeatedHikingTrapezeAndMirrorBySide()
        {
            var seat = FirstPersonMath.Anchor(SailorPosture.Seated, 1, 1.0, 1.0, 0.57, 0.85, 0, 0, 0);
            var hike = FirstPersonMath.Anchor(SailorPosture.Hiking, 1, 1.0, 1.0, 0.57, 0.85, 0, 1, 0);
            var trap = FirstPersonMath.Anchor(SailorPosture.Trapeze, 1, 1.0, 1.0, 0.57, 0.85, 0, 0, 1);
            Assert.Greater(hike.z, seat.z);
            Assert.Greater(trap.z, hike.z);
            Assert.That(trap.z - 1.0, Is.InRange(1.09f, 1.41f));
            Assert.That(seat.y - 0.85, Is.InRange(0.75, 0.90));
            Assert.Less(hike.y, seat.y);
            var port = FirstPersonMath.Anchor(SailorPosture.Trapeze, -1, 1.0, 1.0, 0.57, 0.85, 0, 0, 1);
            Assert.AreEqual(-trap.z, port.z, 1e-5f);
        }

        [Test]
        public void RollShareAndSwayScale()
        {
            Assert.AreEqual(0.2f, FirstPersonMath.RollShare(0.8f), 1e-5f);
            Assert.AreEqual(1f, FirstPersonMath.SwaySpeedScale(0), 1e-5f);
            Assert.Less(FirstPersonMath.SwaySpeedScale(25), 0.25f);
        }
    }
}

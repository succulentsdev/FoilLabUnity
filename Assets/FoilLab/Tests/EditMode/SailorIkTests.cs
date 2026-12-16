// SailorIkTests.cs — the rigged sailor's math: framerate-independent damping, the two-bone IK solve on numbers and on live
// transforms, stance blending, the tack duck curve, the tiller-extension grip, and which boats get the rigged sailor.
using NUnit.Framework;
using UnityEngine;

namespace FoilLab.Tests
{
    public class SailorIkTests
    {
        [Test]
        public void DampIsFramerateIndependent()
        {
            float one = SailorIk.Damp(0f, 1f, 6f, 0.1f);
            float two = SailorIk.Damp(SailorIk.Damp(0f, 1f, 6f, 0.05f), 1f, 6f, 0.05f);
            Assert.AreEqual(one, two, 1e-5f);
            Assert.AreEqual(0f, SailorIk.DampT(6f, 0f), 1e-6f);
            Assert.Less(SailorIk.DampT(6f, 10f), 1.0000001f);
        }

        [Test]
        public void SolveMidKeepsSegmentLengthsAndBendsTowardPole()
        {
            Vector3 root = Vector3.zero, target = new Vector3(0, -0.6f, 0.3f), pole = new Vector3(0, 0, 1);
            Vector3 mid = SailorIk.SolveMid(root, target, 0.45f, 0.42f, pole);
            Assert.AreEqual(0.45f, Vector3.Distance(root, mid), 1e-4f);
            Assert.AreEqual(0.42f, Vector3.Distance(mid, target), 1e-3f);
            Vector3 dir = target.normalized;
            Assert.Greater(Vector3.Dot(Vector3.ProjectOnPlane(mid, dir), Vector3.ProjectOnPlane(pole, dir)), 0f, "knee bends toward the pole");
        }

        [Test]
        public void SolveMidClampsOutOfReachTargets()
        {
            Vector3 mid = SailorIk.SolveMid(Vector3.zero, new Vector3(0, 0, 5f), 0.45f, 0.42f, Vector3.up);
            Assert.AreEqual(0.45f, mid.magnitude, 1e-4f);
            Assert.Greater(mid.z, 0.44f, "a straight reach toward the target");
            Vector3 folded = SailorIk.SolveMid(Vector3.zero, Vector3.zero, 0.45f, 0.42f, Vector3.up);
            Assert.IsFalse(float.IsNaN(folded.x) || float.IsNaN(folded.y) || float.IsNaN(folded.z));
        }

        [Test]
        public void SolveChainPutsTheEndOnAReachableTarget()
        {
            var a = new GameObject("upper").transform; var b = new GameObject("lower").transform; var c = new GameObject("end").transform;
            try
            {
                b.SetParent(a, false); b.localPosition = new Vector3(0, -0.45f, 0);
                c.SetParent(b, false); c.localPosition = new Vector3(0, -0.42f, 0);
                a.SetPositionAndRotation(new Vector3(0, 1f, 0), Quaternion.Euler(0, 0, 20));
                var target = new Vector3(0.2f, 0.5f, 0.4f);
                SailorIk.SolveChain(a, b, c, target, new Vector3(0, 1f, 1f));
                Assert.AreEqual(0f, Vector3.Distance(c.position, target), 1e-3f);
                Assert.AreEqual(0.45f, Vector3.Distance(a.position, b.position), 1e-4f, "bones keep their length");
            }
            finally { Object.DestroyImmediate(a.gameObject); }
        }

        [Test]
        public void StanceWeightsBlendAndSumToOne()
        {
            Vector3 w = SailorIk.StanceTarget(SailorStance.Seated);
            for (int i = 0; i < 30; i++)
            {
                w = SailorIk.BlendStance(w, SailorStance.Trapeze, 3.5f, 1f / 60f);
                Assert.AreEqual(1f, w.x + w.y + w.z, 1e-4f);
            }
            Assert.Greater(w.z, 0.5f); Assert.Less(w.z, 1f, "eases in, no snap");
        }

        [Test]
        public void DuckPeaksMidCrossingAndIsZeroAtTheRails()
        {
            Assert.AreEqual(0f, SailorIk.Duck(0.8f, -0.8f, 0.8f), 1e-5f);
            Assert.AreEqual(0f, SailorIk.Duck(0.8f, -0.8f, -0.8f), 1e-5f);
            Assert.AreEqual(1f, SailorIk.Duck(0.8f, -0.8f, 0f), 1e-5f);
            Assert.AreEqual(0f, SailorIk.Duck(0.5f, 0.5f, 0.5f), 1e-5f);
        }

        [Test]
        public void StickGripSitsAtTheStickLengthTowardTheHand()
        {
            Vector3 pivot = new Vector3(-2f, 0.7f, 0f), hand = new Vector3(-1.2f, 1.1f, -0.6f);
            Vector3 g = SailorIk.StickGrip(pivot, hand, 1.1f);
            Assert.AreEqual(1.1f, Vector3.Distance(pivot, g), 1e-4f);
            Assert.Greater(Vector3.Dot((g - pivot).normalized, (hand - pivot).normalized), 0.9999f);
        }

        [Test]
        public void ProfilesCoverHobie16AndF27Only()
        {
            Assert.IsNotNull(SailorBoatProfile.For("hobie16"));
            Assert.IsTrue(SailorBoatProfile.For("hobie16").SmallCat);
            Assert.IsNotNull(SailorBoatProfile.For("corsairF27"));
            Assert.IsFalse(SailorBoatProfile.For("corsairF27").SmallCat);
            Assert.IsNull(SailorBoatProfile.For("hobie"), "Hobie 14 keeps BoatRigView's crew");
            Assert.IsNull(SailorBoatProfile.For("ac75"));
        }
    }
}

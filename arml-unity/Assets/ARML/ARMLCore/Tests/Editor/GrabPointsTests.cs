using ARML.Interaction;
using NUnit.Framework;
using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.Tests.Interaction
{
    public class GrabPointsTests
    {
        private static Vector3[] Joints()
        {
            var joints = new Vector3[21];
            for (int i = 0; i < joints.Length; i++) joints[i] = new Vector3(i, 0f, 0f);
            return joints;
        }

        private static readonly GrabPointOverride[] None = new GrabPointOverride[0];

        private static void AssertNear(Vector3 expected, Vector3 actual)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(1e-4f), $"expected {expected:F4}, got {actual:F4}");
        }

        [Test]
        public void Pinch_UsesPointBetweenThumbAndIndexTips()
        {
            AssertNear(new Vector3(6f, 0f, 0f), GrabPoints.Resolve(Joints(), HandGesture.Pinch, None));
        }

        [Test]
        public void Fist_UsesPalmCenter()
        {
            AssertNear(new Vector3(8.8f, 0f, 0f), GrabPoints.Resolve(Joints(), HandGesture.Fist, None));
        }

        [Test]
        public void Peace_DefaultsToPalmCenter()
        {
            AssertNear(new Vector3(8.8f, 0f, 0f), GrabPoints.Resolve(Joints(), HandGesture.Peace, None));
        }

        [Test]
        public void Override_ChangesPointForItsGesture()
        {
            var overrides = new[] { new GrabPointOverride { gesture = HandGesture.Peace, source = GrabPointSource.IndexMiddleTips } };
            AssertNear(new Vector3(10f, 0f, 0f), GrabPoints.Resolve(Joints(), HandGesture.Peace, overrides));
        }

        [Test]
        public void OverrideForAnotherGesture_IsIgnored()
        {
            var overrides = new[] { new GrabPointOverride { gesture = HandGesture.Peace, source = GrabPointSource.IndexTip } };
            AssertNear(new Vector3(6f, 0f, 0f), GrabPoints.Resolve(Joints(), HandGesture.Pinch, overrides));
        }
    }
}

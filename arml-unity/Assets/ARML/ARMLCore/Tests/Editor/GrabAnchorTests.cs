using ARML.Interaction;
using NUnit.Framework;
using UnityEngine;

namespace ARML.Tests.Interaction
{
    public class GrabAnchorTests
    {
        private static readonly Vector3 Origin = new Vector3(0f, 1f, 0f);
        private static readonly Vector3 Hand = new Vector3(0.1f, 1f, 0.5f);
        private static readonly Vector3 Obj = new Vector3(0.25f, 1.05f, 1.2f);

        private static void AssertNear(Vector3 expected, Vector3 actual)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(1e-4f), $"expected {expected:F4}, got {actual:F4}");
        }

        [Test]
        public void SameInputs_ReturnObjectPosition()
        {
            var anchor = GrabAnchor.Create(Origin, Quaternion.identity, Hand, Obj);
            Assert.IsTrue(anchor.TryGetTarget(Origin, Quaternion.identity, Hand, out Vector3 target));
            AssertNear(Obj, target);
        }

        [Test]
        public void HandDepthError_DoesNotMoveTarget()
        {
            var anchor = GrabAnchor.Create(Origin, Quaternion.identity, Hand, Obj);
            Vector3 handFurther = Origin + (Hand - Origin) * 1.5f; // same ray, wrong depth
            Assert.IsTrue(anchor.TryGetTarget(Origin, Quaternion.identity, handFurther, out Vector3 target));
            AssertNear(Obj, target);
        }

        [Test]
        public void HandMovesAcross_KeepsDistanceFromOrigin()
        {
            Vector3 dir = (Hand - Origin).normalized;
            Vector3 objOnRay = Origin + dir * 1.2f;
            var anchor = GrabAnchor.Create(Origin, Quaternion.identity, Hand, objOnRay);

            Vector3 newDir = Quaternion.Euler(0f, 20f, 0f) * dir;
            Vector3 newHand = Origin + newDir * 0.4f;
            Assert.IsTrue(anchor.TryGetTarget(Origin, Quaternion.identity, newHand, out Vector3 target));
            AssertNear(Origin + newDir * 1.2f, target);
        }

        [Test]
        public void OffsetRotatesWithCamera()
        {
            var anchor = GrabAnchor.Create(Origin, Quaternion.identity, Hand, Obj);
            Quaternion r2 = Quaternion.Euler(0f, 30f, 0f);
            Vector3 rotatedHand = Origin + r2 * (Hand - Origin);
            Assert.IsTrue(anchor.TryGetTarget(Origin, r2, rotatedHand, out Vector3 target));
            AssertNear(Origin + r2 * (Obj - Origin), target);
        }

        [Test]
        public void DegenerateRay_ReturnsFalse()
        {
            var anchor = GrabAnchor.Create(Origin, Quaternion.identity, Hand, Obj);
            Vector3 target = new Vector3(7f, 7f, 7f);
            Assert.IsFalse(anchor.TryGetTarget(Origin, Quaternion.identity, Origin, out target));
            Assert.IsFalse(float.IsNaN(target.x) || float.IsNaN(target.y) || float.IsNaN(target.z));
        }
    }
}

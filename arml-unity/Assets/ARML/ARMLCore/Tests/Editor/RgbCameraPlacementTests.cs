using ARML.SkeletonTracking;
using ARML.Tracking;
using NUnit.Framework;
using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.Tests.SkeletonTracking
{
    public class RgbCameraPlacementTests
    {
        private static readonly Vector4 K = new Vector4(400f, 400f, 300f, 180f);  // fx, fy, cx, cy
        private static readonly Vector2Int Size = new Vector2Int(640, 360);

        private static void AssertNear(Vector3 expected, Vector3 actual)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(1e-4f), $"expected {expected:F4}, got {actual:F4}");
        }

        [Test]
        public void ImageToCameraDirection_CenterIsForward()
        {
            var principal = new Vector2(300f / 640f, 180f / 360f);
            AssertNear(Vector3.forward, RgbCameraPlacement.ImageToCameraDirection(principal, K, Size));
        }

        [Test]
        public void ImageToCameraDirection_RightEdge()
        {
            Vector3 d = RgbCameraPlacement.ImageToCameraDirection(new Vector2(1f, 0.5f), K, Size);
            Assert.That(d.magnitude, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(d.x / d.z, Is.EqualTo((640f - 300f) / 400f).Within(1e-4f));
            Assert.That(d.y, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void ImageToCameraDirection_ImageTopIsUnityUp()
        {
            Vector3 d = RgbCameraPlacement.ImageToCameraDirection(new Vector2(300f / 640f, 0f), K, Size);
            Assert.That(d.y, Is.GreaterThan(0f));
        }

        [Test]
        public void CameraPointToWorld_IdentityChain()
        {
            var cam = new GameObject("camera").transform;
            try
            {
                cam.position = new Vector3(1f, 2f, 3f);
                Vector3 world = RgbCameraPlacement.CameraPointToWorld(
                    cam, Quaternion.identity, Matrix4x4.identity, Matrix4x4.identity, new Vector3(0f, 0f, 1f));
                AssertNear(new Vector3(1f, 2f, 4f), world);
            }
            finally
            {
                Object.DestroyImmediate(cam.gameObject);
            }
        }

        [Test]
        public void TrackedSkeleton_GetJointUsesEnumIndex()
        {
            var skeleton = new TrackedSkeleton();
            skeleton.Joints[(int)SkeletonJoint.RightWrist] = new Vector3(1f, 2f, 3f);
            skeleton.Visible[(int)SkeletonJoint.RightWrist] = true;
            AssertNear(new Vector3(1f, 2f, 3f), skeleton.GetJoint(SkeletonJoint.RightWrist));
            Assert.That(skeleton.IsVisible(SkeletonJoint.RightWrist), Is.True);
            Assert.That(skeleton.IsVisible(SkeletonJoint.LeftWrist), Is.False);
        }
    }
}

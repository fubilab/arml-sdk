using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.SkeletonTracking
{
    /// <summary>
    /// The tracked person in Unity world coordinates. Owned and updated by <see cref="SkeletonTracker"/>. Arrays are
    /// indexed by <see cref="SkeletonJoint"/> (the person's own left/right).
    /// </summary>
    public sealed class TrackedSkeleton
    {
        /// <summary>True while a person is tracked</summary>
        public bool Tracked { get; internal set; }

        /// <summary>Joint positions in the color image, normalized, y down (smoothed)</summary>
        public readonly Vector2[] ImagePositions = new Vector2[SkeletonFrame.JointCount];

        /// <summary>Joint confidence, 0..1</summary>
        public readonly float[] Confidence = new float[SkeletonFrame.JointCount];

        /// <summary>
        /// True when the joint was seen with enough confidence in the latest result. A hidden joint keeps its last
        /// position.
        /// </summary>
        public readonly bool[] Visible = new bool[SkeletonFrame.JointCount];

        /// <summary>
        /// World position of each joint at SkeletonTracker.projectionDistance along its camera ray. The person's
        /// distance is not measured: a projector next to the camera lands on the joint whatever the distance.
        /// </summary>
        public readonly Vector3[] Joints = new Vector3[SkeletonFrame.JointCount];

        /// <summary>Ray from the RGB camera through each joint, in world coordinates</summary>
        public readonly Ray[] Rays = new Ray[SkeletonFrame.JointCount];

        /// <summary>Capture time of the camera image (VIO clock, seconds)</summary>
        public double CaptureTime { get; internal set; }

        /// <summary>Unity time (Time.unscaledTime) of the last update</summary>
        public float LastUpdateTime { get; internal set; }

        public Vector3 GetJoint(SkeletonJoint joint)
        {
            return Joints[(int)joint];
        }

        public Ray GetRay(SkeletonJoint joint)
        {
            return Rays[(int)joint];
        }

        public bool IsVisible(SkeletonJoint joint)
        {
            return Visible[(int)joint];
        }
    }
}

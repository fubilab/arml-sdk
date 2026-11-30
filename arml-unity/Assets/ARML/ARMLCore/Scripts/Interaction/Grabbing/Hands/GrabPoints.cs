using System;
using System.Collections.Generic;
using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.Interaction
{
    /// <summary>Which point of the hand aims at objects for a grab gesture</summary>
    public enum GrabPointSource
    {
        /// <summary>Pinch: between thumb and index tips; any other gesture: palm center</summary>
        Default,
        PinchPoint,
        PalmCenter,
        IndexTip,
        /// <summary>Between the index and middle finger tips (e.g. for Peace)</summary>
        IndexMiddleTips
    }

    [Serializable]
    public struct GrabPointOverride
    {
        public HandGesture gesture;
        public GrabPointSource source;
    }

    /// <summary>The point on a hand that aims at objects, per gesture</summary>
    public static class GrabPoints
    {
        /// <summary>Between thumb tip and index tip</summary>
        public static Vector3 PinchPoint(IReadOnlyList<Vector3> joints)
        {
            return (joints[(int)HandJoint.ThumbTip] + joints[(int)HandJoint.IndexTip]) * 0.5f;
        }

        /// <summary>Average of the wrist and the finger base joints</summary>
        public static Vector3 PalmCenter(IReadOnlyList<Vector3> joints)
        {
            return (joints[(int)HandJoint.Wrist] + joints[(int)HandJoint.IndexMcp] + joints[(int)HandJoint.MiddleMcp] +
                joints[(int)HandJoint.RingMcp] + joints[(int)HandJoint.PinkyMcp]) / 5f;
        }

        /// <summary>
        /// Grab point for a gesture. Pinch aims with the pinch point, every other gesture with the palm center (fingers
        /// are curled or missing in a fist); the first override for the gesture wins.
        /// </summary>
        public static Vector3 Resolve(IReadOnlyList<Vector3> joints, HandGesture gesture, IReadOnlyList<GrabPointOverride> overrides)
        {
            GrabPointSource source = GrabPointSource.Default;
            if (overrides != null)
            {
                for (int i = 0; i < overrides.Count; i++)
                {
                    if (overrides[i].gesture != gesture) continue;
                    source = overrides[i].source;
                    break;
                }
            }
            if (source == GrabPointSource.Default)
            {
                source = gesture == HandGesture.Pinch ? GrabPointSource.PinchPoint : GrabPointSource.PalmCenter;
            }

            switch (source)
            {
                case GrabPointSource.PinchPoint: return PinchPoint(joints);
                case GrabPointSource.IndexTip: return joints[(int)HandJoint.IndexTip];
                case GrabPointSource.IndexMiddleTips:
                    return (joints[(int)HandJoint.IndexTip] + joints[(int)HandJoint.MiddleTip]) * 0.5f;
                default: return PalmCenter(joints);
            }
        }
    }
}

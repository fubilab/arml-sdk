using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.Tracking
{
    /// <summary>Which camera trackers run in a section of an experience. The VIO always runs.</summary>
    public enum TrackingMode
    {
        None,
        Hands,
        Skeleton,
        /// <summary>Experimental: the camera's networks may stall when both run at once</summary>
        Both
    }

    /// <summary>
    /// Switches hand and skeleton tracking for a section of an experience when this component is enabled (put it on a
    /// level object, or toggle it from a timeline). It does nothing when disabled: the next section sets its own
    /// mode. Code can also call <see cref="Vio.SetTracking"/> or set <see cref="Vio.HandTrackingOn"/> and
    /// <see cref="Vio.SkeletonTrackingOn"/> directly.
    /// The trackers must be enabled on the Vio component (EnableHandTracking, EnableSkeletonTracking).
    /// </summary>
    public class TrackingSection : MonoBehaviour
    {
        [Tooltip("Trackers that run while this section is active")]
        public TrackingMode mode = TrackingMode.Skeleton;

        public static (bool hands, bool skeleton) ToSwitches(TrackingMode mode)
        {
            return (mode == TrackingMode.Hands || mode == TrackingMode.Both,
                mode == TrackingMode.Skeleton || mode == TrackingMode.Both);
        }

        private void OnEnable()
        {
            var switches = ToSwitches(mode);
            Vio.SetTracking(switches.hands, switches.skeleton);
        }
    }
}

using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.SkeletonTracking
{
    /// <summary>
    /// Moves this object to a joint of the tracked person (at the SkeletonTracker's projection distance, so that it
    /// is projected onto the joint), smoothly. Hidden while the joint is not visible, when hideWhenLost is set.
    /// </summary>
    public class SkeletonFollower : MonoBehaviour
    {
        [Tooltip("Defaults to the SkeletonTracker in the scene")]
        public SkeletonTracker tracker;

        public SkeletonJoint joint = SkeletonJoint.RightWrist;

        [Tooltip("Offset in world coordinates from the joint")]
        public Vector3 offset;

        [Tooltip("How fast the object follows (1/s). 0 = jump to the joint")]
        public float followSpeed = 15f;

        [Tooltip("Hide the renderers while the joint is not visible")]
        public bool hideWhenLost = true;

        private Renderer[] _renderers;

        private void Start()
        {
            if (tracker == null) tracker = SkeletonTracker.Instance != null ? SkeletonTracker.Instance : FindFirstObjectByType<SkeletonTracker>();
            _renderers = GetComponentsInChildren<Renderer>();
        }

        private void LateUpdate()
        {
            bool visible = tracker != null && tracker.Person.Tracked && tracker.Person.IsVisible(joint);
            if (hideWhenLost)
            {
                foreach (Renderer r in _renderers) r.enabled = visible;
            }
            if (!visible) return;
            Vector3 target = tracker.Person.GetJoint(joint) + offset;
            transform.position = followSpeed <= 0f
                ? target
                : Vector3.Lerp(transform.position, target, 1f - Mathf.Exp(-followSpeed * Time.deltaTime));
        }
    }
}

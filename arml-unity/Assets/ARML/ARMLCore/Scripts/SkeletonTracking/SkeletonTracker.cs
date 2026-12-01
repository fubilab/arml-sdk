using System;
using ARML.HandTracking;
using ARML.Tracking;
using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.SkeletonTracking
{
    /// <summary>
    /// Provides the skeleton of one person (17 joints, MoveNet on the OAK-D) in Unity world coordinates, and simple
    /// body movements. Enable <see cref="Vio.EnableSkeletonTracking"/> to use it; <see cref="Vio.SkeletonTrackingOn"/>
    /// (or a TrackingSection) switches it per section.
    ///
    /// The person's distance is not measured: each joint is placed at <see cref="projectionDistance"/> along the ray
    /// from the RGB camera through the joint, so something placed there is projected onto the joint (the projector
    /// sits next to the camera). Use the rays for anything that needs the real line of sight.
    /// </summary>
    public class SkeletonTracker : MonoBehaviour
    {
        public static SkeletonTracker Instance { get; private set; }

        [Header("Camera")]
        [Tooltip("The PoseProvider that moves the camera object. Its transform is used to place the joints in the world.")]
        public PoseProvider poseProvider;

        [Tooltip("Used when there is no PoseProvider. Defaults to the main camera.")]
        public Transform cameraTransform;

        [Header("Skeleton")]
        [Tooltip("Distance (m) along the camera ray at which the joints are placed")]
        public float projectionDistance = 2f;

        [Tooltip("Joints with a lower confidence count as not visible and keep their last position"), Range(0f, 1f)]
        public float minJointConfidence = 0.3f;

        [Tooltip("The person is reported as not tracked when it was not seen for this long (seconds)")]
        public float lostTimeout = 0.5f;

        [Header("Filtering (One Euro filter, on the image positions)")]
        public bool smooth = true;

        [Range(0.1f, 10f)] public float smoothMinCutoff = 1.5f;

        [Range(0f, 10f)] public float smoothBeta = 1.0f;

        [Header("Movements")]
        public SkeletonMovementSettings movements = new SkeletonMovementSettings();

        /// <summary>The tracked person</summary>
        public TrackedSkeleton Person { get; } = new TrackedSkeleton();

        /// <summary>Number of leg raises so far (legs up and down)</summary>
        public int LegLifts { get { return _detector != null ? _detector.LegLifts : 0; } }

        public bool IsMoving(SkeletonMovement movement)
        {
            return _detector != null && _detector.IsActive(movement);
        }

        /// <summary>True when skeleton tracking is built into the running VIO session and switched on</summary>
        public bool Active { get { return Vio.SkeletonTrackingActive && Vio.SkeletonTrackingOn; } }

        /// <summary>True when the skeleton network stopped answering</summary>
        public bool Stalled { get { return Vio.SkeletonTrackingStalled; } }

        /// <summary>Latency from the frame arriving on the host to the result in ms (diagnostics)</summary>
        public double LatencyMs { get; private set; }

        /// <summary>Skeleton results received per second (diagnostics)</summary>
        public float ResultsPerSecond { get; private set; }

        /// <summary>Raised after a new skeleton result was processed</summary>
        public event Action<SkeletonTracker> Updated;

        public event Action<SkeletonMovement> MovementStarted;
        public event Action<SkeletonMovement> MovementEnded;

        private SkeletonMovementDetector _detector;
        private readonly OneEuroVector3[] _filters = new OneEuroVector3[SkeletonFrame.JointCount];
        private readonly Vector2[] _pixels = new Vector2[SkeletonFrame.JointCount];
        private int _resultsInWindow;
        private float _windowStart;

        private void OnEnable()
        {
            Instance = this;
            _detector = new SkeletonMovementDetector(movements);
            for (int i = 0; i < _filters.Length; i++) _filters[i] = new OneEuroVector3();
            _windowStart = Time.unscaledTime;
        }

        private void OnDisable()
        {
            if (Instance == this) Instance = null;
            LosePerson();
        }

        private void Update()
        {
            if (!Vio.SkeletonTrackingOn)
            {
                LosePerson();
                return;
            }

            SkeletonFrame frame = Vio.SkeletonOutput;
            if (frame != null)
            {
                LatencyMs = frame.LatencyMs;
                _resultsInWindow++;
                if (frame.PersonFound) ProcessFrame(frame);
            }

            float now = Time.unscaledTime;
            if (now - _windowStart >= 1f)
            {
                ResultsPerSecond = _resultsInWindow / (now - _windowStart);
                _resultsInWindow = 0;
                _windowStart = now;
            }
            if (Person.Tracked && now - Person.LastUpdateTime > lostTimeout) LosePerson();
        }

        // Not tracked any more: movements end (events), smoothing starts again
        private void LosePerson()
        {
            if (!Person.Tracked) return;
            Person.Tracked = false;
            for (int i = 0; i < Person.Visible.Length; i++) Person.Visible[i] = false;
            if (_detector == null) return;
            foreach (SkeletonMovement movement in Enum.GetValues(typeof(SkeletonMovement)))
            {
                if (_detector.IsActive(movement)) MovementEnded?.Invoke(movement);
            }
            _detector.Reset();
        }

        /// <summary>
        /// A joint counts as visible when its confidence is high enough and it is inside the image: MoveNet also
        /// guesses joints outside the image (e.g. the shoulders of someone close to the camera), with scores that can
        /// pass the threshold.
        /// </summary>
        public static bool IsJointVisible(Vector2 imagePosition, float score, float minConfidence)
        {
            return score >= minConfidence && imagePosition.x >= 0f && imagePosition.x <= 1f &&
                imagePosition.y >= 0f && imagePosition.y <= 1f;
        }

        /// <summary>The camera transform used to place the joints in the world</summary>
        public Transform CameraObject { get { return ResolveCamera(); } }

        private Transform ResolveCamera()
        {
            if (poseProvider != null) return poseProvider.transform;
            if (cameraTransform != null) return cameraTransform;
            return Camera.main != null ? Camera.main.transform : null;
        }

        private void ProcessFrame(SkeletonFrame frame)
        {
            Transform cam = ResolveCamera();
            Vector2Int size = Vio.ColorImageSize;
            if (cam == null || size.x <= 0 || size.y <= 0) return;

            bool poseTracking = poseProvider == null || poseProvider.PoseTrackingOn;
            Matrix4x4 frameToNow = RgbCameraPlacement.FrameToNow(frame.Timestamp, poseTracking);
            Quaternion inverseOffset = RgbCameraPlacement.InverseRotationOffset(poseProvider);
            Matrix4x4 rgbToOutput = RgbCameraPlacement.RgbToOutput();
            Vector3 origin = RgbCameraPlacement.CameraPointToWorld(cam, inverseOffset, rgbToOutput, frameToNow, Vector3.zero);

            bool restart = !Person.Tracked;
            double dt = Person.Tracked ? frame.Timestamp - Person.CaptureTime : 0.05;
            if (dt <= 0.0) dt = 0.05;

            for (int i = 0; i < SkeletonFrame.JointCount; i++)
            {
                bool visible = IsJointVisible(frame.ImagePositions[i], frame.Scores[i], minJointConfidence);
                Person.Visible[i] = visible;
                Person.Confidence[i] = frame.Scores[i];
                if (!visible) continue;

                Vector2 image = frame.ImagePositions[i];
                if (smooth)
                {
                    Vector3 filtered = _filters[i].Filter(image, (float)dt, smoothMinCutoff, smoothBeta, restart);
                    image = new Vector2(filtered.x, filtered.y);
                }
                Person.ImagePositions[i] = image;

                Vector3 direction = RgbCameraPlacement.ImageToCameraDirection(image, Vio.ColorIntrinsics, size);
                Vector3 point = RgbCameraPlacement.CameraPointToWorld(
                    cam, inverseOffset, rgbToOutput, frameToNow, direction * projectionDistance);
                Person.Joints[i] = point;
                Person.Rays[i] = new Ray(origin, point - origin);
            }
            for (int i = 0; i < SkeletonFrame.JointCount; i++)
            {
                _pixels[i] = new Vector2(Person.ImagePositions[i].x * size.x, Person.ImagePositions[i].y * size.y);
            }

            Person.Tracked = true;
            Person.CaptureTime = frame.Timestamp;
            Person.LastUpdateTime = Time.unscaledTime;

            foreach (SkeletonMovementChange change in _detector.Update(_pixels, Person.Visible))
            {
                if (change.Started) MovementStarted?.Invoke(change.Movement);
                else MovementEnded?.Invoke(change.Movement);
            }
            Updated?.Invoke(this);
        }
    }
}

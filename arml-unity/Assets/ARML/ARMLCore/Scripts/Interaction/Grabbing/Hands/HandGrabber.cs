using System.Collections.Generic;
using ARML.HandTracking;
using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.Interaction
{
    /// <summary>
    /// Grabs <see cref="HandGrabbable"/> objects with a hand gesture (Pinch by default, see
    /// <see cref="HandGrabSettings.grabGestures"/>). An object is picked with a ray from the hand camera through the
    /// hand's grab point, so the hand's distance to the camera does not matter, only where it is in the camera image.
    /// While held, the object keeps its distance along that ray and follows the hand across the image. Short tracking
    /// loss and left/right label flips do not release it (see <see cref="HandGrabSession"/>).
    /// </summary>
    public class HandGrabber : MonoBehaviour
    {
        [Tooltip("Defaults to HandTracker.Instance")]
        public HandTracker tracker;

        public HandGrabSettings settings = new HandGrabSettings();

        [Tooltip("Test key: switches the grab mode (hold the grab gesture / grab and release). Drops a held object.")]
        public KeyCode modeKey = KeyCode.F11;

        [Tooltip("Which point of the hand aims for a gesture. Default: Pinch aims with the pinch point, other gestures " +
            "with the palm center.")]
        public List<GrabPointOverride> grabPointOverrides = new List<GrabPointOverride>();

        [Tooltip("Radius of the sphere cast that picks objects (meters); tolerance to tracking noise.")]
        public float pickRadius = 0.03f;

        public float maxPickDistance = 5f;

        [Tooltip("Layers to pick from. Defaults to the Grabbable layer.")]
        public LayerMask grabbableLayers;

        public HandGrabbable Held { get; private set; }

        public GrabSessionState State { get { return _session.State; } }

        private HandGrabSession _session;
        private float _lossStart;
        private GrabAnchor _anchor;
        private readonly TrackedHandPose[] _poses = new TrackedHandPose[2];
        private readonly float[] _lastUpdate = { -1f, -1f };
        private readonly bool[] _newResult = new bool[2];
        private readonly HandGrabbable[] _hovered = new HandGrabbable[2];
        private readonly GrabArming<HandGrabbable>[] _arming = { new GrabArming<HandGrabbable>(), new GrabArming<HandGrabbable>() };
        private readonly List<HandObservation> _observations = new List<HandObservation>(2);
        private readonly HashSet<HandGrabbable> _shownHovered = new HashSet<HandGrabbable>();
        private readonly HashSet<HandGrabbable> _nowHovered = new HashSet<HandGrabbable>();

        private void Awake()
        {
            _session = new HandGrabSession(settings);
            if (grabbableLayers.value == 0) grabbableLayers = LayerMask.GetMask("Grabbable");
        }

        private void Start()
        {
            Log("mode " + settings.mode + ", grab gestures: " + string.Join(",", settings.grabGestures) +
                (settings.UsesReleaseGestures ? ", release gestures: " + string.Join(",", settings.releaseGestures) : "") +
                ", release after " + settings.releaseConfirmResults + " results, hold " + settings.holdOnLossSeconds + " s");
        }

        /// <summary>Switches HoldGesture <-> GrabAndRelease. A held object is dropped first, so it is never carried
        /// under rules it was not grabbed with.</summary>
        public void ToggleMode()
        {
            if (Held != null)
            {
                Log("released: grab mode changed");
                ReleaseHeld();
            }
            settings.ToggleMode();
            Log("mode " + settings.mode + (settings.UsesReleaseGestures
                ? ", release gestures: " + string.Join(",", settings.releaseGestures) : ""));
        }

        // Grab events only (not per frame), for testing on the device through Player.log
        private static void Log(string message)
        {
            Debug.Log("[HandGrab] " + Time.unscaledTime.ToString("F2") + " " + message);
        }

        private void Update()
        {
            if (modeKey != KeyCode.None && Input.GetKeyDown(modeKey)) ToggleMode();

            HandTracker t = tracker != null ? tracker : HandTracker.Instance;
            if (t == null || t.CameraObject == null || !t.TryGetRgbCameraPosition(out Vector3 origin)) return;
            Quaternion cameraRotation = t.CameraObject.rotation;

            _poses[0] = t.Left;
            _poses[1] = t.Right;
            for (int i = 0; i < _poses.Length; i++)
            {
                _newResult[i] = _poses[i].Tracked && _poses[i].LastUpdateTime != _lastUpdate[i];
                _lastUpdate[i] = _poses[i].LastUpdateTime;
            }

            // The object was taken away by something else (placed on a PlacementTarget) or disabled
            if (Held != null && Held.state != Grabbable.GrabbableState.GRABBED)
            {
                Held.SetHandVisual(HandGrabVisual.Idle);
                Held = null;
                _session.Cancel();
            }
            else if (Held != null && !Held.isActiveAndEnabled)
            {
                ReleaseHeld();
            }

            float now = Time.unscaledTime;
            if (_session.State == GrabSessionState.Idle) UpdateIdle(origin, cameraRotation, now);
            else UpdateHeld(origin, cameraRotation, now);
        }

        private void FixedUpdate()
        {
            if (Held != null && _session.State != GrabSessionState.Idle) Held.UpdateGrabbedPosition();
        }

        private void OnDisable()
        {
            if (Held != null) ReleaseHeld();
            ClearHover();
        }

        private void UpdateIdle(Vector3 origin, Quaternion cameraRotation, float now)
        {
            for (int i = 0; i < _poses.Length; i++)
            {
                TrackedHandPose pose = _poses[i];
                _hovered[i] = null;
                if (!pose.Tracked)
                {
                    _arming[i].Update(false, false, false, null);
                    continue;
                }

                bool rawIsGrab = settings.IsGrabGesture(pose.RawGesture);
                bool stableIsGrab = settings.IsGrabGesture(pose.Gesture);
                HandGesture aim = rawIsGrab ? pose.RawGesture : stableIsGrab ? pose.Gesture : DefaultGrabGesture();
                Vector3 point = GrabPoints.Resolve(pose.Joints, aim, grabPointOverrides);
                Vector3 ray = point - origin;
                if (ray.sqrMagnitude < 1e-8f) continue;

                _hovered[i] = Pick(origin, ray.normalized);
                HandGrabbable target = _arming[i].Update(true, rawIsGrab, stableIsGrab, _hovered[i]);
                if (target != null && target.CanHandGrab)
                {
                    StartGrab(target, pose.Gesture, origin, cameraRotation, point, now);
                    return;
                }
            }
            UpdateHover();
        }

        private void UpdateHeld(Vector3 origin, Quaternion cameraRotation, float now)
        {
            _observations.Clear();
            for (int i = 0; i < _poses.Length; i++)
            {
                TrackedHandPose pose = _poses[i];
                var observation = new HandObservation
                {
                    Tracked = pose.Tracked, NewResult = _newResult[i], Gesture = pose.Gesture, RawGesture = pose.RawGesture
                };
                if (pose.Tracked)
                {
                    // Always aim with the gesture the grab started with, so a gesture flicker does not move the object
                    Vector3 ray = GrabPoints.Resolve(pose.Joints, _session.GrabGesture, grabPointOverrides) - origin;
                    if (ray.sqrMagnitude < 1e-8f) observation.Tracked = false;
                    else observation.RayDirection = ray.normalized;
                }
                _observations.Add(observation);
            }

            GrabSessionState before = _session.State;
            switch (_session.Step(_observations, now))
            {
                case GrabStep.Follow:
                    if (before == GrabSessionState.WaitingForHand) Log("resumed after " + (now - _lossStart).ToString("F2") + " s");
                    Vector3 point = GrabPoints.Resolve(_poses[_session.HandIndex].Joints, _session.GrabGesture, grabPointOverrides);
                    if (_anchor.TryGetTarget(origin, cameraRotation, point, out Vector3 target)) Held.SetHandTarget(target);
                    Held.SetHandVisual(HandGrabVisual.Grabbed);
                    break;
                case GrabStep.Wait:
                    if (before == GrabSessionState.Holding)
                    {
                        _lossStart = now;
                        Log("lost the hand, waiting");
                    }
                    Held.SetHandVisual(HandGrabVisual.WaitingForHand);
                    break;
                case GrabStep.Release:
                    Log(before == GrabSessionState.WaitingForHand && now - _lossStart >= settings.holdOnLossSeconds
                        ? "released: hand not back in time"
                        : settings.UsesReleaseGestures ? "released: release gesture" : "released: grab gesture gone");
                    ReleaseHeld();
                    break;
            }
        }

        private void StartGrab(HandGrabbable target, HandGesture gesture, Vector3 origin, Quaternion cameraRotation,
            Vector3 point, float now)
        {
            ClearHover();
            Held = target;
            // the Rigidbody (on the model) is what moves, not necessarily the root transform
            _anchor = GrabAnchor.Create(origin, cameraRotation, point, target.rb.position);
            _session.Begin((point - origin).normalized, gesture, now);
            target.Grab();
            target.SetHandVisual(HandGrabVisual.Grabbed);
            Log("grabbed " + target.name + " with " + gesture);
            foreach (GrabArming<HandGrabbable> arming in _arming) arming.Reset(blockUntilOpen: true);
        }

        private void ReleaseHeld()
        {
            HandGrabbable released = Held;
            Held = null;
            _session.Cancel();
            foreach (GrabArming<HandGrabbable> arming in _arming) arming.Reset(blockUntilOpen: true);
            if (released == null) return;
            if (released.state == Grabbable.GrabbableState.GRABBED) released.Release();
            released.SetHandVisual(HandGrabVisual.Idle);
        }

        private HandGrabbable Pick(Vector3 origin, Vector3 direction)
        {
            if (!Physics.SphereCast(origin, pickRadius, direction, out RaycastHit hit, maxPickDistance, grabbableLayers,
                QueryTriggerInteraction.Ignore))
            {
                return null;
            }
            HandGrabbable grabbable = hit.collider.GetComponentInParent<HandGrabbable>();
            return grabbable != null && grabbable.CanHandGrab ? grabbable : null;
        }

        private HandGesture DefaultGrabGesture()
        {
            return settings.grabGestures != null && settings.grabGestures.Count > 0 ? settings.grabGestures[0] : HandGesture.Pinch;
        }

        private void UpdateHover()
        {
            _nowHovered.Clear();
            foreach (HandGrabbable h in _hovered)
            {
                if (h != null) _nowHovered.Add(h);
            }
            foreach (HandGrabbable h in _shownHovered)
            {
                if (h != null && !_nowHovered.Contains(h)) h.SetHandVisual(HandGrabVisual.Idle);
            }
            foreach (HandGrabbable h in _nowHovered) h.SetHandVisual(HandGrabVisual.Hovered);
            _shownHovered.Clear();
            _shownHovered.UnionWith(_nowHovered);
        }

        private void ClearHover()
        {
            foreach (HandGrabbable h in _shownHovered)
            {
                if (h != null && h != Held) h.SetHandVisual(HandGrabVisual.Idle);
            }
            _shownHovered.Clear();
        }
    }
}

using System;
using System.Collections.Generic;
using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.Interaction
{
    /// <summary>One hand as seen by a grab session this frame</summary>
    public struct HandObservation
    {
        public bool Tracked;

        /// <summary>A new hand tracking result arrived for this hand this frame</summary>
        public bool NewResult;

        /// <summary>Stable gesture of the hand (informational; the session decides on <see cref="RawGesture"/>)</summary>
        public HandGesture Gesture;

        /// <summary>
        /// Gesture of the latest result. The session decides on it, not on the stable gesture: HandTracker restarts the
        /// stable gesture at None whenever it finds a hand again (after a loss or a left/right label flip) and needs a few
        /// results to confirm it, which would drop the object. The release confirmation count debounces it instead.
        /// </summary>
        public HandGesture RawGesture;

        /// <summary>Normalized direction from the hand camera to the hand's grab point</summary>
        public Vector3 RayDirection;
    }

    /// <summary>How a hand grab starts and ends</summary>
    public enum HandGrabMode
    {
        /// <summary>Hold the grab gesture to carry the object; letting go of the gesture releases it</summary>
        HoldGesture,

        /// <summary>
        /// The grab gesture picks the object up; it then follows the hand whatever the hand does (other gestures,
        /// short tracking losses) until a release gesture is shown. A lost hand never releases the object.
        /// </summary>
        GrabAndRelease
    }

    [Serializable]
    public class HandGrabSettings
    {
        [Tooltip("HoldGesture: hold the grab gesture to carry, let go of it to release. GrabAndRelease: the grab gesture " +
            "picks up, the object follows the hand until a release gesture; a lost hand never releases.")]
        public HandGrabMode mode = HandGrabMode.HoldGesture;

        [Tooltip("Gestures that grab. HoldGesture mode: holding any of them carries the object.")]
        public List<HandGesture> grabGestures = new List<HandGesture> { HandGesture.Pinch };

        [Tooltip("HoldGesture mode: how long a held object waits for its hand when hand tracking loses it (seconds). " +
            "GrabAndRelease waits until a hand comes back.")]
        public float holdOnLossSeconds = 1f;

        [Tooltip("Max angle (degrees) between the hand's last ray and a hand's ray to keep following it.")]
        public float matchAngle = 15f;

        [Tooltip("Max angle (degrees) to pick the hand up again after it was lost (it may have moved).")]
        public float reacquireAngle = 25f;

        [Tooltip("The grab gesture must be gone (or, with release gestures, a release gesture shown) for this many hand " +
            "tracking results in a row to release.")]
        public int releaseConfirmResults = 2;

        [Tooltip("GrabAndRelease mode: any of these gestures releases the held object")]
        public List<HandGesture> releaseGestures = new List<HandGesture> { HandGesture.ThumbsUp };

        public bool IsGrabGesture(HandGesture gesture)
        {
            return grabGestures != null && grabGestures.Contains(gesture);
        }

        /// <summary>GrabAndRelease mode with at least one release gesture: grab once, carry until a release gesture</summary>
        public bool UsesReleaseGestures
        {
            get { return mode == HandGrabMode.GrabAndRelease && releaseGestures != null && releaseGestures.Count > 0; }
        }

        /// <summary>Parses "hold" / "release" or the enum names, ignoring case</summary>
        public static bool TryParseMode(string text, out HandGrabMode mode)
        {
            string value = (text ?? "").Trim().ToLowerInvariant();
            if (value == "hold" || value == "holdgesture") { mode = HandGrabMode.HoldGesture; return true; }
            if (value == "release" || value == "grabandrelease") { mode = HandGrabMode.GrabAndRelease; return true; }
            mode = HandGrabMode.HoldGesture;
            return false;
        }

        /// <summary>Switches HoldGesture <-> GrabAndRelease (ThumbsUp releases when no release gesture is set)</summary>
        public void ToggleMode()
        {
            mode = mode == HandGrabMode.HoldGesture ? HandGrabMode.GrabAndRelease : HandGrabMode.HoldGesture;
            if (mode == HandGrabMode.GrabAndRelease && (releaseGestures == null || releaseGestures.Count == 0))
            {
                releaseGestures = new List<HandGesture> { HandGesture.ThumbsUp };
            }
        }

        public bool IsReleaseGesture(HandGesture gesture)
        {
            return UsesReleaseGestures && releaseGestures.Contains(gesture);
        }

        /// <summary>Parses a comma separated list of gesture names ("Peace,Fist"), ignoring case and unknown names</summary>
        public static List<HandGesture> ParseGestures(string list)
        {
            var gestures = new List<HandGesture>();
            if (string.IsNullOrEmpty(list)) return gestures;
            foreach (string name in list.Split(','))
            {
                if (Enum.TryParse(name.Trim(), true, out HandGesture gesture) && Enum.IsDefined(typeof(HandGesture), gesture))
                {
                    gestures.Add(gesture);
                }
            }
            return gestures;
        }
    }

    public enum GrabSessionState { Idle, Holding, WaitingForHand }

    public enum GrabStep { None, Follow, Wait, Release }

    /// <summary>
    /// The life of one grab: follows the grabbing hand by where it is in the camera image (not by its left/right label,
    /// which flickers), keeps the object when the hand is lost for a short time, and releases only after the grab
    /// gesture was gone for a few results (or, with release gestures, after a release gesture was shown for a few).
    /// </summary>
    public sealed class HandGrabSession
    {
        private readonly HandGrabSettings _settings;
        private float _lossStart;
        private int _releaseCount;

        public HandGrabSession(HandGrabSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        public GrabSessionState State { get; private set; } = GrabSessionState.Idle;

        /// <summary>The gesture the grab started with. The grab point is aimed with it until release.</summary>
        public HandGesture GrabGesture { get; private set; }

        /// <summary>Index of the followed hand in the list of the last Step; -1 while waiting or idle</summary>
        public int HandIndex { get; private set; } = -1;

        public Vector3 LastRayDirection { get; private set; }

        public void Begin(Vector3 rayDirection, HandGesture gesture, float time)
        {
            State = GrabSessionState.Holding;
            GrabGesture = gesture;
            LastRayDirection = rayDirection;
            HandIndex = -1;
            _releaseCount = 0;
            _lossStart = time;
        }

        public void Cancel()
        {
            State = GrabSessionState.Idle;
            HandIndex = -1;
            _releaseCount = 0;
        }

        public GrabStep Step(IReadOnlyList<HandObservation> hands, float time)
        {
            if (State == GrabSessionState.Idle) return GrabStep.None;

            // With release gestures only the release gesture lets go: a lost hand never releases, and it is picked up
            // again wherever it comes back (it is the only tracked hand)
            if (State == GrabSessionState.WaitingForHand && !_settings.UsesReleaseGestures &&
                time - _lossStart >= _settings.holdOnLossSeconds)
            {
                return Release();
            }

            float limit = State == GrabSessionState.Holding ? _settings.matchAngle
                : _settings.UsesReleaseGestures ? 180f : _settings.reacquireAngle;
            int index = FindClosest(hands, limit);
            if (index < 0)
            {
                if (State == GrabSessionState.Holding)
                {
                    State = GrabSessionState.WaitingForHand;
                    _lossStart = time;
                    _releaseCount = 0;
                }
                HandIndex = -1;
                return GrabStep.Wait;
            }

            HandObservation hand = hands[index];
            LastRayDirection = hand.RayDirection;
            if (_settings.UsesReleaseGestures)
            {
                // the object follows the hand whatever it does; only the release gesture, confirmed, lets go
                if (!_settings.IsReleaseGesture(hand.RawGesture)) _releaseCount = 0;
                else if (hand.NewResult) _releaseCount++;
                if (_releaseCount >= Mathf.Max(1, _settings.releaseConfirmResults)) return Release();
                State = GrabSessionState.Holding;
                HandIndex = index;
                return GrabStep.Follow;
            }
            if (_settings.IsGrabGesture(hand.RawGesture))
            {
                _releaseCount = 0;
                State = GrabSessionState.Holding;
                HandIndex = index;
                return GrabStep.Follow;
            }

            if (hand.NewResult) _releaseCount++;
            if (_releaseCount >= Mathf.Max(1, _settings.releaseConfirmResults)) return Release();

            if (State == GrabSessionState.WaitingForHand)
            {
                HandIndex = -1;
                return GrabStep.Wait;
            }
            HandIndex = index;
            return GrabStep.Follow;
        }

        private GrabStep Release()
        {
            Cancel();
            return GrabStep.Release;
        }

        private int FindClosest(IReadOnlyList<HandObservation> hands, float maxAngle)
        {
            int best = -1;
            float bestAngle = maxAngle;
            for (int i = 0; i < hands.Count; i++)
            {
                if (!hands[i].Tracked) continue;
                float angle = Vector3.Angle(LastRayDirection, hands[i].RayDirection);
                if (angle <= bestAngle)
                {
                    bestAngle = angle;
                    best = i;
                }
            }
            return best;
        }
    }
}

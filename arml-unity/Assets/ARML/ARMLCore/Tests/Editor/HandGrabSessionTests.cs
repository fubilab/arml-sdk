using System.Collections.Generic;
using ARML.Interaction;
using NUnit.Framework;
using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.Tests.Interaction
{
    public class HandGrabSessionTests
    {
        private static readonly Vector3 Fwd = Vector3.forward;
        private static readonly HandObservation Untracked = new HandObservation { Tracked = false };

        private static Vector3 Rot(float degrees) => Quaternion.Euler(0f, degrees, 0f) * Fwd;

        private static HandObservation Obs(Vector3 dir, HandGesture gesture, bool newResult = true) =>
            new HandObservation { Tracked = true, NewResult = newResult, Gesture = gesture, RawGesture = gesture, RayDirection = dir };

        // What HandTracker reports for a hand it just found again: the stable gesture restarts at None and needs
        // gestureConfirmResults results, while the raw gesture is right from the first result
        private static HandObservation Fresh(Vector3 dir, HandGesture raw) =>
            new HandObservation { Tracked = true, NewResult = true, Gesture = HandGesture.None, RawGesture = raw, RayDirection = dir };

        private static List<HandObservation> Hands(params HandObservation[] hands) => new List<HandObservation>(hands);

        private static HandGrabSession Started(HandGrabSettings settings = null, HandGesture gesture = HandGesture.Pinch)
        {
            var session = new HandGrabSession(settings ?? new HandGrabSettings());
            session.Begin(Fwd, gesture, 0f);
            return session;
        }

        // Grab-and-release mode: Peace grabs, the object follows whatever the hand does, thumbs up (default) releases
        private static HandGrabSettings PeaceThumbsUp() => new HandGrabSettings
        {
            mode = HandGrabMode.GrabAndRelease,
            grabGestures = new List<HandGesture> { HandGesture.Peace }
        };

        [Test]
        public void GrabAndRelease_DefaultReleaseGestureIsThumbsUp()
        {
            var settings = new HandGrabSettings { mode = HandGrabMode.GrabAndRelease };
            Assert.That(settings.IsReleaseGesture(HandGesture.ThumbsUp), Is.True);
            Assert.That(settings.IsReleaseGesture(HandGesture.Five), Is.False);
        }

        [Test]
        public void HoldMode_IsDefault_ReleaseGesturesUnused()
        {
            var settings = new HandGrabSettings { grabGestures = new List<HandGesture> { HandGesture.Peace } };
            Assert.That(settings.mode, Is.EqualTo(HandGrabMode.HoldGesture));
            var s = Started(settings, HandGesture.Peace);
            s.Step(Hands(Obs(Fwd, HandGesture.Five)), 0.1f);
            Assert.AreEqual(GrabStep.Release, s.Step(Hands(Obs(Fwd, HandGesture.Five)), 0.2f));
        }

        [Test]
        public void ParseMode_AcceptsShortNames()
        {
            Assert.That(HandGrabSettings.TryParseMode("release", out HandGrabMode a) && a == HandGrabMode.GrabAndRelease, Is.True);
            Assert.That(HandGrabSettings.TryParseMode("hold", out HandGrabMode b) && b == HandGrabMode.HoldGesture, Is.True);
            Assert.That(HandGrabSettings.TryParseMode("GrabAndRelease", out HandGrabMode c) && c == HandGrabMode.GrabAndRelease, Is.True);
            Assert.That(HandGrabSettings.TryParseMode("toss", out _), Is.False);
        }

        [Test]
        public void ToggleMode_SwitchesBetweenHoldAndRelease()
        {
            var settings = new HandGrabSettings();
            settings.ToggleMode();
            Assert.That(settings.mode, Is.EqualTo(HandGrabMode.GrabAndRelease));
            Assert.That(settings.UsesReleaseGestures, Is.True);
            settings.ToggleMode();
            Assert.That(settings.mode, Is.EqualTo(HandGrabMode.HoldGesture));
        }

        [Test]
        public void ToggleMode_WithoutReleaseGestures_UsesThumbsUp()
        {
            // a scene without release gestures would otherwise toggle into a release mode that never releases
            var settings = new HandGrabSettings { releaseGestures = new List<HandGesture>() };
            settings.ToggleMode();
            Assert.That(settings.UsesReleaseGestures, Is.True);
            Assert.That(settings.IsReleaseGesture(HandGesture.ThumbsUp), Is.True);
        }

        [Test]
        public void ReleaseGestureMode_OtherGestures_KeepFollowing()
        {
            var s = Started(PeaceThumbsUp(), HandGesture.Peace);
            float t = 0f;
            foreach (var gesture in new[] { HandGesture.Five, HandGesture.None, HandGesture.Fist, HandGesture.Four, HandGesture.Five })
            {
                t += 0.07f;
                Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Obs(Fwd, gesture)), t), gesture.ToString());
            }
            Assert.AreEqual(GrabSessionState.Holding, s.State);
        }

        [Test]
        public void ReleaseGestureMode_ReleaseGesture_ReleasesAfterConfirmResults()
        {
            var s = Started(PeaceThumbsUp(), HandGesture.Peace);
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Obs(Fwd, HandGesture.ThumbsUp)), 0.1f));
            Assert.AreEqual(GrabStep.Release, s.Step(Hands(Obs(Fwd, HandGesture.ThumbsUp)), 0.2f));
            Assert.AreEqual(GrabSessionState.Idle, s.State);
        }

        [Test]
        public void ReleaseGestureMode_SingleReleaseResult_DoesNotRelease()
        {
            var s = Started(PeaceThumbsUp(), HandGesture.Peace);
            s.Step(Hands(Obs(Fwd, HandGesture.ThumbsUp)), 0.1f);
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Obs(Fwd, HandGesture.Five)), 0.2f));
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Obs(Fwd, HandGesture.ThumbsUp)), 0.3f));
            Assert.AreEqual(GrabSessionState.Holding, s.State);
        }

        [Test]
        public void ReleaseGestureMode_HandBackWithOtherGesture_Resumes()
        {
            var s = Started(PeaceThumbsUp(), HandGesture.Peace);
            Assert.AreEqual(GrabStep.Wait, s.Step(Hands(Untracked), 0.1f));
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Fresh(Rot(10f), HandGesture.Five)), 0.5f));
            Assert.AreEqual(GrabSessionState.Holding, s.State);
        }

        [Test]
        public void ReleaseGestureMode_HandGoneLong_KeepsHolding()
        {
            // only the release gesture lets go (user, ARML test 2026-12-01: losing the hand dropped the cube)
            var s = Started(PeaceThumbsUp(), HandGesture.Peace);
            s.Step(Hands(Untracked), 0.1f);
            Assert.AreEqual(GrabStep.Wait, s.Step(Hands(Untracked), 10f));
            Assert.AreEqual(GrabSessionState.WaitingForHand, s.State);
        }

        [Test]
        public void ReleaseGestureMode_HandBackElsewhere_Resumes()
        {
            // the hand may come back anywhere in the image; it is the only tracked hand
            var s = Started(PeaceThumbsUp(), HandGesture.Peace);
            s.Step(Hands(Untracked), 0.1f);
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Fresh(Rot(60f), HandGesture.Five)), 5f));
            Assert.AreEqual(GrabSessionState.Holding, s.State);
        }

        [Test]
        public void HoldMode_HandGoneTooLong_StillReleases()
        {
            var s = Started();
            s.Step(Hands(Untracked), 0.1f);
            Assert.AreEqual(GrabStep.Release, s.Step(Hands(Untracked), 0.1f + new HandGrabSettings().holdOnLossSeconds + 0.01f));
        }

        [Test]
        public void LabelFlip_KeepsFollowing()
        {
            var s = Started();
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Obs(Fwd, HandGesture.Pinch), Untracked), 0.1f));
            Assert.AreEqual(0, s.HandIndex);
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Untracked, Obs(Fwd, HandGesture.Pinch)), 0.2f));
            Assert.AreEqual(1, s.HandIndex);
        }

        [Test]
        public void PicksClosestHand()
        {
            var s = Started();
            s.Step(Hands(Obs(Rot(20f), HandGesture.Pinch), Obs(Rot(5f), HandGesture.Pinch)), 0.1f);
            Assert.AreEqual(1, s.HandIndex);
        }

        [Test]
        public void ShortLoss_ThenReturn_Resumes()
        {
            var s = Started();
            Assert.AreEqual(GrabStep.Wait, s.Step(Hands(Untracked, Untracked), 0.1f));
            Assert.AreEqual(GrabSessionState.WaitingForHand, s.State);
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Obs(Rot(20f), HandGesture.Pinch)), 0.6f));
            Assert.AreEqual(GrabSessionState.Holding, s.State);
        }

        [Test]
        public void ReturnJustBeforeHoldLimit_Resumes()
        {
            var s = Started();
            s.Step(Hands(Untracked), 0.1f);
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Obs(Fwd, HandGesture.Pinch)), 1.09f));
        }

        [Test]
        public void ReturnJustAfterHoldLimit_Released()
        {
            var s = Started();
            s.Step(Hands(Untracked), 0.1f);
            Assert.AreEqual(GrabStep.Release, s.Step(Hands(Obs(Fwd, HandGesture.Pinch)), 1.11f));
            Assert.AreEqual(GrabSessionState.Idle, s.State);
        }

        [Test]
        public void ReturnsOpen_ReleasesAfterConfirm()
        {
            var s = Started();
            s.Step(Hands(Untracked), 0.1f);
            Assert.AreEqual(GrabStep.Wait, s.Step(Hands(Obs(Fwd, HandGesture.Five)), 0.2f));
            Assert.AreEqual(GrabStep.Release, s.Step(Hands(Obs(Fwd, HandGesture.Five)), 0.3f));
        }

        [Test]
        public void SingleOpenResult_DoesNotRelease()
        {
            var s = Started();
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Obs(Fwd, HandGesture.None)), 0.1f));
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Obs(Fwd, HandGesture.Pinch)), 0.2f));
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Obs(Fwd, HandGesture.None)), 0.3f));
        }

        [Test]
        public void OpenWithoutNewResult_NotCounted()
        {
            var s = Started();
            for (int i = 1; i <= 5; i++)
            {
                Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Obs(Fwd, HandGesture.None, newResult: false)), i * 0.01f));
            }
        }

        [Test]
        public void TwoOpenResults_Release()
        {
            var s = Started();
            s.Step(Hands(Obs(Fwd, HandGesture.Five)), 0.1f);
            Assert.AreEqual(GrabStep.Release, s.Step(Hands(Obs(Fwd, HandGesture.Five)), 0.2f));
        }

        [Test]
        public void OtherHandFarAway_DoesNotSteal()
        {
            var s = Started();
            s.Step(Hands(Untracked, Untracked), 0.1f);
            Assert.AreEqual(GrabStep.Wait, s.Step(Hands(Untracked, Obs(Rot(90f), HandGesture.Pinch)), 0.5f));
            Assert.AreEqual(GrabStep.Release, s.Step(Hands(Untracked, Obs(Rot(90f), HandGesture.Pinch)), 1.2f));
        }

        [Test]
        public void GrabGesture_FixedDuringFlicker()
        {
            var s = Started();
            s.Step(Hands(Obs(Fwd, HandGesture.None)), 0.1f);
            Assert.AreEqual(HandGesture.Pinch, s.GrabGesture);
        }

        [Test]
        public void CustomGesture_Fist_PinchCountsAsOpen()
        {
            var settings = new HandGrabSettings { grabGestures = new List<HandGesture> { HandGesture.Fist } };
            var s = Started(settings, HandGesture.Fist);
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Obs(Fwd, HandGesture.Fist)), 0.1f));
            s.Step(Hands(Obs(Fwd, HandGesture.Pinch)), 0.2f);
            Assert.AreEqual(GrabStep.Release, s.Step(Hands(Obs(Fwd, HandGesture.Pinch)), 0.3f));
        }

        [Test]
        public void Reacquired_StableNoneRawPinch_Resumes()
        {
            var s = Started();
            s.Step(Hands(Untracked), 0.1f);
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Fresh(Fwd, HandGesture.Pinch)), 0.6f));
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Fresh(Fwd, HandGesture.Pinch)), 0.7f));
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Fresh(Fwd, HandGesture.Pinch)), 0.8f));
        }

        [Test]
        public void LabelFlip_FreshPoseStableNone_KeepsHolding()
        {
            var s = Started();
            s.Step(Hands(Obs(Fwd, HandGesture.Pinch), Untracked), 0.1f);
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Untracked, Fresh(Fwd, HandGesture.Pinch)), 0.2f));
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(Untracked, Fresh(Fwd, HandGesture.Pinch)), 0.3f));
            Assert.AreEqual(1, s.HandIndex);
        }

        [Test]
        public void OpenRawWhileStableStillPinch_ReleasesAfterConfirm()
        {
            var s = Started();
            var open = new HandObservation { Tracked = true, NewResult = true, Gesture = HandGesture.Pinch, RawGesture = HandGesture.Five, RayDirection = Fwd };
            Assert.AreEqual(GrabStep.Follow, s.Step(Hands(open), 0.1f));
            Assert.AreEqual(GrabStep.Release, s.Step(Hands(open), 0.2f));
        }

        [Test]
        public void OtherHandThirtyDegreesAway_DoesNotStealDuringWait()
        {
            var s = Started();
            s.Step(Hands(Untracked, Untracked), 0.1f);
            Assert.AreEqual(GrabStep.Wait, s.Step(Hands(Untracked, Obs(Rot(30f), HandGesture.Pinch)), 0.5f));
            Assert.AreEqual(GrabStep.Release, s.Step(Hands(Untracked, Obs(Rot(30f), HandGesture.Pinch)), 1.2f));
        }

        [Test]
        public void ParseGestures_CommaListIgnoresCaseAndUnknown()
        {
            CollectionAssert.AreEqual(new[] { HandGesture.Peace, HandGesture.Fist },
                HandGrabSettings.ParseGestures("peace, Fist,bogus"));
        }

        [Test]
        public void ParseGestures_NothingValid_ReturnsEmpty()
        {
            CollectionAssert.IsEmpty(HandGrabSettings.ParseGestures("bogus"));
        }

        [Test]
        public void Idle_StepReturnsNone()
        {
            var s = new HandGrabSession(new HandGrabSettings());
            Assert.AreEqual(GrabStep.None, s.Step(Hands(Obs(Fwd, HandGesture.Pinch)), 0.1f));
        }
    }
}

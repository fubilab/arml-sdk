using System;
using UnityEngine;

namespace ARML.Interaction
{
    /// <summary>What a hand is doing with a <see cref="HandGrabbable"/>, for visual feedback</summary>
    public enum HandGrabVisual { Idle, Hovered, Grabbed, WaitingForHand }

    /// <summary>
    /// A grabbable object moved by a <see cref="HandGrabber"/>: it eases toward the target the grabber gives it.
    /// Uses the <see cref="Grabbable"/> states, events and placement targets. Needs a collider on a layer the grabber
    /// picks from and a Rigidbody on its model.
    /// </summary>
    public class HandGrabbable : Grabbable
    {
        private Vector3 _target;
        private bool _hasTarget;

        public HandGrabVisual HandVisual { get; private set; } = HandGrabVisual.Idle;

        public event Action<HandGrabVisual> HandVisualChanged;

        /// <summary>True when a hand may grab it: enabled and FREE or PLACED</summary>
        public bool CanHandGrab
        {
            get { return isActiveAndEnabled && (state == GrabbableState.FREE || state == GrabbableState.PLACED); }
        }

        public void SetHandVisual(HandGrabVisual visual)
        {
            if (HandVisual == visual) return;
            HandVisual = visual;
            HandVisualChanged?.Invoke(visual);
        }

        public void SetHandTarget(Vector3 worldTarget)
        {
            _target = worldTarget;
            _hasTarget = true;
        }

        public override void Grab()
        {
            // A gaze grab (CameraGrabber) may be running its dwell timer on this object: stop it, or it would grab
            // the object a second time when it finishes
            if (attemptingToGrab && iTimer != null) iTimer.CancelInteraction();
            rb.isKinematic = true;
            _target = rb.position;
            _hasTarget = true;
            base.Grab();
        }

        /// <summary>Releases in place; the object stays kinematic where it is.</summary>
        public override void Release()
        {
            _hasTarget = false;
            base.Release();
        }

        public override void UpdateGrabbedPosition()
        {
            if (!_hasTarget) return;
            rb.MovePosition(Vector3.Lerp(rb.position, _target, Time.fixedDeltaTime * lerpScale));
        }
    }
}

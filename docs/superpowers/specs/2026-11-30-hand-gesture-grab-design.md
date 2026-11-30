# Hand gesture grab: design

Date: 2026-11-30, branch `feature/hand-tracking`. Size: small change (short design).

## Why

First gesture-based hand interaction for ARML: grab an object by holding a gesture (pinch by default), move it, release it. Hand tracking on
the ARML is noisy (dropouts of a few frames, left/right label flips, depth off by ~1.5x), so the interaction has to
survive all three without dropping the object.

## Goals

- A test cube in `Examples/HandTracking/Scenes/HandTrackingExample.unity` that is grabbed while a pinch is held,
  follows the hand, and is released when the pinch opens.
- The grab gesture is a setting, not hard-coded: pinch by default, but Fist, Peace or any other `HandGesture` works the
  same way (hold the gesture to grab and carry, let go of it to release). Everything below says "grab gesture" for this.
- Short tracking loss does not release the object; when the hand comes back, the object moves to its new position.
- A left/right label flip of the grabbing hand does not change the grab.
- Distance between camera and hand does not matter: what counts is where the hand is in the camera image.

## Non-goals

- Moving the object in depth (closer/further). Possible later as option B (relative push/pull), not now.
- Rotating the object, two-handed grabs, throwing.
- Different grab gestures per object (one setting on the grabber for now).
- Any change to the native tracker or to `HandTracker`'s pinch detection thresholds.

## Approaches considered

- **A. Depth stays fixed (chosen by the user).** Ray from the RGB camera through the grab point picks the object;
  while held, the object keeps its distance along that ray and follows the hand across the image. Immune to depth noise;
  no push/pull.
- B. Relative push/pull: as A plus smoothed relative depth change. Wobbles with today's depth quality.
- C. Slide on a plane (like `PlaneboundGrabbable`). Only fits objects lying on a known surface.

## Design

**Grab gesture and grab point.** `HandGrabber` has a `grabGestures` list (`HandGesture` values, default `[Pinch]`); a
hand is "grabbing" while its stable `Gesture` is in the list. Each gesture needs a point on the hand to aim with:
Pinch -> `PinchPoint` (between thumb and index tips); every other gesture -> `PalmCenter`, because fingertips are
missing or curled in a fist and the palm is the most stable part of the skeleton. The grab point can be overridden per
gesture in the inspector (gesture -> joint or palm center) if, say, Peace should aim with the fingertips. Note from the
earlier tests: a fist tends to lose the hand (fingers vanish), so Fist relies on the grace period more than Pinch does.

**Picking (distance independent).** `HandTracker` exposes the RGB camera's current world position
(`cam.TransformPoint(inverseOffset * rgbToOutput.MultiplyPoint3x4(Vector3.zero))`). Ray = RGB camera origin ->
grab point. Any error in the hand's depth only slides the grab point along this ray, so the ray itself is exact.
The grab gesture grabs the nearest grabbable the ray hits (`Physics.SphereCast` with a small radius, e.g. 3 cm at 1 m
expressed as an angle, for tolerance to tracking noise). Only a grab gesture that *starts* on the object grabs it (no
grabbing by sweeping a closed hand into it). Because the stable gesture is confirmed over a few results, the hover target
is taken from where the hand was when the gesture *candidate* started, so the slight hand movement while closing it
does not miss a small object.

**Moving.** At grab time store, in the RGB camera frame: `t` = distance of the object along the ray and the offset of
the object from the ray point. Every update: object target = new origin + new ray direction * `t` + offset (rotated with
the camera). The object moves smoothly toward the target (existing `lerpScale` style).

**Grab session, not hand label.** `HandGrabber` keeps its own record of the grabbing hand: last image position (ray
direction) and last update time. Each `HandTracker.Updated`, it looks at both `Left` and `Right` and takes the tracked
hand whose ray direction is closest to the last one (within a max angle). The label is ignored, so a Left->Right flip
just continues the session.

**Grace period on loss.** If no matching hand is seen, the object stays where it is (state still GRABBED) for
`holdOnLossSeconds` (default 1.0 s). Within it: a matching hand showing the grab gesture resumes the grab and the object moves to
the new target (same `t` and offset); a hand that comes back without it releases. When the time runs out, release
in place. Matching after a loss uses a wider angle than during tracking, because the hand may have moved.

**Release.** Decided on the *raw* gesture of each result (`RawGesture` not in `grabGestures`) for
`releaseConfirmResults` results in a row (default 2), not on the stable gesture: HandTracker restarts the stable gesture
at None whenever it finds a hand again (after a loss or a label flip) and needs 3 results to confirm it, which would drop
the object exactly when the hold-on-loss and label-flip handling should keep it. The confirmation count debounces the
raw gesture; Pinch also has its own hysteresis. (Changed after the final review.)

**Components.**
- `HandGrabber` (new, `Scripts/Interaction/Grabbing/`): the session logic above; one grab at a time; inspector settings
  for grab gestures and their grab points, hold time, match angles, release confirmation, pick radius; state for debugging.
- `HandGrabbable : Grabbable` (new): `UpdateGrabbedPosition` follows the target given by `HandGrabber`. Reuses
  Grabbable's states (FREE/GRABBED/PLACED), events and placement targets. `HandGrabber` calls `Grab()`/`Release()`
  directly; the dwell/button timer path of `CameraGrabber` is not used.
- Test cube in the example scene with collider, kinematic Rigidbody, `HandGrabbable`, and a color per state
  (idle / grab ray hovering / grabbed / held without hand) so the behaviour is visible on the projector.

## Left to the builder

- Exact defaults for match angles and pick radius (defaults 15 deg tracking / 25 deg after loss (two hands 30 cm apart at 50 cm are ~33 deg apart); tune on the ARML).
- Null-safety in `Grabbable` paths that assume an `InteractionTimer` or layers ("Grabbed"/"Grabbable") exist.
- Whether `HandGrabber` reads hands from the `Updated` event or polls in `Update` (event preferred: new data only).

## Calls made by Claude (not discussed)

- Reuse `Grabbable` via a subclass rather than a standalone script, so hand-grabbed objects work with placement targets.
- Ray from the RGB camera, not the projector camera.
- Palm center as the grab point for non-pinch gestures; grab gesture must start on the object; 1.0 s hold; 2-result release confirmation; state colors on the test cube.

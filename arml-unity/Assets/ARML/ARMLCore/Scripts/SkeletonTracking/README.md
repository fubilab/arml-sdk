# Skeleton tracking

Tracks the skeleton of one person in front of the ARML (17 joints, MoveNet SinglePose Lightning) on the OAK-D, next to
the Spectacular AI VIO and the hand tracking, in the same DepthAI pipeline (native plugin, see sai-unity
`plugin/README.md`). Everything here is called *skeleton*; *pose* means the VIO (`PoseProvider`).

## Use it in a scene

1. `Vio` component: enable **Enable Skeleton Tracking** (or `"useSkeletonTracking": true` in `launcherSettings.json`
   when *Read Launcher Settings* is on). The model is in `Assets/StreamingAssets/SkeletonTracking`.
2. Add a **SkeletonTracker** and assign the camera's `PoseProvider`. Read the person from `SkeletonTracker.Person`:
   `Tracked`, per joint (`SkeletonJoint`, the person's own left/right) `GetJoint` (world position), `GetRay` (ray from
   the RGB camera through the joint), `IsVisible`, `ImagePositions`, `Confidence`.
3. Optional: **SkeletonVisualizer** draws dots and bones, **SkeletonFollower** moves an object to a joint, the
   `HandTrackingDebugOverlay` shows the skeleton status and draws the 2D skeleton over the camera image (F2).

The person's distance is not measured. Each joint is placed `projectionDistance` (2 m) along the ray from the RGB
camera through the joint: the projector sits next to the camera, so something placed there is projected onto the joint
whatever the distance. Use `GetRay` when the real line of sight matters (e.g. raycasts).

## Sections: switching hands and skeleton

The VIO always runs; hand and skeleton tracking are switched per section without restarting it:

- a **TrackingSection** component (mode None / Hands / Skeleton / Both) sets the trackers when it is enabled, e.g. on
  a level object or toggled from a timeline;
- or from code: `Vio.SetTracking(hands, skeleton)`, `Vio.HandTrackingOn`, `Vio.SkeletonTrackingOn`;
- `Vio.HandTrackingOnAtStart` / `SkeletonTrackingOnAtStart` set the start (a section enabled before the VIO starts
  wins); the choice survives a session restart after a stall.

Projection background: `HandTrackingDebugOverlay.backgroundFollowsTrackers` makes it follow the section
(`handsBackground` black while hand tracking runs, `skeletonBackground` white otherwise); on in the example scene. Under
a light projection the shadow of the hand makes hands hard to track (also seen in the November projection tests), and
hand tracking is meant for arm's length: at 2-3 m, the skeleton's distance, a hand is only 10-20 px in the image.

Both trackers must be enabled on the `Vio` to be switchable. A tracker that is off gets no camera images, so it costs
nothing on the OAK. **Both at once is experimental**: in stall tests on the ARML the camera's networks stopped
answering much more often. Switching hands off releases a hand grab (the hands are reported as not tracked).

## Movements

`SkeletonTracker` recognises `LeftArmRaised`, `RightArmRaised`, `BothArmsRaised`, `LeftLegRaised`, `RightLegRaised`
(events `MovementStarted` / `MovementEnded`, `IsMoving`) and counts leg raises (`LegLifts`, for marching / legs up and
down). The rules work along the body's own up direction (hips to shoulders) in units of the torso length, so a tilted
lantern does not matter; thresholds are in `SkeletonTracker.movements` (enter/exit with hysteresis, confirmation over a
few results):

- arm raised: the wrist above -0.35 torso lengths relative to its shoulder (ends below -0.55). Hanging arms are at about
  -0.9, an arm raised sideways to shoulder height at about 0, overhead higher: both count.
- leg raised: the knee above -0.35 relative to its own hip (ends below -0.45); standing knees are at -0.86 .. -0.56.
  The own hip, not the other knee, because the raised leg often hides the standing knee.

When a movement's joints are briefly not visible it keeps its state for `hiddenHoldResults` (8, about 0.5 s); longer,
it ends. Under white projection the knee confidence keeps dropping below 0.3 (projector test 2026-12-01: knees visible in
59% of the results vs 94% without projection, same distance); without the hold a knee lift fell apart into 0.1-0.3 s
pieces (median 0.26 s), with it they last 0.64 s (median) on the same log.

The defaults come from a cued recording on the ARML (2026-12-01, one person at 2-3 m): every cued arm raise (right,
left, both) and all knee lifts were recognised 2-3 s after the spoken cue, nothing while standing still. Joints count
as visible only with confidence >= 0.3 *and* inside the image (MoveNet also guesses joints outside the image). Limits
seen there: a hand raised to the face counts as an arm raised (walking up close); someone very close to the camera,
with the head and shoulders out of the image, can produce short false arm events. A movement needs all its joints
visible: legs need the whole body in view, which with the OAK-D Pro W's wide camera means roughly 2 m or more.
Tools to retune on a new recording: `plugin/tools/skeleton_tracking/analyze_movements.py` and `simulate_movements.py`
in sai-unity.

## Example and tests

`ARML/Skeleton Tracking/Create Example Scene` (or `-executeMethod ARMLCore.Editor.SkeletonTrackingExample.CreateScene`)
creates `Assets/ARML/Examples/SkeletonTracking/Scenes/SkeletonTrackingExample.unity` from the hand tracking example:
skeleton enabled and on at start, a sphere following the right wrist, and test keys F7 hands, F8 skeleton, F9 both,
F10 none (launch option `-trackingMode skeleton|hands|both|none`). `ARML/Hand Tracking/Enable Tracker Switching In Example Scene` adds the same keys to the hand tracking example,
starting with hands (`HandTrackingExample.AddTrackerSwitching`).
`SkeletonTrackingExample.BuildPlayer` builds it
like the hand example. EditMode tests: `SkeletonFrameTests`, `TrackingSwitchesTests`, `SkeletonMovementDetectorTests`,
`RgbCameraPlacementTests`, `TrackingSectionTests`.

Limits: one person (the tracker follows one, normally the most prominent); no depth; the movement thresholds are
starting values, to be tuned on the ARML.

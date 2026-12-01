# Skeleton tracking: design

Date: 2026-12-01. Branches: `feature/hand-tracking` (arml-sdk), `feat/hand-tracking` (sai-unity). Size: project.

## Naming (user requirement)

Everything in this feature is called **skeleton**, never "pose": `SkeletonTracker`, `SkeletonJoint`,
`skeleton_tracker.cpp`, `SAI_SKELETON_*`, `EnableSkeletonTracking`, and so on. "Pose" belongs to the VIO
(`PoseProvider`, camera poses, `PoseTrackingOn`) and must not be reused. The throwaway test option from 2026-12-01
(`SAI_POSE_BLOB`, `SAI_POSE_FPS`, `SAI_HAND_IDLE`, uncommitted in sai-unity) is replaced by this feature, not kept.

## Why

Experiences on the ARML need body interaction: things that follow a person's body, and simple body movements (raising
an arm, lifting a leg, moving legs up and down) that drive mechanics. The exact mechanics are not decided yet, so the
feature provides the skeleton points plus a small, extendable set of recognised movements.

The person is someone **in front of the lantern** (the ARML is handheld and points away from its holder). **One
person** at a time.

The **VIO is always on**. Hand tracking and skeleton tracking are switched **on and off per section** of an
experience. Running both at once is allowed but not expected to be reliable (see Constraints).

## Goals

- 17 skeleton points (MoveNet: nose, eyes, ears, shoulders, elbows, wrists, hips, knees, ankles) of one person, each
  with a confidence, in the camera image and as a ray / world position in Unity.
- Objects can follow a skeleton point so that the projection lands on that body part, without knowing the person's
  distance.
- Recognised movements: left/right arm raised, both arms raised, left/right leg raised, with events when they start
  and end, and a count of leg lifts (for "moving legs up and down").
- Switch hand tracking and skeleton tracking on/off while the experience runs, without restarting the VIO session.
- Example scene to see the skeleton on the projector and to try section switching.

## Non-goals

- Distance/depth of the person (user: depth does not matter for now). No stereo depth for the skeleton.
- Several people, or choosing between people.
- A "light" hand mode (palm detection only). Discussed earlier, separate piece of work.
- Fixing the palm network stall (separate investigation, see the hand tracking README).
- Running the skeleton model on the ARML's CPU/GPU (approach B below), unless A turns out not to work.

## Anti-goals

- Anything that restarts the VIO when a section switches (the VIO would start again from its origin).
- Changing how hand tracking behaves for scenes that don't use the skeleton.
- Names that mix up skeleton and VIO pose.

## Constraints (measured on the ARML, 2026-12-01)

- The OAK's networks share 8 shaves; palm (4) and hand landmark (4) use them all. The MoveNet blob also needs 4. Three
  networks in one pipeline work (they time-share), and a network that gets no inputs costs nothing.
- Stall test (VIO on, idle stress, 30 fps colour, 150 s runs): hands only 3/5 runs stalled; hands + skeleton network
  built in but not fed 2/5; skeleton only (hand networks idle) 0/4 (~11 results/s); hands + skeleton fed together 5/5.
  So per-section switching works, both at once does not (yet).
- Skeleton latency on the OAK: ~50-60 ms per inference next to the VIO. Palm latency unchanged by the skeleton network.
- The hand tracking worker thread is currently also what passes the colour frames to Unity (`ColorFrameQueue`), so it
  cannot simply stop when hands are switched off.
- `ConfigurationWrapper` (C++) and `Configuration.cs` must keep the same layout; new fields are appended at the end.
- A stall restarts the whole VIO session (`Vio.RestartAfterStall`); the VIO starts again from its origin.
- The colour camera runs whenever either tracker is built in; it is the main heat source. Switching a tracker off saves
  OAK compute, not much heat.
- Native builds: the Windows DLL for the Editor, and the Linux `.so` for the ARML built on the dev PC in the
  `ubuntu:22.04` Docker container (as for the hand tracking), never on the ARML. Both get copied into arml-unity's
  plugin folders. Test harnesses on the ARML live under `/media/fubilab/nvmedrive`, not on the eMMC.
- Full-body points need the whole body in view: with the OAK-D Pro W's wide colour camera that means roughly 2 m or more;
  closer, the legs leave the image and leg movements cannot be recognised.

## Approaches considered

- **A. Native skeleton tracker in the SAI plugin, built like the hand tracker (chosen by the user).** MoveNet
  Lightning on the OAK in the same DepthAI pipeline, fed by a C++ worker thread that crops around the person and
  decodes the points; Unity reads results like it reads hand frames. Runtime switching by feeding or not feeding each
  network. Needs a new Linux `.so`. The path tested on the ARML; host stays light.
- B. Skeleton model in Unity on the ARML's CPU/GPU (Unity Inference Engine on the colour frames). Independent of the
  OAK and its stall, so hands + skeleton at once would work, but competes with Unity's rendering on the N5105 (CPU
  benchmark: 40 ms per frame on 1 core next to VIO + hands, Unity not running) and duplicates the pipeline. Kept as the
  fallback for sections that need both; the Unity-side API below would stay the same.
- C. One native thread alternating hands and skeleton. Simpler threading but each slows the other when both are on;
  only worth it if both-at-once were the normal case.

## Design

### Model

MoveNet SinglePose Lightning, 192 x 192 input, output `Identity` = 17 x (y, x, score) normalised to the input image.
Blob: `movenet_singlepose_lightning_U8_transpose.blob` from geaxgx/depthai_movenet (4 shaves, U8 input, same input
layout as our palm blob). Stored in `Assets/StreamingAssets/SkeletonTracking/` with its licence files (MoveNet: Apache
2.0, Google; conversion: geaxgx/depthai_movenet, MIT), versioned with a `.gitignore` exception like the hand blobs.

### Native (sai-unity `plugin/`)

**Pipeline.** `ConfigurationWrapper` gets, appended: `enableSkeletonTracking`, `skeletonTrackingModelPath`. When
enabled, `sai_depthai_pipeline_build` adds `XLinkIn sai_skeleton_input -> NeuralNetwork (1 thread) -> XLinkOut
sai_skeleton`, next to the hand networks if those are enabled too. The colour camera setup (planar preview, fps from
`handTrackingColorFps`, which becomes "colour fps while any tracker is enabled") applies when either tracker is enabled.

**Colour frames.** Colour frames are read from the device in one place and handed to whichever trackers exist, and
to `ColorFrameQueue` for Unity. This replaces the hand tracker's ownership of the colour queue, so that Unity keeps
getting frames when hands are off or not built in. Each tracker keeps only the latest frame (no backlog).

**`SkeletonTracker` (new `skeleton_tracker.cpp/.hpp`, `skeleton_tracking.cpp/.hpp` for the pure logic).** Own worker
thread, like `HandTracker`:
- Crop region tracking, ported from geaxgx/depthai_movenet host mode (Google's reference "crop region" logic): first
  frame and after a loss, the whole frame letterboxed to a square; then a square crop around the person derived from
  the previous points (torso and body extent, with margin). The crop is resized to 192 x 192 and sent to the device;
  the output is mapped back to normalised colour image coordinates.
- Person found when enough torso points (shoulders, hips) are above a score threshold; otherwise the frame result says
  "no person" and the crop goes back to the whole frame.
- One inference in flight; runs on every new colour frame (max = camera fps), slowed down by the existing temperature
  governor levels.
- Network timeouts are counted like the palm's: after `stallTimeouts` timeouts in a row the skeleton reports stalled.
- Pure functions (crop, decode, person check) in `skeleton_tracking.cpp` so they are unit tested without a device, like
  `hand_tracking.cpp`. Offline replay of recorded colour clips works the same way as `SAI_HAND_REPLAY` (generalised or a
  `SAI_SKELETON_REPLAY`), and `SAI_SKELETON_LOG` writes per-result JSON lines like `SAI_HAND_LOG`.

**Runtime switching.** New exports:
- `sai_depthai_session_set_tracking(session, bool handsOn, bool skeletonOn)`: a tracker that is off keeps its thread
  but sends nothing to its network(s) and publishes no results; its tracking state is reset (next "on" starts with a
  search). Ignored for a tracker that is not built in.
- `sai_depthai_session_get_skeleton_frame(session, afterSequence, ...)`: like `get_hand_frame`; one block: person found,
  overall score, 17 x (x, y normalised in the colour image, score), crop region. Returns -2 when not built in, -1 when
  nothing new.
- `sai_depthai_session_get_skeleton_status(session, ...)`: stalled flag (and the shared temperature/throttle level).
- Colour intrinsics for the rays: reuse `sai_depthai_session_get_hand_info` generalised (or a twin
  `get_skeleton_info`), builder's choice.

### Unity (arml-sdk `arml-unity/Assets/ARML/ARMLCore`)

**Wrapper.** `Configuration.cs` gets the two appended fields; `Session.cs` gets `GetSkeletonFrame`,
`TryGetSkeletonTrackingStatus`, `SetTracking(bool hands, bool skeleton)`; new `SkeletonFrame.cs` parses the buffer
(like `HandFrame.cs`).

**`Vio`.**
- New inspector fields: `EnableSkeletonTracking` (builds the network in; also `useSkeletonTracking` in the launcher
  settings, like `useHandTracking`), `SkeletonTrackingModelFolder` (`SkeletonTracking`).
- Runtime switches: `Vio.HandTrackingOn` and `Vio.SkeletonTrackingOn` (static, like the other hand tracking
  properties). Setting them calls `Session.SetTracking`. Initial values: inspector `HandTrackingOnAtStart` and
  `SkeletonTrackingOnAtStart` (both default true; only meaningful when the tracker is enabled). They are re-applied after
  a stall restart. When both are on, log one warning that running both at once is experimental.
- `Vio.SkeletonOutput` (latest new `SkeletonFrame`, like `HandOutput`), `SkeletonTrackingActive`,
  `SkeletonTrackingStalled`. The stall recovery treats a skeleton stall like a hand stall.

**`SkeletonTracker` component** (new, `Scripts/SkeletonTracking/`), modelled on `HandTracker`:
- `Person` (a `TrackedSkeleton`): `Tracked`, per joint (`SkeletonJoint` enum, 17 values in MoveNet order) the image
  position (normalised), confidence, ray (origin = RGB camera, direction through the joint) and world position at
  `projectionDistance` (default 2 m) along the ray. Joints below `minJointConfidence` are flagged not visible and keep
  their last position.
- Same placement chain as `HandTracker`: RGB camera at capture time -> now with `Vio.CameraPoses` -> VIO output ->
  camera object, including the `PoseProvider` rotation offset. Shared code is factored out rather than copied where
  it is easy.
- One Euro smoothing per joint (reuse `OneEuroVector3`), on the image-space position before making the ray.
- `lostTimeout` like `HandTracker`; switching skeleton tracking off makes the person not tracked at once.
- Events: `Updated`, `MovementStarted(SkeletonMovement)`, `MovementEnded(SkeletonMovement)`.
- `Active`, `Stalled`, `LatencyMs`, `ResultsPerSecond` for diagnostics.

**Movements** (`SkeletonMovement` enum: `LeftArmRaised`, `RightArmRaised`, `BothArmsRaised`, `LeftLegRaised`,
`RightLegRaised`), evaluated on image positions in a body frame so they work when the lantern is tilted. Left and right are always the
person's own (as MoveNet reports them, and as an instruction like "raise your right arm" means), so the person's left
side appears on the right of the camera image:
- Body "up" = from the hip midpoint to the shoulder midpoint; body size = that torso length.
- Arm raised: wrist above the shoulder along "up" by more than a fraction of the torso length (enter/exit thresholds
  with hysteresis, like the pinch).
- Leg raised: knee higher than the other knee along "up" by more than a fraction of the torso length (hysteresis).
- A movement is only evaluated when all the joints it needs are visible; it needs `movementConfirmResults` results in a
  row to start or end, like `gestureConfirmResults`.
- `LegLifts` counter: increments each time a leg-raised movement starts (for marching / legs up and down).
- Thresholds are inspector fields; the defaults get tuned on the ARML.

**Section switching.** `TrackingSection` component (new): a `mode` (None / Hands / Skeleton / Both); on enable it sets
`Vio.HandTrackingOn` / `Vio.SkeletonTrackingOn`. It can sit on a level object, be toggled from a timeline (SetActive),
or be replaced by calling the `Vio` properties from code. On disable it does nothing (the next section sets its own
mode).

**Visuals and debugging.**
- `SkeletonVisualizer`: dots and bones at the world positions, in the same style as `HandSkeletonVisualizer` dots, so
  it can be checked on the projector.
- `HandTrackingDebugOverlay` (or a skeleton twin, builder's choice) shows skeleton rate, latency, stalled, active
  movements and the leg lift count, and draws the 2D skeleton over the camera image (F2 view).
- Example scene `Assets/ARML/Examples/SkeletonTracking/Scenes/SkeletonTrackingExample.unity`: VIO with hands and
  skeleton enabled, starts in skeleton mode; keys to switch Hands / Skeleton / Both / None; a projected object following
  the right wrist; movement readout.

### Testing

- Native unit tests for crop region, decode and person check (`skeleton_tracking.cpp`), run on WSL like the hand tests.
- Model check: on a recorded clip with a person, the OAK blob's points match MoveNet run with OpenVINO on the CPU (the
  ARML has both in `/media/fubilab/nvmedrive/posebench`), which also settles the input colour order (RGB vs BGR) and
  layout.
- EditMode tests for the movement rules (hysteresis, confirmation, missing joints, tilted body) and for
  `TrackingSection` / switch state.
- On the ARML: section switching at runtime (hands -> skeleton -> hands) with no VIO restart; skeleton-only runs for
  stalls (target: none in the stress test, as measured); a person at 2-4 m with projection on (light on the body) to
  see whether detection holds, like the hand projection tests.

## Left to the builder

- How the colour frames are read once and fanned out (a small frame pump thread, or the first tracker that exists).
- Exact crop region port details and the person score threshold (start from geaxgx's values).
- Whether the hand info export is generalised or twinned for the skeleton.
- Default thresholds for the movements (tune on a recording, like the pinch).
- Whether the debug overlay grows or a skeleton twin is added.

## Calls made by Claude (not discussed with the user)

- Starter set of movements (arm raised L/R/both, leg raised L/R, leg lift count) and the body-relative "up" so a
  tilted lantern does not break them.
- Joints placed at a fixed `projectionDistance` (2 m) along the camera ray, plus the ray itself exposed, since depth is
  out of scope.
- Both trackers on at start by default when built in, with a warning when both run at once.
- A `TrackingSection` component for per-section switching, plus the `Vio` properties for code.
- Colour frames read in one place and handed to both trackers (needed so Unity keeps getting frames when hands are off).
- Model files versioned in StreamingAssets with licences, like the hand models.
- Left/right of joints and movements are the person's own, not as seen in the image.

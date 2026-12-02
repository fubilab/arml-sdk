# Hand tracking

Tracks both hands (21 joints each) with the OAK-D camera, next to the Spectacular AI VIO. The hand models (MediaPipe
palm detection and hand landmarks) run on the OAK-D itself, inside the same DepthAI pipeline as the VIO, so there is no
second process and no conflict over the camera.

Skeleton tracking (one person's body, 17 joints) runs on the same OAK-D and is switched per section with the
hand tracking: see [../SkeletonTracking/README.md](../SkeletonTracking/README.md).

## Use it in a scene

1. `Vio` component: enable **Enable Hand Tracking** (or `"useHandTracking": true` in `launcherSettings.json` when
   *Read Launcher Settings* is on).
2. Add a **HandTracker** component and assign the camera's `PoseProvider`. Read the hands from `HandTracker.Left` and
   `HandTracker.Right`: `Tracked`, `Joints` (Unity world space, indexed by `HandJoint`), `Gesture`, `PalmCenter`,
   `PinchDistance`.
3. Optional: **HandSkeletonVisualizer** draws the joints, **HandTrackingDebugOverlay** shows rates and latency (F1).

`Assets/ARML/Examples/HandTracking/Scenes/HandTrackingExample.unity` is the example scene (VIO, PoseProvider, hand tracking, skeleton, overlay). The overlay shows the OAK camera image as the background of the whole view, behind the 3D hands (F2 toggles it, F1 hides the text, Esc closes the application), to line the hands up with the real image and the projection. `Camera View Fit` chooses between filling the view (crops), fitting the whole image, or stretching. The overlay also prints the field of view of the OAK next to the one of the Unity camera: set the vertical field of view of the Unity camera to the OAK one for the 3D skeleton to line up with the image.
It also runs in the Unity Editor (Play) when the OAK-D is connected and not used by another program (`Run In Editor`
on the `Vio` component, on by default). The Editor keeps the native plugin loaded, so `spectacularAI_unity.dll` can
only be replaced after closing the Editor. If the camera cannot be opened, the `Vio` component logs the reason instead
of throwing. `ARMLCore.Editor.HandTrackingPlayTest.Run` runs the scene in Play mode in batch mode (see the file).

## Gestures

Each hand has a recognized gesture, `HandTracker.Left.Gesture` / `Right.Gesture` (`HandGesture`, `DisplayName()` gives
the UI name). They use the rules of depthai_hand_tracker on the landmarks:

| Gesture | Fingers |
| --- | --- |
| Open hand (`Five`) | all five open |
| Fist | all closed |
| Thumbs up | thumb out, the other four closed (the hand orientation is not checked) |
| Peace | index and middle open, the others closed |
| One | index only |
| Two | thumb and index |
| Three | thumb, index and middle |
| Four | index, middle, ring and little, thumb closed |
| Pinch | tips of thumb and index finger together (see below) |

Pinch is recognized by `HandTracker` from the joints and takes priority over the other gestures. It uses the distance
across the image between thumb tip and index tip relative to the size of the hand (`PinchRatio`: 0.6 or more for an
open hand, about 0.2 for a fist, 0.02 to 0.14 for a pinch), so it does not depend on the hand size calibration. The
depth difference of the two tips is left out on purpose: the hand model estimates it badly (the tips of a pinch were
about half a palm length apart in depth), so with it a pinch could not be told from other poses. A pinch starts below
`pinchEnterRatio` (0.14) and ends above `pinchExitRatio` (0.2). `PinchStrength` (0..1) is the analog value and
`PinchPoint` the world position between the two tips, where to grab (its depth is as noisy as the tips' depth).
The thresholds come from one guided recording of one person (pinch with both hands, from the back, from the side,
near, far, moving, against open hand, fist, thumbs up and a thumb and index with a small gap): all pinch poses were
detected and none of the others, but a pinch seen from the side (thumb side facing the camera) is close to the limit.
The overlay shows the live ratio, in case another hand needs different values.

Anything else is `None`. The gesture is stable: it only changes after the new gesture was seen in
`HandTracker.gestureConfirmResults` (3) results in a row, `RawGesture` is the unfiltered value of the latest result.
`HandTracker.GestureChanged` fires when a stable gesture changes (a lost hand changes to `None`). The example scene
shows a readout per hand at the bottom of the screen and a label at each hand (`Show Gestures` on the overlay).

## Grabbing with the hands

`HandGrabber` (next to the `HandTracker`) picks up `HandGrabbable` objects with a ray from the RGB camera through the
hand, so the hand's depth does not matter: the object keeps its distance along the ray and follows the hand across the
image. A grab gesture must start on the object. The grab follows the grabbing hand by where it is in the image, not by
its left/right label. Two modes (`HandGrabber.settings.mode`):

- **HoldGesture** (default): hold a grab gesture (`grabGestures`, e.g. Peace) to carry the object; it is released
  when the gesture is gone for `releaseConfirmResults` (2) results, or when the hand stays lost for
  `holdOnLossSeconds` (1 s).
- **GrabAndRelease**: a grab gesture picks the object up; it then follows the hand whatever the hand does (other
  gestures, relaxing the hand) until a release gesture (`releaseGestures`, default ThumbsUp) is seen for
  `releaseConfirmResults` results. A lost hand never releases the object: it waits where it is and follows again when
  a hand comes back, anywhere in the image. On the ARML (2026-12-01, Peace to grab, thumbs up to release) all 8 grabs
  ended with the thumbs up and 7 hand losses of 0.1-1.3 s were carried through; in HoldGesture mode the same losses
  dropped the object.

F11 switches the mode while running (a held object is dropped first); the debug overlay shows the current mode.
Launch options for builds: `-handGrabMode hold|release`, `-handGrabGestures Peace`, `-handReleaseGestures ThumbsUp`
(also selects `release`), `-handGrabRelease N`, `-handGrabHold seconds` (see `HandTrackingCommandLine`).

## Models

The OpenVINO blobs live in `Assets/StreamingAssets/HandTracking` (see `NOTICE.txt` and the licence files there).
`palm_detection_sh4.blob` and `hand_landmark_full_sh4.blob` are versioned (exceptions in `arml-unity/.gitignore`,
plain git like the Vosk models). `hand_landmark_lite_sh4.blob` is faster but less accurate and stays local, because
`*.blob` is otherwise git-ignored: copy it from `depthai_hand_tracker/models` and set `Landmark Model File` on the
`Vio` component to use it. The same files work for every OAK-D and for Windows and Linux builds.

## Things to know

* **Handedness.** The model classifies hands as it sees them. Depending on how the camera is mounted left and right
  can be swapped: use `HandTracker.swapHandedness`.
* **Hand distance.** Without depth the size of an average hand is assumed, so the distance is only accurate to about
  10%. Stereo depth fixes the size of the user's hand (`Hand Tracking Use Depth` on `Vio`). The development OAK-D has
  an IR-pass lens on its right camera, which is not the standard setup of the ARML: on it stereo only worked with the
  OAK IR dot projector (`Hand Tracking Ir Projector Intensity`), which adds IR dots to the left camera image and may
  affect the VIO. On a standard camera try depth with the projector off first. The depth results from the development
  camera (stereo hand size about 1.5x the size-based one) are not trustworthy: the modified lens probably invalidates
  the factory calibration of that camera.
* **Finding hands.** The palm detection model only sees 128 x 128 pixels. Looking at the whole frame it misses hands
  that are not big in the image (on an ARML screenshot a hand ~30 cm from the camera was not detected at all). While
  no hand is tracked the plugin therefore looks at a different square crop of the frame at each search (center, left,
  right, whole frame), so a hand is found within about 0.8 s at the idle search rate (one search every 200 ms, kept low because every palm run risks the stall described below). Once a hand is tracked it is
  followed at full resolution. The plugin env variable `SAI_HAND_SEARCH_CROPS=0` switches this off, and
  `SAI_HAND_LOG` adds the palm and landmark scores for diagnosing a hand that is not found.
* **Pose tracking switch.** When the VIO loses tracking, the camera object (and with it the content and the hands
  in the world) drifts away. F6 in the debug overlay (`-handPose 0|1` on the command line) switches the
  `PoseProvider` off: the camera goes back to its start pose and stays there, and the hands are placed relative to
  this fixed camera without the VIO motion compensation. F6 again follows the VIO from its next output.
* **Projected light on the hands.** On the ARML, black and gray projection do not hurt the tracking, but bright white
  light on the hands makes the landmark model reject closed hands (fist, pinch: found in 21 % of the results instead of
  100 %). `HandProjectionMask` projects a dark disc onto each tracked hand (hand radius + `margin`, moved ahead by the
  tracking `latency`, kept for `holdAfterLost` after the hand is lost). It covers everything behind it, including the
  hand visual. F5 toggles it; `HandTrackingCommandLine` adds one (off) to scenes that have none, `-handMask 1` and
  `-handMaskMargin 0.04` switch and size it. A darker camera exposure also fixes white light, but it stops the VIO in a
  dark scene, see the plugin README (`SAI_HAND_AE_COMPENSATION`).
* **Stalls.** On the ARML the palm network sometimes stops running for good while the VIO and the landmark network
  keep running. It is a hang inside the camera firmware (depthai 2.28, shipped with Spectacular AI): the inputs reach
  the camera, the network stops taking them, and nothing shows in memory, temperature, USB or the firmware log. It
  happens at random, more often the more the camera has to do (color camera at 30 fps about 5x more often than at 15,
  more with landmark work), see the plugin README. It cannot be fixed here, so it is made rarer and short: 15 fps
  color camera, one landmark thread, palm search every 200 ms while no hand is tracked, and the plugin reports a
  stall after two network answers that are 0.5 s late (normal answers take at most ~0.15 s). `HandTracker.Stalled`
  and the overlay show it, and `Vio` restarts the VIO session after `Restart On Stall Seconds` (1, 0 = never), up to
  `Max Stall Restarts` (3) in a row. The VIO starts again from its origin, so the hand positions in the world jump
  back with it.
* **Latency.** The hand tracking runs at about 16-22 Hz with 100-160 ms from the camera exposure to the result. The
  hands are placed with the camera pose at the capture time and moved to the current camera pose, so camera motion
  during that time is compensated, but hand motion is not.
* **Device load and heat.** The networks run on a device that is also busy with the VIO. `FastVio` makes each network
  call noticeably faster. The OAK-D gets hot: in free air on a desk the VIO alone settles at about 78 C and with hand
  tracking the chip reached 100 C within four minutes, after which the networks stopped answering. Hand tracking
  therefore searches for new hands at a modest rate and slows down when the camera is hot. `HandTracker.DeviceTemperature`,
  `ThrottleLevel` and `Stalled` report this (also shown in the debug overlay). Check the temperature in the ARML
  enclosure before relying on it.
* **Color frame rate.** `Hand Tracking Color Fps` (15) lowers the frame rate of the color camera: it runs cooler and the
  networks answer faster, and hand tracking does not run faster than that anyway.
* **Linux.** The native plugin (`spectacularAI_unity`) must be rebuilt for Linux, on Ubuntu 22.04 (a build on a newer
  Ubuntu does not load there), see `sai-unity/plugin/README.md`, and `libspectacularAI_unity.so` replaced in
  `Plugins/SpectacularAI/Plugins/Linux_Ubuntu_x86-64`. The old `.so` has no hand tracking: the `Vio` component logs an
  error and disables it, the VIO itself keeps working (the overlay then says `hand tracking is off:` with the reason,
  the same text as `Vio.HandTrackingProblem`). On the ARML: close other users of the OAK, enable
  `useHandTracking` in `launcherSettings.json` (or `Enable Hand Tracking` on `Vio`), and check hand labels, the
  temperature in the overlay, latency and the VIO quality.
* **Command line (example scene).** `-handDepth 0|1 -handIr 0..1 -handModel file.blob -handMaxHands 1|2 -handSwap 0|1
  -handSmooth 0|1 -handLog file.csv`, and for projection tests `-handFeed 0|1 -handVisual off|dots|skeleton
  -handBackground default|black|gray|white|red|green|blue -handLabels 0|1 -handText 0|1` (see below).
* **Projection tests.** The camera sees what the projector puts on the hands, so a camera image or a full skeleton
  drawn on them can look like a hand, and the light and the shadow of the hand change how it looks. For tests with the
  projector on, the example scene can draw almost nothing on the hands: F2 switches the camera image off, F3 cycles the
  hand visual (`Dots` = a small dot at the wrist and at each fingertip plus a white dot at the pinch point, `Skeleton`,
  `Off`), F4 cycles the background through black, gray, white, red, green and blue (strong light, shadows and
  colored light on the hands), and `Show Hand Labels` switches the floating label above each hand off. The text and
  the two gesture panels stay at the edges of the view. The same can be set at start with the command line options
  above, e.g. `-handFeed 0 -handVisual dots -handBackground white -handLabels 0`. The example scene also passes the
  launcher's default VIO tracker mask (`trackerMasks 0.314,0.347,0.700,0.748`) so the VIO does not use the projected
  area and the hands for tracking.

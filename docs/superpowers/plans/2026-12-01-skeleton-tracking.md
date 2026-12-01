# Skeleton Tracking Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** One person's 17-point skeleton (MoveNet Lightning on the OAK) in Unity, with simple body movements, and hand
tracking and skeleton tracking switched on/off per section without restarting the VIO.

**Architecture:** In the SAI native plugin (sai-unity), a new `FrameDispatcher` thread reads the colour frames once
and hands them to Unity, the existing `HandTracker` and a new `SkeletonTracker` (own worker thread, MoveNet crop
tracking ported from geaxgx/depthai_movenet). A new export switches each tracker on/off by feeding or not feeding its
networks. In Unity (arml-sdk), the C# wrapper reads skeleton frames; `Vio` owns the on/off switches; a
`SkeletonTracker` component places joints along camera rays and recognises movements; `TrackingSection` switches
modes per section.

**Tech Stack:** C++ (C++14 on Linux, C++20 MSVC), DepthAI 2.28 inside Spectacular AI 1.39.0, CMake; Unity 6000.3.8f1,
C#, NUnit EditMode tests; Docker `ubuntu:22.04` for the Linux build; Python + OpenVINO on the ARML for the model check.

**Spec:** `docs/superpowers/specs/2026-12-01-skeleton-tracking-design.md` (arml-sdk)

**Repos:** native work in `C:\FuBIntLab\repos\sai-unity` branch `feat/hand-tracking` (paths below start at
`plugin/`); Unity work in `C:\FuBIntLab\repos\arml-sdk` branch `feature/hand-tracking` (paths start at
`arml-unity/Assets/`, abbreviated `ARMLCore/` = `arml-unity/Assets/ARML/ARMLCore/`).

## Global Constraints

- Naming: everything is **skeleton**, never "pose" (`SkeletonTracker`, `SkeletonJoint`, `skeleton_tracker.cpp`,
  `SAI_SKELETON_*`, `EnableSkeletonTracking`). "Pose" stays for the VIO (`PoseProvider`, `CameraPoses`).
- Switching a tracker on/off never restarts the VIO session.
- `ConfigurationWrapper` (C++) and `Configuration.cs` keep the same layout; new fields only appended at the end.
- Native code compiles as C++14 on Linux (`CMakeLists.txt` sets it): no `std::optional`, structured bindings, `if constexpr`.
- The Linux `.so` is built on the dev PC in Docker `ubuntu:22.04`, never on the ARML; ARML test files go under
  `/media/fubilab/nvmedrive/` (not the eMMC). Ask the user before changing anything else on the ARML.
- Commit messages carry no Claude/AI co-author or attribution trailer (user rule).
- Left/right of joints and movements are the person's own (MoveNet's labels), not as seen in the image.
- Scenes that do not enable the skeleton behave exactly as before (hand tracking unchanged).

## Review Focus

1. Legs out of the image (person closer than ~2 m): leg movements must not fire or stay stuck; arm movements still work. Test in Task 9.
2. Lantern held tilted (up to 90°): arm raised must still be recognised, because "up" is the body's hip→shoulder axis. Test in Task 9.
3. Person walks out of view: the native crop goes back to the whole frame and the Unity person becomes not tracked after `lostTimeout`; on return the person is found again. Native test in Task 2; Unity check in Task 12 Step 2.
4. A switch set for a tracker that is not built in, or set before the session starts / during a stall restart: no exception, takes effect (or is ignored) once the session runs, and is re-applied after a restart. Tests in Tasks 4 and 8.
5. Switching hands off while a hand is tracked (e.g. mid-grab): hands become not tracked at once, so `HandGrabber` releases rather than freezing. Check in Task 8 Step 5.

---

## Part 1: Native plugin (sai-unity)

### Task 1: Remove the throwaway pose experiment

**Files:**
- Modify (revert): `plugin/src/depthai.cpp`, `plugin/src/hand_tracker.cpp`, `plugin/include/spectacularAI/unity/hand_tracker.hpp`
- Delete: `plugin/tools/hand_tracking/arml_pose_stress_runs.sh`
- Keep: the `first=` / `pose_answered=` summary fields in `plugin/tools/hand_tracking/arml_nn_death_runs.sh`, renamed to match skeleton messages (`first=palm|skeleton`, `skeleton_answered=`; grep for `"skeleton inference timed out"` and `"[sai-skeleton] wall"`).

- [ ] **Step 1:** `git diff --stat` shows only the experiment (3 source files, 2 scripts). Revert the 3 source files with `git checkout -- <files>`, delete the pose stress script, edit the death-run script as above.
- [ ] **Step 2:** `cmake --build target --config Release` and `target\Release\main_hand_tracking.exe` → exits 0.
- [ ] **Step 3:** Commit `Skeleton prep: drop pose experiment, death runs report the failing network`.

### Task 2: Pure skeleton logic (crop, input, decode) with unit tests

**Files:**
- Create: `plugin/include/spectacularAI/unity/skeleton_tracking.hpp`, `plugin/src/skeleton_tracking.cpp`
- Create: `plugin/examples/main_skeleton_tracking.cpp` (unit tests, same `CHECK` macro style as `main_hand_tracking.cpp`)
- Modify: `plugin/CMakeLists.txt` (add `src/skeleton_tracking.cpp` to `PLUGIN_SRC`; add executable `main_skeleton_tracking` like `main_hand_tracking`)

**Interfaces (namespace `saiSkeletonTracking`):**
- Produces:
  - `constexpr int kSkeletonInputSize = 192; constexpr int kNumSkeletonJoints = 17; constexpr float kMinJointScore = 0.2f;`
  - `enum SkeletonJoint { Nose, LeftEye, RightEye, LeftEar, RightEar, LeftShoulder, RightShoulder, LeftElbow, RightElbow, LeftWrist, RightWrist, LeftHip, RightHip, LeftKnee, RightKnee, LeftAnkle, RightAnkle };` (MoveNet order, 0..16)
  - `struct SkeletonCrop { float x, y, size; };` square in colour image pixels, may extend outside the image
  - `struct SkeletonResult { bool personFound; float torsoScore; SkeletonCrop crop; std::array<float, 51> joints; };` joints = 17 × (x, y normalised to the colour image 0..1, score)
  - `SkeletonCrop initialSkeletonCrop(int width, int height);`
  - `void makeSkeletonInput(const std::uint8_t* planarRgb, int width, int height, const SkeletonCrop& crop, std::vector<std::uint8_t>& out, bool bgr);` → planar 3×192×192, outside-image pixels 0
  - `SkeletonResult decodeSkeleton(const std::vector<float>& raw, const SkeletonCrop& crop, int width, int height);` raw = MoveNet `Identity`, 17 × (y, x, score) normalised to the crop
  - `bool torsoVisible(const SkeletonResult& r);`
  - `SkeletonCrop nextSkeletonCrop(const SkeletonResult& r, int width, int height);`

- [ ] **Step 1: Write the failing tests** in `main_skeleton_tracking.cpp`:
  - `initialSkeletonCrop(640, 360)` → `{0, -140, 640}` (whole frame letterboxed into a square).
  - decode: crop `{100, 50, 200}`, raw joint 0 = (y 0.5, x 0.25, s 0.9) → joint 0 = (x (100+50)/640, y (50+100)/360, 0.9).
  - `torsoVisible`: true with one shoulder and one hip ≥ 0.2; false with both hips < 0.2.
  - `nextSkeletonCrop` with no visible torso → equals `initialSkeletonCrop` (Review Focus 3).
  - `nextSkeletonCrop` for a small person centred at (320, 180) (shoulders/hips ±20 px, all joints ±60 px, scores 0.9) → square centred on the hip midpoint, half size = max(torso range × 1.9, body range × 1.2) = 72 px → `{248, 108, 144}`.
  - `nextSkeletonCrop` whose half size would exceed max(w,h)/2 → initial crop.
  - `makeSkeletonInput`: a 4×2 image with known planar values and crop `{0,-1,4}` → padded rows are 0, `bgr=true` swaps planes 0 and 2.
- [ ] **Step 2:** Build `main_skeleton_tracking` → fails to link (functions missing).
- [ ] **Step 3: Implement** in `skeleton_tracking.cpp`. `nextSkeletonCrop` is Google's MoveNet "determine_crop_region" (also in geaxgx/depthai_movenet), in colour-image pixels:
  ```
  if !torsoVisible(r): return initialSkeletonCrop(w, h)
  c = midpoint of LeftHip, RightHip (pixels)
  torso = max |joint - c| over the 4 shoulder/hip joints, separately in x and y
  body  = max |joint - c| over all joints with score >= kMinJointScore, separately in x and y
  half  = max(torso.x*1.9, torso.y*1.9, body.x*1.2, body.y*1.2)
  half  = min(half, max(c.x, w - c.x, c.y, h - c.y))
  if half > max(w, h) / 2: return initialSkeletonCrop(w, h)
  return { c.x - half, c.y - half, 2*half }
  ```
  `personFound = torsoVisible(r)`; `torsoScore` = mean score of the 4 torso joints. Resize in `makeSkeletonInput` is nearest neighbour, like `makePalmInput`.
- [ ] **Step 4:** `target\Release\main_skeleton_tracking.exe` → exits 0; `main_hand_tracking.exe` still exits 0.
- [ ] **Step 5:** Commit `Skeleton tracking: crop region, input and decoding with unit tests`.

### Task 3: FrameDispatcher (colour frames read once, temperature governor moved)

**Files:**
- Create: `plugin/include/spectacularAI/unity/frame_dispatcher.hpp`, `plugin/src/frame_dispatcher.cpp` (add to `PLUGIN_SRC`)
- Modify: `plugin/include/spectacularAI/unity/hand_tracker.hpp`, `plugin/src/hand_tracker.cpp`, `plugin/include/spectacularAI/unity/depthai.hpp` (move `ColorFrameQueue` into `frame_dispatcher.hpp`), `plugin/src/depthai.cpp`

**Interfaces:**
- Produces (namespace `saiTracking`):
  - `class FrameConsumer { public: virtual ~FrameConsumer() = default; virtual void offerFrame(const std::shared_ptr<dai::ImgFrame>& frame, bool waitUntilProcessed) = 0; };`
  - `class FrameDispatcher { public: struct Settings { std::string replayPath; bool replayRealtime = false; bool replayLoop = false; float throttleStartC = 88.0f; }; FrameDispatcher(const Settings&, std::shared_ptr<dai::DataOutputQueue> color, std::function<float()> chipTemperature, std::shared_ptr<ColorFrameQueue> unityFrames); ~FrameDispatcher(); void addConsumer(FrameConsumer* consumer); void start(); bool replayFinished() const; float chipTemperature() const; int throttleLevel() const; };`
  - `HandTracker` becomes a `FrameConsumer`; `Endpoints::color` and `Endpoints::chipTemperature` are removed; `Endpoints` gains `std::function<int()> throttleLevel`. `HandTrackerStatus` keeps its fields (temperature and level filled from the dispatcher by `sai_depthai_session_get_hand_status`).
- Behaviour: the dispatcher thread gets the newest live frame (drain like today's `tryGet` loop) or the next replay frame (the `ReplayReader`, realtime and loop logic move here from `HandTracker::run`), pushes it to `unityFrames`, then offers it to each consumer: latest-slot hand-off live and in realtime replay; `waitUntilProcessed = true` in non-realtime replay so no frame is skipped. Temperature poll (1 s) and level computation move here unchanged. `HandTracker::run` waits on its slot (condition variable, 100 ms timeout so `_stop` is seen) and keeps its own pacing (`minCycleMs`).
- `SessionWrapper` owns the dispatcher and the trackers; declare the trackers **before** the dispatcher member so the dispatcher (which calls into them) is destroyed first. `sai_depthai_session_hand_replay_finished` reads `replayFinished()`.

- [ ] **Step 1: Baseline.** Before changing code, run the hand replay regression on the existing clip: `tools/hand_tracking/run_replay.ps1 -Name before` (with `HAND_TEST_DIR` set to the folder holding `rec1\slice.raw`, as the script expects). Keep `rec1\log_before.jsonl`.
- [ ] **Step 2: Implement** the dispatcher and the HandTracker changes above.
- [ ] **Step 3:** `run_replay.ps1 -Name after`, then `python tools/hand_tracking/compare_tracks.py rec1/log_before.jsonl rec1/log_after.jsonl` → identical landmarks and gestures for every frame (non-realtime replay processes every frame in order both times).
- [ ] **Step 4:** Live check on the dev OAK: `target\Release\main_depthai.exe <palm blob> <landmark blob>` 60 s → hand results and the preview window as before; `main_hand_tracking.exe` exits 0.
- [ ] **Step 5:** Commit `Native: FrameDispatcher reads colour frames once and feeds the trackers`.

### Task 4: Runtime on/off for hands, and the set_tracking export

**Files:**
- Modify: `plugin/include/spectacularAI/unity/hand_tracker.hpp`, `plugin/src/hand_tracker.cpp`, `plugin/include/spectacularAI/unity/depthai.hpp`, `plugin/src/depthai.cpp`, `plugin/examples/main_depthai.cpp`

**Interfaces:**
- Produces:
  - `void HandTracker::setOn(bool on);` off: the thread keeps consuming frames but sends nothing to its networks, publishes no results (`getLatest()` returns the last result from before, but `get_hand_frame` returns -1), resets tracking state (`usePreviousLandmarks = false`, hands cleared, `consecutiveTimeouts = 0`) so the next "on" starts with a search; `HandTrackerStatus::stalled` false while off.
  - `EXPORT_API void sai_depthai_session_set_tracking(SessionWrapper* session, bool handsOn, bool skeletonOn);` a tracker that is not built in is ignored (skeleton part wired in Task 5).
  - Harness: `SAI_TRACKING=hands|skeleton|both|none` in `main_depthai` calls it at start (default `both`); `SAI_TRACKING_TOGGLE_S=<n>` cycles hands→skeleton→hands every n seconds (for the switching test in Task 14).

- [ ] **Step 1:** Harness check, hands on/off: `SAI_TRACKING=none` 30 s → VIO output lines continue, no hand results, no palm timeouts; `SAI_TRACKING_TOGGLE_S=10` 60 s with a hand in view → hand results only in the "hands" windows, VIO output never stops, no session restart (Review Focus 4 for the native side).
- [ ] **Step 2:** `run_replay.ps1 -Name after4` + `compare_tracks.py` against `log_before.jsonl` → identical (default on).
- [ ] **Step 3:** Commit `Native: switch hand tracking on and off at runtime (sai_depthai_session_set_tracking)`.

### Task 5: SkeletonTracker thread, pipeline and exports

**Files:**
- Create: `plugin/include/spectacularAI/unity/skeleton_tracker.hpp`, `plugin/src/skeleton_tracker.cpp` (add to `PLUGIN_SRC`)
- Modify: `plugin/include/spectacularAI/unity/depthai.hpp`, `plugin/src/depthai.cpp`, `plugin/examples/main_depthai.cpp`, `plugin/README.md` (new "Skeleton tracking" section: exports, env vars, model)

**Interfaces:**
- Consumes: Task 2 functions; `FrameConsumer`, `FrameDispatcher::throttleLevel()` (Task 3).
- Produces:
  - `ConfigurationWrapper` appended: `bool enableSkeletonTracking=false; const char* skeletonTrackingModelPath="";` The colour camera setup (planar preview, `handTrackingColorFps`) applies when hands **or** skeleton are enabled.
  - Pipeline: `XLinkIn "sai_skeleton_input" -> NeuralNetwork (setNumInferenceThreads(1)) -> XLinkOut "sai_skeleton"`.
  - `class SkeletonTracker : public saiTracking::FrameConsumer { public: struct Settings { int networkTimeoutMs = 500; int stallTimeouts = 2; std::string logPath; bool inputBgr = false; }; struct Endpoints { std::shared_ptr<dai::DataInputQueue> input; std::shared_ptr<dai::DataOutputQueue> output; std::function<int()> throttleLevel; }; SkeletonTracker(const Settings&, const Endpoints&); ~SkeletonTracker(); void offerFrame(...) override; void setOn(bool on); std::shared_ptr<const SkeletonFrame> getLatest() const; bool stalled() const; };` with `struct SkeletonFrame { int64_t sequence; double deviceTimestamp; double latencyMs; saiSkeletonTracking::SkeletonResult result; };`
  - Worker: per frame, input from `makeSkeletonInput(crop)`, one inference in flight, `decodeSkeleton`, crop = `nextSkeletonCrop`; at throttle level ≥1 skip every other frame, ≥2 two of three, 3 → 2 results/s. Timeouts like the palm: message `"[sai-skeleton] skeleton inference timed out (<n>) wall <t> sent <k>"`; stalled after `stallTimeouts` in a row. Every 5 s a stats line `"[sai-skeleton] wall <t> sent <k> answered <m> latency_ms median <x> p90 <y>"`. `SAI_SKELETON_LOG` writes one JSON line per result (`seq`, `t`, `lat_ms`, `person`, `crop`, `joints`). Env `SAI_SKELETON_BGR=1` sets `inputBgr`.
  - Exports: `EXPORT_API int sai_skeleton_tracking_float_stride();` → 57. Block layout: `[0]` person found 0/1, `[1]` torso score, `[2..5]` crop x_min, y_min, x_max, y_max normalised to the image, `[6..56]` 17 × (x, y normalised, score).
  - `EXPORT_API int sai_depthai_session_get_skeleton_frame(const SessionWrapper*, int64_t afterSequence, int64_t* sequence, double* deviceTimestamp, double* latencyMs, float* buffer, int bufferFloats);` → 1 written, -1 nothing new (or off), -2 not built in.
  - `EXPORT_API bool sai_depthai_session_get_skeleton_status(const SessionWrapper*, bool* stalled);` false when not built in.
  - `EXPORT_API bool sai_depthai_session_get_color_info(const SessionWrapper*, float* intrinsics, int* width, int* height);` colour intrinsics whenever either tracker is built in (`get_hand_info` stays as is).
  - `set_tracking` (Task 4) now also calls `SkeletonTracker::setOn`.
  - Harness: `SAI_SKELETON_MODEL=<blob>` enables the skeleton; the preview window draws the skeleton bones in the colour image.

- [ ] **Step 1:** Harness, skeleton only (`SAI_SKELETON_MODEL=<movenet blob>`, no hand blobs) on the dev OAK with a person in view, 60 s → stats lines with ~10+ answers/s, `person` true in the log, preview bones follow the person; nobody in view → `person` false and crop back to the whole frame (Review Focus 3).
- [ ] **Step 2:** Harness with all three networks, `SAI_TRACKING_TOGGLE_S=10` → results alternate between hands and skeleton, VIO continuous.
- [ ] **Step 3:** `main_skeleton_tracking.exe`, `main_hand_tracking.exe` exit 0; hand replay still identical to `log_before.jsonl`.
- [ ] **Step 4:** Commit `Native: skeleton tracker (MoveNet Lightning) next to the hand tracker`.

### Task 6: Model check against OpenVINO, colour order, ARML stress

**Files:**
- Create: `plugin/tools/skeleton_tracking/compare_openvino.py`, `plugin/tools/skeleton_tracking/arml_skeleton_stress_runs.sh` (the four conditions base/idle/skeleton/both of the 2026-12-01 test, using `SAI_SKELETON_MODEL` and `SAI_TRACKING`)

- [ ] **Step 1:** Ask the user for a recording session: person 2–3 m in front of the ARML, standing, raising arms, lifting legs, ~30 s. Build the harness for the ARML in `/media/fubilab/nvmedrive/posebench` (as on 2026-12-01) and record with `RECORD_COLOR=1 SAI_SKELETON_MODEL=... SAI_SKELETON_LOG=...`.
- [ ] **Step 2:** `compare_openvino.py <color.raw> <skeleton.jsonl> <movenet FP32 .xml>` (runs on the ARML with `PYTHONPATH=/media/fubilab/nvmedrive/posebench/pylib`): for each logged result, crop the same frame with the logged crop, run the IR, report mean |Δ| of joints with score ≥ 0.3. Run once with `SAI_SKELETON_BGR=0`, once with 1. Expected: one order gives mean |Δ| < 0.02 (normalised); make that order the default in `Settings::inputBgr` and note it in the README.
- [ ] **Step 3:** `arml_skeleton_stress_runs.sh <blob> 5 150` (device still, no hands) → skeleton-only 0 stalls expected (as measured: 0/4); record the table in the README.
- [ ] **Step 4:** Commit `Skeleton tracking: OpenVINO model check and ARML stress script`.

### Task 7: Builds into arml-unity

- [ ] **Step 1: Windows:** close the Unity Editor (it locks the DLL), `cmake --build target --config Release`, copy `target\Release\spectacularAI_unity.dll` to `arml-sdk\arml-unity\Assets\ARML\ARMLCore\Plugins\SpectacularAI\Plugins\Windows\`.
- [ ] **Step 2: Linux** (Docker Desktop must be running; if it fails to start after a force-quit, delete the stale `userAnalyticsOtlpHttp.sock` via `wsl -u root rm` first):
  ```powershell
  docker run --rm -v C:\FuBIntLab\repos\sai-unity\plugin:/src -v C:\FuBIntLab\spectacular\spectacularAI_depthaiPlugin_cpp_non-commercial_1.39.0\Linux_Ubuntu_x86-64:/sai ubuntu:22.04 bash -c "apt-get update -qq && apt-get install -y -qq build-essential cmake >/dev/null && mkdir -p /tmp/b && cd /tmp/b && cmake /src -DCMAKE_BUILD_TYPE=Release -Ddepthai_DIR=/sai/lib/cmake/depthai -DspectacularAI_depthaiPlugin_DIR=/sai/lib/cmake/spectacularAI >/dev/null && make -j8 spectacularAI_unity main_skeleton_tracking main_hand_tracking && ./main_skeleton_tracking && ./main_hand_tracking && mkdir -p /src/target-linux && cp libspectacularAI_unity.so /src/target-linux/"
  ```
  Expected: both test programs exit 0; `objdump -T target-linux/libspectacularAI_unity.so | grep -o 'GLIBC_[0-9.]*' | sort -uV | tail -1` ≤ `GLIBC_2.35`. Copy it to `ARMLCore/Plugins/SpectacularAI/Plugins/Linux_Ubuntu_x86-64/`.
- [ ] **Step 3:** Commit in arml-sdk `Spectacular AI plugin: skeleton tracking build (Windows, Linux)`.

## Part 2: Unity (arml-sdk)

### Task 8: C# wrapper, Vio switches and stall handling

**Files:**
- Create: `ARMLCore/Plugins/SpectacularAI/SDK/Wrappers/DepthAI/SkeletonFrame.cs`, `ARMLCore/Plugins/SpectacularAI/SDK/Wrappers/DepthAI/TrackingSwitches.cs`
- Modify: `.../DepthAI/Configuration.cs` (append `EnableSkeletonTracking`, `SkeletonTrackingModelPath`, same marshalling as the hand fields), `.../DepthAI/Session.cs`, `.../DepthAI/Vio.cs`, `ARMLCore/Scripts/SceneManagement/ApplicationLauncher.cs` (`[DefaultValue(false)] public bool useSkeletonTracking;`), `ARMLCore/Scripts/HandTracking/HandTracker.cs`
- Test: `ARMLCore/Tests/Editor/SkeletonFrameTests.cs`, `ARMLCore/Tests/Editor/TrackingSwitchesTests.cs`

**Interfaces (namespace `SpectacularAI.DepthAI`):**
- Produces:
  - `public enum SkeletonJoint { Nose = 0, LeftEye, RightEye, LeftEar, RightEar, LeftShoulder, RightShoulder, LeftElbow, RightElbow, LeftWrist, RightWrist, LeftHip, RightHip, LeftKnee, RightKnee, LeftAnkle, RightAnkle }` and `public const int SkeletonFrame.JointCount = 17;`
  - `public sealed class SkeletonFrame { long Sequence; double Timestamp; double LatencyMs; bool PersonFound; float TorsoScore; Rect Crop; Vector2[] ImagePositions; float[] Scores; static SkeletonFrame Parse(long sequence, double timestamp, double latencyMs, float[] buffer, int stride); }` (image positions normalised, y down)
  - `Session`: `SkeletonFrame GetSkeletonFrame()`, `bool TryGetSkeletonTrackingStatus(out bool stalled)`, `void SetTracking(bool handsOn, bool skeletonOn)`, `bool TryGetColorCameraInfo(out Vector4 intrinsics, out Vector2Int imageSize)`.
  - `public sealed class TrackingSwitches { TrackingSwitches(bool handsBuiltIn, bool skeletonBuiltIn); bool HandsRequested; bool SkeletonRequested; bool HandsOn => HandsRequested && handsBuiltIn; bool SkeletonOn => ...; bool Set(bool hands, bool skeleton) /* true when the effective state changed */; bool BothOn; void Rebuild(bool handsBuiltIn, bool skeletonBuiltIn) /* keeps the requests */ }`
  - `Vio` inspector: `EnableSkeletonTracking`, `SkeletonTrackingModelFolder = "SkeletonTracking"`, `SkeletonModelFile = "movenet_singlepose_lightning_U8_transpose.blob"`, `HandTrackingOnAtStart = true`, `SkeletonTrackingOnAtStart = true`. Statics: `HandTrackingOn { get; set; }`, `SkeletonTrackingOn { get; set; }` (setter stores the request in a static `TrackingSwitches` and calls `Session.SetTracking` when a session runs; logs once `"[VIO] Hand and skeleton tracking both on: experimental, the camera's networks may stall."` when `BothOn` becomes true), `SkeletonFrame SkeletonOutput`, `bool SkeletonTrackingActive`, `bool SkeletonTrackingStalled`, `string SkeletonTrackingProblem`, `Vector4 ColorIntrinsics`, `Vector2Int ColorImageSize`.
  - `Vio.StartSession`: skeleton enabled by `EnableSkeletonTracking || launcher useSkeletonTracking` when the blob exists in StreamingAssets; `HandTrackingColorFps` applies when either tracker is enabled; at session start (and after a stall restart) applies the current requests (initially the `...OnAtStart` values). The per-frame update that fills `CameraPoses` / `RgbToOutput` (today `UpdateWithHandTracking`, renamed `UpdateWithTracking`) runs when **either** tracker is enabled. A skeleton stall triggers the same restart path as a hand stall (log text names which one).
  - `HandTracker.Update`: when `!Vio.HandTrackingOn`, `LoseHand(Left)` and `LoseHand(Right)` immediately (Review Focus 5).

- [ ] **Step 1: Write the failing tests.**
  - `SkeletonFrameTests.Parse_ReadsCropJointsAndScores`: a 57-float buffer with person 1, torso 0.8, crop (0.1, 0.2, 0.5, 0.9), joint 9 = (0.3, 0.4, 0.7) → `PersonFound`, `TorsoScore == 0.8f`, `Crop == Rect(0.1, 0.2, 0.4, 0.7)`, `ImagePositions[(int)SkeletonJoint.LeftWrist] == (0.3, 0.4)`, `Scores[9] == 0.7f`.
  - `TrackingSwitchesTests`: `NotBuiltIn_RequestIgnored` (skeleton not built in, `Set(false, true)` → `SkeletonOn` false, no exception); `RequestBeforeBuild_AppliesAfterRebuild` (`Rebuild(true, true)` after `Set(false, true)` → `SkeletonOn` true, `HandsOn` false); `Set_ReturnsTrueOnlyOnChange`; `BothOn_WhenBothBuiltInAndRequested` (Review Focus 4).
- [ ] **Step 2:** Run the EditMode tests (Unity Test Runner, or batch: `Unity.exe -batchmode -projectPath arml-unity -runTests -testPlatform EditMode -testResults results.xml`; only when the Editor is closed) → new tests fail to compile.
- [ ] **Step 3: Implement** the interfaces above.
- [ ] **Step 4:** EditMode tests pass (all 34 existing + new).
- [ ] **Step 5:** Editor play check with the OAK (Run In Editor): `EnableHandTracking` only → behaviour as before; both enabled → `Vio.SkeletonOutput` non-null with a person in view; toggling `Vio.HandTrackingOn` in the inspector debug view does not restart the session (no `[VIO] StartSession` log); in the hand tracking example, grab the cube, then switch hands off → the cube is released (not frozen in the air).
- [ ] **Step 6:** Commit `Vio: skeleton tracking option and runtime hand/skeleton switches`.

### Task 9: Movement recognition (pure)

**Files:**
- Create: `ARMLCore/Scripts/SkeletonTracking/SkeletonMovementDetector.cs` (namespace `ARML.SkeletonTracking`)
- Test: `ARMLCore/Tests/Editor/SkeletonMovementDetectorTests.cs`

**Interfaces:**
- Produces:
  - `public enum SkeletonMovement { LeftArmRaised, RightArmRaised, BothArmsRaised, LeftLegRaised, RightLegRaised }`
  - `[Serializable] public class SkeletonMovementSettings { float armRaisedEnter = 0.15f; float armRaisedExit = 0.05f; float legRaisedEnter = 0.25f; float legRaisedExit = 0.12f; int confirmResults = 2; }` (fractions of the torso length)
  - `public sealed class SkeletonMovementDetector { SkeletonMovementDetector(SkeletonMovementSettings settings); IReadOnlyList<SkeletonMovementChange> Update(Vector2[] pixelPositions, bool[] visible); bool IsActive(SkeletonMovement m); int LegLifts { get; } void Reset(); }` with `public readonly struct SkeletonMovementChange { SkeletonMovement Movement; bool Started; }`. Positions in image pixels (y down), so the caller multiplies normalised positions by the image size.
- Rules: up = (shoulder midpoint − hip midpoint) normalised; torso = its length; arm raised when `dot(wrist − shoulder, up) / torso > enter` (ends below `exit`); leg raised when `dot(knee − otherKnee, up) / torso > enter` (ends below `exit`); a rule needs all its joints visible, otherwise its raw state is "not raised" (it can end, never start); start/end each need `confirmResults` results in a row; `BothArmsRaised` starts when both arm movements are active and ends when either ends; `LegLifts` += 1 each time `LeftLegRaised` or `RightLegRaised` starts.

- [ ] **Step 1: Write the failing tests** (build a standing body in pixels: shoulders y=200, hips y=400, knees y=550, wrists y=380 at x ±60):
  - `ArmRaised_StartsAfterConfirmResults` (right wrist at y=150 → no change on result 1, `RightArmRaised` started on result 2).
  - `ArmRaised_HysteresisHoldsBetweenThresholds` (wrist at 0.10 torso above the shoulder after starting → still active).
  - `BothArms_StartAndEnd`.
  - `TiltedBody_ArmStillRecognised` (whole body rotated 90° in the image → `RightArmRaised` starts) — Review Focus 2.
  - `LegsNotVisible_LegMovementsNeverStart_ArmsStillWork` (knees invisible, knee positions set to "raised" values → no leg change; arm raise still starts) — Review Focus 1.
  - `LegLifts_CountsEachRaise` (left, right, left raises → 3).
  - `LegHiddenWhileRaised_Ends` (leg active, knees become invisible for `confirmResults` results → `LeftLegRaised` ended).
- [ ] **Step 2:** Run → compile failure.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Tests pass.
- [ ] **Step 5:** Commit `Skeleton tracking: movement recognition (arms, legs, leg lifts)`.

### Task 10: SkeletonTracker component and shared camera placement

**Files:**
- Create: `ARMLCore/Scripts/Tracking/RgbCameraPlacement.cs` (namespace `ARML.Tracking`), `ARMLCore/Scripts/SkeletonTracking/SkeletonTracker.cs`, `ARMLCore/Scripts/SkeletonTracking/TrackedSkeleton.cs`
- Modify: `ARMLCore/Scripts/HandTracking/HandTracker.cs` (use `RgbCameraPlacement`, no behaviour change)
- Test: `ARMLCore/Tests/Editor/RgbCameraPlacementTests.cs`, `ARMLCore/Tests/Editor/TrackedSkeletonTests.cs`

**Interfaces:**
- Consumes: `Vio.SkeletonOutput`, `Vio.ColorIntrinsics`, `Vio.ColorImageSize`, `Vio.SkeletonTrackingOn/Active/Stalled` (Task 8); `SkeletonMovementDetector` (Task 9); `OneEuroVector3` (make it `public` or move it to `ARML.Tracking`).
- Produces:
  - `public static class RgbCameraPlacement { static Vector3 ImageToCameraDirection(Vector2 normalized, Vector4 intrinsics, Vector2Int imageSize); /* camera frame x right, y down, z forward, unit length */ static Matrix4x4 FrameToNow(double captureTime, bool poseTracking); static Vector3 CameraPointToWorld(Transform cameraObject, Quaternion inverseRotationOffset, Matrix4x4 rgbToOutput, Matrix4x4 frameToNow, Vector3 cameraPoint); }` — the chain currently inline in `HandTracker.ProcessFrame`.
  - `public sealed class TrackedSkeleton { bool Tracked; Vector2[] ImagePositions; float[] Confidence; bool[] Visible; Vector3[] Joints /* world, at projectionDistance along the ray */; Ray[] Rays; double CaptureTime; float LastUpdateTime; Vector3 GetJoint(SkeletonJoint j); Ray GetRay(SkeletonJoint j); bool IsVisible(SkeletonJoint j); }`
  - `public class SkeletonTracker : MonoBehaviour { static SkeletonTracker Instance; PoseProvider poseProvider; Transform cameraTransform; float projectionDistance = 2f; float minJointConfidence = 0.3f; float lostTimeout = 0.5f; bool smooth = true; float smoothMinCutoff = 1.5f; float smoothBeta = 1.0f; SkeletonMovementSettings movements; TrackedSkeleton Person; int LegLifts; bool IsMoving(SkeletonMovement m); bool Active; bool Stalled; double LatencyMs; float ResultsPerSecond; event Action<SkeletonTracker> Updated; event Action<SkeletonMovement> MovementStarted; event Action<SkeletonMovement> MovementEnded; }`
- Behaviour: per new `SkeletonOutput` with `PersonFound`: joints with confidence ≥ `minJointConfidence` are visible; smoothing (One Euro) on the normalised image position; ray origin = `CameraPointToWorld(0)`, direction through `ImageToCameraDirection` placed with the same chain; `Joints[i] = origin + dir * projectionDistance`; invisible joints keep their last position. Movement detector fed with pixel positions. Not tracked after `lostTimeout` without a person, or immediately when `!Vio.SkeletonTrackingOn` (then the detector is `Reset()` and active movements end with `MovementEnded`).

- [ ] **Step 1: Write the failing tests:**
  - `ImageToCameraDirection_CenterIsForward` (principal point → (0,0,1)); `..._RightEdge` (x = width → direction x/z = (width − cx)/fx).
  - `CameraPointToWorld_IdentityChain` (identity matrices, camera object at (1,2,3) → point (0,0,1) maps to (1,2,4)).
  - `TrackedSkeleton_GetJointUsesEnumIndex`.
- [ ] **Step 2:** Run → compile failure.
- [ ] **Step 3:** Implement `RgbCameraPlacement`, refactor `HandTracker` to use it, implement `TrackedSkeleton` and `SkeletonTracker`.
- [ ] **Step 4:** All EditMode tests pass, including the 34 hand/grab tests (the refactor must not change them).
- [ ] **Step 5:** Commit `Skeleton tracking: SkeletonTracker component, shared RGB camera placement`.

### Task 11: TrackingSection component

**Files:**
- Create: `ARMLCore/Scripts/Tracking/TrackingSection.cs` (namespace `ARML.Tracking`)
- Test: `ARMLCore/Tests/Editor/TrackingSectionTests.cs`

**Interfaces:**
- Produces: `public enum TrackingMode { None, Hands, Skeleton, Both }`; `public class TrackingSection : MonoBehaviour { public TrackingMode mode = TrackingMode.Skeleton; public static (bool hands, bool skeleton) ToSwitches(TrackingMode mode); }` — `OnEnable` sets `Vio.HandTrackingOn` and `Vio.SkeletonTrackingOn`; `OnDisable` does nothing.

- [ ] **Step 1:** Test `ToSwitches` for all four modes.
- [ ] **Step 2:** Run → fail. **Step 3:** Implement. **Step 4:** Pass.
- [ ] **Step 5:** Commit `Tracking: TrackingSection switches hands/skeleton per section`.

### Task 12: Visuals, overlay, example scene, models, docs

**Files:**
- Create: `ARMLCore/Scripts/SkeletonTracking/SkeletonVisualizer.cs` (dots + bones at `Person.Joints`, hidden joints not drawn; dot style like `HandSkeletonVisualizer`'s Dots mode)
- Modify: `ARMLCore/Scripts/HandTracking/HandTrackingDebugOverlay.cs` (skeleton line: rate, latency, stalled, active movements, leg lifts; 2D bones over the F2 camera image from `SkeletonOutput.ImagePositions`)
- Create: `ARMLCore/Scripts/Editor/SkeletonTrackingExampleBuilder.cs` (menu `ARML/Examples/Create Skeleton Tracking Example` + static method for `-executeMethod`): copies `Examples/HandTracking/Scenes/HandTrackingExample.unity` to `Examples/SkeletonTracking/Scenes/SkeletonTrackingExample.unity`, sets `Vio.EnableSkeletonTracking = true`, `HandTrackingOnAtStart = false`, adds `SkeletonTracker` (same `poseProvider` as the `HandTracker`), `SkeletonVisualizer`, a small sphere that follows `RightWrist` (`SkeletonFollower` helper inside the example folder), and a key switcher (F5 hands, F6 skeleton, F7 both, F8 none → `Vio.HandTrackingOn/SkeletonTrackingOn`).
- Add: `arml-unity/Assets/StreamingAssets/SkeletonTracking/movenet_singlepose_lightning_U8_transpose.blob` (from `/media/fubilab/nvmedrive/posebench/models/` or github geaxgx/depthai_movenet), `LICENSE-movenet-Apache-2.0.txt`, `LICENSE-depthai_movenet-MIT.txt`, `NOTICE.txt`; `arml-unity/.gitignore`: `!/[Aa]ssets/[Ss]treamingAssets/SkeletonTracking/movenet_singlepose_lightning_U8_transpose.blob`
- Create: `ARMLCore/Scripts/SkeletonTracking/README.md` (use in a scene, switching sections, movements and thresholds, limits: one person, whole body ≥ ~2 m, both-at-once experimental); link it from `ARMLCore/Scripts/HandTracking/README.md`.

- [ ] **Step 1:** Run the builder (menu, or `Unity.exe -batchmode -quit -projectPath arml-unity -executeMethod ARMLCore.Editor.SkeletonTrackingExampleBuilder.Build` with the Editor closed) → scene file exists and opens without missing scripts.
- [ ] **Step 2:** Editor play with the OAK and a person: bones over the camera image (F2) line up; the sphere follows the right wrist; F5/F6/F8 switch without a VIO restart log; raising an arm shows the movement in the overlay.
- [ ] **Step 3:** `git status` shows the blob tracked (gitignore exception works), licence files present.
- [ ] **Step 4:** Commit `Skeleton tracking: visualizer, overlay, example scene, model and docs`.

### Task 13: ARML acceptance

- [ ] **Step 1:** Ask the user to build the example scene player for Linux (or build in batch mode if the Editor is closed) and copy it to `/media/fubilab/nvmedrive/unitybuilds/`.
- [ ] **Step 2:** With the user: person at 2–4 m, projector on with the scene running; switch F6 → F5 → F6 several times → `Player.log` has no VIO restart and no `StartSession` after the first; skeleton follows, hands work in the hands section.
- [ ] **Step 3:** Movement thresholds: the user does each movement 5 times; read the overlay/`SAI_SKELETON_LOG`; adjust the `SkeletonMovementSettings` defaults if a movement is missed or fires falsely; note the values and the test in the SkeletonTracking README.
- [ ] **Step 4:** Commit any default changes `Skeleton tracking: movement thresholds from the ARML test`.

---

## Self-review notes

- Spec coverage: naming (Global Constraints), model + licences (Tasks 6, 12), pipeline/exports (Tasks 4–5), frames read once (Task 3), switching without VIO restart (Tasks 4, 8, 11, 13), stall handling (Tasks 5, 8), `SkeletonTracker` placement/smoothing/events (Task 10), movements incl. leg lift count and body-relative up (Task 9), visuals/overlay/example (Task 12), testing incl. OpenVINO check and ARML stress/projection (Tasks 6, 13), builds (Task 7).
- Left open by the spec and decided here: frame fan-out = `FrameDispatcher` thread; colour intrinsics = new `get_color_info` export; overlay extended rather than twinned.

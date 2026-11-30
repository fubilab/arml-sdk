# Hand Gesture Grab Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Grab, move and release objects by holding a configurable hand gesture (Pinch by default), robust to short tracking loss, left/right label flips and wrong hand depth.

**Architecture:** Pure C# logic (anchor math, grab point choice, grab session, pre-grab arming) in small classes with EditMode tests; a thin `HandGrabber` MonoBehaviour adapts `HandTracker` hands to that logic, picks objects with a sphere cast from the RGB camera through the hand's grab point, and drives a new `HandGrabbable : Grabbable`. An editor menu adds a test cube to the hand tracking example scene.

**Tech Stack:** Unity 6000.3.8f1, C#, Unity Test Framework 1.6.0 (NUnit, EditMode), existing `ARML.HandTracking.HandTracker` and `ARML.Interaction.Grabbable`.

**Spec:** `docs/superpowers/specs/2026-11-30-hand-gesture-grab-design.md`

## Global Constraints

- Branch `feature/hand-tracking`, repo `C:\FuBIntLab\repos\arml-sdk`, Unity project `arml-unity`.
- Defaults: `grabGestures = [Pinch]`, `holdOnLossSeconds = 1.0`, `releaseConfirmResults = 2`, pick radius 0.03 m.
- Grab point: Pinch -> `PinchPoint` (mean of ThumbTip and IndexTip); every other gesture -> `PalmCenter` (mean of Wrist, IndexMcp, MiddleMcp, RingMcp, PinkyMcp); per-gesture inspector override.
- Ray origin is the RGB camera's current world position, never the projector/Unity camera.
- Object keeps its distance along the ray from grab time (no depth movement).
- Only a grab gesture that starts on the object grabs it; one grab at a time per `HandGrabber`.
- No changes to native code or to `HandTracker`'s pinch thresholds; keep per-frame host work small (N5105).
- Runtime code goes in the `ARMLCore` assembly, namespace `ARML.Interaction`, folder `Assets/ARML/ARMLCore/Scripts/Interaction/Grabbing/Hands/`.

## Running the tests

Close the Unity Editor first (batch mode needs the project lock), or use Window > General > Test Runner > EditMode in the open Editor.

```bash
"/c/Program Files/Unity/Hub/Editor/6000.3.8f1/Editor/Unity.exe" -batchmode -nographics \
  -projectPath C:/FuBIntLab/repos/arml-sdk/arml-unity -runTests -testPlatform EditMode \
  -testFilter "ARML.Tests.Interaction" -testResults "$SCRATCH/editmode.xml" -logFile -
```
Pass = exit code 0 and `result="Passed"` on the root `test-run` element of the XML. `$SCRATCH` is the session scratchpad.

## Review Focus

1. **Gesture flickers mid-hold** (Pinch -> None for one result): the grab point must not jump from pinch point to palm center, so the object must not jump. The session keeps the gesture it started with (`HandGrabSession.GrabGesture`) and the grabber always aims with that gesture's point. Test in Task 3.
2. **The other hand shows the grab gesture far away while the grabbing hand is lost:** it must not take over the object; the object is released when the hold time runs out. Test in Task 3.
3. **Hand returns right at the hold limit:** back at 0.99 s resumes, at 1.01 s the object was already released. Test in Task 3.
4. **Degenerate ray** (grab point equal to the ray origin, e.g. untracked joints at zero): `GrabAnchor` must not return NaN; it returns the last valid target. Test in Task 1.
5. **Object already held by `CameraGrabber` or LOCKED/GRABBED:** the hand must not grab it. Manual check in Task 6.

---

### Task 1: Test assembly and `GrabAnchor` (depth-independent target math)

**Files:**
- Create: `Assets/ARML/ARMLCore/Tests/Editor/ARMLCore.Tests.Editor.asmdef`
- Create: `Assets/ARML/ARMLCore/Scripts/Interaction/Grabbing/Hands/GrabAnchor.cs`
- Test: `Assets/ARML/ARMLCore/Tests/Editor/GrabAnchorTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace ARML.Interaction {
    public readonly struct GrabAnchor {
      public readonly float Distance;      // object distance along the ray at grab time
      public readonly Vector3 LocalOffset; // object offset from the ray point, in camera space
      public static GrabAnchor Create(Vector3 rayOrigin, Quaternion cameraRotation, Vector3 grabPoint, Vector3 objectPosition);
      // returns false (target untouched) when grabPoint is within 1e-4 m of rayOrigin
      public bool TryGetTarget(Vector3 rayOrigin, Quaternion cameraRotation, Vector3 grabPoint, out Vector3 target);
    }
  }
  ```

- [ ] **Step 1: Create the test asmdef**

  Name `ARMLCore.Tests.Editor`, references `ARMLCore`, `UnityEngine.TestRunner`, `UnityEditor.TestRunner`; `includePlatforms: ["Editor"]`; `overrideReferences: true`, `precompiledReferences: ["nunit.framework.dll"]`; `defineConstraints: ["UNITY_INCLUDE_TESTS"]`. Test namespace `ARML.Tests.Interaction`.

- [ ] **Step 2: Write the failing tests** (`GrabAnchorTests`)

  ```csharp
  Vector3 o = new Vector3(0, 1, 0); Quaternion r = Quaternion.identity;
  Vector3 hand = new Vector3(0.1f, 1f, 0.5f); Vector3 obj = new Vector3(0.25f, 1.05f, 1.2f);
  var a = GrabAnchor.Create(o, r, hand, obj);

  [Test] SameInputs_ReturnObjectPosition:    TryGetTarget(o, r, hand) -> true, target ≈ obj (1e-4)
  [Test] HandDepthError_DoesNotMoveTarget:   TryGetTarget(o, r, o + (hand - o) * 1.5f) ≈ obj   // same ray, wrong depth
  [Test] HandMovesAcross_KeepsDistanceFromOrigin:
         object on the ray (obj = o + (hand-o).normalized * 1.2f); new hand rotated 20° about Y around o
         -> target ≈ o + newDir * 1.2f
  [Test] OffsetRotatesWithCamera:            Create with r, then TryGetTarget with r2 = Euler(0,30,0) and the hand
         rotated by r2 around o -> target ≈ o + r2 * (obj - o)
  [Test] DegenerateRay_ReturnsFalse:         TryGetTarget(o, r, o) -> false, no NaN
  ```

- [ ] **Step 3: Run tests, expect compile failure** (GrabAnchor missing).

- [ ] **Step 4: Implement `GrabAnchor`**

  `u = (grabPoint - rayOrigin).normalized`; `Distance = Dot(objectPosition - rayOrigin, u)`; `LocalOffset = Inverse(cameraRotation) * (objectPosition - (rayOrigin + u * Distance))`. Target = `rayOrigin + u' * Distance + cameraRotation' * LocalOffset`.

- [ ] **Step 5: Run tests, expect PASS.**

- [ ] **Step 6: Commit** — `git add Assets/ARML/ARMLCore/Tests Assets/ARML/ARMLCore/Scripts/Interaction/Grabbing/Hands` (include `.meta` files Unity generated) — message `Hand grab: GrabAnchor target math + EditMode test assembly`.

---

### Task 2: Grab point per gesture

**Files:**
- Create: `Assets/ARML/ARMLCore/Scripts/Interaction/Grabbing/Hands/GrabPoints.cs`
- Modify: `Assets/ARML/ARMLCore/Scripts/HandTracking/HandTracker.cs:63-88` (`PalmCenter`, `PinchPoint` delegate to `GrabPoints`)
- Test: `Assets/ARML/ARMLCore/Tests/Editor/GrabPointsTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace ARML.Interaction {
    public enum GrabPointSource { Default, PinchPoint, PalmCenter, IndexTip, IndexMiddleTips }
    [Serializable] public struct GrabPointOverride { public HandGesture gesture; public GrabPointSource source; }
    public static class GrabPoints {
      public static Vector3 PinchPoint(IReadOnlyList<Vector3> joints);
      public static Vector3 PalmCenter(IReadOnlyList<Vector3> joints);
      // Default: Pinch -> PinchPoint, any other gesture -> PalmCenter; the first matching override wins
      public static Vector3 Resolve(IReadOnlyList<Vector3> joints, HandGesture gesture, IReadOnlyList<GrabPointOverride> overrides);
    }
  }
  ```

- [ ] **Step 1: Write the failing tests** — joints array of 21 with `joints[i] = new Vector3(i, 0, 0)`:

  ```csharp
  Resolve(j, Pinch, none) == (j[4] + j[8]) / 2            // ThumbTip, IndexTip -> (6,0,0)
  Resolve(j, Fist, none)  == (j[0]+j[5]+j[9]+j[13]+j[17]) / 5   // (8.8,0,0)
  Resolve(j, Peace, none) == palm center
  Resolve(j, Peace, [{Peace, IndexMiddleTips}]) == (j[8] + j[12]) / 2
  Resolve(j, Pinch, [{Peace, IndexTip}]) == pinch point  // override for another gesture ignored
  ```

- [ ] **Step 2: Run, expect compile failure.**
- [ ] **Step 3: Implement `GrabPoints`; make `TrackedHandPose.PalmCenter`/`PinchPoint` return `GrabPoints.PalmCenter(Joints)` / `GrabPoints.PinchPoint(Joints)`.** (`HandTracker` lives in `ARML.HandTracking`, same assembly.)
- [ ] **Step 4: Run all EditMode tests, expect PASS.**
- [ ] **Step 5: Commit** — `Hand grab: grab point per gesture`.

---

### Task 3: `HandGrabSession` (follow by position, hold on loss, release confirmation)

**Files:**
- Create: `Assets/ARML/ARMLCore/Scripts/Interaction/Grabbing/Hands/HandGrabSession.cs`
- Test: `Assets/ARML/ARMLCore/Tests/Editor/HandGrabSessionTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace ARML.Interaction {
    public struct HandObservation {
      public bool Tracked; public bool NewResult;   // NewResult: a new tracking result arrived for this hand this frame
      public HandGesture Gesture;                   // stable gesture
      public Vector3 RayDirection;                  // normalized, RGB camera -> grab point of the session's gesture
    }
    [Serializable] public class HandGrabSettings {
      public List<HandGesture> grabGestures = new List<HandGesture> { HandGesture.Pinch };
      public float holdOnLossSeconds = 1f;
      public float matchAngle = 25f;      // max angle to the last ray to keep following a hand
      public float reacquireAngle = 40f;  // max angle after a loss
      public int releaseConfirmResults = 2;
      public bool IsGrabGesture(HandGesture g);
    }
    public enum GrabSessionState { Idle, Holding, WaitingForHand }
    public enum GrabStep { None, Follow, Wait, Release }
    public sealed class HandGrabSession {
      public HandGrabSession(HandGrabSettings settings);
      public GrabSessionState State { get; }
      public HandGesture GrabGesture { get; }   // gesture the grab started with, fixed until Release
      public int HandIndex { get; }             // index into the last Step's list, -1 while waiting/idle
      public Vector3 LastRayDirection { get; }
      public void Begin(Vector3 rayDirection, HandGesture gesture, float time);
      public GrabStep Step(IReadOnlyList<HandObservation> hands, float time);  // returns None when Idle
      public void Cancel();                     // back to Idle without a Release step
    }
  }
  ```
  Matching ignores list position and labels: the closest tracked hand by angle to `LastRayDirection` within the current limit.
  Holding: matched + grab gesture -> Follow (reset release count); matched without it -> count only on `NewResult`, Release at `releaseConfirmResults`, otherwise Follow; no match -> WaitingForHand, Wait.
  WaitingForHand: `time - lossStart >= holdOnLossSeconds` -> Release; matched + grab gesture -> Holding, Follow; matched without it -> same counting -> Release, else Wait; no match -> Wait.

- [ ] **Step 1: Write the failing tests** (helper `Obs(dir, gesture, newResult=true, tracked=true)`, `fwd = Vector3.forward`, settings default):

  ```csharp
  LabelFlip_KeepsFollowing:   Begin(fwd,Pinch,0); Step([Obs(fwd,Pinch), untracked],0.1)==Follow, HandIndex==0;
                              Step([untracked, Obs(fwd,Pinch)],0.2)==Follow, HandIndex==1
  PicksClosestHand:           Step([Obs(rot 20°,Pinch), Obs(rot 5°,Pinch)]) -> HandIndex==1
  ShortLoss_ThenReturn:       Step([untracked,untracked],0.1)==Wait, State==WaitingForHand;
                              Step([Obs(rot 30°,Pinch)],0.6)==Follow, State==Holding   // within reacquireAngle
  HoldLimit_Boundary:         loss at 0.1; return at 1.09 -> Follow; (fresh session) return at 1.11 -> Release
  ReturnsOpen_ReleasesAfterConfirm: after loss: Step([Obs(fwd,Five)])==Wait; next Step([Obs(fwd,Five)])==Release
  SingleOpenResult_DoesNotRelease:  Holding: Step([Obs(fwd,None)])==Follow; Step([Obs(fwd,Pinch)])==Follow; Step([Obs(fwd,None)])==Follow
  OpenWithoutNewResult_NotCounted:  Step([Obs(fwd,None,newResult:false)]) x5 -> never Release
  OtherHandFarAway_DoesNotSteal:    loss at 0.1; Step([Obs(rot 90°,Pinch)],0.5)==Wait; Step(...,1.2)==Release
  GrabGesture_FixedDuringFlicker:   Begin(fwd,Pinch,0); Step([Obs(fwd,None)]); GrabGesture==Pinch
  CustomGesture_Fist:               settings.grabGestures=[Fist]; Begin(fwd,Fist,0); Step([Obs(fwd,Fist)])==Follow; Pinch counts as open
  ```

- [ ] **Step 2: Run, expect compile failure.**
- [ ] **Step 3: Implement `HandGrabSettings` and `HandGrabSession` as specified above.**
- [ ] **Step 4: Run all EditMode tests, expect PASS.**
- [ ] **Step 5: Commit** — `Hand grab: grab session with hold on loss and label-independent hand matching`.

---

### Task 4: `GrabArming` (gesture must start on the object)

**Files:**
- Create: `Assets/ARML/ARMLCore/Scripts/Interaction/Grabbing/Hands/GrabArming.cs`
- Test: `Assets/ARML/ARMLCore/Tests/Editor/GrabArmingTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace ARML.Interaction {
    // One per hand label, used only while no grab is active.
    public sealed class GrabArming<T> where T : class {
      // rawIsGrab: RawGesture is a grab gesture; stableIsGrab: Gesture is a grab gesture; hovered: object under the
      // hand's ray this frame (or null). Returns the object to grab exactly once, on the frame the stable gesture
      // turns into a grab gesture; null otherwise.
      public T Update(bool tracked, bool rawIsGrab, bool stableIsGrab, T hovered);
      public void Reset();
    }
  }
  ```
  Rule: while the hand is open, remember `hovered` as `lastOpenHover`. On the first frame `rawIsGrab` is true, arm `lastOpenHover ?? hovered`. On the rising edge of `stableIsGrab`, return the armed object (may be null) and mark consumed; nothing more until the hand is open again (`!rawIsGrab && !stableIsGrab`). Untracked -> Reset.

- [ ] **Step 1: Write the failing tests** (T = string):

  ```csharp
  OnsetOverCube_HandDriftsOff_StillGrabs: U(t,false,false,"cube"); U(t,true,false,null); U(t,true,false,null);
                                          U(t,true,true,null) == "cube"
  ReturnsOnlyOnce:                        next U(t,true,true,"cube") == null
  ClosedHandSweptOntoCube_NoGrab:         U(t,false,false,null); U(t,true,false,null); U(t,true,true,null) == null;
                                          U(t,true,true,"cube") == null   // already closed when it reached the cube
  OpenAgain_Rearms:                       after a grab, U(t,false,false,"cube"); U(t,true,false,"cube"); U(t,true,true,"cube") == "cube"
  LostHand_Resets:                        arm on "cube", U(false,...), then U(t,true,true,null) == null
  ```

- [ ] **Step 2: Run, expect compile failure.**
- [ ] **Step 3: Implement `GrabArming<T>`.**
- [ ] **Step 4: Run all EditMode tests, expect PASS.**
- [ ] **Step 5: Commit** — `Hand grab: grab arming (gesture must start on the object)`.

---

### Task 5: RGB camera position from `HandTracker`

**Files:**
- Modify: `Assets/ARML/ARMLCore/Scripts/HandTracking/HandTracker.cs` (`ProcessFrame` around lines 322-329)

**Interfaces:**
- Produces: `public bool TryGetRgbCameraPosition(out Vector3 position)` on `HandTracker` — current world position of the RGB camera: `cam.TransformPoint(inverseOffset * rgbToOutput.MultiplyPoint3x4(Vector3.zero))`, computed on demand from the current camera transform (the camera moves between results). False when there is no camera object.

- [ ] **Step 1: Extract the `inverseOffset` and `rgbToOutput` computation in `ProcessFrame` into private helpers used by both `ProcessFrame` and `TryGetRgbCameraPosition`.** No behaviour change for joints.
- [ ] **Step 2: Compile** (run the EditMode tests; a compile error fails the run). Expected: PASS.
- [ ] **Step 3: Commit** — `HandTracker: expose RGB camera position`.

---

### Task 6: `HandGrabbable`, `HandGrabber`, state colors

**Files:**
- Create: `Assets/ARML/ARMLCore/Scripts/Interaction/Grabbing/Hands/HandGrabbable.cs`
- Create: `Assets/ARML/ARMLCore/Scripts/Interaction/Grabbing/Hands/HandGrabber.cs`
- Create: `Assets/ARML/ARMLCore/Scripts/Interaction/Grabbing/Hands/HandGrabStateColor.cs`

**Interfaces:**
- Consumes: Tasks 1-5 (`GrabAnchor`, `GrabPoints.Resolve`, `HandGrabSession`, `HandGrabSettings`, `GrabArming<T>`, `HandTracker.TryGetRgbCameraPosition`, `HandTracker.Instance/Left/Right`, `TrackedHandPose.Gesture/RawGesture/Tracked/LastUpdateTime/Joints`).
- Produces:
  ```csharp
  public enum HandGrabVisual { Idle, Hovered, Grabbed, WaitingForHand }
  public class HandGrabbable : Grabbable {
    public HandGrabVisual HandVisual { get; }
    public event Action<HandGrabVisual> HandVisualChanged;
    public void SetHandVisual(HandGrabVisual visual);
    public void SetHandTarget(Vector3 worldTarget);
    public bool CanHandGrab { get; }        // state is FREE or PLACED
    // Grab(): rb.isKinematic = true, then base.Grab(). UpdateGrabbedPosition(): rb.MovePosition(Lerp(rb.position, target, Time.fixedDeltaTime * lerpScale)).
  }
  public class HandGrabber : MonoBehaviour {
    public HandTracker tracker;                         // defaults to HandTracker.Instance
    public HandGrabSettings settings;
    public List<GrabPointOverride> grabPointOverrides;
    public float pickRadius = 0.03f;
    public float maxPickDistance = 5f;
    public LayerMask grabbableLayers;                   // default: "Grabbable"
    public HandGrabbable Held { get; }
    public GrabSessionState State { get; }
  }
  public class HandGrabStateColor : MonoBehaviour {     // on the HandGrabbable; sets Renderer.material.color
    public Color idle = Color.white, hovered = Color.yellow, grabbed = Color.green, waitingForHand = new Color(1f, 0.5f, 0f);
  }
  ```

- [ ] **Step 1: Implement `HandGrabbable`.** On release it stays kinematic where it is (the test cube floats).
- [ ] **Step 2: Implement `HandGrabber.Update`:**
  - Per hand (Left, Right): `NewResult = LastUpdateTime != stored value`.
  - Idle: per hand, ray origin = RGB camera position, grab point = `GrabPoints.Resolve(joints, gesture-for-aiming, overrides)` where gesture-for-aiming is the raw gesture if it is a grab gesture, otherwise the first entry of `grabGestures`. `Physics.SphereCast(origin, pickRadius, dir, out hit, maxPickDistance, grabbableLayers)` -> `hit.collider.GetComponentInParent<HandGrabbable>()`, only if `CanHandGrab`. Feed `GrabArming` per label; when it returns an object: `anchor = GrabAnchor.Create(origin, camera.rotation, grabPoint, obj.position)`, `session.Begin(dir, pose.Gesture, Time.unscaledTime)`, `obj.Grab()`. Update hover visuals (Hovered/Idle) on hovered objects.
  - Active: build `HandObservation`s aiming with `session.GrabGesture`'s point (Review Focus 1); `Step`. Follow -> `anchor.TryGetTarget(...)` with the matched hand -> `SetHandTarget`, visual Grabbed; Wait -> visual WaitingForHand (target unchanged); Release -> `Held.Release()`, visual Idle, reset both armings.
  - Use `Time.unscaledTime` (HandTracker's clock).
- [ ] **Step 3: `HandGrabber.FixedUpdate` calls `Held.UpdateGrabbedPosition()`; `OnDisable` releases `Held` and cancels the session.**
- [ ] **Step 4: Implement `HandGrabStateColor`** (subscribe to `HandVisualChanged` in `OnEnable`).
- [ ] **Step 5: Compile + run all EditMode tests.** Expected: PASS.
- [ ] **Step 6: Commit** — `Hand grab: HandGrabbable, HandGrabber, state colors`.

---

### Task 7: Test cube in the example scene, live check

**Files:**
- Create: `Assets/ARML/ARMLCore/Scripts/Editor/HandGrabExampleSetup.cs`
- Modify: `Assets/ARML/Examples/HandTracking/Scenes/HandTrackingExample.unity` (via the menu, saved in the Editor)

**Interfaces:**
- Consumes: Task 6 components.
- Produces: menu item `ARML/Hand Tracking/Add Grab Test Cube` (`HandGrabExampleSetup.AddGrabTestCube()`), idempotent (reuses an existing `HandGrabTestCube` and `HandGrabber`).

- [ ] **Step 1: Implement the menu.** Creates `HandGrabTestCube`: primitive cube 0.1 m, 0.6 m in front of the HandTracker's camera object, layer `Grabbable`, `BoxCollider`, `Rigidbody` (kinematic, no gravity), `HandGrabbable` with its serialized `model` field set to the cube itself (via `SerializedObject.FindProperty("model")`), `HandGrabStateColor`. Adds `HandGrabber` to the HandTracker's GameObject if missing. Marks the scene dirty.
- [ ] **Step 2: In the Editor: open the example scene, run the menu, save the scene.** Expected: cube visible in front of the camera, no console errors on entering Play mode without a camera connected.
- [ ] **Step 3: Live check with the OAK-D in the Editor** (user): pinch over the cube -> green, follows the hand; move the hand toward/away from the camera while pinching -> cube does not move in depth; hide the hand < 1 s and show it pinching elsewhere -> orange, then jumps to the hand; hide > 1 s -> released; open the hand -> released after ~2 results; set `grabGestures = [Fist]` -> same with a fist; with the cube held, grab it with a `CameraGrabber` scene (or set it LOCKED) -> the hand does not grab a non-FREE/PLACED cube (Review Focus 5).
- [ ] **Step 4: Commit** — `Hand grab: example scene test cube`.
- [ ] **Step 5 (later, user): Linux player build and ARML test** with `HandTrackingExample.BuildPlayer`.

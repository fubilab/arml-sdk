using System;
using System.Globalization;
using System.IO;
using System.Text;
using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.HandTracking
{
    /// <summary>How the camera image is fitted to the view</summary>
    public enum CameraViewFit
    {
        /// <summary>Covers the whole view, the image is cropped when the aspect ratios differ</summary>
        Fill,
        /// <summary>Shows the whole image, with empty bars when the aspect ratios differ</summary>
        Fit,
        /// <summary>Fills the whole view, the image is distorted when the aspect ratios differ</summary>
        Stretch
    }

    /// <summary>Solid color behind the 3D scene, to test the hand tracking under projected light and shadows</summary>
    public enum ProjectionBackground
    {
        /// <summary>The background of the scene camera</summary>
        SceneDefault,
        Black,
        Gray,
        White,
        Red,
        Green,
        Blue
    }

    /// <summary>
    /// On screen diagnostics of the VIO and the hand tracking, and the image of the OAK color camera as the
    /// background of the whole view, behind the 3D scene. F1 toggles the text, F2 the camera image, F3 the hand
    /// visual (see <see cref="HandSkeletonVisualizer"/>), F4 the background color, Esc closes the application.
    /// </summary>
    public class HandTrackingDebugOverlay : MonoBehaviour
    {
        public HandTracker tracker;
        public KeyCode toggleKey = KeyCode.F1;
        public bool visible = true;

        [Tooltip("Closes the application (stops Play mode in the Editor). None disables it.")]
        public KeyCode quitKey = KeyCode.Escape;

        [Header("Camera view")]
        [Tooltip("Show the image of the OAK color camera as the background of the whole view, behind the 3D scene. F2 toggles it.")]
        public bool showCameraView = true;

        public KeyCode cameraViewToggleKey = KeyCode.F2;

        [Tooltip("Fill covers the whole view (crops the image when the aspect ratios differ), Fit shows the whole image, " +
            "Stretch distorts the image to the view.")]
        public CameraViewFit cameraViewFit = CameraViewFit.Fill;

        [Tooltip("The camera that renders the scene. Defaults to the camera of the HandTracker's camera object, or the main camera.")]
        public Camera viewCamera;

        [Header("Projection test")]
        [Tooltip("Solid color behind the 3D scene (the camera image must be off), to test the hand tracking under projected " +
            "light and with the shadow of the hand. F4 cycles through the colors.")]
        public ProjectionBackground background = ProjectionBackground.SceneDefault;

        public KeyCode backgroundKey = KeyCode.F4;

        [Tooltip("The background follows the running trackers (Vio.HandTrackingOn): handsBackground while hand tracking " +
            "runs (the shadow of the hand on a light projection makes hands hard to track), skeletonBackground " +
            "otherwise. F4 switches back to the fixed background above.")]
        public bool backgroundFollowsTrackers = false;

        public ProjectionBackground handsBackground = ProjectionBackground.Black;
        public ProjectionBackground skeletonBackground = ProjectionBackground.White;

        /// <summary>The background for the running trackers: the hands' one when hand tracking runs (also with both)</summary>
        public static ProjectionBackground SectionBackground(bool handsOn, bool skeletonOn,
            ProjectionBackground hands, ProjectionBackground skeleton)
        {
            return handsOn ? hands : skeleton;
        }

        [Tooltip("Switches the HandTracker's PoseProvider on and off (off: fixed camera at its start pose, the VIO is " +
            "not used to place the hands). None disables the key.")]
        public KeyCode poseTrackingKey = KeyCode.F6;

        [Header("Gestures")]
        [Tooltip("Show the recognized gesture of each hand: a large readout at the bottom of the screen and a label at each hand.")]
        public bool showGestures = true;

        [Tooltip("The label above each hand. Switch it off when projecting onto the hands: it lights the hand.")]
        public bool showHandLabels = true;

        // same colors as HandSkeletonVisualizer
        private static readonly Color LeftColor = new Color(1f, 0.65f, 0f);
        private static readonly Color RightColor = new Color(0.1f, 0.9f, 0.3f);
        private GUIStyle _captionStyle;
        private GUIStyle _gestureStyle;
        private GUIStyle _handLabelStyle;

        [Tooltip("Optional: write a CSV log of the tracked hands (wrist and palm in world coordinates, camera pose)")]
        public string csvPath;

        private StreamWriter _csv;
        private string _vioStatus = "-";

        private readonly StringBuilder _text = new StringBuilder();
        private GUIStyle _style;
        private float _lastLog;

        private Texture2D _cameraTexture;
        private byte[] _cameraPixels;
        private long _cameraSequence = -1;
        private string _cameraProblem = "";
        private GameObject _backgroundQuad;
        private Material _backgroundMaterial;
        private bool _oakFovKnown;
        private float _oakFovHorizontal;
        private float _oakFovVertical;

        private HandSkeletonVisualizer _visualizer;
        private ARML.SkeletonTracking.SkeletonTracker _skeleton;
        private ARML.Interaction.HandGrabber _grabber;
        // part of the screen covered by the camera image (Fill crops it: > 1), for drawing the 2D skeleton over it
        private Vector2 _imageScreenFraction = Vector2.one;
        private ProjectionBackground _appliedBackground = (ProjectionBackground)(-1);
        private bool _backgroundSaved;
        private CameraClearFlags _savedClearFlags;
        private Color _savedBackgroundColor;

        private void Start()
        {
            _visualizer = FindFirstObjectByType<HandSkeletonVisualizer>();
            _skeleton = FindFirstObjectByType<ARML.SkeletonTracking.SkeletonTracker>();
            _grabber = FindFirstObjectByType<ARML.Interaction.HandGrabber>();
            if (tracker == null) tracker = FindFirstObjectByType<HandTracker>();
            if (tracker != null && !string.IsNullOrEmpty(csvPath))
            {
                _csv = new StreamWriter(csvPath, false);
                _csv.WriteLine("unity_time,capture_time,hand,conf,gesture,stereo_calibrated,wrist_x,wrist_y,wrist_z," +
                    "palm_x,palm_y,palm_z,cam_x,cam_y,cam_z,cam_qx,cam_qy,cam_qz,cam_qw,latency_ms,stereo_depth,hand_scale,raw_gesture");
                tracker.Updated += LogHands;
            }
        }

        private void OnDestroy()
        {
            if (_backgroundQuad != null) Destroy(_backgroundQuad);
            if (_backgroundMaterial != null) Destroy(_backgroundMaterial);
            if (_cameraTexture != null) Destroy(_cameraTexture);
            if (tracker != null) tracker.Updated -= LogHands;
            if (_csv != null)
            {
                _csv.Dispose();
                _csv = null;
            }
        }

        private void LogHands(HandTracker source)
        {
            if (_csv == null) return;
            Transform cam = source.CameraObject;
            WriteHand(source.Left, cam, source.LatencyMs);
            WriteHand(source.Right, cam, source.LatencyMs);
        }

        private void WriteHand(TrackedHandPose hand, Transform cam, double latencyMs)
        {
            // only hands that were updated by this result
            if (!hand.Tracked || hand.LastUpdateTime != Time.unscaledTime) return;
            var ci = CultureInfo.InvariantCulture;
            Vector3 w = hand.Wrist, p = hand.PalmCenter;
            Vector3 c = cam != null ? cam.position : Vector3.zero;
            UnityEngine.Quaternion q = cam != null ? cam.rotation : UnityEngine.Quaternion.identity;
            _csv.WriteLine(string.Join(",", new[]
            {
                Time.unscaledTime.ToString("F4", ci), hand.CaptureTime.ToString("F4", ci), hand.Hand.ToString(),
                hand.Confidence.ToString("F3", ci), hand.Gesture.ToString(), hand.DepthCalibrated ? "1" : "0",
                w.x.ToString("F4", ci), w.y.ToString("F4", ci), w.z.ToString("F4", ci),
                p.x.ToString("F4", ci), p.y.ToString("F4", ci), p.z.ToString("F4", ci),
                c.x.ToString("F4", ci), c.y.ToString("F4", ci), c.z.ToString("F4", ci),
                q.x.ToString("F5", ci), q.y.ToString("F5", ci), q.z.ToString("F5", ci), q.w.ToString("F5", ci),
                latencyMs.ToString("F1", ci),
                hand.StereoDepth.ToString("F4", ci), hand.HandScale.ToString("F4", ci), hand.RawGesture.ToString()
            }));
        }

        private void Update()
        {
            if (quitKey != KeyCode.None && Input.GetKeyDown(quitKey))
            {
                Debug.Log("[HandTracking] " + quitKey + " pressed, closing the application.");
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
                return;
            }
            if (Input.GetKeyDown(toggleKey)) visible = !visible;
            if (Vio.Output != null) _vioStatus = Vio.Output.Status.ToString();
            if (Input.GetKeyDown(cameraViewToggleKey)) showCameraView = !showCameraView;
            if (backgroundKey != KeyCode.None && Input.GetKeyDown(backgroundKey))
            {
                backgroundFollowsTrackers = false;
                background = (ProjectionBackground)(((int)background + 1) % Enum.GetValues(typeof(ProjectionBackground)).Length);
                Debug.Log("[HandTracking] Background: " + background);
            }
            if (poseTrackingKey != KeyCode.None && Input.GetKeyDown(poseTrackingKey) && tracker != null && tracker.poseProvider != null)
            {
                tracker.poseProvider.SetPoseTracking(!tracker.poseProvider.PoseTrackingOn);
                Debug.Log("[HandTracking] Pose tracking (PoseProvider): " + (tracker.poseProvider.PoseTrackingOn ? "on" : "off, fixed camera"));
            }
            if (backgroundFollowsTrackers)
            {
                background = SectionBackground(Vio.HandTrackingOn, Vio.SkeletonTrackingOn, handsBackground, skeletonBackground);
            }
            ApplyBackground();
            if (showCameraView) UpdateCameraView();

            // Same information in the log, so it can be inspected without looking at the screen
            if (tracker != null && Time.unscaledTime - _lastLog > 2f)
            {
                _lastLog = Time.unscaledTime;
                // wall clock, to line it up with the hand log of the native plugin (SAI_HAND_LOG, "wall")
                Debug.Log("[HandTracking] " + DateTime.Now.ToString("HH:mm:ss.fff") + " " + Describe(false));
            }
        }

        // Copies the newest frame of the OAK color camera into a texture
        private void UpdateCameraView()
        {
            Session session = Vio.ActiveSession;
            if (session == null) return;
            try
            {
                using (ColorFrame frame = session.GetColorFrame())
                {
                    if (frame == null || frame.SequenceNumber == _cameraSequence) return;
                    if (_cameraTexture == null || _cameraTexture.width != frame.Width || _cameraTexture.height != frame.Height)
                    {
                        if (_cameraTexture != null) Destroy(_cameraTexture);
                        _cameraTexture = new Texture2D(frame.Width, frame.Height, TextureFormat.RGBA32, false);
                        _cameraPixels = new byte[frame.Width * frame.Height * 4];
                        if (_backgroundMaterial != null) _backgroundMaterial.mainTexture = _cameraTexture;
                    }
                    if (!frame.CopyToRgba(_cameraPixels)) return;
                    _cameraTexture.SetPixelData(_cameraPixels, 0);
                    _cameraTexture.Apply(false);
                    _cameraSequence = frame.SequenceNumber;
                    if (_backgroundQuad == null) CreateBackground();
                    if (!_oakFovKnown) ReadOakFieldOfView(session);
                }
            }
            catch (EntryPointNotFoundException)
            {
                Debug.LogWarning("[HandTracking] The native plugin cannot provide the camera image, camera view disabled.");
                _cameraProblem = "the native plugin (libspectacularAI_unity) cannot provide the camera image, it is the old build";
                showCameraView = false;
            }
        }

        // Solid color behind the scene, for tests with the projector
        private void ApplyBackground()
        {
            if (background == _appliedBackground) return;
            Camera camera = ResolveViewCamera();
            if (camera == null) return;
            if (!_backgroundSaved)
            {
                _savedClearFlags = camera.clearFlags;
                _savedBackgroundColor = camera.backgroundColor;
                _backgroundSaved = true;
            }
            _appliedBackground = background;
            if (background == ProjectionBackground.SceneDefault)
            {
                camera.clearFlags = _savedClearFlags;
                camera.backgroundColor = _savedBackgroundColor;
                return;
            }
            Color color;
            switch (background)
            {
                case ProjectionBackground.Gray: color = new Color(0.5f, 0.5f, 0.5f); break;
                case ProjectionBackground.White: color = Color.white; break;
                case ProjectionBackground.Red: color = new Color(1f, 0f, 0f); break;
                case ProjectionBackground.Green: color = new Color(0f, 1f, 0f); break;
                case ProjectionBackground.Blue: color = new Color(0f, 0f, 1f); break;
                default: color = Color.black; break;
            }
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = color;
        }

        // The field of view of the OAK color camera, to compare with the field of view of the Unity camera
        private void ReadOakFieldOfView(Session session)
        {
            if (!session.TryGetHandTrackingInfo(out Vector4 intrinsics, out Vector2Int size)) return;
            if (size.x <= 0 || size.y <= 0 || intrinsics.x <= 0f || intrinsics.y <= 0f) return;
            _oakFovHorizontal = 2f * Mathf.Atan(size.x / (2f * intrinsics.x)) * Mathf.Rad2Deg;
            _oakFovVertical = 2f * Mathf.Atan(size.y / (2f * intrinsics.y)) * Mathf.Rad2Deg;
            _oakFovKnown = true;
        }

        private Camera ResolveViewCamera()
        {
            if (viewCamera != null) return viewCamera;
            Transform cameraObject = tracker != null ? tracker.CameraObject : null;
            Camera camera = cameraObject != null ? cameraObject.GetComponent<Camera>() : null;
            return camera != null ? camera : Camera.main;
        }

        // A quad in front of the camera that covers the view. It is drawn first, so the 3D scene is in front of it.
        private void CreateBackground()
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("UI/Default");
            if (shader == null)
            {
                Debug.LogWarning("[HandTracking] No shader for the camera view, camera view disabled.");
                showCameraView = false;
                return;
            }
            _backgroundQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _backgroundQuad.name = "OAK camera feed";
            Destroy(_backgroundQuad.GetComponent<Collider>());
            _backgroundMaterial = new Material(shader) { mainTexture = _cameraTexture };
            _backgroundMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Background;
            var meshRenderer = _backgroundQuad.GetComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _backgroundMaterial;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            _backgroundQuad.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_backgroundQuad == null) return;
            Camera camera = ResolveViewCamera();
            bool show = showCameraView && _cameraTexture != null && camera != null;
            if (_backgroundQuad.activeSelf != show) _backgroundQuad.SetActive(show);
            if (!show) return;

            if (_backgroundQuad.transform.parent != camera.transform) _backgroundQuad.transform.SetParent(camera.transform, false);

            // size of the view at the distance of the quad
            float distance = Mathf.Min(camera.farClipPlane * 0.5f, 100f);
            float height = 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float width = height * camera.aspect;
            var size = new Vector2(width, height);
            if (cameraViewFit != CameraViewFit.Stretch)
            {
                float imageAspect = (float)_cameraTexture.width / _cameraTexture.height;
                bool viewIsWider = camera.aspect > imageAspect;
                bool matchWidth = cameraViewFit == CameraViewFit.Fill ? viewIsWider : !viewIsWider;
                size = matchWidth ? new Vector2(width, width / imageAspect) : new Vector2(height * imageAspect, height);
            }
            _imageScreenFraction = new Vector2(size.x / width, size.y / height);
            Transform quad = _backgroundQuad.transform;
            quad.localPosition = new Vector3(0f, 0f, distance);
            quad.localRotation = UnityEngine.Quaternion.identity;
            quad.localScale = new Vector3(size.x, size.y, 1f);
        }

        private string Describe(bool multiline)
        {
            _text.Length = 0;
            string sep = multiline ? "\n" : " | ";
            _text.Append("VIO: ").Append(_vioStatus)
                .Append(" poses ").Append(Vio.CameraPoses.Count);
            if (tracker != null && tracker.poseProvider != null && !tracker.poseProvider.PoseTrackingOn)
            {
                _text.Append(" (POSE TRACKING OFF: fixed camera)");
            }
            _text.Append(sep).Append("trackers: hands ").Append(Vio.HandTrackingOn ? "on" : "off")
                .Append(", skeleton ").Append(Vio.SkeletonTrackingOn ? "on" : "off");
            if (Vio.HandTrackingOn && Vio.SkeletonTrackingOn) _text.Append(" (both: experimental)");
            AppendSkeleton(sep);
            if (tracker == null)
            {
                return _text.Append(sep).Append("no HandTracker").ToString();
            }
            _text.Append(sep).Append("hand tracking ").Append(tracker.Active ? "ON" : "OFF")
                .Append("  ").Append(tracker.ResultsPerSecond.ToString("0.0")).Append(" results/s")
                .Append("  latency ").Append(tracker.LatencyMs.ToString("0")).Append(" ms");
            if (!tracker.Active && !string.IsNullOrEmpty(Vio.HandTrackingProblem))
            {
                _text.Append(sep).Append("hand tracking is off: ").Append(Vio.HandTrackingProblem);
            }
            if (_cameraProblem.Length > 0)
            {
                _text.Append(sep).Append("camera view off: ").Append(_cameraProblem);
            }
            else if (showCameraView && _cameraTexture == null)
            {
                _text.Append(sep).Append("camera view: no image yet")
                    .Append(Vio.HandTrackingActive || Vio.SkeletonTrackingActive ? "" :
                        " (the color camera only runs with hand or skeleton tracking)");
            }
            if (_oakFovKnown)
            {
                // to line up the 3D skeleton with the camera image, set the vertical field of view of the Unity camera
                // to the one of the OAK
                _text.Append(sep).Append("field of view (h x v): OAK ")
                    .Append(_oakFovHorizontal.ToString("0.0")).Append(" x ").Append(_oakFovVertical.ToString("0.0"));
                Camera camera = ResolveViewCamera();
                if (camera != null)
                {
                    _text.Append(" deg, Unity camera ")
                        .Append(Camera.VerticalToHorizontalFieldOfView(camera.fieldOfView, camera.aspect).ToString("0.0"))
                        .Append(" x ").Append(camera.fieldOfView.ToString("0.0")).Append(" deg");
                }
            }
            _text.Append(sep).Append("view: camera image ").Append(showCameraView ? "on" : "off")
                .Append(", background ").Append(background).Append(backgroundFollowsTrackers ? " (follows trackers)" : "")
                .Append(", hand visual ").Append(_visualizer != null ? _visualizer.mode.ToString() : "-");
            if (multiline)
            {
                _text.Append(sep).Append("keys: F1 text, F2 camera image, F3 hand visual, F4 background, F5 hand mask, F6 pose tracking, Esc quit");
                if (_skeleton != null) _text.Append(sep).Append("trackers: F7 hands, F8 skeleton, F9 both, F10 none");
            }
            if (_grabber != null)
            {
                _text.Append(sep).Append("grab: ").Append(_grabber.settings.mode == ARML.Interaction.HandGrabMode.HoldGesture
                    ? "hold the gesture" : "grab and release (" + string.Join(",", _grabber.settings.releaseGestures) + " releases)");
                if (multiline && _grabber.modeKey != KeyCode.None) _text.Append(", ").Append(_grabber.modeKey).Append(" switches");
            }
            _text.Append(sep).Append("camera ").Append(tracker.DeviceTemperature.ToString("0")).Append(" C");
            if (tracker.ThrottleLevel > 0) _text.Append("  SLOWED DOWN (level ").Append(tracker.ThrottleLevel).Append(")");
            if (tracker.Stalled) _text.Append("  STALLED - camera not answering");
            AppendHand(tracker.Left, sep);
            AppendHand(tracker.Right, sep);
            return _text.ToString();
        }

        private void AppendSkeleton(string sep)
        {
            if (_skeleton == null) return;
            _text.Append(sep).Append("skeleton tracking ").Append(_skeleton.Active ? "ON" : "OFF");
            if (!Vio.SkeletonTrackingActive && !string.IsNullOrEmpty(Vio.SkeletonTrackingProblem))
            {
                _text.Append(": ").Append(Vio.SkeletonTrackingProblem);
                return;
            }
            _text.Append("  ").Append(_skeleton.ResultsPerSecond.ToString("0.0")).Append(" results/s")
                .Append("  latency ").Append(_skeleton.LatencyMs.ToString("0")).Append(" ms");
            if (_skeleton.Stalled) _text.Append("  STALLED - camera not answering");
            ARML.SkeletonTracking.TrackedSkeleton person = _skeleton.Person;
            if (!person.Tracked)
            {
                _text.Append(sep).Append("person: -");
                return;
            }
            int visible = 0;
            foreach (bool v in person.Visible) visible += v ? 1 : 0;
            _text.Append(sep).Append("person: ").Append(visible).Append("/17 joints");
            foreach (ARML.SkeletonTracking.SkeletonMovement movement in
                Enum.GetValues(typeof(ARML.SkeletonTracking.SkeletonMovement)))
            {
                if (_skeleton.IsMoving(movement)) _text.Append("  ").Append(movement);
            }
            _text.Append("  leg lifts ").Append(_skeleton.LegLifts);
        }

        // The 2D skeleton over the camera image (F2), straight from the image positions: shows what the network sees,
        // independent of the 3D placement
        private void DrawSkeletonOverImage()
        {
            if (_skeleton == null || !showCameraView || _cameraTexture == null || !_skeleton.Person.Tracked) return;
            ARML.SkeletonTracking.TrackedSkeleton person = _skeleton.Person;
            int[,] bones = ARML.SkeletonTracking.SkeletonVisualizer.Bones;
            for (int i = 0; i < bones.GetLength(0); i++)
            {
                int a = bones[i, 0], b = bones[i, 1];
                if (!person.Visible[a] || !person.Visible[b]) continue;
                DrawGuiLine(ImageToGui(person.ImagePositions[a]), ImageToGui(person.ImagePositions[b]),
                    new Color(0.2f, 0.9f, 1f), 4f);
            }
            for (int i = 0; i < person.Visible.Length; i++)
            {
                if (!person.Visible[i]) continue;
                Vector2 p = ImageToGui(person.ImagePositions[i]);
                Color previous = GUI.color;
                GUI.color = new Color(1f, 0.2f, 0.2f);
                GUI.DrawTexture(new Rect(p.x - 5f, p.y - 5f, 10f, 10f), Texture2D.whiteTexture);
                GUI.color = previous;
            }
        }

        private Vector2 ImageToGui(Vector2 normalized)
        {
            return new Vector2(
                Screen.width * (0.5f + (normalized.x - 0.5f) * _imageScreenFraction.x),
                Screen.height * (0.5f + (normalized.y - 0.5f) * _imageScreenFraction.y));
        }

        private static void DrawGuiLine(Vector2 a, Vector2 b, Color color, float width)
        {
            Vector2 d = b - a;
            if (d.sqrMagnitude < 1f) return;
            Matrix4x4 saved = GUI.matrix;
            Color previous = GUI.color;
            GUI.color = color;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, d.magnitude, width), Texture2D.whiteTexture);
            GUI.matrix = saved;
            GUI.color = previous;
        }

        private void AppendHand(TrackedHandPose hand, string sep)
        {
            _text.Append(sep).Append(hand.Hand).Append(": ");
            if (!hand.Tracked)
            {
                _text.Append("-");
                return;
            }
            Vector3 w = hand.Wrist;
            _text.Append(hand.Gesture.DisplayName());
            if (hand.RawGesture != hand.Gesture) _text.Append(" (now ").Append(hand.RawGesture.DisplayName()).Append(")");
            _text.Append("  conf ").Append(hand.Confidence.ToString("0.00"))
                .Append(" wrist (").Append(w.x.ToString("0.00")).Append(", ").Append(w.y.ToString("0.00"))
                .Append(", ").Append(w.z.ToString("0.00")).Append(")  pinch ratio ")
                .Append(hand.PinchRatio.ToString("0.00")).Append(" (strength ").Append(hand.PinchStrength.ToString("0.00")).Append(")")
                .Append(hand.DepthCalibrated ? " [stereo]" : " [size prior]");
        }

        private void OnGUI()
        {
            DrawSkeletonOverImage();
            if (!visible) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = 18, richText = false };
                _style.normal.textColor = Color.white;
            }
            string text = Describe(true);
            Vector2 textSize = _style.CalcSize(new GUIContent(text));
            // keep the text readable over the camera image or a light background
            DrawBox(new Rect(8, 4, textSize.x + 16, textSize.y + 12), 0.6f);
            GUI.Label(new Rect(12, 8, textSize.x + 8, textSize.y + 4), text, _style);

            if (showGestures && tracker != null) DrawGestures();
        }

        private static void DrawBox(Rect rect, float alpha)
        {
            Color previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, alpha);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        // A readout per hand at the bottom of the screen, and a label above each tracked hand
        private void DrawGestures()
        {
            int big = Mathf.Max(28, Screen.height / 15);
            int small = Mathf.Max(14, Screen.height / 45);
            if (_gestureStyle == null)
            {
                _captionStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                _gestureStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                _handLabelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            }
            _captionStyle.fontSize = small;
            _gestureStyle.fontSize = big;
            _handLabelStyle.fontSize = Mathf.Max(18, Screen.height / 28);

            float panelWidth = Mathf.Min(Screen.width * 0.32f, big * 12f);
            float panelHeight = big + small + 28f;
            float y = Screen.height - panelHeight - 16f;
            DrawGesturePanel(new Rect(Screen.width * 0.5f - panelWidth - 8f, y, panelWidth, panelHeight), tracker.Left, "LEFT HAND", LeftColor, small, big);
            DrawGesturePanel(new Rect(Screen.width * 0.5f + 8f, y, panelWidth, panelHeight), tracker.Right, "RIGHT HAND", RightColor, small, big);

            Camera camera = ResolveViewCamera();
            if (camera != null && showHandLabels)
            {
                DrawHandLabel(tracker.Left, camera, LeftColor);
                DrawHandLabel(tracker.Right, camera, RightColor);
            }
        }

        private void DrawGesturePanel(Rect rect, TrackedHandPose hand, string caption, Color color, int small, int big)
        {
            DrawBox(rect, 0.6f);
            _captionStyle.normal.textColor = color;
            GUI.Label(new Rect(rect.x, rect.y + 6f, rect.width, small + 8f), caption, _captionStyle);

            string text = !hand.Tracked ? "no hand" : (hand.Gesture == HandGesture.None ? "-" : hand.Gesture.DisplayName());
            _gestureStyle.normal.textColor = hand.Tracked ? Color.white : new Color(1f, 1f, 1f, 0.4f);
            GUI.Label(new Rect(rect.x, rect.y + small + 12f, rect.width, big + 14f), text, _gestureStyle);
        }

        private void DrawHandLabel(TrackedHandPose hand, Camera camera, Color color)
        {
            if (!hand.Tracked || hand.Gesture == HandGesture.None) return;
            Vector3 screen = camera.WorldToScreenPoint(hand.PalmCenter);
            if (screen.z <= 0f) return;

            var content = new GUIContent(hand.Gesture.DisplayName());
            Vector2 size = _handLabelStyle.CalcSize(content);
            // above the palm; the screen y axis of the camera points up, the one of the GUI points down
            var rect = new Rect(screen.x - size.x * 0.5f - 8f, Screen.height - screen.y - size.y - 70f, size.x + 16f, size.y + 6f);
            DrawBox(rect, 0.6f);
            _handLabelStyle.normal.textColor = color;
            GUI.Label(rect, content, _handLabelStyle);
        }
    }
}

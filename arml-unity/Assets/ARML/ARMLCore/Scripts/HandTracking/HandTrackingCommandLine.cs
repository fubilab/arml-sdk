using System;
using ARML.Interaction;
using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.HandTracking
{
    /// <summary>
    /// Command line overrides for testing builds of the hand tracking example:
    ///   -handDepth 0|1   -handIr 0..1   -handModel file.blob   -handMaxHands 1|2   -handSwap 0|1   -handSmooth 0|1
    ///   -handLog path.csv
    /// and for tests with the projector, where nobody may have a keyboard at hand:
    ///   -handFeed 0|1                     camera image behind the scene (the camera sees what is projected)
    ///   -handVisual off|dots|skeleton     what is drawn on the hands, dots is the least intrusive
    ///   -handBackground default|black|gray|white|red|green|blue
    ///   -handLabels 0|1                   gesture label above each hand
    ///   -handText 0|1                     the text of the overlay
    ///   -handMask 0|1                     project darkness onto the hands (HandProjectionMask, F5 toggles it)
    ///   -handMaskMargin meters            margin of the mask around the hand
    ///   -handPose 0|1                     PoseProvider follows the VIO (1) or the camera stays fixed (0), F6 toggles it
    ///   -handGrabGestures Peace,Fist      gestures that grab with the HandGrabber (default Pinch)
    ///   -handGrabMode hold|release        hold the grab gesture to carry (default), or grab once and carry until a
    ///                                     release gesture (a lost hand never releases)
    ///   -handReleaseGestures ThumbsUp     release gestures (default ThumbsUp); also selects -handGrabMode release
    ///   -handGrabRelease N                results without the grab gesture (or with a release gesture) before releasing
    ///   -handGrabHold seconds             how long a held object waits for a lost hand
    /// Runs before the Vio component starts its session. Adds a HandProjectionMask (off) when the scene has none, so
    /// that F5 works in every scene with this component.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class HandTrackingCommandLine : MonoBehaviour
    {
        public Vio vio;
        public HandTracker tracker;
        public HandTrackingDebugOverlay overlay;

        private void Awake()
        {
            HandSkeletonVisualizer visualizer = FindFirstObjectByType<HandSkeletonVisualizer>();
            HandProjectionMask mask = FindFirstObjectByType<HandProjectionMask>();
            HandGrabber grabber = FindFirstObjectByType<HandGrabber>();
            if (mask == null)
            {
                mask = gameObject.AddComponent<HandProjectionMask>();
                mask.tracker = tracker;
                mask.maskOn = false;
            }
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                string value = args[i + 1];
                switch (args[i])
                {
                    case "-handDepth":
                        if (vio != null) vio.HandTrackingUseDepth = value != "0";
                        break;
                    case "-handIr":
                        if (vio != null) vio.HandTrackingIrProjectorIntensity = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                        break;
                    case "-handModel":
                        if (vio != null) vio.LandmarkModelFile = value;
                        break;
                    case "-handMaxHands":
                        if (vio != null) vio.HandTrackingMaxHands = int.Parse(value);
                        break;
                    case "-handSwap":
                        if (tracker != null) tracker.swapHandedness = value != "0";
                        break;
                    case "-handSmooth":
                        if (tracker != null) tracker.smooth = value != "0";
                        break;
                    case "-handLog":
                        if (overlay != null) overlay.csvPath = value;
                        break;
                    case "-handFeed":
                        if (overlay != null) overlay.showCameraView = value != "0";
                        break;
                    case "-handVisual":
                        if (visualizer != null && Enum.TryParse(value, true, out HandVisualMode mode)) visualizer.mode = mode;
                        break;
                    case "-handBackground":
                        if (overlay != null)
                        {
                            if (value.Equals("default", StringComparison.OrdinalIgnoreCase)) overlay.background = ProjectionBackground.SceneDefault;
                            else if (Enum.TryParse(value, true, out ProjectionBackground background)) overlay.background = background;
                        }
                        break;
                    case "-handLabels":
                        if (overlay != null) overlay.showHandLabels = value != "0";
                        break;
                    case "-handText":
                        if (overlay != null) overlay.visible = value != "0";
                        break;
                    case "-handPose":
                        if (tracker != null && tracker.poseProvider != null) tracker.poseProvider.PoseTrackingOn = value != "0";
                        break;
                    case "-handMask":
                        mask.maskOn = value != "0";
                        break;
                    case "-handGrabGestures":
                        if (grabber != null)
                        {
                            var gestures = HandGrabSettings.ParseGestures(value);
                            if (gestures.Count > 0) grabber.settings.grabGestures = gestures;
                            else Debug.LogWarning("[HandGrab] No known gesture in -handGrabGestures " + value);
                        }
                        break;
                    case "-handGrabMode":
                        if (grabber != null)
                        {
                            if (HandGrabSettings.TryParseMode(value, out HandGrabMode grabMode)) grabber.settings.mode = grabMode;
                            else Debug.LogWarning("[HandGrab] Unknown -handGrabMode " + value + " (hold or release)");
                        }
                        break;
                    case "-handReleaseGestures":
                        if (grabber != null)
                        {
                            var gestures = HandGrabSettings.ParseGestures(value);
                            if (gestures.Count > 0)
                            {
                                grabber.settings.releaseGestures = gestures;
                                grabber.settings.mode = HandGrabMode.GrabAndRelease;
                            }
                            else Debug.LogWarning("[HandGrab] No known gesture in -handReleaseGestures " + value);
                        }
                        break;
                    case "-handGrabRelease":
                        if (grabber != null) grabber.settings.releaseConfirmResults = int.Parse(value);
                        break;
                    case "-handGrabHold":
                        if (grabber != null)
                        {
                            grabber.settings.holdOnLossSeconds = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                        }
                        break;
                    case "-handMaskMargin":
                        mask.margin = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                        break;
                }
            }
        }
    }
}

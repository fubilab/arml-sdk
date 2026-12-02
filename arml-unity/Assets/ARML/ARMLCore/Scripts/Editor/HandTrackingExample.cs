using System;
using ARML.HandTracking;
using ARML.SkeletonTracking;
using ARML.Tracking;
using SpectacularAI.DepthAI;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ARMLCore.Editor
{
    /// <summary>
    /// Batch mode build of the hand tracking example scene (Assets/ARML/Examples/HandTracking) as a standalone
    /// player, for testing:
    /// Unity -batchmode -nographics -quit -projectPath ... -executeMethod ARMLCore.Editor.HandTrackingExample.BuildPlayer -buildOutput path\app.exe
    /// For the ARML add -buildPlatform linux (and -buildTarget Linux64 so that the Editor starts on that platform) with
    /// -buildOutput "path/hand tracking scene.x86_64".
    /// The scene can switch to skeleton tracking (F7 hands, F8 skeleton, F9 both, F10 none), see AddTrackerSwitching:
    /// Unity -batchmode -quit -projectPath ... -executeMethod ARMLCore.Editor.HandTrackingExample.EnableTrackerSwitching
    /// </summary>
    public static class HandTrackingExample
    {
        public const string ScenePath = "Assets/ARML/Examples/HandTracking/Scenes/HandTrackingExample.unity";

        [MenuItem("ARML/Hand Tracking/Enable Tracker Switching In Example Scene")]
        public static void EnableTrackerSwitching()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            AddTrackerSwitching(handsOnAtStart: true);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + ScenePath);
            Debug.Log("[HandTracking] Tracker switching enabled in " + ScenePath);
        }

        /// <summary>
        /// In the open scene: builds the skeleton network into the pipeline (the VIO keeps running when the trackers
        /// switch), starts in the hands or the skeleton section, adds a SkeletonTracker + SkeletonVisualizer next to the
        /// HandTracker, the section keys (TrackingModeKeys) and a projection background that follows the section
        /// (white skeleton, black hands: the hand's shadow on a light projection makes hands hard to track).
        /// </summary>
        public static SkeletonTracker AddTrackerSwitching(bool handsOnAtStart)
        {
            Vio vio = Object.FindFirstObjectByType<Vio>();
            HandTracker hands = Object.FindFirstObjectByType<HandTracker>();
            if (vio == null || hands == null) throw new InvalidOperationException("The scene has no Vio or HandTracker");
            vio.EnableSkeletonTracking = true;
            vio.HandTrackingOnAtStart = handsOnAtStart;
            vio.SkeletonTrackingOnAtStart = !handsOnAtStart;
            EditorUtility.SetDirty(vio);

            GameObject host = hands.gameObject;
            SkeletonTracker skeleton = host.GetComponent<SkeletonTracker>();
            if (skeleton == null) skeleton = host.AddComponent<SkeletonTracker>();
            skeleton.poseProvider = hands.poseProvider;
            skeleton.cameraTransform = hands.cameraTransform;
            if (host.GetComponent<SkeletonVisualizer>() == null) host.AddComponent<SkeletonVisualizer>().tracker = skeleton;
            if (host.GetComponent<TrackingModeKeys>() == null) host.AddComponent<TrackingModeKeys>();
            EditorUtility.SetDirty(host);

            HandTrackingDebugOverlay overlay = Object.FindFirstObjectByType<HandTrackingDebugOverlay>();
            if (overlay != null)
            {
                overlay.background = handsOnAtStart ? ProjectionBackground.Black : ProjectionBackground.White;
                overlay.backgroundFollowsTrackers = true;
                overlay.handsBackground = ProjectionBackground.Black;
                overlay.skeletonBackground = ProjectionBackground.White;
                EditorUtility.SetDirty(overlay);
            }
            return skeleton;
        }

        public static void BuildPlayer()
        {
            string output = GetArgument("-buildOutput");
            if (string.IsNullOrEmpty(output)) throw new ArgumentException("-buildOutput <path to .exe> is required");
            bool linux = string.Equals(GetArgument("-buildPlatform"), "linux", StringComparison.OrdinalIgnoreCase);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = output,
                target = linux ? BuildTarget.StandaloneLinux64 : BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[HandTracking] Build {report.summary.result}: {report.summary.outputPath} ({report.summary.totalErrors} errors)");
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        private static string GetArgument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name) return args[i + 1];
            }
            return null;
        }
    }
}

using System;
using System.IO;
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
    /// The skeleton tracking example scene: a copy of the hand tracking example with skeleton tracking enabled, starting
    /// in the skeleton section, a projection background that follows the section (white skeleton, black hands), a SkeletonTracker + SkeletonVisualizer, a sphere that follows the right wrist and test
    /// keys for the sections (F7 hands, F8 skeleton, F9 both, F10 none).
    /// Create: menu ARML/Skeleton Tracking/Create Example Scene, or batch
    ///   Unity -batchmode -quit -projectPath ... -executeMethod ARMLCore.Editor.SkeletonTrackingExample.CreateScene
    /// Build (like HandTrackingExample.BuildPlayer):
    ///   ... -executeMethod ARMLCore.Editor.SkeletonTrackingExample.BuildPlayer -buildOutput path [-buildPlatform linux]
    /// </summary>
    public static class SkeletonTrackingExample
    {
        public const string ScenePath = "Assets/ARML/Examples/SkeletonTracking/Scenes/SkeletonTrackingExample.unity";

        [MenuItem("ARML/Skeleton Tracking/Create Example Scene")]
        public static void CreateScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            AssetDatabase.Refresh();
            // created again from the hand tracking example
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null) AssetDatabase.DeleteAsset(ScenePath);
            if (!AssetDatabase.CopyAsset(HandTrackingExample.ScenePath, ScenePath))
            {
                throw new InvalidOperationException("Could not copy " + HandTrackingExample.ScenePath + " to " + ScenePath);
            }
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            Vio vio = Object.FindFirstObjectByType<Vio>();
            HandTracker hands = Object.FindFirstObjectByType<HandTracker>();
            if (vio == null || hands == null) throw new InvalidOperationException("The hand tracking example has no Vio or HandTracker");
            vio.EnableSkeletonTracking = true;
            vio.HandTrackingOnAtStart = false;
            vio.SkeletonTrackingOnAtStart = true;
            EditorUtility.SetDirty(vio);

            GameObject host = hands.gameObject;
            SkeletonTracker skeleton = host.GetComponent<SkeletonTracker>();
            if (skeleton == null) skeleton = host.AddComponent<SkeletonTracker>();
            skeleton.poseProvider = hands.poseProvider;
            skeleton.cameraTransform = hands.cameraTransform;
            if (host.GetComponent<SkeletonVisualizer>() == null) host.AddComponent<SkeletonVisualizer>().tracker = skeleton;
            if (host.GetComponent<TrackingModeKeys>() == null) host.AddComponent<TrackingModeKeys>();
            // projection background: white for the skeleton, black while hands run (the shadow of the hand on a light
            // projection makes hands hard to track). The overlay's F4 key switches to fixed colours.
            HandTrackingDebugOverlay overlay = Object.FindFirstObjectByType<HandTrackingDebugOverlay>();
            if (overlay != null)
            {
                overlay.background = ProjectionBackground.White;
                overlay.backgroundFollowsTrackers = true;
                overlay.handsBackground = ProjectionBackground.Black;
                overlay.skeletonBackground = ProjectionBackground.White;
                EditorUtility.SetDirty(overlay);
            }
            EditorUtility.SetDirty(host);

            GameObject follower = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            follower.name = "Right wrist follower";
            Object.DestroyImmediate(follower.GetComponent<Collider>());
            follower.transform.localScale = Vector3.one * 0.15f;
            follower.AddComponent<SkeletonFollower>().tracker = skeleton;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[SkeletonTracking] Example scene created: " + ScenePath);
        }

        public static void BuildPlayer()
        {
            string output = GetArgument("-buildOutput");
            if (string.IsNullOrEmpty(output)) throw new ArgumentException("-buildOutput <path> is required");
            bool linux = string.Equals(GetArgument("-buildPlatform"), "linux", StringComparison.OrdinalIgnoreCase);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = output,
                target = linux ? BuildTarget.StandaloneLinux64 : BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[SkeletonTracking] Build {report.summary.result}: {report.summary.outputPath} ({report.summary.totalErrors} errors)");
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

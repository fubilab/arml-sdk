using ARML.HandTracking;
using ARML.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ARMLCore.Editor
{
    /// <summary>
    /// Adds a hand grab test cube (and a HandGrabber next to the HandTracker) to the open scene.
    /// Batch: Unity -batchmode -projectPath ... -executeMethod ARMLCore.Editor.HandGrabExampleSetup.AddToExampleScene -quit
    /// </summary>
    public static class HandGrabExampleSetup
    {
        public const string CubeName = "HandGrabTestCube";

        [MenuItem("ARML/Hand Tracking/Add Grab Test Cube")]
        public static void AddGrabTestCube()
        {
            HandTracker tracker = Object.FindFirstObjectByType<HandTracker>();
            if (tracker == null)
            {
                Debug.LogError("[HandGrab] No HandTracker in the open scene");
                return;
            }

            if (tracker.GetComponent<HandGrabber>() == null) Undo.AddComponent<HandGrabber>(tracker.gameObject);

            GameObject cube = GameObject.Find(CubeName);
            if (cube == null)
            {
                cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = CubeName;
                Undo.RegisterCreatedObjectUndo(cube, "Add Grab Test Cube");
                Transform cam = tracker.CameraObject;
                cube.transform.position = cam != null ? cam.position + cam.forward * 0.6f : new Vector3(0f, 0f, 0.6f);
                cube.transform.localScale = Vector3.one * 0.1f;
            }

            int layer = LayerMask.NameToLayer("Grabbable");
            if (layer >= 0) cube.layer = layer;

            // (no ?? on Unity objects: a missing component is a "fake null" in the Editor)
            Rigidbody rb = cube.GetComponent<Rigidbody>();
            if (rb == null) rb = Undo.AddComponent<Rigidbody>(cube);
            rb.isKinematic = true;
            rb.useGravity = false;

            HandGrabbable grabbable = cube.GetComponent<HandGrabbable>();
            if (grabbable == null) grabbable = Undo.AddComponent<HandGrabbable>(cube);
            var serialized = new SerializedObject(grabbable);
            serialized.FindProperty("model").objectReferenceValue = cube;
            SerializedProperty colliderProperty = serialized.FindProperty("grabbableCollider");
            if (colliderProperty != null) colliderProperty.objectReferenceValue = cube.GetComponent<BoxCollider>();
            serialized.ApplyModifiedProperties();

            // Interactable.Reset adds an inactive "Model" cube child; the cube itself is the model here
            Transform extraModel = cube.transform.Find("Model");
            if (extraModel != null) Undo.DestroyObjectImmediate(extraModel.gameObject);

            if (cube.GetComponent<HandGrabStateColor>() == null) Undo.AddComponent<HandGrabStateColor>(cube);

            EditorSceneManager.MarkSceneDirty(cube.scene);
            Selection.activeGameObject = cube;
            Debug.Log("[HandGrab] Grab test cube ready");
        }

        /// <summary>Batch mode: opens the hand tracking example scene, adds the cube and saves the scene.</summary>
        public static void AddToExampleScene()
        {
            var scene = EditorSceneManager.OpenScene(HandTrackingExample.ScenePath);
            AddGrabTestCube();
            if (!EditorSceneManager.SaveScene(scene)) throw new System.Exception("[HandGrab] Could not save " + scene.path);
        }
    }
}

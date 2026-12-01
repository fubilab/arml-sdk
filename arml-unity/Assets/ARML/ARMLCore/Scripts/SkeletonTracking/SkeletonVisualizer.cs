using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.SkeletonTracking
{
    /// <summary>
    /// Debug visualization of the tracked person: a dot per visible joint and a line per bone, at the joints' world
    /// positions (SkeletonTracker.projectionDistance along the camera rays), so it lands on the person when projected.
    /// Put it on any GameObject in the scene, next to a <see cref="SkeletonTracker"/>.
    /// </summary>
    public class SkeletonVisualizer : MonoBehaviour
    {
        [Tooltip("Defaults to the SkeletonTracker in the scene")]
        public SkeletonTracker tracker;

        public bool show = true;

        [Tooltip("Joint dot diameter in meters (at the projection distance)")]
        public float jointSize = 0.05f;

        [Tooltip("Bone line width in meters")]
        public float boneWidth = 0.015f;

        public Color jointColor = new Color(1f, 0.2f, 0.2f);
        public Color boneColor = new Color(0.2f, 0.9f, 1f);

        [Tooltip("Optional material. When empty a simple unlit material is created.")]
        public Material material;

        /// <summary>Bones as pairs of SkeletonJoint indices</summary>
        public static readonly int[,] Bones =
        {
            {5, 6}, {5, 7}, {7, 9}, {6, 8}, {8, 10}, {5, 11}, {6, 12}, {11, 12},
            {11, 13}, {13, 15}, {12, 14}, {14, 16}, {0, 5}, {0, 6}
        };

        private GameObject _root;
        private Transform[] _joints;
        private LineRenderer[] _bones;

        private void Start()
        {
            if (tracker == null) tracker = SkeletonTracker.Instance != null ? SkeletonTracker.Instance : FindFirstObjectByType<SkeletonTracker>();
            // always included in builds
            if (material == null) material = new Material(Shader.Find("Hidden/Internal-Colored"));
            _root = new GameObject("Skeleton");
            _root.transform.SetParent(transform, false);

            var jointMaterial = new Material(material) { color = jointColor };
            var boneMaterial = new Material(material) { color = boneColor };
            _joints = new Transform[SkeletonFrame.JointCount];
            for (int i = 0; i < _joints.Length; i++)
            {
                GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.name = ((SkeletonJoint)i).ToString();
                Destroy(sphere.GetComponent<Collider>());
                sphere.GetComponent<MeshRenderer>().sharedMaterial = jointMaterial;
                sphere.transform.SetParent(_root.transform, false);
                _joints[i] = sphere.transform;
            }
            _bones = new LineRenderer[Bones.GetLength(0)];
            for (int i = 0; i < _bones.Length; i++)
            {
                var go = new GameObject("Bone " + (SkeletonJoint)Bones[i, 0] + "-" + (SkeletonJoint)Bones[i, 1]);
                go.transform.SetParent(_root.transform, false);
                var line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.sharedMaterial = boneMaterial;
                line.startColor = line.endColor = boneColor;
                _bones[i] = line;
            }
            _root.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_root == null) return;
            TrackedSkeleton person = tracker != null ? tracker.Person : null;
            bool visible = show && person != null && person.Tracked;
            if (_root.activeSelf != visible) _root.SetActive(visible);
            if (!visible) return;

            for (int i = 0; i < _joints.Length; i++)
            {
                bool on = person.Visible[i];
                if (_joints[i].gameObject.activeSelf != on) _joints[i].gameObject.SetActive(on);
                if (!on) continue;
                _joints[i].position = person.Joints[i];
                _joints[i].localScale = Vector3.one * jointSize;
            }
            for (int i = 0; i < _bones.Length; i++)
            {
                int a = Bones[i, 0], b = Bones[i, 1];
                bool on = person.Visible[a] && person.Visible[b];
                if (_bones[i].gameObject.activeSelf != on) _bones[i].gameObject.SetActive(on);
                if (!on) continue;
                _bones[i].startWidth = _bones[i].endWidth = boneWidth;
                _bones[i].SetPosition(0, person.Joints[a]);
                _bones[i].SetPosition(1, person.Joints[b]);
            }
        }
    }
}

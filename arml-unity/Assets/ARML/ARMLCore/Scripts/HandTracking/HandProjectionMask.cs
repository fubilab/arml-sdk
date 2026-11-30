using UnityEngine;

namespace ARML.HandTracking
{
    /// <summary>
    /// Projects darkness onto the tracked hands: a disc per hand, drawn over the whole scene and facing the camera
    /// that renders the projector image. Bright projected light on the hands (a white background) makes the hand
    /// landmark model reject closed hands (fist, pinch); under black or gray projection tracking is as good as without
    /// projection (ARML tests 2026-11-24, see README). The disc covers the hand plus a margin, is moved ahead along the
    /// hand's motion by the tracking latency, and stays a moment after the hand is lost so it can be found again in
    /// the dark. It hides everything behind it, including the hand visual.
    /// </summary>
    public class HandProjectionMask : MonoBehaviour
    {
        [Tooltip("Defaults to the HandTracker in the scene")]
        public HandTracker tracker;

        [Tooltip("The camera that renders the projector image. Defaults to the camera of the HandTracker's camera " +
            "object, or the main camera.")]
        public Camera viewCamera;

        [Tooltip("Draw the mask. F5 toggles it.")]
        public bool maskOn = true;

        public KeyCode toggleKey = KeyCode.F5;

        public Color color = Color.black;

        [Tooltip("Added to the hand's radius (palm center to the farthest joint), meters")]
        public float margin = 0.04f;

        [Tooltip("The hand is shown where it was this long ago (camera exposure to Unity frame): the disc is moved " +
            "ahead along the hand's motion by this time, seconds")]
        public float latency = 0.15f;

        [Tooltip("Extra radius per m/s of hand speed, to cover prediction errors, meters per (m/s)")]
        public float speedMargin = 0.05f;

        [Tooltip("The disc stays this long (growing) after the hand was lost, seconds")]
        public float holdAfterLost = 1.0f;

        [Tooltip("Growth of the radius per second while the hand is lost, meters per second")]
        public float lostGrowth = 0.15f;

        private const int Segments = 48;

        private sealed class Disc
        {
            public GameObject Root;
            public Vector3 Center;
            public float Radius;
            public Vector3 Velocity;
            public Vector3 LastPalm;
            public float LastSeen = -1f;
            public bool HasLast;
        }

        private Disc _left;
        private Disc _right;
        private Material _material;
        private Mesh _mesh;

        private void Start()
        {
            if (tracker == null) tracker = HandTracker.Instance != null ? HandTracker.Instance : FindFirstObjectByType<HandTracker>();
            // Always included in builds. Drawn after everything else and without depth test, so it covers the scene.
            _material = new Material(Shader.Find("Hidden/Internal-Colored")) { color = color };
            _material.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            _material.SetInt("_ZWrite", 0);
            _material.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            _material.renderQueue = 4500;
            _mesh = CreateDiscMesh();
            _left = CreateDisc("Left hand mask");
            _right = CreateDisc("Right hand mask");
        }

        private static Mesh CreateDiscMesh()
        {
            // unit disc in the XY plane, facing -Z (like a quad)
            var vertices = new Vector3[Segments + 1];
            var triangles = new int[Segments * 3];
            vertices[0] = Vector3.zero;
            for (int i = 0; i < Segments; i++)
            {
                float angle = 2f * Mathf.PI * i / Segments;
                vertices[i + 1] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                triangles[3 * i] = 0;
                triangles[3 * i + 1] = 1 + (i + 1) % Segments;
                triangles[3 * i + 2] = 1 + i;
            }
            var mesh = new Mesh { name = "Hand mask disc", vertices = vertices, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        private Disc CreateDisc(string name)
        {
            // not parented: the disc is placed and scaled in world space
            var root = new GameObject(name);
            root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var meshRenderer = root.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _material;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            root.SetActive(false);
            return new Disc { Root = root };
        }

        private void Update()
        {
            if (toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey))
            {
                maskOn = !maskOn;
                Debug.Log("[HandTracking] Projection mask under the hands: " + (maskOn ? "on" : "off"));
            }
        }

        private void LateUpdate()
        {
            if (tracker == null || _left == null) return;
            if (_material.color != color) _material.color = color;
            Camera view = ResolveViewCamera();
            Apply(_left, tracker.Left, view);
            Apply(_right, tracker.Right, view);
        }

        private Camera ResolveViewCamera()
        {
            if (viewCamera != null) return viewCamera;
            Transform cameraObject = tracker != null ? tracker.CameraObject : null;
            Camera camera = cameraObject != null ? cameraObject.GetComponent<Camera>() : null;
            return camera != null ? camera : Camera.main;
        }

        private void Apply(Disc disc, TrackedHandPose pose, Camera view)
        {
            float now = Time.unscaledTime;
            if (pose.Tracked)
            {
                Vector3 palm = pose.PalmCenter;
                float radius = 0f;
                for (int i = 0; i < pose.Joints.Length; i++) radius = Mathf.Max(radius, (pose.Joints[i] - palm).magnitude);

                // hand velocity from the results (smoothed), for the latency lead
                if (disc.HasLast && pose.LastUpdateTime > disc.LastSeen && disc.LastSeen >= 0f)
                {
                    float dt = pose.LastUpdateTime - disc.LastSeen;
                    if (dt > 0.001f && dt < 0.5f)
                    {
                        Vector3 velocity = (palm - disc.LastPalm) / dt;
                        disc.Velocity = Vector3.Lerp(disc.Velocity, velocity, 0.5f);
                    }
                }
                if (!disc.HasLast || pose.LastUpdateTime > disc.LastSeen)
                {
                    disc.LastPalm = palm;
                    disc.LastSeen = pose.LastUpdateTime;
                    disc.HasLast = true;
                }
                float speed = Mathf.Min(disc.Velocity.magnitude, 3f);
                disc.Center = palm + disc.Velocity * latency;
                disc.Radius = radius + margin + speedMargin * speed;
            }
            else if (disc.HasLast && now - disc.LastSeen < holdAfterLost)
            {
                // keep it where the hand was going, growing
                disc.Radius += lostGrowth * Time.unscaledDeltaTime;
            }
            else
            {
                disc.HasLast = false;
                disc.Velocity = Vector3.zero;
            }

            bool show = maskOn && view != null && disc.HasLast;
            if (disc.Root.activeSelf != show) disc.Root.SetActive(show);
            if (!show) return;

            Transform t = disc.Root.transform;
            t.position = disc.Center;
            // face the view camera
            Vector3 toCamera = view.transform.position - disc.Center;
            if (toCamera.sqrMagnitude > 1e-6f) t.rotation = Quaternion.LookRotation(-toCamera, view.transform.up);
            t.localScale = Vector3.one * disc.Radius;
        }

        private void OnDisable()
        {
            if (_left != null && _left.Root != null) _left.Root.SetActive(false);
            if (_right != null && _right.Root != null) _right.Root.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_left != null && _left.Root != null) Destroy(_left.Root);
            if (_right != null && _right.Root != null) Destroy(_right.Root);
            if (_material != null) Destroy(_material);
            if (_mesh != null) Destroy(_mesh);
        }
    }
}

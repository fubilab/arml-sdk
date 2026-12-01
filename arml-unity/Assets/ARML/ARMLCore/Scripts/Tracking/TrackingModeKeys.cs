using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.Tracking
{
    /// <summary>
    /// Test keys that switch the trackers like a section change would (Vio.SetTracking, the VIO keeps running):
    /// F7 hands, F8 skeleton, F9 both (experimental), F10 none. Also as launch option -trackingMode hands|skeleton|both|none.
    /// </summary>
    public class TrackingModeKeys : MonoBehaviour
    {
        public KeyCode handsKey = KeyCode.F7;
        public KeyCode skeletonKey = KeyCode.F8;
        public KeyCode bothKey = KeyCode.F9;
        public KeyCode noneKey = KeyCode.F10;

        private void Start()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-trackingMode" && System.Enum.TryParse(args[i + 1], true, out TrackingMode mode)) Switch(mode);
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(handsKey)) Switch(TrackingMode.Hands);
            else if (Input.GetKeyDown(skeletonKey)) Switch(TrackingMode.Skeleton);
            else if (Input.GetKeyDown(bothKey)) Switch(TrackingMode.Both);
            else if (Input.GetKeyDown(noneKey)) Switch(TrackingMode.None);
        }

        private static void Switch(TrackingMode mode)
        {
            var switches = TrackingSection.ToSwitches(mode);
            Vio.SetTracking(switches.hands, switches.skeleton);
            Debug.Log("[Tracking] Mode: " + mode);
        }
    }
}

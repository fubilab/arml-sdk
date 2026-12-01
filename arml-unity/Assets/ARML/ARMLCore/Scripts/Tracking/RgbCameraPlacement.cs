using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.Tracking
{
    /// <summary>
    /// Places things seen by the OAK's RGB camera (hands, skeleton joints) in the Unity world: RGB camera at the capture
    /// time -> RGB camera now (VIO camera poses) -> pose of the VIO output -> camera object (PoseProvider), including
    /// the PoseProvider's rotation offset. Camera coordinates are Unity's: x right, y up, z forward.
    /// </summary>
    public static class RgbCameraPlacement
    {
        /// <summary>
        /// Unit direction in Unity camera coordinates through a point of the color image (normalized, y down),
        /// from the intrinsics (fx, fy, cx, cy in pixels) and the image size.
        /// </summary>
        public static Vector3 ImageToCameraDirection(Vector2 normalized, Vector4 intrinsics, Vector2Int imageSize)
        {
            float u = normalized.x * imageSize.x;
            float v = normalized.y * imageSize.y;
            float x = (u - intrinsics.z) / intrinsics.x;
            float y = (v - intrinsics.w) / intrinsics.y;
            // image y points down, Unity camera y points up
            return new Vector3(x, -y, 1f).normalized;
        }

        /// <summary>
        /// Camera motion between the capture time and now, in Unity camera coordinates of the RGB camera. Identity when
        /// pose tracking is off (the camera is then treated as fixed) or the VIO poses are not known.
        /// </summary>
        public static Matrix4x4 FrameToNow(double captureTime, bool poseTracking)
        {
            if (poseTracking && Vio.CameraPoses.TryGet(captureTime, out Matrix4x4 cameraAtFrame) &&
                Vio.CameraPoses.TryGetLatest(out _, out Matrix4x4 cameraNow))
            {
                return cameraNow.inverse * cameraAtFrame;
            }
            return Matrix4x4.identity;
        }

        /// <summary>A point in the RGB camera's Unity camera coordinates at capture time, in world coordinates now</summary>
        public static Vector3 CameraPointToWorld(Transform cameraObject, Quaternion inverseRotationOffset,
            Matrix4x4 rgbToOutput, Matrix4x4 frameToNow, Vector3 cameraPoint)
        {
            Vector3 local = inverseRotationOffset * rgbToOutput.MultiplyPoint3x4(frameToNow.MultiplyPoint3x4(cameraPoint));
            return cameraObject.TransformPoint(local);
        }

        /// <summary>The PoseProvider adds a rotation offset to the camera object (but not in BNO mode)</summary>
        public static Quaternion InverseRotationOffset(PoseProvider poseProvider)
        {
            if (poseProvider != null && !poseProvider.UseOrientationFromBNO)
            {
                return Quaternion.Inverse(Quaternion.Euler(poseProvider.rotationOffset));
            }
            return Quaternion.identity;
        }

        /// <summary>RGB camera to VIO output pose, identity until the VIO knows it</summary>
        public static Matrix4x4 RgbToOutput()
        {
            return Vio.RgbToOutputKnown ? Vio.RgbToOutput : Matrix4x4.identity;
        }
    }
}

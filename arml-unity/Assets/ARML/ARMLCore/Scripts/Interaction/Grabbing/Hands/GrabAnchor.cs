using UnityEngine;

namespace ARML.Interaction
{
    /// <summary>
    /// Where a hand-held object sits relative to the ray from the hand camera through the hand. The object keeps its
    /// distance along that ray from grab time, so an error in the hand's depth (which only slides the hand along the
    /// ray) does not move it; moving the hand across the camera image moves it across.
    /// </summary>
    public readonly struct GrabAnchor
    {
        private const float MinRayLength = 1e-4f;

        /// <summary>Distance of the object along the ray at grab time</summary>
        public readonly float Distance;

        /// <summary>Offset of the object from its point on the ray, in camera space (rotates with the camera)</summary>
        public readonly Vector3 LocalOffset;

        private GrabAnchor(float distance, Vector3 localOffset)
        {
            Distance = distance;
            LocalOffset = localOffset;
        }

        public static GrabAnchor Create(Vector3 rayOrigin, Quaternion cameraRotation, Vector3 grabPoint, Vector3 objectPosition)
        {
            Vector3 ray = grabPoint - rayOrigin;
            if (ray.sqrMagnitude < MinRayLength * MinRayLength)
            {
                // No usable direction: hold the object where it is, relative to the camera
                return new GrabAnchor(0f, Quaternion.Inverse(cameraRotation) * (objectPosition - rayOrigin));
            }
            Vector3 u = ray.normalized;
            float distance = Vector3.Dot(objectPosition - rayOrigin, u);
            Vector3 offset = objectPosition - (rayOrigin + u * distance);
            return new GrabAnchor(distance, Quaternion.Inverse(cameraRotation) * offset);
        }

        /// <summary>Target position of the object for the current ray. False (target untouched) when there is no ray.</summary>
        public bool TryGetTarget(Vector3 rayOrigin, Quaternion cameraRotation, Vector3 grabPoint, out Vector3 target)
        {
            Vector3 ray = grabPoint - rayOrigin;
            if (ray.sqrMagnitude < MinRayLength * MinRayLength)
            {
                target = default;
                return false;
            }
            target = rayOrigin + ray.normalized * Distance + cameraRotation * LocalOffset;
            return true;
        }
    }
}

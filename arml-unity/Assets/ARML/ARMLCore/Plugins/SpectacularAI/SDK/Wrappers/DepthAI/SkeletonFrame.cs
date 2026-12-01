using UnityEngine;

namespace SpectacularAI.DepthAI
{
    /// <summary>
    /// The 17 joints of the MoveNet skeleton model. Left and right are the person's own: the person's left side
    /// appears on the right of the camera image when they face the camera.
    /// </summary>
    public enum SkeletonJoint
    {
        Nose = 0,
        LeftEye, RightEye, LeftEar, RightEar,
        LeftShoulder, RightShoulder, LeftElbow, RightElbow, LeftWrist, RightWrist,
        LeftHip, RightHip, LeftKnee, RightKnee, LeftAnkle, RightAnkle
    }

    /// <summary>
    /// Result of skeleton tracking (one person) for one color camera frame. Positions are in the color image.
    /// </summary>
    public sealed class SkeletonFrame
    {
        public const int JointCount = 17;

        /// <summary>Sequence number of the color frame</summary>
        public long Sequence;

        /// <summary>Capture time of the frame in seconds, same clock as VioOutput.Pose.Time</summary>
        public double Timestamp;

        /// <summary>Time from the frame arriving on the host to this result (ms)</summary>
        public double LatencyMs;

        /// <summary>True when a person was found (at least one shoulder and one hip visible)</summary>
        public bool PersonFound;

        /// <summary>Mean score of the shoulders and hips, 0..1</summary>
        public float TorsoScore;

        /// <summary>The part of the image the network looked at, normalized (may extend outside 0..1)</summary>
        public Rect Crop;

        /// <summary>Joint positions in the color image, normalized to 0..1, y pointing down</summary>
        public readonly Vector2[] ImagePositions = new Vector2[JointCount];

        /// <summary>Joint scores (confidence), 0..1</summary>
        public readonly float[] Scores = new float[JointCount];

        /// <summary>Layout of the native buffer, see sai_depthai_session_get_skeleton_frame in the native plugin</summary>
        public static SkeletonFrame Parse(long sequence, double timestamp, double latencyMs, float[] buffer, int stride)
        {
            var frame = new SkeletonFrame
            {
                Sequence = sequence,
                Timestamp = timestamp,
                LatencyMs = latencyMs,
                PersonFound = buffer[0] > 0.5f,
                TorsoScore = buffer[1],
                Crop = Rect.MinMaxRect(buffer[2], buffer[3], buffer[4], buffer[5])
            };
            for (int i = 0; i < JointCount && 6 + i * 3 + 2 < stride; i++)
            {
                frame.ImagePositions[i] = new Vector2(buffer[6 + i * 3], buffer[6 + i * 3 + 1]);
                frame.Scores[i] = buffer[6 + i * 3 + 2];
            }
            return frame;
        }
    }
}

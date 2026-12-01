using NUnit.Framework;
using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.Tests.SkeletonTracking
{
    public class SkeletonFrameTests
    {
        [Test]
        public void Parse_ReadsCropJointsAndScores()
        {
            var buffer = new float[57];
            buffer[0] = 1f;     // person found
            buffer[1] = 0.8f;   // torso score
            buffer[2] = 0.1f;   // crop x min
            buffer[3] = 0.2f;   // crop y min
            buffer[4] = 0.5f;   // crop x max
            buffer[5] = 0.9f;   // crop y max
            int wrist = 6 + (int)SkeletonJoint.LeftWrist * 3;
            buffer[wrist] = 0.3f;
            buffer[wrist + 1] = 0.4f;
            buffer[wrist + 2] = 0.7f;

            SkeletonFrame frame = SkeletonFrame.Parse(12, 3.5, 80.0, buffer, 57);

            Assert.That(frame.Sequence, Is.EqualTo(12));
            Assert.That(frame.Timestamp, Is.EqualTo(3.5));
            Assert.That(frame.LatencyMs, Is.EqualTo(80.0));
            Assert.That(frame.PersonFound, Is.True);
            Assert.That(frame.TorsoScore, Is.EqualTo(0.8f));
            Assert.That(frame.Crop.x, Is.EqualTo(0.1f).Within(1e-5f));
            Assert.That(frame.Crop.y, Is.EqualTo(0.2f).Within(1e-5f));
            Assert.That(frame.Crop.width, Is.EqualTo(0.4f).Within(1e-5f));
            Assert.That(frame.Crop.height, Is.EqualTo(0.7f).Within(1e-5f));
            Assert.That(frame.ImagePositions[(int)SkeletonJoint.LeftWrist], Is.EqualTo(new Vector2(0.3f, 0.4f)));
            Assert.That(frame.Scores[9], Is.EqualTo(0.7f));
            Assert.That(SkeletonFrame.JointCount, Is.EqualTo(17));
        }

        [Test]
        public void Parse_NoPerson()
        {
            var buffer = new float[57];
            SkeletonFrame frame = SkeletonFrame.Parse(1, 0.0, 0.0, buffer, 57);
            Assert.That(frame.PersonFound, Is.False);
        }
    }
}

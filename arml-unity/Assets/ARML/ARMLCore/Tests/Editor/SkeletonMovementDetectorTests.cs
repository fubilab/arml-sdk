using System.Collections.Generic;
using System.Linq;
using ARML.SkeletonTracking;
using NUnit.Framework;
using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.Tests.SkeletonTracking
{
    public class SkeletonMovementDetectorTests
    {
        // A standing person facing the camera, image pixels (y down). The person's right side is on the image left.
        // Shoulders y=200, hips y=400 (torso 200 px), knees y=550 (0.75 torso below the hips), wrists hanging at y=380
        // (0.9 torso below the shoulders). Defaults: arm raised above -0.35 (exit -0.55) torso lengths relative to the
        // shoulder, leg raised above -0.35 (exit -0.45) relative to its own hip.
        private static Vector2[] Standing()
        {
            var p = new Vector2[SkeletonFrame.JointCount];
            p[(int)SkeletonJoint.Nose] = new Vector2(320, 120);
            p[(int)SkeletonJoint.RightShoulder] = new Vector2(260, 200);
            p[(int)SkeletonJoint.LeftShoulder] = new Vector2(380, 200);
            p[(int)SkeletonJoint.RightElbow] = new Vector2(250, 300);
            p[(int)SkeletonJoint.LeftElbow] = new Vector2(390, 300);
            p[(int)SkeletonJoint.RightWrist] = new Vector2(260, 380);
            p[(int)SkeletonJoint.LeftWrist] = new Vector2(380, 380);
            p[(int)SkeletonJoint.RightHip] = new Vector2(280, 400);
            p[(int)SkeletonJoint.LeftHip] = new Vector2(360, 400);
            p[(int)SkeletonJoint.RightKnee] = new Vector2(280, 550);
            p[(int)SkeletonJoint.LeftKnee] = new Vector2(360, 550);
            p[(int)SkeletonJoint.RightAnkle] = new Vector2(280, 700);
            p[(int)SkeletonJoint.LeftAnkle] = new Vector2(360, 700);
            return p;
        }

        private static bool[] AllVisible()
        {
            return Enumerable.Repeat(true, SkeletonFrame.JointCount).ToArray();
        }

        private static SkeletonMovementDetector Detector()
        {
            return new SkeletonMovementDetector(new SkeletonMovementSettings());
        }

        private static List<SkeletonMovementChange> Run(SkeletonMovementDetector d, Vector2[] p, bool[] v, int times)
        {
            var all = new List<SkeletonMovementChange>();
            for (int i = 0; i < times; i++) all.AddRange(d.Update(p, v));
            return all;
        }

        private static Vector2[] Rotate90(Vector2[] p)
        {
            // rotate the whole body by 90 degrees around (320, 300): the lantern held on its side
            var c = new Vector2(320, 300);
            return p.Select(q => c + new Vector2(-(q.y - c.y), q.x - c.x)).ToArray();
        }

        [Test]
        public void ArmRaised_StartsAfterConfirmResults()
        {
            var d = Detector();
            var p = Standing();
            p[(int)SkeletonJoint.RightWrist] = new Vector2(250, 150);  // 50 px above the shoulder = 0.25 torso
            Assert.That(d.Update(p, AllVisible()), Is.Empty);
            var second = d.Update(p, AllVisible());
            Assert.That(second, Has.Exactly(1).Matches<SkeletonMovementChange>(
                c => c.Movement == SkeletonMovement.RightArmRaised && c.Started));
            Assert.That(d.IsActive(SkeletonMovement.RightArmRaised), Is.True);
            Assert.That(d.IsActive(SkeletonMovement.LeftArmRaised), Is.False);
        }

        [Test]
        public void ArmRaised_HysteresisHoldsBetweenThresholds()
        {
            var d = Detector();
            var p = Standing();
            p[(int)SkeletonJoint.RightWrist] = new Vector2(250, 150);
            Run(d, p, AllVisible(), 2);
            p[(int)SkeletonJoint.RightWrist] = new Vector2(250, 290);  // -0.45: between exit and enter
            Run(d, p, AllVisible(), 5);
            Assert.That(d.IsActive(SkeletonMovement.RightArmRaised), Is.True);
            p[(int)SkeletonJoint.RightWrist] = new Vector2(250, 340);  // -0.7: below the exit threshold
            var changes = Run(d, p, AllVisible(), 2);
            Assert.That(changes, Has.Exactly(1).Matches<SkeletonMovementChange>(
                c => c.Movement == SkeletonMovement.RightArmRaised && !c.Started));
        }

        [Test]
        public void BothArms_StartAndEnd()
        {
            var d = Detector();
            var p = Standing();
            p[(int)SkeletonJoint.RightWrist] = new Vector2(250, 150);
            p[(int)SkeletonJoint.LeftWrist] = new Vector2(390, 150);
            var started = Run(d, p, AllVisible(), 2);
            Assert.That(started.Any(c => c.Movement == SkeletonMovement.BothArmsRaised && c.Started), Is.True);
            p[(int)SkeletonJoint.LeftWrist] = new Vector2(380, 380);
            var ended = Run(d, p, AllVisible(), 2);
            Assert.That(ended.Any(c => c.Movement == SkeletonMovement.BothArmsRaised && !c.Started), Is.True);
            Assert.That(d.IsActive(SkeletonMovement.RightArmRaised), Is.True);
        }

        [Test]
        public void TiltedBody_ArmStillRecognised()
        {
            var d = Detector();
            var p = Standing();
            p[(int)SkeletonJoint.RightWrist] = new Vector2(250, 150);
            var changes = Run(d, Rotate90(p), AllVisible(), 2);
            Assert.That(changes.Any(c => c.Movement == SkeletonMovement.RightArmRaised && c.Started), Is.True);
            Assert.That(d.IsActive(SkeletonMovement.LeftArmRaised), Is.False);
        }

        [Test]
        public void LegsNotVisible_LegMovementsNeverStart_ArmsStillWork()
        {
            var d = Detector();
            var p = Standing();
            p[(int)SkeletonJoint.RightKnee] = new Vector2(280, 420);  // would be "raised" (-0.1) if it were visible
            p[(int)SkeletonJoint.RightWrist] = new Vector2(250, 150);
            var v = AllVisible();
            v[(int)SkeletonJoint.RightKnee] = false;
            v[(int)SkeletonJoint.LeftKnee] = false;
            var changes = Run(d, p, v, 4);
            Assert.That(changes.Any(c => c.Movement == SkeletonMovement.RightLegRaised), Is.False);
            Assert.That(changes.Any(c => c.Movement == SkeletonMovement.RightArmRaised && c.Started), Is.True);
            Assert.That(d.LegLifts, Is.EqualTo(0));
        }

        [Test]
        public void LegLifts_CountsEachRaise()
        {
            var d = Detector();
            var down = Standing();
            var leftUp = Standing();
            leftUp[(int)SkeletonJoint.LeftKnee] = new Vector2(360, 430);   // 0.15 torso below its hip
            var rightUp = Standing();
            rightUp[(int)SkeletonJoint.RightKnee] = new Vector2(280, 430);
            foreach (var stance in new[] { leftUp, down, rightUp, down, leftUp, down })
            {
                Run(d, stance, AllVisible(), 2);
            }
            Assert.That(d.LegLifts, Is.EqualTo(3));
        }

        [Test]
        public void LegHiddenBriefly_StaysRaised()
        {
            // under white projection the knee confidence drops below the threshold for a few results at a time
            var d = Detector();
            var p = Standing();
            p[(int)SkeletonJoint.LeftKnee] = new Vector2(360, 430);
            Run(d, p, AllVisible(), 2);
            var v = AllVisible();
            v[(int)SkeletonJoint.LeftKnee] = false;
            var changes = Run(d, p, v, new SkeletonMovementSettings().hiddenHoldResults);
            Assert.That(changes, Is.Empty);
            Assert.That(d.IsActive(SkeletonMovement.LeftLegRaised), Is.True);
        }

        [Test]
        public void LegHiddenLong_Ends()
        {
            var settings = new SkeletonMovementSettings();
            var d = Detector();
            var p = Standing();
            p[(int)SkeletonJoint.LeftKnee] = new Vector2(360, 430);
            Run(d, p, AllVisible(), 2);
            var v = AllVisible();
            v[(int)SkeletonJoint.LeftKnee] = false;
            var changes = Run(d, p, v, settings.hiddenHoldResults + settings.confirmResults);
            Assert.That(changes.Any(c => c.Movement == SkeletonMovement.LeftLegRaised && !c.Started), Is.True);
        }

        [Test]
        public void LegFlickeringVisibility_CountsOneLift()
        {
            var d = Detector();
            var up = Standing();
            up[(int)SkeletonJoint.LeftKnee] = new Vector2(360, 430);
            var hidden = AllVisible();
            hidden[(int)SkeletonJoint.LeftKnee] = false;
            for (int i = 0; i < 12; i++) d.Update(up, i % 2 == 0 ? AllVisible() : hidden);
            Run(d, Standing(), AllVisible(), 2);
            Assert.That(d.LegLifts, Is.EqualTo(1));
            Assert.That(d.IsActive(SkeletonMovement.LeftLegRaised), Is.False);
        }

        [Test]
        public void ArmRaisedSidewaysToShoulderHeight_Starts()
        {
            // Arms out sideways: the wrist level with the shoulder (measured on a recording on the ARML: -0.1 .. 0.0)
            var d = Detector();
            var p = Standing();
            p[(int)SkeletonJoint.RightElbow] = new Vector2(180, 200);
            p[(int)SkeletonJoint.RightWrist] = new Vector2(100, 205);
            var changes = Run(d, p, AllVisible(), 2);
            Assert.That(changes.Any(c => c.Movement == SkeletonMovement.RightArmRaised && c.Started), Is.True);
        }

        [Test]
        public void StandingStill_NothingStarts()
        {
            var d = Detector();
            Assert.That(Run(d, Standing(), AllVisible(), 10), Is.Empty);
        }

        [Test]
        public void LegRaised_OtherKneeHidden_StillStarts()
        {
            // the raised leg hides the standing knee (seen on the ARML: its score drops below 0.3)
            var d = Detector();
            var p = Standing();
            p[(int)SkeletonJoint.RightKnee] = new Vector2(280, 430);
            var v = AllVisible();
            v[(int)SkeletonJoint.LeftKnee] = false;
            var changes = Run(d, p, v, 2);
            Assert.That(changes.Any(c => c.Movement == SkeletonMovement.RightLegRaised && c.Started), Is.True);
        }

        [TestCase(0.5f, 0.5f, 0.9f, true)]
        [TestCase(0.5f, 0.5f, 0.2f, false)]
        [TestCase(0.5f, -0.05f, 0.9f, false)]
        [TestCase(1.02f, 0.5f, 0.9f, false)]
        public void JointVisible_NeedsScoreAndInsideImage(float x, float y, float score, bool expected)
        {
            Assert.That(SkeletonTracker.IsJointVisible(new Vector2(x, y), score, 0.3f), Is.EqualTo(expected));
        }

        [Test]
        public void Reset_ForgetsActiveMovements()
        {
            var d = Detector();
            var p = Standing();
            p[(int)SkeletonJoint.RightWrist] = new Vector2(250, 150);
            Run(d, p, AllVisible(), 2);
            d.Reset();
            Assert.That(d.IsActive(SkeletonMovement.RightArmRaised), Is.False);
        }
    }
}

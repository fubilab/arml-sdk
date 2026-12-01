using ARML.HandTracking;
using NUnit.Framework;

namespace ARML.Tests.SkeletonTracking
{
    public class SectionBackgroundTests
    {
        // hands are the sensitive tracker under projected light (shadow of the hand), so they win when both run
        [TestCase(true, false, ProjectionBackground.Black)]
        [TestCase(true, true, ProjectionBackground.Black)]
        [TestCase(false, true, ProjectionBackground.White)]
        [TestCase(false, false, ProjectionBackground.White)]
        public void SectionBackground(bool handsOn, bool skeletonOn, ProjectionBackground expected)
        {
            Assert.That(HandTrackingDebugOverlay.SectionBackground(handsOn, skeletonOn,
                ProjectionBackground.Black, ProjectionBackground.White), Is.EqualTo(expected));
        }
    }
}

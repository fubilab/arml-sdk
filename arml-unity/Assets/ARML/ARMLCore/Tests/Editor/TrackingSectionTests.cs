using ARML.Tracking;
using NUnit.Framework;

namespace ARML.Tests.SkeletonTracking
{
    public class TrackingSectionTests
    {
        [TestCase(TrackingMode.None, false, false)]
        [TestCase(TrackingMode.Hands, true, false)]
        [TestCase(TrackingMode.Skeleton, false, true)]
        [TestCase(TrackingMode.Both, true, true)]
        public void ToSwitches(TrackingMode mode, bool hands, bool skeleton)
        {
            var switches = TrackingSection.ToSwitches(mode);
            Assert.That(switches.hands, Is.EqualTo(hands));
            Assert.That(switches.skeleton, Is.EqualTo(skeleton));
        }
    }
}

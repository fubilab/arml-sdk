using NUnit.Framework;
using SpectacularAI.DepthAI;

namespace ARML.Tests.SkeletonTracking
{
    public class TrackingSwitchesTests
    {
        [Test]
        public void NotBuiltIn_RequestIgnored()
        {
            var switches = new TrackingSwitches(true, false);
            Assert.DoesNotThrow(() => switches.Set(false, true));
            Assert.That(switches.SkeletonOn, Is.False);
            Assert.That(switches.HandsOn, Is.False);
            Assert.That(switches.SkeletonRequested, Is.True);
        }

        [Test]
        public void RequestBeforeBuild_AppliesAfterRebuild()
        {
            var switches = new TrackingSwitches(false, false);
            switches.Set(false, true);
            switches.Rebuild(true, true);
            Assert.That(switches.SkeletonOn, Is.True);
            Assert.That(switches.HandsOn, Is.False);
        }

        [Test]
        public void Set_ReturnsTrueOnlyOnChange()
        {
            var switches = new TrackingSwitches(true, true);
            switches.Set(true, false);
            Assert.That(switches.Set(true, false), Is.False);
            Assert.That(switches.Set(false, true), Is.True);
        }

        [Test]
        public void Set_NotBuiltInPart_DoesNotCountAsChange()
        {
            var switches = new TrackingSwitches(true, false);
            switches.Set(true, false);
            Assert.That(switches.Set(true, true), Is.False);
        }

        [Test]
        public void BothOn_WhenBothBuiltInAndRequested()
        {
            var switches = new TrackingSwitches(true, true);
            switches.Set(true, true);
            Assert.That(switches.BothOn, Is.True);
            switches.Set(true, false);
            Assert.That(switches.BothOn, Is.False);
            var handsOnly = new TrackingSwitches(true, false);
            handsOnly.Set(true, true);
            Assert.That(handsOnly.BothOn, Is.False);
        }
    }
}

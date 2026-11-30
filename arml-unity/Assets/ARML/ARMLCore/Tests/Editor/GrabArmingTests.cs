using ARML.Interaction;
using NUnit.Framework;

namespace ARML.Tests.Interaction
{
    public class GrabArmingTests
    {
        private GrabArming<string> _arming;

        [SetUp]
        public void SetUp()
        {
            _arming = new GrabArming<string>();
        }

        private string U(bool raw, bool stable, string hovered, bool tracked = true)
        {
            return _arming.Update(tracked, raw, stable, hovered);
        }

        [Test]
        public void OnsetOverCube_HandDriftsOff_StillGrabs()
        {
            U(false, false, "cube");
            Assert.IsNull(U(true, false, null));
            Assert.IsNull(U(true, false, null));
            Assert.AreEqual("cube", U(true, true, null));
        }

        [Test]
        public void ReturnsOnlyOnce()
        {
            U(false, false, "cube");
            U(true, false, "cube");
            Assert.AreEqual("cube", U(true, true, "cube"));
            Assert.IsNull(U(true, true, "cube"));
        }

        [Test]
        public void ClosedHandSweptOntoCube_NoGrab()
        {
            U(false, false, null);
            U(true, false, null);
            Assert.IsNull(U(true, true, null));
            Assert.IsNull(U(true, true, "cube"));
        }

        [Test]
        public void OpenAgain_Rearms()
        {
            U(false, false, "cube");
            U(true, false, "cube");
            U(true, true, "cube");
            U(false, false, "cube");
            U(true, false, "cube");
            Assert.AreEqual("cube", U(true, true, "cube"));
        }

        [Test]
        public void LostHand_Resets()
        {
            U(false, false, "cube");
            U(true, false, "cube");
            U(false, false, null, tracked: false);
            Assert.IsNull(U(true, true, null));
        }
    
        [Test]
        public void ResetBlockingUntilOpen_StableAlreadyGrab_NoGrab()
        {
            _arming.Reset(blockUntilOpen: true);
            Assert.IsNull(U(true, true, "cube"));
            Assert.IsNull(U(true, true, "cube"));
        }

        [Test]
        public void ResetBlockingUntilOpen_OpenThenGesture_Grabs()
        {
            _arming.Reset(blockUntilOpen: true);
            U(true, true, "cube");
            U(false, false, "cube");
            U(true, false, "cube");
            Assert.AreEqual("cube", U(true, true, "cube"));
        }
    }
}

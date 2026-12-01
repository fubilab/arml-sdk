namespace SpectacularAI.DepthAI
{
    /// <summary>
    /// Which trackers (hands, skeleton) should run, as requested by the experience, and which of them actually can:
    /// a tracker runs only when it is built into the session (Vio.EnableHandTracking / EnableSkeletonTracking).
    /// Requests are kept across session restarts.
    /// </summary>
    public sealed class TrackingSwitches
    {
        private bool _handsBuiltIn;
        private bool _skeletonBuiltIn;

        public TrackingSwitches(bool handsBuiltIn, bool skeletonBuiltIn)
        {
            _handsBuiltIn = handsBuiltIn;
            _skeletonBuiltIn = skeletonBuiltIn;
        }

        public bool HandsRequested { get; private set; }
        public bool SkeletonRequested { get; private set; }

        public bool HandsOn { get { return HandsRequested && _handsBuiltIn; } }
        public bool SkeletonOn { get { return SkeletonRequested && _skeletonBuiltIn; } }

        /// <summary>Both trackers run at once (experimental: the camera's networks may stall)</summary>
        public bool BothOn { get { return HandsOn && SkeletonOn; } }

        /// <summary>Stores the requests. True when what actually runs changed.</summary>
        public bool Set(bool hands, bool skeleton)
        {
            bool handsBefore = HandsOn, skeletonBefore = SkeletonOn;
            HandsRequested = hands;
            SkeletonRequested = skeleton;
            return HandsOn != handsBefore || SkeletonOn != skeletonBefore;
        }

        /// <summary>A (new) session with these trackers built in. The requests are kept.</summary>
        public void Rebuild(bool handsBuiltIn, bool skeletonBuiltIn)
        {
            _handsBuiltIn = handsBuiltIn;
            _skeletonBuiltIn = skeletonBuiltIn;
        }
    }
}

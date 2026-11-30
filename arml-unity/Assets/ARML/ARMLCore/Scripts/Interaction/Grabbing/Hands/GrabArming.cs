namespace ARML.Interaction
{
    /// <summary>
    /// Decides what a hand grabs when its grab gesture is confirmed. Only a gesture that starts on an object grabs it:
    /// the target is the object the open hand pointed at when the raw gesture first appeared, because the stable gesture
    /// is confirmed a few results later and the hand moves a little while closing. A hand that is already closed when it
    /// reaches an object does not grab it. One per hand, used while nothing is held.
    /// </summary>
    public sealed class GrabArming<T> where T : class
    {
        private T _lastOpenHover;
        private T _armed;
        private bool _isArmed;
        private bool _wasStable;
        private bool _consumed;

        /// <summary>
        /// Returns the object to grab exactly once, on the frame the stable gesture turns into a grab gesture; null
        /// otherwise (also when the gesture did not start on an object).
        /// </summary>
        public T Update(bool tracked, bool rawIsGrab, bool stableIsGrab, T hovered)
        {
            if (!tracked)
            {
                Reset();
                return null;
            }

            if (!rawIsGrab && !stableIsGrab)
            {
                Reset();
                _lastOpenHover = hovered;
                return null;
            }

            if (!_isArmed)
            {
                _armed = _lastOpenHover ?? hovered;
                _isArmed = true;
            }

            T result = null;
            if (stableIsGrab && !_wasStable && !_consumed)
            {
                _consumed = true;
                result = _armed;
            }
            _wasStable = stableIsGrab;
            return result;
        }

        /// <summary>
        /// Forgets the hand's state. With blockUntilOpen, nothing is grabbed until the hand was open again (used after a
        /// grab or release, so a hand that still holds the gesture does not grab whatever it points at).
        /// </summary>
        public void Reset(bool blockUntilOpen = false)
        {
            _lastOpenHover = null;
            _armed = null;
            _isArmed = false;
            _wasStable = false;
            _consumed = blockUntilOpen;
        }
    }
}

namespace Telementor.Overlay
{
    /// <summary>
    /// Recognizes a right-click on the locked overlay from the state of the mouse. The overlay gets no mouse
    /// messages then, and the click reaches the sim as well.
    /// </summary>
    public sealed class RightClick
    {
        private bool _wasDown = true; // a button already held at the start doesn't count
        private bool _started;

        /// <param name="down">The right button is held.</param>
        /// <param name="over">The mouse is on the overlay, where a click may open the menu.</param>
        /// <returns>True once, when the button is released after being pressed and released on the overlay.</returns>
        public bool Update(bool down, bool over)
        {
            bool pressed = down && !_wasDown, released = !down && _wasDown;
            _wasDown = down;
            if (pressed) _started = over;
            else if (!over) _started = false;
            if (!released || !_started) return false;
            _started = false;
            return true;
        }
    }
}

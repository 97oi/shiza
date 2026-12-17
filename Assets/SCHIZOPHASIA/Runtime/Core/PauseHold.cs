namespace Schizophasia
{
    public sealed class PauseHold
    {
        private double? pressedAt;
        private bool waitForRelease;

        public bool Update(bool pressed, bool canPause, double now, double duration)
        {
            if (!pressed)
            {
                pressedAt = null;
                waitForRelease = false;
                return false;
            }

            // Удержание, начавшееся вне раунда, не должно сработать после продолжения.
            if (!canPause)
            {
                waitForRelease = true;
                return false;
            }
            if (waitForRelease)
                return false;

            if (!pressedAt.HasValue)
                pressedAt = now;
            if (now - pressedAt.Value < duration)
                return false;

            waitForRelease = true;
            return true;
        }
    }
}

namespace Schizophasia
{
    public sealed class PuzzleAnswerGate
    {
        private string candidate;
        private string answer;
        private bool fromWatch;
        private double openedAt;
        private const double Delay = 0.25;
        private const double Timeout = 5;

        public void Clear() => candidate = null;

        public void CancelWatch()
        {
            if (fromWatch)
                Clear();
        }

        public bool IsPending(string id, string value, double now)
        {
            return candidate != null && id == candidate && value == answer && now - openedAt <= Timeout;
        }

        public bool Press(string id, string value, bool watch, double now)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(value))
            {
                Clear();
                return false;
            }
            if (IsPending(id, value, now) && watch == fromWatch)
            {
                if (now - openedAt < Delay)
                    return false;
                Clear();
                return true;
            }
            candidate = id;
            answer = value;
            fromWatch = watch;
            openedAt = now;
            return false;
        }
    }
}

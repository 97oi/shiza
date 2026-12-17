using System;

namespace Schizophasia
{
    public sealed class TimerModel
    {
        private readonly double duration;
        private double sampledAt;
        private bool running;

        public TimerModel(double duration)
        {
            if (!(duration > 0) || double.IsInfinity(duration))
                throw new ArgumentOutOfRangeException(nameof(duration));
            this.duration = duration;
        }

        public double ActiveElapsed { get; private set; }
        public double Duration => duration;
        public double PenaltySeconds { get; private set; }
        public double Remaining => Math.Max(0, duration - ActiveElapsed - PenaltySeconds);

        internal void Resume(double now)
        {
            sampledAt = now;
            running = true;
        }

        internal void Sample(double now)
        {
            if (!running || now <= sampledAt)
                return;

            ActiveElapsed += Math.Min(Remaining, now - sampledAt);
            sampledAt = now;
        }

        internal void Pause(double now)
        {
            Sample(now);
            running = false;
        }

        internal void ApplyPenalty(double seconds)
        {
            PenaltySeconds += Math.Min(Remaining, seconds);
        }
    }
}

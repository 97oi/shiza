using System;

namespace Schizophasia
{
    public sealed class HorrorTimeline
    {
        private double reliefUntil;
        public int Stage { get; private set; }
        public float Decay { get; private set; }
        public float Intensity { get; private set; }
        public bool InRelief { get; private set; }

        public void Solve(double activeSeconds) => reliefUntil = activeSeconds + 40;

        public void Update(double activeSeconds, double duration)
        {
            double elapsed = activeSeconds * 600 / Math.Max(1, duration);
            Stage = elapsed >= 480 ? 3 : elapsed >= 300 ? 2 : elapsed >= 120 ? 1 : 0;
            double start = Stage == 3 ? 480 : Stage == 2 ? 300 : Stage == 1 ? 120 : 0;
            Decay = (Stage + (float)Math.Clamp((elapsed - start) / 18, 0, 1)) / 4f;
            InRelief = activeSeconds < reliefUntil;
            double sinceRelief = activeSeconds - (reliefUntil - 40);
            float relief = reliefUntil == 0 ? 0 : (float)Math.Clamp(Math.Min(sinceRelief / 1.5, (reliefUntil - activeSeconds) / 7), 0, 1);
            Intensity = (0.25f + 0.75f * Decay) * (1f - 0.70f * relief);
        }
    }
}

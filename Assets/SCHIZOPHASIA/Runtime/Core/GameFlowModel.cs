using System;
using System.Collections.Generic;

namespace Schizophasia
{
    public enum GameState { MainMenu, RoomSetup, Ready, Playing, Paused, Victory, Defeat, Interrupted, Results }
    public enum PauseReason { Manual, Focus, Tracking, Boundary, SystemBoundary }
    public enum AnswerOutcome { GenuineSolved, FalseRejected, Incorrect }

    public sealed class GameFlowModel
    {
        private readonly HashSet<string> confirmedEvents = new HashSet<string>(StringComparer.Ordinal);
        private readonly double duration;
        private readonly int penaltySeconds;

        public GameFlowModel(double duration, int penaltySeconds, int requiredSolutions)
        {
            if (penaltySeconds <= 0 || requiredSolutions <= 0)
                throw new ArgumentOutOfRangeException(penaltySeconds <= 0 ? nameof(penaltySeconds) : nameof(requiredSolutions));

            this.duration = duration;
            this.penaltySeconds = penaltySeconds;
            RequiredSolutions = requiredSolutions;
            Clock = new TimerModel(duration);
        }

        public event Action StateChanged;
        public GameState State { get; private set; }
        public GameState? Outcome { get; private set; }
        public PauseReason PauseCause { get; private set; }
        public TimerModel Clock { get; private set; }
        public int RequiredSolutions { get; }
        public int Solved { get; private set; }
        public int Rejected { get; private set; }
        public int Errors { get; private set; }
        public bool IsDebugRound { get; private set; }
        public bool IsEnding => State == GameState.Victory || State == GameState.Defeat || State == GameState.Interrupted;

        public bool BeginSetup()
        {
            if (State != GameState.MainMenu && State != GameState.Results)
                return false;

            Clock = new TimerModel(duration);
            Solved = Rejected = Errors = 0;
            Outcome = null;
            IsDebugRound = false;
            confirmedEvents.Clear();
            return Transition(GameState.RoomSetup);
        }

        public bool ConfirmRoom(bool debugRound)
        {
            if (State != GameState.RoomSetup)
                return false;

            IsDebugRound = debugRound;
            return Transition(GameState.Ready);
        }

        public bool ReturnToSetup()
        {
            if (State != GameState.Ready)
                return false;

            IsDebugRound = false;
            return Transition(GameState.RoomSetup);
        }

        public bool ReturnToMenu()
        {
            if (State != GameState.RoomSetup && State != GameState.Results)
                return false;

            return Transition(GameState.MainMenu);
        }

        public bool Start(double now)
        {
            if (State != GameState.Ready)
                return false;

            Clock.Resume(now);
            return Transition(GameState.Playing);
        }

        public void Tick(double now)
        {
            if (State != GameState.Playing)
                return;

            Clock.Sample(now);
            if (Clock.Remaining <= 0)
                Finish(GameState.Defeat, now);
        }

        public bool Pause(PauseReason reason, double now)
        {
            Tick(now);
            if (State != GameState.Playing)
                return false;

            Clock.Pause(now);
            PauseCause = reason;
            return Transition(GameState.Paused);
        }

        public bool Resume(double now)
        {
            if (State != GameState.Paused)
                return false;

            Clock.Resume(now);
            return Transition(GameState.Playing);
        }

        public bool Interrupt(double now)
        {
            if (State != GameState.Playing && State != GameState.Paused)
                return false;

            Tick(now);
            return !IsEnding && Finish(GameState.Interrupted, now);
        }

        public bool Submit(string eventId, AnswerOutcome answer, double now)
        {
            Tick(now);
            if (State != GameState.Playing || string.IsNullOrWhiteSpace(eventId) ||
                !Enum.IsDefined(typeof(AnswerOutcome), answer) || !confirmedEvents.Add(eventId))
                return false;

            switch (answer)
            {
                case AnswerOutcome.GenuineSolved:
                    Solved++;
                    if (Solved == RequiredSolutions)
                        Finish(GameState.Victory, now);
                    break;
                case AnswerOutcome.FalseRejected:
                    Rejected++;
                    break;
                case AnswerOutcome.Incorrect:
                    Errors++;
                    Clock.ApplyPenalty(penaltySeconds);
                    if (Clock.Remaining <= 0)
                        Finish(GameState.Defeat, now);
                    break;
            }

            return true;
        }

        public bool ShowResults()
        {
            return IsEnding && Transition(GameState.Results);
        }

        private bool Finish(GameState outcome, double now)
        {
            Clock.Pause(now);
            Outcome = outcome;
            return Transition(outcome);
        }

        private bool Transition(GameState next)
        {
            State = next;
            StateChanged?.Invoke();
            return true;
        }
    }
}

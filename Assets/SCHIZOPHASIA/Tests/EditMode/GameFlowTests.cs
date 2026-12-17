using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class GameFlowTests
    {
        private GameFlowModel flow;

        [SetUp]
        public void SetUp() => flow = new GameFlowModel(600, 30, 5);

        [Test]
        public void RequiresSetupAndReadyBeforeStart()
        {
            Assert.That(flow.Start(0), Is.False);
            Assert.That(flow.ConfirmRoom(true), Is.False);
            Assert.That(flow.BeginSetup(), Is.True);
            Assert.That(flow.Start(0), Is.False);
            Assert.That(flow.ConfirmRoom(true), Is.True);
            Assert.That(flow.ReturnToSetup(), Is.True);
            Assert.That(flow.Start(0), Is.False);
            Assert.That(flow.ConfirmRoom(true), Is.True);
            Assert.That(flow.Start(0), Is.True);
            Assert.That(flow.BeginSetup(), Is.False);
        }

        [Test]
        public void OneActiveSecondAndThirtySecondPenaltyAreSeparate()
        {
            Begin();
            Assert.That(flow.Clock.Remaining, Is.EqualTo(600));
            flow.Tick(1);
            Assert.That(flow.Clock.Remaining, Is.EqualTo(599));
            Assert.That(flow.Submit("one", AnswerOutcome.Incorrect, 1), Is.True);
            Assert.That(flow.Clock.ActiveElapsed, Is.EqualTo(1));
            Assert.That(flow.Clock.Remaining, Is.EqualTo(569));
        }

        [Test]
        public void PauseSuspendsClockAndRejectsAnswersUntilExplicitResume()
        {
            Begin();
            Assert.That(flow.Pause(PauseReason.Tracking, 1), Is.True);
            flow.Tick(101);
            Assert.That(flow.State, Is.EqualTo(GameState.Paused));
            Assert.That(flow.PauseCause, Is.EqualTo(PauseReason.Tracking));
            Assert.That(flow.Submit("one", AnswerOutcome.Incorrect, 101), Is.False);
            Assert.That(flow.Clock.Remaining, Is.EqualTo(599));
            Assert.That(flow.Resume(101), Is.True);
            flow.Tick(102);
            Assert.That(flow.Clock.Remaining, Is.EqualTo(598));
        }

        [Test]
        public void DuplicateConfirmationDoesNotChargeTwice()
        {
            Begin();
            Assert.That(flow.Submit("same", AnswerOutcome.Incorrect, 0), Is.True);
            Assert.That(flow.Submit("same", AnswerOutcome.Incorrect, 0), Is.False);
            Assert.That(flow.Errors, Is.EqualTo(1));
            Assert.That(flow.Clock.PenaltySeconds, Is.EqualTo(30));
        }

        [Test]
        public void TimeoutAtExactDeadlineWinsOverLastAnswerAndFiresOnce()
        {
            Begin();
            for (int i = 0; i < 4; i++)
                Assert.That(flow.Submit($"solved-{i}", AnswerOutcome.GenuineSolved, 0), Is.True);

            int ended = 0;
            flow.StateChanged += () => { if (flow.IsEnding) ended++; };
            Assert.That(flow.Submit("last", AnswerOutcome.GenuineSolved, 600), Is.False);
            flow.Tick(601);
            Assert.That(flow.Outcome, Is.EqualTo(GameState.Defeat));
            Assert.That(flow.Solved, Is.EqualTo(4));
            Assert.That(flow.Clock.Remaining, Is.Zero);
            Assert.That(ended, Is.EqualTo(1));
            Assert.That(flow.ShowResults(), Is.True);
            Assert.That(flow.ShowResults(), Is.False);
        }

        [Test]
        public void PenaltyNeverMakesRemainingNegative()
        {
            Begin();
            Assert.That(flow.Submit("late", AnswerOutcome.Incorrect, 595), Is.True);
            Assert.That(flow.Clock.Remaining, Is.Zero);
            Assert.That(flow.Clock.PenaltySeconds, Is.EqualTo(5));
            Assert.That(flow.Clock.ActiveElapsed, Is.EqualTo(595));
            Assert.That(flow.Outcome, Is.EqualTo(GameState.Defeat));
        }

        [Test]
        public void VictoryDoesNotRequireFalsePuzzlesAndRetryRequiresNewSetup()
        {
            Begin();
            for (int i = 0; i < 5; i++)
                Assert.That(flow.Submit($"solved-{i}", AnswerOutcome.GenuineSolved, 1), Is.True);

            Assert.That(flow.Outcome, Is.EqualTo(GameState.Victory));
            Assert.That(flow.Rejected, Is.Zero);
            Assert.That(flow.ShowResults(), Is.True);
            Assert.That(flow.BeginSetup(), Is.True);
            Assert.That(flow.Outcome, Is.Null);
            Assert.That(flow.Solved, Is.Zero);
            Assert.That(flow.Clock.Remaining, Is.EqualTo(600));
            Assert.That(flow.Start(2), Is.False);
        }

        [Test]
        public void InterruptPreservesPausedTimeAndResults()
        {
            Begin();
            flow.Pause(PauseReason.Manual, 5);
            Assert.That(flow.Interrupt(20), Is.True);
            Assert.That(flow.Interrupt(21), Is.False);
            Assert.That(flow.Outcome, Is.EqualTo(GameState.Interrupted));
            Assert.That(flow.Clock.ActiveElapsed, Is.EqualTo(5));
            Assert.That(flow.ShowResults(), Is.True);
            Assert.That(flow.ReturnToMenu(), Is.True);
        }

        [Test]
        public void TimeoutWithoutAnAnswerStopsClockAndKeepsOneResult()
        {
            Begin();
            flow.Tick(700);
            Assert.That(flow.State, Is.EqualTo(GameState.Defeat));
            Assert.That(flow.ShowResults(), Is.True);
            Assert.That(flow.Interrupt(701), Is.False);
            Assert.That(flow.Resume(702), Is.False);
            flow.Tick(703);
            Assert.That(flow.Outcome, Is.EqualTo(GameState.Defeat));
            Assert.That(flow.Clock.ActiveElapsed, Is.EqualTo(600));
            Assert.That(flow.Clock.Remaining, Is.Zero);
        }

        [Test]
        public void MenuThenNewAttemptClearsCountersPenaltyAndConfirmationIds()
        {
            Begin();
            flow.Submit("same", AnswerOutcome.Incorrect, 1);
            flow.Submit("solved", AnswerOutcome.GenuineSolved, 2);
            flow.Submit("decoy", AnswerOutcome.FalseRejected, 3);
            Assert.That(flow.Interrupt(4), Is.True);
            Assert.That(flow.ShowResults(), Is.True);
            Assert.That(flow.ReturnToMenu(), Is.True);
            Assert.That(flow.BeginSetup(), Is.True);
            Assert.That(flow.State, Is.EqualTo(GameState.RoomSetup));
            Assert.That(flow.Outcome, Is.Null);
            Assert.That(flow.Solved + flow.Rejected + flow.Errors, Is.Zero);
            Assert.That(flow.Clock.PenaltySeconds, Is.Zero);
            Assert.That(flow.Clock.Remaining, Is.EqualTo(600));
            Assert.That(flow.ConfirmRoom(false), Is.True);
            Assert.That(flow.Start(6), Is.True);
            Assert.That(flow.Submit("same", AnswerOutcome.Incorrect, 7), Is.True);
        }

        private void Begin()
        {
            Assert.That(flow.BeginSetup(), Is.True);
            Assert.That(flow.ConfirmRoom(true), Is.True);
            Assert.That(flow.Start(0), Is.True);
        }
    }
}

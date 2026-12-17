using System;
using System.Linq;
using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class PuzzleRoundTests
    {
        private GameFlowModel flow;

        private static PuzzleDefinition[] Bank() => Enumerable.Range(1, 10)
            .Select(i => (PuzzleDefinition)new NumericSequencePuzzle(i.ToString(), i, 2, new[] { i > 7 ? i + 7 : i + 6, i + 8, i + 9 })).ToArray();

        private PuzzleRound Prepare(int slots = 3, double duration = 600, int seed = 41)
        {
            flow = new GameFlowModel(duration, 30, 5);
            flow.BeginSetup();
            flow.ConfirmRoom(false);
            return new PuzzleRound(flow, seed, slots, Bank());
        }

        private void Start(PuzzleRound round)
        {
            flow.Start(0);
            round.FillSlots();
        }

        private static PuzzleInstance Active(PuzzleRound round, bool genuine) =>
            round.Puzzles.First(p => p.Slot.HasValue && (int.Parse(p.Definition.TemplateId) <= 7) == genuine);

        private static string Correct(PuzzleInstance puzzle) => (int.Parse(puzzle.Definition.TemplateId) + 6).ToString();

        [Test]
        public void DiscoveredTaskCanBeReadBeforeSolvingWithoutPenalty()
        {
            var round = Prepare(1);
            Start(round);
            var puzzle = Active(round, true);

            Assert.That(round.Inspect(puzzle), Is.True);
            Assert.That(puzzle.Status, Is.EqualTo(PuzzleStatus.Inspected));
            Assert.That(round.Confirm(puzzle, "preview", PuzzleDecision.Answer, "999", 0), Is.Null);
            Assert.That(flow.Errors, Is.Zero);
            Assert.That(flow.Clock.PenaltySeconds, Is.Zero);

            Assert.That(round.BeginSolving(puzzle), Is.True);
            Assert.That(round.Confirm(puzzle, "confirm", PuzzleDecision.Answer, "999", 0), Is.EqualTo(AnswerOutcome.Incorrect));
            Assert.That(flow.Clock.PenaltySeconds, Is.EqualTo(30));
        }

        [Test]
        public void SeedSelectsSevenDistinctTasksAndNoTasksAppearBeforeStart()
        {
            var first = Prepare(6);
            first.FillSlots();
            Assert.That(first.Puzzles.All(p => p.Status == PuzzleStatus.Pending), Is.True);
            var second = Prepare(6);
            Assert.That(second.Puzzles.Select(p => p.Definition.TemplateId),
                Is.EqualTo(first.Puzzles.Select(p => p.Definition.TemplateId)));
            Assert.That(second.AttemptId, Is.Not.EqualTo(first.AttemptId));
            Assert.That(second.Puzzles.Select(p => p.Id).Distinct().Count(), Is.EqualTo(7));
            Assert.That(second.Puzzles.Count(p => int.Parse(p.Definition.TemplateId) <= 7), Is.EqualTo(5));
            Start(second);
            Assert.That(second.Puzzles.Count(p => p.Slot.HasValue), Is.EqualTo(3));
        }

        [Test]
        public void OneSlotCanOfferOptionalFalseTaskWithoutLosingDiscoveredGenuine()
        {
            var round = Prepare(1);
            Start(round);
            var genuine = Active(round, true);
            Assert.That(round.Inspect(genuine), Is.True);
            Assert.That(round.BeginSolving(genuine), Is.True);
            Assert.That(round.RotateSingleSlot(), Is.True);
            var decoy = Active(round, false);
            round.Inspect(decoy);
            Assert.That(round.Confirm(decoy, "discard", PuzzleDecision.Reject, null, 0), Is.EqualTo(AnswerOutcome.FalseRejected));
            Assert.That(decoy.Slot, Is.Null);
            Assert.That(decoy.Status, Is.EqualTo(PuzzleStatus.Rejected));
            Assert.That(genuine.Slot, Is.EqualTo(0));
            Assert.That(genuine.Status, Is.EqualTo(PuzzleStatus.Solving));
        }

        [Test]
        public void RejectingGenuineOrAnsweringFalseChargesOnceAndKeepsPuzzle()
        {
            var round = Prepare(1);
            Start(round);
            var genuine = Active(round, true);
            round.Inspect(genuine);
            Assert.That(round.Confirm(genuine, "reject", PuzzleDecision.Reject, null, 0), Is.EqualTo(AnswerOutcome.Incorrect));
            Assert.That(round.Confirm(genuine, "reject", PuzzleDecision.Reject, null, 0), Is.Null);
            Assert.That(genuine.Status, Is.EqualTo(PuzzleStatus.Inspected));
            round.RotateSingleSlot();
            var decoy = Active(round, false);
            round.Inspect(decoy);
            round.BeginSolving(decoy);
            Assert.That(round.Confirm(decoy, "answer", PuzzleDecision.Answer, Correct(decoy), 0), Is.EqualTo(AnswerOutcome.Incorrect));
            Assert.That(decoy.Slot, Is.EqualTo(0));
            Assert.That(flow.Errors, Is.EqualTo(2));
            Assert.That(flow.Clock.Remaining, Is.EqualTo(540));
        }

        [Test]
        public void FiveGenuineTasksWinWithBothFalseTasksUnsolvedAndNoDuplicateCredit()
        {
            var round = Prepare();
            Start(round);
            for (int i = 0; i < 5; i++)
            {
                var puzzle = Active(round, true);
                round.Inspect(puzzle);
                round.BeginSolving(puzzle);
                Assert.That(round.Confirm(puzzle, i.ToString(), PuzzleDecision.Answer, Correct(puzzle), i),
                    Is.EqualTo(AnswerOutcome.GenuineSolved));
                Assert.That(round.Confirm(puzzle, "repeat", PuzzleDecision.Answer, Correct(puzzle), i), Is.Null);
            }
            Assert.That(flow.Outcome, Is.EqualTo(GameState.Victory));
            Assert.That(flow.Rejected, Is.Zero);
        }

        [Test]
        public void TimeoutAtExactDeadlinePrecedesFinalCorrectAnswer()
        {
            var round = Prepare(1, duration: 10);
            Start(round);
            for (int i = 0; i < 5; i++)
            {
                var puzzle = Active(round, true);
                round.Inspect(puzzle);
                round.BeginSolving(puzzle);
                var outcome = round.Confirm(puzzle, i.ToString(), PuzzleDecision.Answer, Correct(puzzle), i == 4 ? 10 : i);
                if (i == 4) Assert.That(outcome, Is.Null);
            }
            Assert.That(flow.Outcome, Is.EqualTo(GameState.Defeat));
            Assert.That(flow.Solved, Is.EqualTo(4));
        }

        [Test]
        public void PauseBlocksConfirmationAndExpiredAttemptCannotModifyNextRound()
        {
            var round = Prepare(1, duration: 31);
            Start(round);
            var puzzle = Active(round, true);
            round.Inspect(puzzle);
            flow.Pause(PauseReason.Tracking, 1);
            Assert.That(round.Confirm(puzzle, "reject", PuzzleDecision.Reject, null, 50), Is.Null);
            flow.Resume(50);
            Assert.That(round.Confirm(puzzle, "reject", PuzzleDecision.Reject, null, 50), Is.EqualTo(AnswerOutcome.Incorrect));
            Assert.That(flow.Outcome, Is.EqualTo(GameState.Defeat));
            flow.ShowResults();
            flow.BeginSetup();
            flow.ConfirmRoom(false);
            var next = new PuzzleRound(flow, 41, 1, Bank());
            Start(next);
            Assert.That(round.Confirm(puzzle, "old", PuzzleDecision.Reject, null, 50), Is.Null);
            Assert.That(next.Confirm(puzzle, "foreign", PuzzleDecision.Reject, null, 50), Is.Null);
            Assert.That(flow.Errors, Is.Zero);
        }

        [Test]
        public void RejectsDuplicateTemplatesAndMissingDecoys()
        {
            Prepare();
            Assert.Throws<ArgumentException>(() => new PuzzleRound(flow, 41, 1, Bank().Take(5)));
            Assert.Throws<ArgumentException>(() => new PuzzleRound(flow, 41, 1, Bank().Concat(Bank())));
        }
    }
}

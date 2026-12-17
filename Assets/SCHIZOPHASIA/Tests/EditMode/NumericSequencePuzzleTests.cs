using System;
using System.Linq;
using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class NumericSequencePuzzleTests
    {
        [Test]
        public void AValidSequenceHasOneMatchingChoiceAndOtherChoicesCostOnlyOnConfirm()
        {
            var flow = new GameFlowModel(600, 30, 5);
            flow.BeginSetup();
            flow.ConfirmRoom(false);
            var genuine = Enumerable.Range(1, 5).Select(i =>
                (PuzzleDefinition)new NumericSequencePuzzle("valid-" + i, 2, 2, new[] { 13, 8, 16 }));
            var decoy = Enumerable.Range(1, 2).Select(i =>
                (PuzzleDefinition)new NumericSequencePuzzle("decoy-" + i, 2, 2, new[] { 13, 9, 16 }));
            var round = new PuzzleRound(flow, 9, 1, genuine.Concat(decoy));
            flow.Start(0);
            round.FillSlots();
            var puzzle = round.Puzzles.Single(p => p.Slot.HasValue);
            Assert.That(((NumericSequencePuzzle)puzzle.Definition).Sequence, Is.EqualTo("2, 4, 6, ?"));
            round.Inspect(puzzle);
            Assert.That(flow.Errors, Is.Zero);
            round.BeginSolving(puzzle);
            Assert.That(round.Confirm(puzzle, "first", PuzzleDecision.Answer, "13", 0), Is.EqualTo(AnswerOutcome.Incorrect));
            Assert.That(round.Confirm(puzzle, "first", PuzzleDecision.Answer, "13", 0), Is.Null);
            Assert.That(flow.Clock.PenaltySeconds, Is.EqualTo(30));
            Assert.That(round.Confirm(puzzle, "second", PuzzleDecision.Answer, "8", 0), Is.EqualTo(AnswerOutcome.GenuineSolved));
            Assert.That(round.RotateSingleSlot(), Is.True);
            var falsePuzzle = round.Puzzles.Single(p => p.Slot.HasValue);
            round.Inspect(falsePuzzle);
            round.BeginSolving(falsePuzzle);
            Assert.That(round.Confirm(falsePuzzle, "third", PuzzleDecision.Answer, "8", 0), Is.EqualTo(AnswerOutcome.Incorrect));
            Assert.That(round.Confirm(falsePuzzle, "fourth", PuzzleDecision.Reject, null, 0), Is.EqualTo(AnswerOutcome.FalseRejected));
        }

        [Test]
        public void RejectsDuplicateOptionsAndNonPositiveStep()
        {
            Assert.Throws<ArgumentException>(() => new NumericSequencePuzzle("duplicate", 2, 2, new[] { 8, 8, 16 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new NumericSequencePuzzle("zero", 2, 0, new[] { 8, 13, 16 }));
        }
    }
}

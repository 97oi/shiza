using System.Linq;
using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class JournalEntriesTests
    {
        [Test]
        public void ReusedSlotDoesNotReuseNotesOrUnlockTheNextPuzzle()
        {
            var flow = new GameFlowModel(600, 30, 5);
            flow.BeginSetup();
            flow.ConfirmRoom(false);
            var bank = Enumerable.Range(1, 7).Select(i => new NumericSequencePuzzle(i.ToString(), i, 2,
                new[] { i > 5 ? i + 7 : i + 6, i + 8, i + 9 }));
            var round = new PuzzleRound(flow, 24, 1, bank);
            var journal = new JournalEntries();
            flow.Start(0);
            round.FillSlots();
            var first = round.Puzzles.Single(p => p.Slot.HasValue);
            round.Inspect(first);
            journal.Record(first);
            journal.Current.CheckedStep = true;
            var correct = (int.Parse(first.Definition.TemplateId) + 6).ToString();
            Assert.That(round.Confirm(first, "early", PuzzleDecision.Answer, correct, 1), Is.Null);
            round.BeginSolving(first);
            Assert.That(round.Confirm(first, "answer", PuzzleDecision.Answer, correct, 2), Is.EqualTo(AnswerOutcome.GenuineSolved));

            var next = round.Puzzles.Single(p => p.Slot.HasValue);
            round.Inspect(next);
            Assert.That(journal.Record(next), Is.True);
            Assert.That(journal.Current.Puzzle.Id, Is.Not.EqualTo(first.Id));
            Assert.That(journal.Current.CheckedStep, Is.False);
            Assert.That(journal.Move(-1), Is.True);
            Assert.That(journal.Current.CheckedStep, Is.True);
            Assert.That(flow.Errors, Is.Zero);
        }

        [Test]
        public void JournalRecordsOnlyDiscoveredPuzzlesAndPreservesNotesWhenTurningPages()
        {
            var flow = new GameFlowModel(600, 30, 5);
            flow.BeginSetup();
            flow.ConfirmRoom(false);
            var bank = Enumerable.Range(1, 7).Select(i => new NumericSequencePuzzle(i.ToString(), i, 2, new[] { i > 5 ? i + 7 : i + 6, i + 8, i + 9 }));
            var round = new PuzzleRound(flow, 24, 1, bank);
            var journal = new JournalEntries();
            flow.Start(0);
            round.FillSlots();
            var puzzle = round.Puzzles.Single(p => p.Slot.HasValue);

            Assert.That(journal.Record(puzzle), Is.False);
            Assert.That(journal.Move(1), Is.True);
            Assert.That(journal.Current, Is.Null);
            round.Inspect(puzzle);
            Assert.That(journal.Record(puzzle), Is.True);
            Assert.That(journal.Record(puzzle), Is.False);
            Assert.That(journal.Count, Is.EqualTo(1));
            journal.Current.CheckedStep = true;
            journal.Current.SawMismatch = true;
            Assert.That(journal.Move(1), Is.False);
            Assert.That(journal.Move(-1), Is.True);
            Assert.That(journal.Move(1), Is.True);
            Assert.That(journal.Current.CheckedStep, Is.True);
            Assert.That(journal.Current.SawMismatch, Is.True);
            journal.Clear();
            Assert.That(journal.Count, Is.Zero);
            Assert.That(journal.Page, Is.Zero);
        }
    }
}

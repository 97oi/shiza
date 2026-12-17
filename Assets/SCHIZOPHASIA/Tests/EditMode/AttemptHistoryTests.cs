using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class AttemptHistoryTests
    {
        [Test]
        public void ResultKeepsCountersAndIdempotentEventsAfterInterruption()
        {
            var flow = new GameFlowModel(600, 30, 5);
            flow.BeginSetup();
            flow.ConfirmRoom(false);
            var bank = Enumerable.Range(1, 7).Select(i => new NumericSequencePuzzle(i.ToString(), i, 2, new[] { i > 5 ? i + 7 : i + 6, i + 8, i + 9 }));
            var round = new PuzzleRound(flow, 24, 1, bank);
            var history = new AttemptHistory(round);
            flow.Start(10);
            round.FillSlots();
            var puzzle = round.Puzzles.Single(p => p.Slot.HasValue);
            round.Inspect(puzzle);
            Assert.That(history.Record("discovery", puzzle, "Discovered", 0), Is.True);
            Assert.That(history.Record("discovery", puzzle, "Discovered", 0), Is.False);
            Assert.That(round.Confirm(puzzle, "reject", PuzzleDecision.Reject, null, 15), Is.EqualTo(AnswerOutcome.Incorrect));
            Assert.That(history.Record("reject", puzzle, "Incorrect", flow.Clock.ActiveElapsed), Is.True);
            Assert.That(history.Complete(flow), Is.Null);
            flow.Interrupt(17);
            var result = history.Complete(flow);
            Assert.That(history.Complete(flow), Is.SameAs(result));
            Assert.That(result.outcome, Is.EqualTo("Interrupted"));
            Assert.That(result.activeSeconds, Is.EqualTo(7));
            Assert.That(result.remainingSeconds, Is.EqualTo(563));
            Assert.That(result.penaltySeconds, Is.EqualTo(30));
            Assert.That(result.errors, Is.EqualTo(1));
            Assert.That(result.events.Length, Is.EqualTo(2));
            Assert.That(history.Record("late", puzzle, "Discovered", 0), Is.False);
            Assert.That(result.events[1].kind, Is.EqualTo("Incorrect"));
            Assert.That(result.events[1].puzzleId, Is.EqualTo(puzzle.Id));
        }

        [Test]
        public void AtomicFileStoreDoesNotReplaceAnExistingAttempt()
        {
            string directory = Path.Combine(Path.GetTempPath(), "SchizophasiaTests-" + Guid.NewGuid().ToString("N"));
            string attempt = Guid.NewGuid().ToString("N");
            string path = Path.Combine(directory, attempt + ".json");
            try
            {
                Assert.That(AttemptHistory.WriteOnce(directory, attempt, "first"), Is.EqualTo(path));
                Assert.That(AttemptHistory.WriteOnce(directory, attempt, "second"), Is.EqualTo(path));
                Assert.That(File.ReadAllText(path), Is.EqualTo("first"));
                Assert.That(Directory.GetFiles(directory).Length, Is.EqualTo(1));
                Assert.Throws<ArgumentException>(() => AttemptHistory.WriteOnce(directory, "../outside", ""));
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
                if (Directory.Exists(directory))
                    Directory.Delete(directory);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class RadioPuzzleTests
    {
        [Test]
        public void InputUsesSignalIdsAndCanUndoClearAndCorrect()
        {
            var model = new RadioPuzzleDefinition("radio", new[] { 2, 0, 3 }, new[] { 3, 0, 1, 2 });
            var input = new RadioAnswer(model);
            input.AddButton(3);
            input.AddButton(2);
            input.Undo();
            input.AddButton(1);
            input.AddButton(0);
            input.AddButton(0);
            Assert.That(input.Code(), Is.EqualTo("203"));
            input.Clear();
            Assert.That(input.Complete, Is.False);
            Assert.That(input.Code(), Is.Empty);
        }

        [Test]
        public void SupportsThreeToFiveSignalsAndRejectsBadIds()
        {
            Assert.DoesNotThrow(() => new RadioPuzzleDefinition("five", new[] { 2, 0, 3, 3, 1 }, new[] { 0, 1, 2, 3 }));
            Assert.Throws<ArgumentException>(() => new RadioPuzzleDefinition("short", new[] { 0, 1 }, new[] { 0, 1, 2, 3 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RadioPuzzleDefinition("invalid", new[] { 0, 4, 1 }, new[] { 0, 1, 2, 3 }));
        }

        [Test]
        public void MissingSignalMakesDecoyAndWrongConfirmationChargesOnce()
        {
            var real = new RadioPuzzleDefinition("true", new[] { 2, 0, 3 }, new[] { 0, 1, 2, 3 });
            var decoy = new RadioPuzzleDefinition("false", new[] { 0, 2, 3 }, new[] { 0, 1, 2, 2 });
            var bank = new List<PuzzleDefinition> { real, decoy };
            for (int i = 0; i < 4; i++)
                bank.Add(new NumericSequencePuzzle($"number-{i}", 2, 2, new[] { 8, 12, 14 }));
            bank.Add(new NumericSequencePuzzle("false-number", 2, 2, new[] { 9, 12, 14 }));

            var flow = new GameFlowModel(600, 30, 5);
            flow.BeginSetup();
            flow.ConfirmRoom(false);
            var round = new PuzzleRound(flow, 9, 3, bank);
            flow.Start(0);
            round.FillSlots();
            PuzzleInstance active = null;
            foreach (PuzzleInstance entry in round.Puzzles)
                if (entry.Slot.HasValue && entry.Definition == real)
                    active = entry;
            Assert.That(active, Is.Not.Null);
            round.Inspect(active);
            round.BeginSolving(active);
            var input = new RadioAnswer(real);
            input.AddButton(0);
            input.AddButton(2);
            input.AddButton(3);
            Assert.That(flow.Clock.PenaltySeconds, Is.Zero);
            Assert.That(round.Confirm(active, "wrong", PuzzleDecision.Answer, input.Code(), 0), Is.EqualTo(AnswerOutcome.Incorrect));
            Assert.That(round.Confirm(active, "wrong", PuzzleDecision.Answer, input.Code(), 0), Is.Null);
            Assert.That(flow.Clock.PenaltySeconds, Is.EqualTo(30));
            Assert.That(round.Confirm(active, "right", PuzzleDecision.Answer, "203", 0), Is.EqualTo(AnswerOutcome.GenuineSolved));
        }
    }
}

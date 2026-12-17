using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class SymbolPuzzleTests
    {
        private static readonly int[] Source = { 0, 1, 2 };
        private static readonly int[] Mapping = { 2, 0, 3, 1 };
        private static readonly int[] All = { 0, 1, 2, 3 };

        [Test]
        public void RingsSnapIndependentlyAndWrapAngles()
        {
            var inner = new RingPosition();
            var middle = new RingPosition();
            inner.Snap(-93);
            middle.Snap(135);
            Assert.That(inner.Index, Is.EqualTo(3));
            Assert.That(middle.Index, Is.EqualTo(2));
            inner.Step(1);
            Assert.That(inner.Index, Is.Zero);
            Assert.That(middle.Index, Is.EqualTo(2));
        }

        [Test]
        public void RequiredSymbolMustBeOnTheCorrectRing()
        {
            var model = new SymbolPuzzleDefinition("valid", Source, Mapping, new[] { All, All, All });
            var decoy = new SymbolPuzzleDefinition("false", Source, Mapping,
                new[] { new[] { 0, 1, 1, 3 }, All, All });
            var bank = new List<PuzzleDefinition> { model, decoy };
            for (int i = 0; i < 4; i++)
                bank.Add(new SymbolPuzzleDefinition($"rings-{i}", Source, Mapping, new[] { All, All, All }));
            bank.Add(new NumericSequencePuzzle("false-number", 2, 2, new[] { 9, 12, 14 }));
            var flow = new GameFlowModel(600, 30, 5);
            flow.BeginSetup();
            flow.ConfirmRoom(false);
            var round = new PuzzleRound(flow, 9, 1, bank);
            flow.Start(0);
            round.FillSlots();
            PuzzleInstance active = null;
            foreach (PuzzleInstance entry in round.Puzzles)
                if (entry.Slot.HasValue)
                    active = entry;
            Assert.That(active.Definition, Is.TypeOf<SymbolPuzzleDefinition>());
            round.Inspect(active);
            round.BeginSolving(active);
            Assert.That(round.Confirm(active, "wrong", PuzzleDecision.Answer, "203", 0), Is.EqualTo(AnswerOutcome.Incorrect));
            Assert.That(round.Confirm(active, "wrong", PuzzleDecision.Answer, "203", 0), Is.Null);
            Assert.That(flow.Clock.PenaltySeconds, Is.EqualTo(30));
            Assert.That(round.Confirm(active, "right", PuzzleDecision.Answer, "302", 0), Is.EqualTo(AnswerOutcome.GenuineSolved));
            Assert.That(round.RotateSingleSlot(), Is.True);
            Assert.That(flow.Solved, Is.EqualTo(1));
        }

        [Test]
        public void DisplayUsesOuterToInnerOrderWhileLoadingExistingBank()
        {
            int[] inner = { 2, 1, 0, 3 };
            int[] middle = { 0, 2, 3, 1 };
            int[] outer = { 3, 0, 1, 2 };
            var model = new SymbolPuzzleDefinition("outside-in", Source, Mapping, new[] { inner, middle, outer });
            Assert.That(model.Source, Is.EqualTo(new[] { 2, 1, 0 }));
            Assert.That(model.Rings[0], Is.EqualTo(outer));
            Assert.That(model.Rings[1], Is.EqualTo(middle));
            Assert.That(model.Rings[2], Is.EqualTo(inner));
        }

        [Test]
        public void MalformedSourceAndRingValuesAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SymbolPuzzleDefinition("bad", new[] { 0, 4, 1 }, Mapping, new[] { All, All, All }));
            Assert.Throws<ArgumentException>(() => new SymbolPuzzleDefinition("bad", Source, Mapping, new[] { All, All, new[] { 1, 3 } }));
        }
    }
}

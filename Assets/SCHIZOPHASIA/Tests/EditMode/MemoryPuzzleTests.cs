using System.Collections.Generic;
using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class MemoryPuzzleTests
    {
        private static readonly GridCell X = new(1, 0, 0);
        private static readonly GridCell Y = new(0, 1, 0);
        private static readonly GridCell Z = new(0, 0, 1);

        private static MemoryPuzzleDefinition Square(string id = "square") =>
            new(id, true, 2, .028f, 12, new[] { default, X, Y, X + Y },
                new[] { new[] { default, X }, new[] { default, X } });

        [Test]
        public void RotationsAreThe24RightHandedQuarterTurnOrientations()
        {
            var values = new HashSet<GridCell>();
            foreach (GridRotation rotation in GridRotation.All)
                values.Add(rotation.Apply(new GridCell(1, 2, 3)));
            Assert.That(values.Count, Is.EqualTo(24));
            var rotationY = new GridRotation(Z * -1, Y);
            Assert.That(rotationY.Apply(new GridCell(1, 2, 3)), Is.EqualTo(new GridCell(3, 2, -1)));
        }

        [Test]
        public void SnapUsesNearestLocalCellIncludingNegativeValues()
        {
            Assert.That(MemoryGrid.Snap(.48f, 1.52f, -.51f), Is.EqualTo(new GridCell(0, 2, -1)));
            Assert.That(MemoryGrid.Snap(.5f, -.5f, 0), Is.EqualTo(new GridCell(1, -1, 0)));
        }

        [Test]
        public void BoundsAndOverlapLeaveExistingAssemblyUnchanged()
        {
            var board = new MemoryAssembly(Square());
            Assert.That(board.TryPlace(0, default, 0), Is.True);
            uint before = board.Occupied;
            Assert.That(board.TryPlace(1, X, 0), Is.False);
            Assert.That(board.TryPlace(1, default, 0), Is.False);
            Assert.That(board.TryPlace(1, Y, 24), Is.False);
            Assert.That(board.Occupied, Is.EqualTo(before));
            Assert.That(board.TryPlace(1, Y, 0), Is.True);
        }

        [Test]
        public void RemovingPieceFreesAllItsCells()
        {
            var board = new MemoryAssembly(Square());
            Assert.That(board.TryPlace(0, default, 0), Is.True);
            board.Remove(0);
            Assert.That(board.Occupied, Is.Zero);
            Assert.That(board.TryPlace(1, default, 0), Is.True);
            Assert.That(board.IsPlaced(0), Is.False);
        }

        [Test]
        public void ValidatorFindsSolutionAndRejectsSameVolumeWithoutTiling()
        {
            GridCell[] planar = { default, X, X * 2, Y, X + Y, X * 2 + Y, Y * 2, X * 2 + Y * 2 };
            GridCell[] domino = { default, X };
            var imbalance = new MemoryPuzzleDefinition("unbalanced", false, 3, .027f, 10, planar,
                new[] { domino, domino, domino, domino });
            Assert.That(MemoryTemplateValidator.HasSolution(Square()), Is.True);
            // Каждое домино покрывает две разные чётности, а образец содержит 5 и 3.
            Assert.That(MemoryTemplateValidator.HasSolution(imbalance), Is.False);
        }

        [Test]
        public void ValidatorRejectsShapeAndVolumeMismatch()
        {
            GridCell[] planar = { default, X, X * 2, Y, X + Y, X * 2 + Y, Y * 2, X + Y * 2 };
            GridCell[] domino = { default, X };
            GridCell[] corner = { default, X, Y, Z };
            var incompatible = new MemoryPuzzleDefinition("corner", false, 3, .027f, 10, planar,
                new[] { corner, domino, domino });
            var tooSmall = new MemoryPuzzleDefinition("short", false, 3, .027f, 10, planar,
                new[] { domino, domino });
            Assert.That(MemoryTemplateValidator.HasSolution(incompatible), Is.False);
            Assert.That(MemoryTemplateValidator.HasSolution(tooSmall), Is.False);
        }

        [Test]
        public void DistinctRotationsAndPieceAssignmentCanMakeTheSameAnswer()
        {
            MemoryPuzzleDefinition definition = Square();
            var across = new MemoryAssembly(definition);
            var up = new MemoryAssembly(definition);
            int vertical = 0;
            while (!GridRotation.All[vertical].Right.Equals(Y))
                vertical++;

            Assert.That(across.TryPlace(1, default, 0), Is.True);
            Assert.That(across.TryPlace(0, Y, 0), Is.True);
            Assert.That(up.TryPlace(0, X, vertical), Is.True);
            Assert.That(up.TryPlace(1, default, vertical), Is.True);
            Assert.That(across.Answer, Is.EqualTo(up.Answer));
            Assert.That(across.Occupied, Is.EqualTo(definition.TargetMask));
        }

        [Test]
        public void PreviewWaitsForExplicitStartAndKeepsTimeDuringPause()
        {
            var preview = new MemoryPreview();
            preview.Tick(100, true);
            Assert.That(preview.Started, Is.False);
            preview.Show(12);
            preview.Tick(3, true);
            preview.Tick(8, false);
            Assert.That(preview.Remaining, Is.EqualTo(9));
            preview.Tick(9, true);
            Assert.That(preview.Showing, Is.False);
            preview.Show(12);
            Assert.That(preview.Remaining, Is.EqualTo(12));
        }

        [Test]
        public void RoundChargesOnceAndAcceptsOnlyMatchingOccupancy()
        {
            var flow = new GameFlowModel(600, 30, 5);
            flow.BeginSetup();
            flow.ConfirmRoom(false);
            var bank = new List<PuzzleDefinition> { Square() };
            for (int i = 0; i < 4; i++)
                bank.Add(new NumericSequencePuzzle($"correct-{i}", 2, 2, new[] { 8, 13, 16 }));
            for (int i = 0; i < 2; i++)
                bank.Add(new NumericSequencePuzzle($"false-{i}", 2, 2, new[] { 9, 13, 16 }));
            var round = new PuzzleRound(flow, 9, 1, bank);
            flow.Start(0);
            round.FillSlots();
            PuzzleInstance puzzle = null;
            foreach (PuzzleInstance entry in round.Puzzles)
                if (entry.Slot.HasValue)
                    puzzle = entry;
            Assert.That(puzzle?.Definition, Is.TypeOf<MemoryPuzzleDefinition>());
            round.Inspect(puzzle);
            round.BeginSolving(puzzle);
            var board = new MemoryAssembly((MemoryPuzzleDefinition)puzzle.Definition);

            board.TryPlace(0, default, 0);
            Assert.That(board.Answer, Is.Empty);
            board.TryPlace(1, Z, 0);
            Assert.That(flow.Clock.PenaltySeconds, Is.Zero);
            uint before = board.Occupied;
            Assert.That(round.Confirm(puzzle, "confirmation", PuzzleDecision.Answer, board.Answer, 0),
                Is.EqualTo(AnswerOutcome.Incorrect));
            Assert.That(round.Confirm(puzzle, "confirmation", PuzzleDecision.Answer, board.Answer, 0), Is.Null);
            Assert.That(flow.Clock.PenaltySeconds, Is.EqualTo(30));
            Assert.That(board.Occupied, Is.EqualTo(before));
            board.TryPlace(1, Y, 0);
            Assert.That(round.Confirm(puzzle, "second", PuzzleDecision.Answer, board.Answer, 0),
                Is.EqualTo(AnswerOutcome.GenuineSolved));
            Assert.That(flow.Solved, Is.EqualTo(1));
            Assert.That(puzzle.Status, Is.EqualTo(PuzzleStatus.Solved));
        }

        [Test]
        public void NewAttemptHasAnEmptyAssemblyAndAnUnstartedPreview()
        {
            MemoryPuzzleDefinition definition = Square();
            var old = new MemoryAssembly(definition);
            old.TryPlace(0, default, 0);
            var board = new MemoryAssembly(definition);
            var preview = new MemoryPreview();
            Assert.That(board.Occupied, Is.Zero);
            Assert.That(board.Complete, Is.False);
            Assert.That(preview.Started, Is.False);
        }
    }
}

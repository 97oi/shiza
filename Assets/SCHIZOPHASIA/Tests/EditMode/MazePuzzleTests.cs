using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class MazePuzzleTests
    {
        private static MazePuzzleDefinition Course() =>
            new("route", new[] { "S#E", "...", "..." });

        [Test]
        public void FastDragStopsAtFirstWallButKeepsLastOpenPosition()
        {
            var travel = new MazeTravel(Course());
            Assert.That(travel.Move(2, 0), Is.False);
            Assert.That(travel.X, Is.GreaterThan(.45f).And.LessThan(.5f));
            Assert.That(travel.ReachedExit, Is.False);
            travel.MoveCell(0, 1);
            Assert.That(travel.Move(2, 1), Is.True);
            Assert.That(travel.Move(2, 0), Is.True);
            Assert.That(travel.ReachedExit, Is.True);
            travel.Reset();
            Assert.That(travel.X, Is.Zero);
            Assert.That(travel.ReachedExit, Is.False);
        }

        [Test]
        public void DiagonalCannotCutThroughBlockedCornerOrLeaveBoard()
        {
            var maze = new MazePuzzleDefinition("diagonal", new[] { "S#.", "#..", "..E" });
            var travel = new MazeTravel(maze);
            Assert.That(travel.Move(2, 2), Is.False);
            Assert.That(travel.X, Is.LessThan(.5f));
            Assert.That(travel.Move(-2, 0), Is.False);
            Assert.That(travel.X, Is.GreaterThan(-.5f));
        }

        [Test]
        public void BreadthFirstSearchDistinguishesRealAndFalseAndResultIsUnique()
        {
            var real = Course();
            var decoy = new MazePuzzleDefinition("no-route", new[] { "S#E", ".##", "..." });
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
            var active = new List<PuzzleInstance>();
            foreach (PuzzleInstance entry in round.Puzzles)
                if (entry.Slot.HasValue && entry.Definition == real)
                    active.Add(entry);
            Assert.That(active.Count, Is.EqualTo(1));
            PuzzleInstance puzzle = active[0];
            round.Inspect(puzzle);
            round.BeginSolving(puzzle);
            Assert.That(round.Confirm(puzzle, "finish", PuzzleDecision.Answer, "exit", 0), Is.EqualTo(AnswerOutcome.GenuineSolved));
            Assert.That(round.Confirm(puzzle, "finish", PuzzleDecision.Answer, "exit", 0), Is.Null);
            Assert.That(flow.Clock.PenaltySeconds, Is.Zero);
        }

        [Test]
        public void RequiresExactlyOneStartAndExit()
        {
            Assert.Throws<ArgumentException>(() => new MazePuzzleDefinition("bad", new[] { "SS.", "...", "..E" }));
        }
    }
}

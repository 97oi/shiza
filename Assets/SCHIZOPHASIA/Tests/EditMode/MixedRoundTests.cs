using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class MixedRoundTests
    {
        private static List<PuzzleDefinition> Bank()
        {
            var result = new List<PuzzleDefinition>();
            var origin = new GridCell(0, 0, 0);
            var x = new GridCell(1, 0, 0);
            var y = new GridCell(0, 1, 0);
            var z = new GridCell(0, 0, 1);
            int[] all = { 0, 1, 2, 3 };
            for (int i = 0; i < 3; i++)
            {
                result.Add(new NumericSequencePuzzle($"number-{i}", 2, 2, new[] { 8, 13, 16 }));
                result.Add(new NumericSequencePuzzle($"number-decoy-{i}", 2, 2, new[] { 9, 13, 16 }));
                result.Add(new MemoryPuzzleDefinition($"memory-{i}", true, 2, .028f, 12,
                    new[] { origin, x, y, x + y }, new[] { new[] { origin, x }, new[] { origin, x } }));
                result.Add(new MemoryPuzzleDefinition($"memory-decoy-{i}", false, 2, .028f, 12,
                    new[] { origin, x, y, x + y, z }, new[] { new[] { origin, x }, new[] { origin, x } }));
                result.Add(new RadioPuzzleDefinition($"radio-{i}", new[] { 0, 1, 2 }, all));
                result.Add(new RadioPuzzleDefinition($"radio-decoy-{i}", new[] { 0, 1, 2 }, new[] { 0, 1, 1, 3 }));
                result.Add(new MazePuzzleDefinition($"maze-{i}", new[] { "S#E", "...", "..." }));
                result.Add(new MazePuzzleDefinition($"maze-decoy-{i}", new[] { "S#E", ".##", "..." }));
                result.Add(new SymbolPuzzleDefinition($"symbol-{i}", new[] { 0, 1, 2 }, new[] { 2, 0, 3, 1 },
                    new[] { all, all, all }));
                result.Add(new SymbolPuzzleDefinition($"symbol-decoy-{i}", new[] { 0, 1, 2 }, new[] { 2, 0, 3, 1 },
                    new[] { new[] { 0, 1, 1, 3 }, all, all }));
            }
            return result;
        }

        private static GameFlowModel Prepared()
        {
            var flow = new GameFlowModel(600, 30, 5);
            flow.BeginSetup();
            flow.ConfirmRoom(false);
            return flow;
        }

        [TestCase("number-")]
        [TestCase("radio-")]
        [TestCase("memory-")]
        [TestCase("symbol-")]
        [TestCase("maze-")]
        public void RetryAfterTwoErrorsAndRejectedGenuine(string prefix)
        {
            var game = Prepared();
            var round = new PuzzleRound(game, 26, 3, Bank());
            game.Start(0);
            round.FillSlots();
            var target = round.Puzzles.Single(p => p.Definition.TemplateId.StartsWith(prefix) &&
                !p.Definition.TemplateId.Contains("decoy"));
            for (int step = 0; !target.Slot.HasValue && step < 4; step++)
            {
                var other = round.Puzzles.First(p => p.Slot.HasValue && !p.Definition.TemplateId.Contains("decoy"));
                round.Inspect(other);
                round.BeginSolving(other);
                round.Confirm(other, other.Id, PuzzleDecision.Answer, CorrectCode(other.Definition), step + 1);
            }
            Assert.IsTrue(round.Inspect(target));
            int? slot = target.Slot;
            Assert.AreEqual(AnswerOutcome.Incorrect, round.Confirm(target, "reject", PuzzleDecision.Reject, null, 5));
            Assert.IsTrue(round.BeginSolving(target));
            for (int i = 1; i <= 2; i++)
            {
                string key = "wrong" + i;
                Assert.AreEqual(AnswerOutcome.Incorrect, round.Confirm(target, key, PuzzleDecision.Answer, "invalid", 5 + i));
                Assert.IsNull(round.Confirm(target, key, PuzzleDecision.Answer, "invalid", 5 + i));
                Assert.AreEqual(30 * (i + 1), game.Clock.PenaltySeconds);
                Assert.AreEqual(slot, target.Slot);
                Assert.AreEqual(PuzzleStatus.Solving, target.Status);
            }
            Assert.AreEqual(AnswerOutcome.GenuineSolved, round.Confirm(target, "correct",
                PuzzleDecision.Answer, CorrectCode(target.Definition), 9));
        }

        [Test]
        public void SeedsPickFiveDistinctKindsAndTwoRandomDecoys()
        {
            List<PuzzleDefinition> bank = Bank();
            var decoySets = new HashSet<string>();
            var realChoices = new HashSet<string>();
            for (int seed = 0; seed < 18; seed++)
            {
                var round = new PuzzleRound(Prepared(), seed, 8, bank);
                var decoys = round.Puzzles.Where(p => p.Definition.TemplateId.Contains("-decoy-")).ToArray();
                var genuine = round.Puzzles.Except(decoys).ToArray();
                Assert.That(genuine.Length, Is.EqualTo(5));
                Assert.That(genuine.Select(p => p.Definition.GetType()).Distinct().Count(), Is.EqualTo(5));
                Assert.That(decoys.Length, Is.EqualTo(2));
                Assert.That(round.Puzzles.Select(p => p.Definition.TemplateId).Distinct().Count(), Is.EqualTo(7));
                decoySets.Add(string.Join(",", decoys.Select(p => p.Definition.TemplateId).OrderBy(id => id)));
                realChoices.Add(genuine.Single(p => p.Definition is NumericSequencePuzzle).Definition.TemplateId);
            }
            Assert.That(decoySets.Count, Is.GreaterThan(1));
            Assert.That(realChoices.Count, Is.EqualTo(3));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(5)]
        public void ZonesAreReusedAndVictoryNeedsOnlyTheFiveGenuineTasks(int availableZones)
        {
            var game = Prepared();
            var round = new PuzzleRound(game, 26, availableZones, Bank());
            game.Start(0);
            round.FillSlots();
            var kinds = new HashSet<Type>();
            for (int i = 0; i < 5; i++)
            {
                Assert.That(round.Puzzles.Count(p => p.Slot.HasValue), Is.LessThanOrEqualTo(Math.Min(availableZones, 3)));
                PuzzleInstance puzzle = round.Puzzles.First(p => p.Slot.HasValue &&
                    !p.Definition.TemplateId.Contains("-decoy-"));
                round.Inspect(puzzle);
                round.BeginSolving(puzzle);
                Assert.That(round.Confirm(puzzle, i.ToString(CultureInfo.InvariantCulture), PuzzleDecision.Answer,
                    CorrectCode(puzzle.Definition), i + 1), Is.EqualTo(AnswerOutcome.GenuineSolved));
                Assert.That(puzzle.Slot, Is.Null);
                Assert.That(kinds.Add(puzzle.Definition.GetType()), Is.True);
            }

            Assert.That(game.State, Is.EqualTo(GameState.Victory));
            Assert.That(game.Rejected, Is.Zero);
            Assert.That(game.Solved, Is.EqualTo(5));
        }

        [Test]
        public void PauseAndTimeoutBlockAnswerAndRetryUsesFreshState()
        {
            var game = Prepared();
            var round = new PuzzleRound(game, 20, 1, Bank());
            game.Start(0);
            round.FillSlots();
            PuzzleInstance task = round.Puzzles.Single(p => p.Slot.HasValue);
            round.Inspect(task);
            round.BeginSolving(task);
            game.Pause(PauseReason.Manual, 5);
            Assert.That(round.Confirm(task, "paused", PuzzleDecision.Answer, CorrectCode(task.Definition), 6), Is.Null);
            game.Resume(10);
            game.Tick(700);
            Assert.That(game.State, Is.EqualTo(GameState.Defeat));
            Assert.That(round.Confirm(task, "late", PuzzleDecision.Answer, CorrectCode(task.Definition), 700), Is.Null);
            game.ShowResults();
            game.BeginSetup();
            game.ConfirmRoom(false);
            var retry = new PuzzleRound(game, 20, 1, Bank());
            Assert.That(retry.AttemptId, Is.Not.EqualTo(round.AttemptId));
            Assert.That(retry.Puzzles.All(entry => entry.Status == PuzzleStatus.Pending), Is.True);
            Assert.That(game.Clock.PenaltySeconds, Is.Zero);
        }

        [Test]
        public void TypedZonesReuseWallAndSurfaceWithoutLettingDecoysBlockVictory()
        {
            PuzzlePlacement[] zones = { PuzzlePlacement.Wall, PuzzlePlacement.Surface, PuzzlePlacement.FreeSpace };
            for (int seed = 0; seed < 18; seed++)
            {
                var game = Prepared();
                var round = new PuzzleRound(game, seed, zones, Bank());
                Assert.That(game.Start(0), Is.True);
                round.FillSlots();

                for (int i = 0; i < PuzzleRound.GenuineCount; i++)
                {
                    var active = round.Puzzles.Where(puzzle => puzzle.Slot.HasValue).ToArray();
                    Assert.That(active.Length, Is.LessThanOrEqualTo(PuzzleRound.MaxActive));
                    foreach (var puzzle in active)
                        Assert.That(zones[puzzle.Slot.Value], Is.EqualTo(PuzzleRound.PlacementFor(puzzle.Definition)));

                    var genuine = active.First(puzzle => !puzzle.Definition.TemplateId.Contains("-decoy-"));
                    Assert.That(round.Inspect(genuine), Is.True);
                    Assert.That(round.BeginSolving(genuine), Is.True);
                    Assert.That(round.Confirm(genuine, genuine.Id, PuzzleDecision.Answer,
                        CorrectCode(genuine.Definition), i + 1), Is.EqualTo(AnswerOutcome.GenuineSolved));
                }

                Assert.That(game.State, Is.EqualTo(GameState.Victory));
                Assert.That(game.Rejected, Is.Zero);
            }
        }

        [Test]
        public void MovingKeepsPendingZonesButReleasesFinishedOnes()
        {
            PuzzlePlacement[] zones = { PuzzlePlacement.Wall, PuzzlePlacement.Surface, PuzzlePlacement.FreeSpace };
            var game = Prepared();
            var round = new PuzzleRound(game, 26, zones, Bank());
            game.Start(0);
            round.FillSlots();
            for (int i = 0; i < PuzzleRound.GenuineCount; i++)
            {
                var current = round.Puzzles.First(p => p.Slot.HasValue && !p.Definition.TemplateId.Contains("-decoy-"));
                int slot = current.Slot.Value;
                Assert.IsTrue(round.ReservesSlot(slot));
                round.Inspect(current);
                round.BeginSolving(current);
                round.Confirm(current, current.Id, PuzzleDecision.Answer, CorrectCode(current.Definition), i + 1);
                bool remaining = round.Puzzles.Any(p => PuzzleRound.PlacementFor(p.Definition) == zones[slot] &&
                    p.Status != PuzzleStatus.Solved && p.Status != PuzzleStatus.Rejected);
                Assert.AreEqual(remaining, round.ReservesSlot(slot));
            }
        }

        [Test]
        public void TypedZonesRejectRoomMissingSpaceForAGenuinePuzzle()
        {
            PuzzlePlacement[] zones = { PuzzlePlacement.Wall, PuzzlePlacement.Surface };
            var game = Prepared();

            Assert.Throws<ArgumentException>(() => new PuzzleRound(game, 26, zones, Bank()));
            Assert.That(game.State, Is.EqualTo(GameState.Ready));
        }

        private static string CorrectCode(PuzzleDefinition model)
        {
            if (model is MemoryPuzzleDefinition memory)
                return memory.TargetMask.ToString("X", CultureInfo.InvariantCulture);
            if (model is RadioPuzzleDefinition)
                return "012";
            if (model is MazePuzzleDefinition)
                return "exit";
            if (model is SymbolPuzzleDefinition)
                return "302";
            return "8";
        }
    }
}

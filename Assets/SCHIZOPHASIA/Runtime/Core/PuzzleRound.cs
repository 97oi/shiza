using System;
using System.Collections.Generic;
using System.Linq;

namespace Schizophasia
{
    public enum PuzzleStatus { Pending, Available, Inspected, Solving, Solved, Rejected }
    public enum PuzzleDecision { Answer, Reject }
    public enum PuzzlePlacement { Wall, Surface, FreeSpace }

    public sealed class PuzzleInstance
    {
        internal PuzzleInstance(string id, PuzzleDefinition definition)
        {
            Id = id;
            Definition = definition;
        }

        public string Id { get; }
        public PuzzleDefinition Definition { get; }
        public PuzzleStatus Status { get; internal set; }
        public int? Slot { get; internal set; }
    }

    public sealed class PuzzleRound
    {
        public const int GenuineCount = 5;
        public const int FalseCount = 2;
        public const int MaxActive = 3;

        private readonly GameFlowModel flow;
        private readonly TimerModel clock;
        private readonly IReadOnlyList<PuzzleInstance> puzzles;
        private readonly PuzzleInstance[] slots;
        private readonly PuzzlePlacement[] zonePlacements;
        private int nextFalseIndex;

        public PuzzleRound(GameFlowModel flow, int seed, int availableZones, IEnumerable<PuzzleDefinition> bank)
            : this(flow, seed, availableZones, bank, null)
        {
        }

        public PuzzleRound(GameFlowModel flow, int seed, IReadOnlyList<PuzzlePlacement> placements,
            IEnumerable<PuzzleDefinition> bank)
            : this(flow, seed, placements?.Count ?? 0, bank,
                placements == null ? throw new ArgumentNullException(nameof(placements)) : placements.ToArray())
        {
        }

        private PuzzleRound(GameFlowModel flow, int seed, int availableZones, IEnumerable<PuzzleDefinition> bank,
            PuzzlePlacement[] placements)
        {
            this.flow = flow ?? throw new ArgumentNullException(nameof(flow));
            if (flow.State != GameState.Ready || flow.IsDebugRound || flow.RequiredSolutions != GenuineCount)
                throw new ArgumentException("Expected a prepared standard round.", nameof(flow));
            if (availableZones < 1)
                throw new ArgumentOutOfRangeException(nameof(availableZones));
            if (bank == null)
                throw new ArgumentNullException(nameof(bank));
            var definitions = bank.ToArray();
            if (definitions.Any(d => d == null) ||
                definitions.Select(d => d.TemplateId).Distinct(StringComparer.Ordinal).Count() != definitions.Length ||
                definitions.Count(d => d.IsGenuine) < GenuineCount || definitions.Count(d => !d.IsGenuine) < FalseCount)
                throw new ArgumentException("The bank needs unique templates and enough tasks of both kinds.", nameof(bank));

            Seed = seed;
            AttemptId = Guid.NewGuid().ToString("N");
            clock = flow.Clock;
            zonePlacements = placements;
            slots = new PuzzleInstance[placements == null ? Math.Min(availableZones, MaxActive) : availableZones];
            var random = new Random(seed);
            Shuffle(definitions, random);
            var genuine = Pick(definitions, true, GenuineCount).ToArray();
            if (placements != null)
            {
                foreach (PuzzleDefinition definition in genuine)
                    if (Array.IndexOf(placements, PlacementFor(definition)) < 0)
                        throw new ArgumentException("Для обязательной головоломки нет совместимой зоны.", nameof(placements));

                definitions = definitions.Where(d => Array.IndexOf(placements, PlacementFor(d)) >= 0).ToArray();
                if (definitions.Count(d => !d.IsGenuine) < FalseCount)
                    throw new ArgumentException("Для двух ложных головоломок нет совместимых вариантов.", nameof(placements));
            }

            var selected = genuine.Concat(Pick(definitions, false, FalseCount)).ToArray();
            Shuffle(selected, random);
            puzzles = Array.AsReadOnly(selected.Select((d, index) => new PuzzleInstance($"{AttemptId}/{index + 1}", d)).ToArray());
        }

        public string AttemptId { get; }
        public int Seed { get; }
        public IReadOnlyList<PuzzleInstance> Puzzles => puzzles;
        public bool AcceptsInput => ReferenceEquals(flow.Clock, clock) && flow.State == GameState.Playing;

        public bool ReservesSlot(int slot)
        {
            if (slots[slot] != null || zonePlacements == null)
                return true;

            foreach (var puzzle in puzzles)
                if (IsWaiting(puzzle) && PlacementFor(puzzle.Definition) == zonePlacements[slot])
                    return true;

            return false;
        }

        public void FillSlots()
        {
            if (!AcceptsInput)
                return;
            if (zonePlacements != null)
            {
                FillCompatibleSlots();
                return;
            }

            for (int slot = 0; slot < slots.Length; slot++)
            {
                if (slots[slot] != null)
                    continue;
                bool needsGenuine = !slots.Any(p => p != null && p.Definition.IsGenuine);
                PuzzleInstance next = null;
                if (slot == 0 && puzzles.All(p => p.Status == PuzzleStatus.Pending))
                    next = puzzles.FirstOrDefault(p => p.Definition.IsGenuine && p.Definition is MemoryPuzzleDefinition);
                if (next == null && slot == 1 && puzzles.All(p => p.Status == PuzzleStatus.Pending || p.Slot == 0))
                    next = puzzles.FirstOrDefault(p => p.Definition.IsGenuine && p.Definition is RadioPuzzleDefinition && IsWaiting(p));
                if (next == null && slot == 2 && puzzles.All(p => p.Status == PuzzleStatus.Pending || p.Slot.HasValue))
                    next = puzzles.FirstOrDefault(p => p.Definition.IsGenuine && p.Definition is MazePuzzleDefinition && IsWaiting(p));
                if (next == null && needsGenuine)
                    next = puzzles.FirstOrDefault(p => IsWaiting(p) && p.Definition.IsGenuine);
                next ??= puzzles.FirstOrDefault(IsWaiting);
                if (next != null)
                    Assign(slot, next);
            }
        }

        public static PuzzlePlacement PlacementFor(PuzzleDefinition definition)
        {
            if (definition is NumericSequencePuzzle || definition is SymbolPuzzleDefinition)
                return PuzzlePlacement.Wall;
            if (definition is MemoryPuzzleDefinition)
                return PuzzlePlacement.FreeSpace;
            return PuzzlePlacement.Surface;
        }

        private void FillCompatibleSlots()
        {
            int active = slots.Count(puzzle => puzzle != null);
            // Пока есть ожидающие настоящие задачи, сначала выделяем зоны им.
            for (int pass = 0; pass < 2 && active < MaxActive; pass++)
            {
                bool genuine = pass == 0;
                for (int slot = 0; slot < slots.Length && active < MaxActive; slot++)
                {
                    if (slots[slot] != null)
                        continue;

                    PuzzlePlacement placement = zonePlacements[slot];
                    var next = puzzles.FirstOrDefault(puzzle => IsWaiting(puzzle)
                        && puzzle.Definition.IsGenuine == genuine && PlacementFor(puzzle.Definition) == placement);
                    if (next == null)
                        continue;

                    Assign(slot, next);
                    active++;
                }
            }
        }

        public bool Inspect(PuzzleInstance puzzle)
        {
            if (!AcceptsInput || !IsActive(puzzle))
                return false;
            if (puzzle.Status == PuzzleStatus.Available)
                puzzle.Status = PuzzleStatus.Inspected;
            return true;
        }

        public bool BeginSolving(PuzzleInstance puzzle)
        {
            if (!AcceptsInput || !IsActive(puzzle) || puzzle.Status != PuzzleStatus.Inspected)
                return false;
            puzzle.Status = PuzzleStatus.Solving;
            return true;
        }

        public bool RotateSingleSlot()
        {
            if (!AcceptsInput || zonePlacements != null || slots.Length != 1 || slots[0] == null)
                return false;
            PuzzleInstance current = slots[0];
            PuzzleInstance next;
            if (current.Definition.IsGenuine)
            {
                var alternatives = puzzles.Where(p => !p.Definition.IsGenuine && IsWaiting(p)).ToArray();
                next = alternatives.Length == 0
                    ? puzzles.FirstOrDefault(p => p.Definition.IsGenuine && IsWaiting(p))
                    : alternatives[nextFalseIndex++ % alternatives.Length];
                if (next == null)
                    return false;
            }
            else
            {
                next = puzzles.FirstOrDefault(p => p.Definition.IsGenuine && IsWaiting(p));
                if (next == null)
                    return false;
            }

            Release(current);
            Assign(0, next);
            return true;
        }

        public AnswerOutcome? Confirm(PuzzleInstance puzzle, string confirmationId,
            PuzzleDecision decision, string answer, double now)
        {
            if (!AcceptsInput || !IsActive(puzzle) || string.IsNullOrWhiteSpace(confirmationId) ||
                (puzzle.Status != PuzzleStatus.Inspected && puzzle.Status != PuzzleStatus.Solving))
                return null;

            AnswerOutcome outcome;
            switch (decision)
            {
                case PuzzleDecision.Answer:
                    if (puzzle.Status != PuzzleStatus.Solving || string.IsNullOrWhiteSpace(answer))
                        return null;
                    outcome = puzzle.Definition.IsGenuine && puzzle.Definition.Accepts(answer)
                        ? AnswerOutcome.GenuineSolved : AnswerOutcome.Incorrect;
                    break;
                case PuzzleDecision.Reject:
                    outcome = puzzle.Definition.IsGenuine ? AnswerOutcome.Incorrect : AnswerOutcome.FalseRejected;
                    break;
                default:
                    return null;
            }

            if (!flow.Submit($"{AttemptId}/{confirmationId}", outcome, now))
                return null;
            if (outcome != AnswerOutcome.Incorrect)
            {
                Release(puzzle);
                puzzle.Status = outcome == AnswerOutcome.GenuineSolved ? PuzzleStatus.Solved : PuzzleStatus.Rejected;
                FillSlots();
            }
            return outcome;
        }

        private bool IsActive(PuzzleInstance puzzle) =>
            puzzle?.Slot is int slot && slot < slots.Length && ReferenceEquals(slots[slot], puzzle);

        private static bool IsWaiting(PuzzleInstance puzzle) =>
            !puzzle.Slot.HasValue && puzzle.Status != PuzzleStatus.Solved && puzzle.Status != PuzzleStatus.Rejected;

        private void Assign(int slot, PuzzleInstance puzzle)
        {
            slots[slot] = puzzle;
            puzzle.Slot = slot;
            if (puzzle.Status == PuzzleStatus.Pending)
                puzzle.Status = PuzzleStatus.Available;
        }

        private void Release(PuzzleInstance puzzle)
        {
            slots[puzzle.Slot.Value] = null;
            puzzle.Slot = null;
            if (puzzle.Status == PuzzleStatus.Available)
                puzzle.Status = PuzzleStatus.Pending;
        }

        private static IEnumerable<PuzzleDefinition> Pick(PuzzleDefinition[] bank, bool genuine, int count)
        {
            if (!genuine)
            {
                // Банк уже перемешан по seed. Ложные шаблоны выбираются без квот по типу.
                foreach (PuzzleDefinition definition in bank)
                {
                    if (definition.IsGenuine)
                        continue;
                    yield return definition;
                    if (--count == 0)
                        yield break;
                }
                yield break;
            }

            var types = new HashSet<Type>();
            var selected = new HashSet<PuzzleDefinition>();
            // Сначала берём один случайный шаблон каждого доступного типа.
            foreach (PuzzleDefinition definition in bank)
            {
                if (!definition.IsGenuine || !types.Add(definition.GetType()))
                    continue;
                selected.Add(definition);
                yield return definition;
                if (--count == 0)
                    yield break;
            }

            foreach (PuzzleDefinition definition in bank)
            {
                if (!definition.IsGenuine || !selected.Add(definition))
                    continue;
                yield return definition;
                if (--count == 0)
                    yield break;
            }
        }

        private static void Shuffle<T>(T[] items, Random random)
        {
            for (int i = items.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
        }
    }
}

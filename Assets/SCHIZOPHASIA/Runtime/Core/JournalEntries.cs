using System;
using System.Collections.Generic;

namespace Schizophasia
{
    public sealed class JournalEntries
    {
        private readonly List<Entry> entries = new();
        private readonly HashSet<string> ids = new(StringComparer.Ordinal);

        public sealed class Entry
        {
            public Entry(PuzzleInstance puzzle) => Puzzle = puzzle;
            public PuzzleInstance Puzzle { get; }
            public bool CheckedStep { get; set; }
            public bool SawMismatch { get; set; }
        }

        public int Count => entries.Count;
        public int Page { get; private set; }
        public Entry Current => Page < 2 ? null : entries[Page - 2];
        public int LastPage => entries.Count + 1;

        public bool Record(PuzzleInstance puzzle)
        {
            if (puzzle == null || puzzle.Status == PuzzleStatus.Pending || puzzle.Status == PuzzleStatus.Available ||
                !ids.Add(puzzle.Id))
                return false;
            entries.Add(new Entry(puzzle));
            Page = LastPage;
            return true;
        }

        public bool Move(int direction)
        {
            if (direction != -1 && direction != 1)
                return false;
            int next = Page + direction;
            if (next < 0 || next > LastPage)
                return false;
            Page = next;
            return true;
        }

        public void Clear()
        {
            entries.Clear();
            ids.Clear();
            Page = 0;
        }
    }
}

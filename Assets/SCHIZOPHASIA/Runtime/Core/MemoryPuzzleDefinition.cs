using System;
using System.Collections.Generic;
using System.Globalization;

namespace Schizophasia
{
    public sealed class MemoryPuzzleDefinition : PuzzleDefinition
    {
        public MemoryPuzzleDefinition(string id, bool genuine, int size, float cellSize, float previewSeconds,
            GridCell[] target, GridCell[][] pieces) : base(id, genuine)
        {
            if ((size != 2 && size != 3) || !(cellSize >= .018f && cellSize <= .030f) ||
                !(previewSeconds >= 1 && previewSeconds <= 45) ||
                pieces == null || pieces.Length < 2 || pieces.Length > 5 || target == null ||
                !MemoryGrid.TryMask(size, target, default, 0, out uint targetMask) || !Connected(target))
                throw new ArgumentException("Неверный размер сетки, образец или время показа: " + id);

            var copies = new List<IReadOnlyList<GridCell>>();
            foreach (GridCell[] piece in pieces)
            {
                if (piece == null || piece.Length < 2 || Array.IndexOf(piece, default(GridCell)) < 0 ||
                    new HashSet<GridCell>(piece).Count != piece.Length || !Connected(piece) || !Fits(size, piece))
                    throw new ArgumentException("Некорректная составная деталь: " + id);
                copies.Add(Array.AsReadOnly((GridCell[])piece.Clone()));
            }

            Size = size;
            CellSize = cellSize;
            PreviewSeconds = previewSeconds;
            Target = Array.AsReadOnly((GridCell[])target.Clone());
            TargetMask = targetMask;
            Pieces = copies.AsReadOnly();
        }

        public int Size { get; }
        public float CellSize { get; }
        public float PreviewSeconds { get; }
        public IReadOnlyList<GridCell> Target { get; }
        public uint TargetMask { get; }
        public IReadOnlyList<IReadOnlyList<GridCell>> Pieces { get; }

        internal override bool Accepts(string answer) =>
            uint.TryParse(answer, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint mask) && mask == TargetMask;

        private static bool Fits(int size, GridCell[] piece)
        {
            for (int z = 0; z < size; z++)
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        if (MemoryGrid.TryMask(size, piece, new GridCell(x, y, z), 0, out _))
                            return true;
            return false;
        }

        private static bool Connected(GridCell[] cells)
        {
            var reached = new List<GridCell> { cells[0] };
            for (int i = 0; i < reached.Count; i++)
            {
                foreach (GridCell cell in cells)
                {
                    GridCell difference = reached[i] - cell;
                    if (Math.Abs(difference.X) + Math.Abs(difference.Y) + Math.Abs(difference.Z) == 1 && !reached.Contains(cell))
                        reached.Add(cell);
                }
            }

            return reached.Count == cells.Length;
        }
    }

    public static class MemoryTemplateValidator
    {
        public static bool HasSolution(MemoryPuzzleDefinition definition)
        {
            int volume = 0;
            foreach (IReadOnlyList<GridCell> piece in definition.Pieces)
                volume += piece.Count;
            if (volume != definition.Target.Count)
                return false;

            var possibilities = new List<uint[]>();
            foreach (IReadOnlyList<GridCell> piece in definition.Pieces)
            {
                var placements = new HashSet<uint>();
                // Для валидатора перебираем только размещения внутри образца. Игровая сетка использует все ячейки.
                for (int rotation = 0; rotation < GridRotation.All.Count; rotation++)
                    foreach (GridCell origin in definition.Target)
                        if (MemoryGrid.TryMask(definition.Size, piece, origin, rotation, out uint mask) &&
                            (mask & definition.TargetMask) == mask)
                            placements.Add(mask);

                if (placements.Count == 0)
                    return false;
                var unique = new uint[placements.Count];
                placements.CopyTo(unique);
                possibilities.Add(unique);
            }

            possibilities.Sort((a, b) => a.Length.CompareTo(b.Length));
            return Fill(possibilities, 0, 0, definition.TargetMask);
        }

        private static bool Fill(List<uint[]> possibilities, int piece, uint used, uint target)
        {
            if (piece == possibilities.Count)
                return used == target;
            foreach (uint mask in possibilities[piece])
                if ((used & mask) == 0 && Fill(possibilities, piece + 1, used | mask, target))
                    return true;

            return false;
        }
    }
}

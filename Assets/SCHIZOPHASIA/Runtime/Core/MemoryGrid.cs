using System;
using System.Collections.Generic;
using System.Globalization;

namespace Schizophasia
{
    public readonly struct GridCell : IEquatable<GridCell>
    {
        public GridCell(int x, int y, int z) { X = x; Y = y; Z = z; }
        public int X { get; }
        public int Y { get; }
        public int Z { get; }
        public bool Equals(GridCell other) => X == other.X && Y == other.Y && Z == other.Z;
        public override bool Equals(object other) => other is GridCell cell && Equals(cell);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
        public static GridCell operator +(GridCell a, GridCell b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static GridCell operator -(GridCell a, GridCell b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static GridCell operator *(GridCell a, int scale) => new(a.X * scale, a.Y * scale, a.Z * scale);
        public static int Dot(GridCell a, GridCell b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public static GridCell Cross(GridCell a, GridCell b) =>
            new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    }

    public readonly struct GridRotation
    {
        public static readonly IReadOnlyList<GridRotation> All = CreateRotations();
        public GridRotation(GridCell right, GridCell up)
        {
            Right = right;
            Up = up;
            Forward = GridCell.Cross(right, up);
        }

        public GridCell Right { get; }
        public GridCell Up { get; }
        public GridCell Forward { get; }
        public GridCell Apply(GridCell cell) => Right * cell.X + Up * cell.Y + Forward * cell.Z;

        private static IReadOnlyList<GridRotation> CreateRotations()
        {
            GridCell[] axes = { new(1, 0, 0), new(0, 1, 0), new(0, 0, 1), new(-1, 0, 0), new(0, -1, 0), new(0, 0, -1) };
            var rotations = new List<GridRotation>();
            foreach (GridCell right in axes)
                foreach (GridCell up in axes)
                    if (GridCell.Dot(right, up) == 0)
                        rotations.Add(new GridRotation(right, up));
            return rotations.AsReadOnly();
        }
    }

    public static class MemoryGrid
    {
        public static GridCell Snap(float x, float y, float z) => new(
            (int)Math.Round(x, MidpointRounding.AwayFromZero),
            (int)Math.Round(y, MidpointRounding.AwayFromZero),
            (int)Math.Round(z, MidpointRounding.AwayFromZero));

        public static bool Contains(int size, GridCell cell) =>
            cell.X >= 0 && cell.Y >= 0 && cell.Z >= 0 && cell.X < size && cell.Y < size && cell.Z < size;

        public static bool TryMask(int size, IReadOnlyList<GridCell> piece, GridCell origin, int rotation, out uint mask)
        {
            mask = 0;
            if (rotation < 0 || rotation >= GridRotation.All.Count)
                return false;
            GridRotation orientation = GridRotation.All[rotation];
            foreach (GridCell offset in piece)
            {
                GridCell cell = origin + orientation.Apply(offset);
                if (!Contains(size, cell))
                    return false;
                uint bit = 1u << (cell.X + size * (cell.Y + size * cell.Z));
                if ((mask & bit) != 0)
                    return false;
                mask |= bit;
            }

            return mask != 0;
        }
    }

    public sealed class MemoryAssembly
    {
        private readonly uint[] placements;
        private readonly MemoryPuzzleDefinition definition;

        public MemoryAssembly(MemoryPuzzleDefinition definition)
        {
            this.definition = definition;
            placements = new uint[definition.Pieces.Count];
        }

        public uint Occupied { get; private set; }
        public bool Complete => Array.IndexOf(placements, 0u) < 0;
        public bool IsPlaced(int piece) => placements[piece] != 0;
        public string Answer => Complete ? Occupied.ToString("X", CultureInfo.InvariantCulture) : "";

        public bool TryPlace(int piece, GridCell origin, int rotation)
        {
            uint others = Occupied & ~placements[piece];
            if (!MemoryGrid.TryMask(definition.Size, definition.Pieces[piece], origin, rotation, out uint candidate) ||
                (others & candidate) != 0)
                return false;

            placements[piece] = candidate;
            Occupied = others | candidate;
            return true;
        }

        public void Remove(int piece)
        {
            Occupied &= ~placements[piece];
            placements[piece] = 0;
        }
    }

    public sealed class MemoryPreview
    {
        public bool Started { get; private set; }
        public float Remaining { get; private set; }
        public bool Showing => Remaining > 0;
        public void Show(float duration)
        {
            Started = true;
            Remaining = Math.Max(0, duration);
        }

        public void Tick(float seconds, bool playing)
        {
            if (playing && Showing)
                Remaining = Math.Max(0, Remaining - seconds);
        }
    }
}

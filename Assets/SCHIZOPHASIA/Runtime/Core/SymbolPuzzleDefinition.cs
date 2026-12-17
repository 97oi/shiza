using System;
using System.Collections.Generic;

namespace Schizophasia
{
    public sealed class SymbolPuzzleDefinition : PuzzleDefinition
    {
        private static readonly string[] Names = { "круг", "квадрат", "треугольник", "ромб" };
        public IReadOnlyList<int> Source { get; }
        public IReadOnlyList<int> Mapping { get; }
        public IReadOnlyList<IReadOnlyList<int>> Rings { get; }
        private readonly string answer;

        public SymbolPuzzleDefinition(string id, int[] source, int[] mapping, int[][] rings)
            : base(id, IsPlayable(source, mapping, rings))
        {
            var outsideIn = (int[])source.Clone();
            Array.Reverse(outsideIn);
            Source = Array.AsReadOnly(outsideIn);
            Mapping = Array.AsReadOnly((int[])mapping.Clone());
            var copies = new List<IReadOnlyList<int>>();
            var code = new char[3];
            for (int i = 0; i < 3; i++)
            {
                copies.Add(Array.AsReadOnly((int[])rings[rings.Length - 1 - i].Clone()));
                code[i] = (char)('0' + Mapping[Source[i]]);
            }
            Rings = copies.AsReadOnly();
            answer = new string(code);
        }

        public static string SymbolName(int value) => Names[value];
        internal override bool Accepts(string value) => answer == value;

        private static bool IsPlayable(int[] source, int[] mapping, int[][] rings)
        {
            if (source?.Length != 3 || mapping?.Length != 4 || rings?.Length != 3)
                throw new ArgumentException("Ожидаются три символа, четыре соответствия и три кольца.");
            ValidateIds(source);
            ValidateIds(mapping);
            bool playable = true;
            for (int i = 0; i < 3; i++)
            {
                if (rings[i]?.Length != 4)
                    throw new ArgumentException("На кольце должно быть четыре позиции.");
                ValidateIds(rings[i]);
                if (Array.IndexOf(rings[i], mapping[source[i]]) < 0)
                    playable = false;
            }
            return playable;
        }

        private static void ValidateIds(int[] values)
        {
            foreach (int value in values)
                if (value < 0 || value > 3)
                    throw new ArgumentOutOfRangeException(nameof(values));
        }
    }

    public sealed class RingPosition
    {
        public int Index { get; private set; }

        public void Step(int count) => Index = (Index + count + 4) % 4;

        public void Snap(float angle) =>
            Index = ((int)Math.Round(angle / 90, MidpointRounding.AwayFromZero) % 4 + 4) % 4;
    }
}

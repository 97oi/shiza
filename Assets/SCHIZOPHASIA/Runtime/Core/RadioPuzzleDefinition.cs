using System;
using System.Collections.Generic;

namespace Schizophasia
{
    public sealed class RadioPuzzleDefinition : PuzzleDefinition
    {
        private readonly string answer;
        public IReadOnlyList<int> Sample { get; }
        public IReadOnlyList<int> Buttons { get; }

        public RadioPuzzleDefinition(string id, int[] sample, int[] buttons)
            : base(id, IsPlayable(sample, buttons))
        {
            Sample = Array.AsReadOnly((int[])sample.Clone());
            Buttons = Array.AsReadOnly((int[])buttons.Clone());
            var code = new char[sample.Length];
            for (int i = 0; i < sample.Length; i++)
                code[i] = (char)('0' + sample[i]);
            answer = new string(code);
        }

        internal override bool Accepts(string value) => answer == value;

        private static bool IsPlayable(int[] sample, int[] buttons)
        {
            if (sample == null || sample.Length < 3 || sample.Length > 5 || buttons == null || buttons.Length != 4)
                throw new ArgumentException("Ожидается 3–5 сигналов и четыре кнопки.");
            foreach (int signal in buttons)
                if (signal < 0 || signal > 3)
                    throw new ArgumentOutOfRangeException(nameof(buttons));
            bool playable = true;
            foreach (int signal in sample)
            {
                if (signal < 0 || signal > 3)
                    throw new ArgumentOutOfRangeException(nameof(sample));
                if (Array.IndexOf(buttons, signal) < 0)
                    playable = false;
            }
            return playable;
        }
    }

    public sealed class RadioAnswer
    {
        private readonly List<int> values = new();
        private readonly RadioPuzzleDefinition definition;
        public IReadOnlyList<int> Values => values;
        public bool Complete => values.Count == definition.Sample.Count;

        public RadioAnswer(RadioPuzzleDefinition definition) => this.definition = definition;

        public void AddButton(int button)
        {
            if (!Complete && button >= 0 && button < definition.Buttons.Count)
                values.Add(definition.Buttons[button]);
        }

        public void Undo()
        {
            if (values.Count > 0)
                values.RemoveAt(values.Count - 1);
        }

        public void Clear() => values.Clear();

        public string Code()
        {
            if (!Complete)
                return "";
            var code = new char[values.Count];
            for (int i = 0; i < values.Count; i++)
                code[i] = (char)('0' + values[i]);
            return new string(code);
        }
    }
}

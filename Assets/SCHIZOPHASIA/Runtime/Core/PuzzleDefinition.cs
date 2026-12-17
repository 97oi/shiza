using System;
using System.Collections.Generic;
using System.Globalization;

namespace Schizophasia
{
    public abstract class PuzzleDefinition
    {
        protected PuzzleDefinition(string templateId, bool genuine)
        {
            if (string.IsNullOrWhiteSpace(templateId))
                throw new ArgumentException("Expected a template identifier.", nameof(templateId));
            TemplateId = templateId;
            IsGenuine = genuine;
        }

        public string TemplateId { get; }
        internal bool IsGenuine { get; }
        internal abstract bool Accepts(string answer);
    }

    public sealed class NumericSequencePuzzle : PuzzleDefinition
    {
        private readonly int answer;
        public string Sequence { get; }
        public string Rule { get; }
        public IReadOnlyList<int> Choices { get; }

        public NumericSequencePuzzle(string templateId, int first, int step, int[] choices)
            : base(templateId, ContainsAnswer(first, step, choices))
        {
            Choices = Array.AsReadOnly((int[])choices.Clone());
            checked
            {
                answer = first + 3 * step;
                Sequence = FormattableString.Invariant(
                    $"{first}, {first + step}, {first + 2 * step}, ?");
                Rule = FormattableString.Invariant($"Прибавляй {step} к предыдущему числу.");
            }
        }

        private static bool ContainsAnswer(int first, int step, int[] choices)
        {
            if (step <= 0)
                throw new ArgumentOutOfRangeException(nameof(step));
            if (choices == null || choices.Length != 3 || new HashSet<int>(choices).Count != 3)
                throw new ArgumentException("Expected three different choices.", nameof(choices));
            return Array.IndexOf(choices, checked(first + 3 * step)) >= 0;
        }

        internal override bool Accepts(string value) =>
            IsGenuine && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) && number == answer;
    }
}

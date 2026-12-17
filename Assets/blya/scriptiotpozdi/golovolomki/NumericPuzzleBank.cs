using System;
using System.Collections.Generic;
using UnityEngine;

namespace Schizophasia
{
    [CreateAssetMenu(menuName = "SCHIZOPHASIA/Numeric puzzle bank")]
    public sealed class NumericPuzzleBank : ScriptableObject
    {
        [Serializable]
        private sealed class Template
        {
            public string id;
            public int first;
            [Min(1)] public int step;
            public int[] choices;
        }

        [SerializeField] private Template[] templates;

        internal List<PuzzleDefinition> Create(int seed)
        {
            if (templates == null)
                throw new InvalidOperationException("В банке числовых задач нет шаблонов.");
            var result = new List<PuzzleDefinition>();
            var random = new System.Random(seed);
            foreach (Template template in templates)
            {
                if (template == null || template.choices == null)
                    throw new InvalidOperationException("В числовом шаблоне отсутствуют варианты ответа.");
                var choices = (int[])template.choices.Clone();
                // Позиция правильного ответа меняется от раунда к раунду.
                for (int i = choices.Length - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    (choices[i], choices[j]) = (choices[j], choices[i]);
                }
                result.Add(new NumericSequencePuzzle(template.id, template.first, template.step, choices));
            }
            return result;
        }
    }
}

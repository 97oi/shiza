using System;
using System.Collections.Generic;
using UnityEngine;

namespace Schizophasia
{
    [CreateAssetMenu(menuName = "SCHIZOPHASIA/Radio puzzle bank")]
    public sealed class RadioPuzzleBank : ScriptableObject
    {
        [Serializable]
        private sealed class Template
        {
            public string id;
            public int[] sample;
            public int[] buttons;
        }
        [SerializeField] private Template[] templates;

        public List<PuzzleDefinition> Create()
        {
            var definitions = new List<PuzzleDefinition>();
            foreach (Template template in templates ?? Array.Empty<Template>())
            {
                if (template == null)
                    throw new InvalidOperationException("Пустой шаблон радиоприёмника.");
                definitions.Add(new RadioPuzzleDefinition(template.id, template.sample, template.buttons));
            }
            return definitions;
        }
    }
}

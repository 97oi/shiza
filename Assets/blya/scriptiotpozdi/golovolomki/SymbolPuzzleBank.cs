using System;
using System.Collections.Generic;
using UnityEngine;

namespace Schizophasia
{
    [CreateAssetMenu(menuName = "SCHIZOPHASIA/Symbol puzzle bank")]
    public sealed class SymbolPuzzleBank : ScriptableObject
    {
        [Serializable]
        private sealed class Template
        {
            public string id;
            public int[] source;
            public int[] mapping;
            public int[] inner;
            public int[] middle;
            public int[] outer;
        }
        [SerializeField] private Template[] templates;

        public List<PuzzleDefinition> Create()
        {
            var definitions = new List<PuzzleDefinition>();
            foreach (Template template in templates ?? Array.Empty<Template>())
            {
                if (template == null)
                    throw new InvalidOperationException("Пустой шаблон колец.");
                definitions.Add(new SymbolPuzzleDefinition(template.id, template.source, template.mapping,
                    new[] { template.inner, template.middle, template.outer }));
            }
            return definitions;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Schizophasia
{
    [CreateAssetMenu(menuName = "SCHIZOPHASIA/Maze puzzle bank")]
    public sealed class MazePuzzleBank : ScriptableObject
    {
        [Serializable]
        private sealed class Template
        {
            public string id;
            public string[] rows;
        }
        [SerializeField] private Template[] templates;

        public List<PuzzleDefinition> Create()
        {
            var result = new List<PuzzleDefinition>();
            foreach (Template template in templates ?? Array.Empty<Template>())
            {
                if (template == null)
                    throw new InvalidOperationException("Пустой шаблон лабиринта.");
                result.Add(new MazePuzzleDefinition(template.id, template.rows));
            }
            return result;
        }
    }
}

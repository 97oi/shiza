using System;
using System.Collections.Generic;
using UnityEngine;

namespace Schizophasia
{
    [CreateAssetMenu(menuName = "SCHIZOPHASIA/Memory puzzle bank")]
    public sealed class MemoryPuzzleBank : ScriptableObject
    {
        [Serializable]
        private sealed class Piece
        {
            public Vector3Int[] cells;
        }

        [Serializable]
        private sealed class Template
        {
            public string id;
            public bool genuine;
            [Range(2, 3)] public int size = 3;
            [Range(.018f, .030f)] public float cellSize = .028f;
            [Range(1, 45)] public float previewSeconds = 10;
            public Vector3Int[] target;
            public Piece[] pieces;
        }

        [SerializeField] private Template[] templates;

        public List<MemoryPuzzleDefinition> Create()
        {
            if (templates == null)
                throw new InvalidOperationException("В банке задач на память нет шаблонов.");

            var result = new List<MemoryPuzzleDefinition>();
            foreach (Template template in templates)
            {
                if (template?.pieces == null || template.target == null)
                    throw new InvalidOperationException("У задачи на память нет образца или деталей.");
                var pieces = new GridCell[template.pieces.Length][];
                for (int i = 0; i < pieces.Length; i++)
                    pieces[i] = ConvertCells(template.pieces[i]?.cells);
                result.Add(new MemoryPuzzleDefinition(template.id, template.genuine, template.size,
                    template.cellSize, template.previewSeconds, ConvertCells(template.target), pieces));
            }
            return result;
        }

        private static GridCell[] ConvertCells(Vector3Int[] cells)
        {
            if (cells == null)
                return null;
            var result = new GridCell[cells.Length];
            for (int i = 0; i < cells.Length; i++)
                result[i] = new GridCell(cells[i].x, cells[i].y, cells[i].z);
            return result;
        }

#if UNITY_EDITOR
        [ContextMenu("Проверить решаемость шаблонов")]
        private void ValidateTemplates()
        {
            try
            {
                List<MemoryPuzzleDefinition> definitions = Create();
                var ids = new HashSet<string>();
                int real = 0, falseCount = 0;
                for (int i = 0; i < definitions.Count; i++)
                {
                    MemoryPuzzleDefinition definition = definitions[i];
                    bool solution = MemoryTemplateValidator.HasSolution(definition);
                    if (solution != templates[i].genuine || !ids.Add(definition.TemplateId))
                        throw new InvalidOperationException("Проверь подлинность и ID: " + definition.TemplateId);
                    if (solution)
                        real++;
                    else
                        falseCount++;
                }

                if (real < 3 || falseCount < 3)
                    throw new InvalidOperationException("Требуются минимум три настоящих и три ложных шаблона.");
            }
            catch (Exception exception)
            {
                Debug.LogError(exception.Message, this);
            }
        }
#endif
    }
}

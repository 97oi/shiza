using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Schizophasia
{
    public sealed class PuzzleHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private Renderer[] targets;
        private readonly HashSet<int> pointers = new();
        private MaterialPropertyBlock previous;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        private void Awake() => previous = new MaterialPropertyBlock();

        public void OnPointerEnter(PointerEventData pointer)
        {
            if (pointers.Add(pointer.pointerId) && pointers.Count == 1)
                SetHighlight(true);
        }

        public void OnPointerExit(PointerEventData pointer)
        {
            if (pointers.Remove(pointer.pointerId) && pointers.Count == 0)
                SetHighlight(false);
        }

        private void OnDisable()
        {
            if (pointers.Count == 0)
                return;
            pointers.Clear();
            SetHighlight(false);
        }

        private void SetHighlight(bool enabled)
        {
            if (previous == null || targets == null)
                return;
            foreach (var target in targets)
            {
                if (target == null)
                    continue;
                var materials = target.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (material == null || !material.HasProperty(BaseColor))
                        continue;
                    target.GetPropertyBlock(previous, i);
                    Color color = material.GetColor(BaseColor);
                    previous.SetColor(BaseColor, enabled ? Color.Lerp(color, new Color(.93f, .80f, .59f), .19f) : color);
                    target.SetPropertyBlock(previous, i);
                }
            }
        }
    }
}

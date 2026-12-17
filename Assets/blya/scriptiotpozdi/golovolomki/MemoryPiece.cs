using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class MemoryPiece : MonoBehaviour
    {
        [SerializeField] private Grabbable grab;
        [SerializeField] private Behaviour controllerGrab;
        [SerializeField] private Behaviour handGrab;
        [SerializeField] private Transform cells;
        [SerializeField] private GameObject editorPreview;
        [SerializeField] private BoxCollider grabCollider;

        public bool Held => grab.SelectingPoints?.Count > 0;
        internal bool WasHeld { get; set; }
        internal Vector3 Home { get; private set; }

        internal void Build(IReadOnlyList<GridCell> shape, Transform cellPrefab, float cellSize, Vector3 trayCenter)
        {
            editorPreview.SetActive(false);
            var bounds = new Bounds(Vector3.zero, Vector3.one * cellSize);
            foreach (GridCell cell in shape)
            {
                Vector3 center = MemoryPuzzleView.Vector(cell) * cellSize;
                Transform part = Instantiate(cellPrefab, cells);
                part.localPosition = center;
                part.localScale = Vector3.one * cellSize;
                bounds.Encapsulate(center + Vector3.one * (cellSize / 2));
                bounds.Encapsulate(center - Vector3.one * (cellSize / 2));
            }

            // Один Grabbable держит всю деталь. Коллайдер захвата не проверяет сборку.
            grabCollider.center = bounds.center;
            grabCollider.size = bounds.size;
            Home = trayCenter - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            ReturnHome();
        }

        internal void SetGrab(bool enabled)
        {
            if (enabled == controllerGrab.enabled && enabled == handGrab.enabled)
                return;
            controllerGrab.enabled = enabled;
            handGrab.enabled = enabled;
        }

        internal void ReturnHome() => transform.SetLocalPositionAndRotation(Home, Quaternion.identity);
    }
}

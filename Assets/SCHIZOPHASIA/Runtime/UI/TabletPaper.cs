using UnityEngine;
using UnityEngine.UI;

namespace Schizophasia
{
    [AddComponentMenu("UI/Tablet Paper")]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TabletPaper : MaskableGraphic
    {
        [SerializeField] private Vector2[] outline =
        {
            new(0, 0), new(1, 0), new(1, 1), new(0, 1)
        };

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (outline == null || outline.Length < 3)
                return;

            Rect bounds = GetPixelAdjustedRect();
            mesh.AddVert(bounds.center, color, Vector2.zero);
            foreach (Vector2 point in outline)
            {
                Vector2 position = bounds.min + Vector2.Scale(point, bounds.size);
                mesh.AddVert(position, color, Vector2.zero);
            }
            for (int i = 0; i < outline.Length; i++)
                mesh.AddTriangle(0, i + 1, (i + 1) % outline.Length + 1);
        }

        public void SetOutline(Vector2[] points)
        {
            outline = points;
            SetVerticesDirty();
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Meta.XR.MRUtilityKit;
using TMPro;
using UnityEngine;
using Label = Meta.XR.MRUtilityKit.MRUKAnchor.SceneLabels;

namespace Schizophasia
{
    public sealed class RoomVisualization : MonoBehaviour
    {
        [SerializeField] private LineRenderer outlinePrefab;
        [SerializeField] private TMP_Text labelPrefab;
        [SerializeField] private Material structure;
        [SerializeField] private Material furniture;
        [SerializeField] private Material doorway;
        [SerializeField] private Material selected;
        [SerializeField] private Material ignored;
        [SerializeField] private Material puzzle;
        [SerializeField] private Material horror;
        [SerializeField] private bool showPuzzleDebug;
        [SerializeField] private bool showHorrorDebug;
        public bool ShowsPuzzleZones
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return showPuzzleDebug;
#else
                return false;
#endif
            }
        }
        private LineRenderer hoverLine;
        private LineRenderer draftLine;
        private static readonly int[] BoxOrder = { 0, 1, 3, 2, 0, 4, 5, 1, 5, 7, 3, 7, 6, 2, 6, 4 };
        private readonly Vector3[] draftPath = new Vector3[BoxOrder.Length];
        private Vector3 previousDraftCenter;
        private Vector3 previousDraftSize;
        private Quaternion previousDraftRotation;
        private bool previousDraftValid;
        private MRUKAnchor shownAnchor;
        private RoomLocalShape shownLocal;
        [SerializeField, Min(0.001f)] private float outlineWidth = 0.006f;
        [SerializeField, Min(0.001f)] private float zoneWidth = 0.012f;
        [SerializeField, Min(0)] private float appearDuration = 0.45f;
        private readonly List<GameObject> visuals = new List<GameObject>();
        private readonly List<LineRenderer> lines = new List<LineRenderer>();
        private float revealStarted;

        public void Clear()
        {
            foreach (var visual in visuals)
            {
                visual.SetActive(false);
                Destroy(visual);
            }
            visuals.Clear();
            lines.Clear();
        }

        public void Draw(IReadOnlyList<MRUKAnchor> anchors, HashSet<MRUKAnchor> excluded, MRUKAnchor focus,
            IReadOnlyList<RoomZone> puzzles, IReadOnlyList<RoomZone> horrorZones, float width, Vector3 viewer)
        {
            Clear();
            revealStarted = Time.unscaledTime;
            foreach (var anchor in anchors)
            {
                var material = anchor == focus ? selected : excluded.Contains(anchor) ? ignored
                    : anchor.HasAnyLabel(Label.DOOR_FRAME | Label.WINDOW_FRAME) ? doorway
                    : anchor.VolumeBounds.HasValue ? furniture : structure;
                var plane = RoomPlacement.PlanePoints(anchor);
                Vector3 center = anchor.transform.position;
                if (plane.Length >= 3)
                {
                    center = plane.Aggregate(Vector3.zero, (sum, p) => sum + p) / plane.Length;
                    var offset = (viewer - center).normalized * 0.012f;
                    Line(plane.Select(p => p + offset).ToArray(), material, outlineWidth, true);
                }
                if (anchor.VolumeBounds.HasValue)
                {
                    var b = anchor.VolumeBounds.Value;
                    var t = anchor.transform;
                    center = t.TransformPoint(b.center);
                    Vector3[] box = new Vector3[8];
                    for (int i = 0; i < box.Length; i++)
                        box[i] = t.TransformPoint(new Vector3(
                            (i & 1) == 0 ? b.min.x : b.max.x,
                            (i & 2) == 0 ? b.min.y : b.max.y,
                            (i & 4) == 0 ? b.min.z : b.max.z));
                    center.y = box.Max(p => p.y);
                    Line(new[] { box[0], box[1], box[3], box[2], box[0], box[4], box[5], box[1],
                        box[5], box[7], box[3], box[7], box[6], box[2], box[6], box[4] }, material, outlineWidth, false);
                }

                bool showLabel = anchor == focus || !anchor.HasAnyLabel(Label.WALL_FACE | Label.INNER_WALL_FACE | Label.FLOOR | Label.CEILING)
                    || plane.Length >= 3;
                if (showLabel)
                    Caption(NameFor(anchor) + (excluded.Contains(anchor) ? " (исключено)" : ""),
                        center + Vector3.up * (anchor.VolumeBounds.HasValue ? 0.10f : 0.04f), viewer);
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            for (int i = 0; ShowsPuzzleZones && i < puzzles.Count; i++)
            {
                var zone = puzzles[i];
                Square(zone.Center + Vector3.up * 0.035f, zone.Rotation, width, puzzle, zoneWidth);
                Caption(zone.IsFallback ? "Запасная зона" : "Игровая зона " + (i + 1),
                    zone.Center + Vector3.up * 0.16f, viewer);
            }
            if (!showHorrorDebug) return;
            foreach (var zone in horrorZones)
            {
                if (zone.Support.HasAnyLabel(Label.FLOOR))
                {
                    Square(zone.Center, zone.Rotation, 0.32f, horror, zoneWidth);
                    Caption("Зона эффекта", zone.Center + Vector3.up * 0.16f, viewer);
                    continue;
                }

                var half = zone.Rotation * Vector3.right * 0.17f;
                Line(new[] { zone.Center - half + Vector3.up * 0.24f, zone.Center - half - Vector3.up * 0.24f,
                    zone.Center + half - Vector3.up * 0.24f, zone.Center + half + Vector3.up * 0.24f },
                    horror, zoneWidth, true);
                Caption("Зона эффекта", zone.Center + Vector3.up * 0.28f, viewer);
            }
#endif
        }

        public void DrawLocal(RoomLocalShape shape, bool active, bool excluded, Vector3 viewer)
        {
            Line(BoxPath(shape.Center, shape.Size, shape.Rotation), active ? selected : excluded ? ignored : furniture,
                outlineWidth, false);
            Caption(shape.Name + (excluded ? " (исключено)" : ""), shape.Center + Vector3.up * (shape.Size.y / 2f + 0.10f), viewer);
        }

        public void ShowHover(MRUKAnchor anchor, RoomLocalShape local)
        {
            if (anchor == shownAnchor && local == shownLocal) return;
            shownAnchor = anchor;
            shownLocal = local;
            if (hoverLine != null) hoverLine.gameObject.SetActive(false);
            if (local != null)
                DrawOverlay(ref hoverLine, BoxPath(local.Center, local.Size, local.Rotation), selected, false);
            else if (anchor != null && anchor.VolumeBounds is Bounds box)
            {
                var corners = RoomSetupController.BoxCorners(box).Select(anchor.transform.TransformPoint).ToArray();
                DrawOverlay(ref hoverLine, BoxPath(corners), selected, false);
            }
            else if (anchor != null)
                DrawOverlay(ref hoverLine, RoomPlacement.PlanePoints(anchor), selected, true);
        }

        public void ShowDraft(Vector3 center, Vector3 size, Quaternion rotation, bool valid)
        {
            if (draftLine != null && draftLine.gameObject.activeSelf && center.Equals(previousDraftCenter) &&
                size.Equals(previousDraftSize) && rotation.Equals(previousDraftRotation) && valid == previousDraftValid)
                return;

            var half = size * 0.5f;
            for (int i = 0; i < BoxOrder.Length; i++)
                draftPath[i] = center + rotation * RoomSetupController.BoxCorner(half, BoxOrder[i]);

            DrawOverlay(ref draftLine, draftPath, valid ? puzzle : doorway, false);
            previousDraftCenter = center;
            previousDraftSize = size;
            previousDraftRotation = rotation;
            previousDraftValid = valid;
        }

        public void HideDraft()
        {
            if (draftLine != null) draftLine.gameObject.SetActive(false);
            ShowHover(null, null);
        }

        private void DrawOverlay(ref LineRenderer line, Vector3[] points, Material mat, bool loop)
        {
            if (points.Length < 2) return;
            if (line == null)
            {
                line = Instantiate(outlinePrefab, transform);
                line.useWorldSpace = true;
                line.widthCurve = AnimationCurve.Constant(0, 1, zoneWidth);
                line.widthMultiplier = 1;
            }
            if (line.sharedMaterial != mat)
                line.sharedMaterial = mat;
            if (line.loop != loop)
                line.loop = loop;
            if (line.positionCount != points.Length)
                line.positionCount = points.Length;
            line.SetPositions(points);
            line.gameObject.SetActive(true);
        }

        private static Vector3[] BoxPath(Vector3 center, Vector3 size, Quaternion rotation) =>
            BoxPath(RoomSetupController.BoxCorners(new Bounds(Vector3.zero, size))
                .Select(p => center + rotation * p).ToArray());

        private static Vector3[] BoxPath(Vector3[] corners)
        {
            var path = new Vector3[BoxOrder.Length];
            for (int i = 0; i < BoxOrder.Length; i++)
                path[i] = corners[BoxOrder[i]];
            return path;
        }

        private void Update()
        {
            if (lines.Count == 0)
                return;
            float t = appearDuration <= 0 ? 1f : Mathf.Clamp01((Time.unscaledTime - revealStarted) / appearDuration);
            foreach (var line in lines)
            {
                line.widthMultiplier = Mathf.Lerp(0.001f, 1, t);
            }
            if (t >= 1)
                lines.Clear();
        }

        private void Square(Vector3 position, Quaternion rotation, float width, Material material, float lineWidth)
        {
            var half = width * 0.5f;
            Line(new[] { position + rotation * new Vector3(-half, 0, -half), position + rotation * new Vector3(-half, 0, half),
                position + rotation * new Vector3(half, 0, half), position + rotation * new Vector3(half, 0, -half) },
                material, lineWidth, true);
        }

        private void Line(Vector3[] points, Material material, float width, bool loop)
        {
            var line = Instantiate(outlinePrefab, transform);
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.loop = loop;
            line.widthCurve = AnimationCurve.Constant(0, 1, width);
            line.widthMultiplier = 0.001f;
            line.positionCount = points.Length;
            line.SetPositions(points);
            lines.Add(line);
            visuals.Add(line.gameObject);
        }

        private void Caption(string value, Vector3 point, Vector3 viewer)
        {
            var towards = viewer - point;
            if (towards.sqrMagnitude < 0.01f)
                return;
            var caption = Instantiate(labelPrefab, point + towards.normalized * 0.035f,
                Quaternion.LookRotation(-towards), transform);
            caption.SetText(value);
            visuals.Add(caption.gameObject);
        }

        public static string NameFor(MRUKAnchor anchor)
        {
            if (anchor.HasAnyLabel(Label.FLOOR)) return "Пол";
            if (anchor.HasAnyLabel(Label.CEILING)) return "Потолок";
            if (anchor.HasAnyLabel(Label.DOOR_FRAME)) return "Дверной проём";
            if (anchor.HasAnyLabel(Label.WINDOW_FRAME)) return "Окно";
            if (anchor.HasAnyLabel(Label.WALL_FACE | Label.INNER_WALL_FACE)) return "Стена";
            if (anchor.HasAnyLabel(Label.TABLE)) return "Стол";
            if (anchor.HasAnyLabel(Label.STORAGE)) return "Шкаф или полка";
            if (anchor.HasAnyLabel(Label.COUCH)) return "Диван";
            if (anchor.HasAnyLabel(Label.BED)) return "Кровать";
            if (anchor.HasAnyLabel(Label.SCREEN)) return "Экран";
            if (anchor.HasAnyLabel(Label.LAMP)) return "Светильник";
            if (anchor.HasAnyLabel(Label.PLANT)) return "Растение";
            if (anchor.HasAnyLabel(Label.WALL_ART)) return "Настенный декор";
            return "Предмет";
        }
    }
}

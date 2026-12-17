using System;
using System.Collections.Generic;
using System.Linq;
using Meta.XR.MRUtilityKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Label = Meta.XR.MRUtilityKit.MRUKAnchor.SceneLabels;

namespace Schizophasia
{
    public sealed partial class RoomSetupController
    {
        [SerializeField] private GameObject tools;
        [SerializeField] private GameObject actions;
        [SerializeField] private GameObject editorControls;
        [SerializeField] private TMP_Text editorStatus;
        [SerializeField] private RoomManualCollider physicalProxy;
        [SerializeField] private GameObject editObjectAction, removeObjectAction, exclusionAction;
        [SerializeField] private GameObject kindAction;
        [SerializeField] private TMP_Text pointLabel;
        [SerializeField] private Button applyAction;
        [SerializeField] private TMP_Text exclusionLabel;
        [SerializeField] private TMP_Text parameterLabel;
        [SerializeField] private Slider objectParameter;
        [SerializeField] private RoomResizeHandle resizeHandlePrefab;
        private readonly RoomResizeHandle[] resizeHandles = new RoomResizeHandle[3];
        private bool choosingSize;
        private int sizeAxis;
        private readonly List<GameObject> hiddenRoomViews = new List<GameObject>();
        private bool waitingForPoint;
        private readonly List<RoomLocalShape> localObjects = new List<RoomLocalShape>();
        private readonly HashSet<Guid> ignoredLocal = new HashSet<Guid>();
        private readonly List<GameObject> proxies = new List<GameObject>();
        private RoomLocalShape selectedLocal;
        private RoomLocalShape draft;
        private bool editingObject;
        private MRUKAnchor hoverAnchor;
        private RoomLocalShape hoverLocal;
        private float nearest;
        private bool wantsSelection;
        private Vector3 hitPoint;
        private bool pointed;
        private Vector3 lastPoint;
        private bool hasLastPoint;
        private static readonly string[] SizeFields = { "Ширина", "Высота", "Глубина" };

        public bool CanUseRoomRay => preparationOpen && previewRoom != null && game.HasTrackedHead &&
            tools.activeInHierarchy;

        internal bool ContainsTablet(Vector3 point, Quaternion rotation, Vector3 half)
        {
            var room = game.Flow.State == GameState.Results
                ? provider.Current(head.position)
                : previewRoom != null ? previewRoom : ConfirmedPlan?.Room;
            if (room == null)
                return true;
            for (int i = 0; i < 8; i++)
                if (!room.IsPositionInRoom(point + rotation * BoxCorner(half, i)))
                    return false;
            foreach (var shape in localObjects)
                if (shape.Intersects(point, half, rotation))
                    return false;
            return true;
        }

        public void BeginRayFrame()
        {
            hoverAnchor = null;
            hoverLocal = null;
            nearest = float.PositiveInfinity;
            wantsSelection = pointed = false;
        }

        public void SampleRoomRay(Ray ray, float reach, bool clicked)
        {
            SubmitRoomRay(ray, FirstRoomSurface(ray, reach), clicked);
        }

        internal void SubmitRoomRay(Ray ray, RoomRayHit hit, bool clicked)
        {
            if (!hit.Selectable || hit.Distance >= nearest && (!clicked || wantsSelection) || wantsSelection && !clicked) return;
            nearest = hit.Distance;
            hoverAnchor = hit.Anchor;
            hoverLocal = hit.Local;
            wantsSelection = clicked;
            hitPoint = ray.GetPoint(hit.Distance);
            pointed = true;
        }

        public void EndRayFrame()
        {
            visualization.ShowHover(preparationOpen ? hoverAnchor : null, preparationOpen ? hoverLocal : null);
            if (!pointed) return;
            lastPoint = hitPoint;
            hasLastPoint = true;
            if (!wantsSelection) return;

            if (editingObject)
            {
                if (!waitingForPoint) return;
                waitingForPoint = false;
                var point = hitPoint;
                point.y += draft.Size.y * 0.5f;
                draft = draft.With(center: point);
                ShowEditor();
                return;
            }

            if (hoverLocal != null) SelectLocal(hoverLocal);
            else Select(hoverAnchor);
            OpenTools();
        }

        public void OpenTools()
        {
            if (!preparationOpen || previewRoom == null || !game.HasTrackedHead || tools == null) return;
            editingObject = false;
            draft = null;
            waitingForPoint = false;
            visualization.HideDraft();
            ClearResizeHandles();
            ShowToolsOnly();
            editorControls.SetActive(false);
            actions.SetActive(true);
            RefreshActions();
        }

        private void ShowToolsOnly()
        {
            if (hiddenRoomViews.Count == 0)
            {
                foreach (Transform view in tools.transform.parent)
                {
                    if (view == tools.transform || !view.gameObject.activeSelf) continue;
                    hiddenRoomViews.Add(view.gameObject);
                    view.gameObject.SetActive(false);
                }
            }
            tools.SetActive(true);
        }

        private void RefreshActions()
        {
            bool local = selectedLocal != null;
            if (exclusionLabel != null)
            {
                bool omitted = local ? ignoredLocal.Contains(selectedLocal.Id) : selected != null && excluded.Contains(selected);
                exclusionLabel.SetText(omitted ? "Вернуть в размещение" : "Исключить из размещения");
            }
            editObjectAction.SetActive(local || IsFurniture(selected));
            removeObjectAction.SetActive(local);
            exclusionAction.SetActive(CanExclude);
            editorStatus.SetText(SelectionDescription());
        }

        public void ToggleFromTools()
        {
            ToggleExclusion();
            if (tools.activeSelf) RefreshActions();
        }

        public void ArmPoint()
        {
            if (!editingObject) return;
            ClearResizeHandles();
            waitingForPoint = !waitingForPoint;
            ShowEditor();
        }

        private void RestoreRoomViews()
        {
            foreach (var view in hiddenRoomViews)
                if (view != null) view.SetActive(true);
            hiddenRoomViews.Clear();
        }

        private string SelectionDescription()
        {
            if (selectedLocal != null)
                return $"{selectedLocal.Name}: {selectedLocal.Size.x:F2} × {selectedLocal.Size.y:F2} × {selectedLocal.Size.z:F2} м";
            if (selected == null) return "Предмет не выбран";
            if (selected.VolumeBounds is Bounds box)
                return $"{RoomVisualization.NameFor(selected)}: {box.size.x:F2} × {box.size.y:F2} × {box.size.z:F2} м";
            if (selected.PlaneRect is Rect plane)
                return $"{RoomVisualization.NameFor(selected)}: {plane.width:F2} × {plane.height:F2} м";
            return RoomVisualization.NameFor(selected);
        }

        public void CloseTools()
        {
            editingObject = false;
            draft = null;
            waitingForPoint = false;
            visualization.HideDraft();
            ClearResizeHandles();
            if (tools != null) tools.SetActive(false);
            RestoreRoomViews();
            if (preparationOpen && previewRoom != null) RefreshView();
        }

        public void AddObject()
        {
            if (!CanUseRoomRay) return;
            var size = new Vector3(0.65f, 0.78f, 0.55f);
            var position = hasLastPoint ? lastPoint : head.position + Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            Transform floor = RoomPlacement.PrimaryFloor(previewRoom).transform;
            position.y = RoomPlacementSettings.FloorHeightAt(floor.position, floor.forward, position) + size.y * 0.5f;
            draft = new RoomLocalShape(Guid.NewGuid(), null, RoomObjectKind.Table, position, size, head.eulerAngles.y);
            BeginEdit();
        }

        public void EditObject()
        {
            if (!CanUseRoomRay || selectedLocal == null && (selected == null ||
                selected.HasAnyLabel(Label.FLOOR | Label.CEILING | Label.WALL_FACE | Label.INNER_WALL_FACE))) return;
            draft = selectedLocal;
            if (draft == null)
            {
                var t = selected.transform;
                var corners = RoomPlacement.PlanePoints(selected);
                if (selected.VolumeBounds is Bounds b)
                    corners = BoxCorners(b).Select(t.TransformPoint).ToArray();
                if (corners.Length < 3) return;
                Vector3 center = corners.Aggregate(Vector3.zero, (sum, p) => sum + p) / corners.Length;
                var forward = Vector3.ProjectOnPlane(t.forward, Vector3.up);
                if (forward.sqrMagnitude < 0.1f) forward = Vector3.ProjectOnPlane(t.up, Vector3.up);
                float yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
                Quaternion inv = Quaternion.Euler(0, -yaw, 0);
                var localBounds = new Bounds(inv * (corners[0] - center), Vector3.zero);
                foreach (var point in corners) localBounds.Encapsulate(inv * (point - center));
                var size = Vector3.Max(localBounds.size, Vector3.one * 0.15f);
                var kind = selected.HasAnyLabel(Label.TABLE) ? RoomObjectKind.Table :
                    selected.HasAnyLabel(Label.STORAGE) ? RoomObjectKind.Storage : RoomObjectKind.Obstacle;
                draft = new RoomLocalShape(Guid.NewGuid(), selected, kind, center, size, yaw);
            }
            BeginEdit();
        }

        public void DeleteObject()
        {
            if (!CanUseRoomRay || selectedLocal == null) return;
            var old = selectedLocal;
            localObjects.Remove(old);
            ignoredLocal.Remove(old.Id);
            selectedLocal = null;
            selected = old.Source;
            ApplyLocal();
            OpenTools();
        }

        private void BeginEdit()
        {
            editingObject = true;
            choosingSize = false;
            sizeAxis = -1;
            waitingForPoint = false;
            ShowToolsOnly();
            actions.SetActive(false);
            editorControls.SetActive(true);
            if (objectParameter != null)
            {
                objectParameter.gameObject.SetActive(false);
                parameterLabel.gameObject.SetActive(false);
            }
            kindAction.SetActive(true);
            ShowEditor();
        }

        public void EditSize()
        {
            if (!editingObject || objectParameter == null)
                return;
            sizeAxis = (sizeAxis + 1) % 3;
            choosingSize = true;
            ConfigureParameter(SizeFields[sizeAxis], .15f, 3f, draft.Size[sizeAxis]);
            if (resizeHandlePrefab == null || resizeHandles[0] != null)
                return;
            for (int i = 0; i < resizeHandles.Length; i++)
            {
                RoomResizeHandle handle = Instantiate(resizeHandlePrefab, transform);
                handle.Bind(this, i);
                handle.Refresh(draft);
                resizeHandles[i] = handle;
            }
        }

        public void EditAngle()
        {
            if (!editingObject || objectParameter == null)
                return;
            ClearResizeHandles();
            choosingSize = false;
            ConfigureParameter("Угол", 0f, 360f, Mathf.Repeat(draft.Yaw, 360f));
        }

        private void ConfigureParameter(string label, float min, float max, float value)
        {
            waitingForPoint = false;
            objectParameter.minValue = min;
            objectParameter.maxValue = max;
            objectParameter.SetValueWithoutNotify(value);
            objectParameter.gameObject.SetActive(true);
            parameterLabel.gameObject.SetActive(true);
            parameterLabel.SetText(label);
            ShowEditor();
        }

        public void ChangeParameter(float value)
        {
            if (!editingObject || draft == null)
                return;
            if (choosingSize)
            {
                Vector3 size = draft.Size;
                size[sizeAxis] = value;
                Vector3 center = draft.Center;
                if (sizeAxis == 1) center.y += (size.y - draft.Size.y) * .5f;
                draft = draft.With(center: center, size: size);
            }
            else
                draft = draft.With(yaw: value);
            ShowEditor();
        }

        internal bool TryGetResizeAxis(int axis, out Vector3 opposite, out Vector3 direction)
        {
            opposite = direction = default;
            if (!editingObject || draft == null || waitingForPoint)
                return false;
            Vector3 localAxis = Vector3.zero;
            localAxis[axis] = 1f;
            direction = draft.Rotation * localAxis;
            opposite = draft.Center - direction * draft.Size[axis] * .5f;
            return true;
        }

        internal void ResizeByEdge(int axis, Vector3 opposite, Vector3 direction, Vector3 point)
        {
            Vector3 size = draft.Size;
            float length = Mathf.Clamp(Vector3.Dot(point - opposite, direction), .15f, 3f);
            if (Mathf.Abs(size[axis] - length) < .001f)
                return;
            size[axis] = length;
            draft = draft.With(center: opposite + direction * length * .5f, size: size);
            if (choosingSize && sizeAxis == axis)
                objectParameter.SetValueWithoutNotify(length);
            ShowEditor();
        }

        internal void FinishResize() => ShowEditor();

        private void ClearResizeHandles()
        {
            for (int i = 0; i < resizeHandles.Length; i++)
            {
                var handle = resizeHandles[i];
                if (handle == null)
                    continue;
                handle.gameObject.SetActive(false);
                Destroy(handle.gameObject);
                resizeHandles[i] = null;
            }
        }

        public void NextKind()
        {
            if (!editingObject) return;
            draft = draft.With(kind: (RoomObjectKind)(((int)draft.Kind + 1) % 4));
            ShowEditor();
        }

        private bool ValidObject(RoomLocalShape shape)
        {
            var half = shape.Size * 0.5f;
            foreach (var corner in BoxCorners(new Bounds(Vector3.zero, shape.Size)))
            {
                var point = shape.Center + shape.Rotation * corner;
                if (!previewRoom.IsPositionInRoom(point + Vector3.up * 0.018f))
                    return false;
            }
            if (localObjects.Any(s => s.Id != shape.Id && s.Intersects(shape.Center, half, shape.Rotation)))
                return false;

            // У распознанной мебели уже есть коллайдеры MRUK.
            foreach (var anchor in objects)
            {
                if (anchor == shape.Source || !anchor.VolumeBounds.HasValue) continue;
                var volume = anchor.VolumeBounds.Value;
                var t = anchor.transform;
                if (volume.Contains(t.InverseTransformPoint(shape.Center))) return false;
                Vector3 center = t.TransformPoint(volume.center);
                var inv = Quaternion.Inverse(shape.Rotation);
                if (new Bounds(Vector3.zero, shape.Size).Contains(inv * (center - shape.Center))) return false;
                foreach (var point in BoxCorners(new Bounds(Vector3.zero, shape.Size * 0.94f)))
                    if (volume.Contains(t.InverseTransformPoint(shape.Center + shape.Rotation * point)))
                        return false;
            }
            return true;
        }

        private void ShowEditor()
        {
            pointLabel.SetText(waitingForPoint ? "Отмена наведения" : "Указать лучом");
            string instruction = waitingForPoint ? "\nНаведи луч вне панели и нажми." : "";
            if (editingObject)
            {
                bool valid = ValidObject(draft);
                applyAction.interactable = valid && !waitingForPoint;
                editorStatus.SetText(
                    $"{draft.Name}: {draft.Size.x:F2} × {draft.Size.y:F2} × {draft.Size.z:F2} м, поворот {draft.Yaw:F0}°" +
                    (valid ? "" : "\nПроверь пересечения и границы.") + instruction);
                visualization.ShowDraft(draft.Center, draft.Size, draft.Rotation, valid);
                foreach (var handle in resizeHandles)
                    if (handle != null)
                        handle.Refresh(draft);
            }
        }

        public void ApplyDraft()
        {
            if (!CanUseRoomRay || waitingForPoint) return;
            if (editingObject)
            {
                if (!ValidObject(draft)) return;
                var shape = draft;
                localObjects.RemoveAll(s => s.Id == shape.Id);
                localObjects.Add(shape);
                SelectLocal(shape, redraw: false);
            }
            else return;
            ApplyLocal();
            OpenTools();
        }

        private void ApplyLocal()
        {
            foreach (var proxy in proxies)
            {
                proxy.SetActive(false);
                Destroy(proxy);
            }
            proxies.Clear();
            if (physicalProxy != null)
            {
                foreach (var shape in localObjects)
                {
                    if (shape.Source != null) continue;
                    var proxy = Instantiate(physicalProxy, shape.Center, shape.Rotation, transform);
                    proxy.GetComponent<BoxCollider>().size = shape.Size;
                    proxies.Add(proxy.gameObject);
                }
            }
            placement.SetLocal(localObjects, Array.Empty<RoomZone>(), ignoredLocal);
            RebuildZones();
        }

        private void SelectLocal(RoomLocalShape shape, bool redraw = true)
        {
            selected = null;
            selectedLocal = shape;
            if (!redraw) return;
            RefreshView();
        }

        private MRUKAnchor[] SelectableAnchors() => objects.Where(a => !localObjects.Any(s => s.Source == a)).ToArray();

        private void ResetLocal()
        {
            selectedLocal = null;
            localObjects.Clear();
            ignoredLocal.Clear();
            foreach (var proxy in proxies)
            {
                proxy.SetActive(false);
                Destroy(proxy);
            }
            proxies.Clear();
            placement.SetLocal(localObjects, Array.Empty<RoomZone>());
            hasLastPoint = false;
            editingObject = false;
            draft = null;
            if (tools != null) tools.SetActive(false);
            RestoreRoomViews();
            visualization.HideDraft();
            ClearResizeHandles();
        }

        internal static Vector3[] BoxCorners(Bounds b)
        {
            var points = new Vector3[8];
            for (int i = 0; i < 8; i++)
                points[i] = b.center + BoxCorner(b.extents, i);
            return points;
        }

        internal static Vector3 BoxCorner(Vector3 half, int index) =>
            new Vector3((index & 1) == 0 ? -half.x : half.x,
                (index & 2) == 0 ? -half.y : half.y,
                (index & 4) == 0 ? -half.z : half.z);
    }
}

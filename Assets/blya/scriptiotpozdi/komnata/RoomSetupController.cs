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
    [DisallowMultipleComponent]
    public sealed partial class RoomSetupController : MonoBehaviour
    {
        [SerializeField] private GameFlowController game;
        [SerializeField] private RoomProvider provider;
        [SerializeField] private RoomPlacementSettings settings;
        [SerializeField] private RoomVisualization visualization;
        [SerializeField] private Transform head;
        [SerializeField] private TMP_Text roomStatus;
        [SerializeField] private Button confirm;
        [SerializeField] private Button reloadRoom;
        [SerializeField] private Button scanRoom;
        [SerializeField] private Button repairRoom;
        private readonly HashSet<MRUKAnchor> excluded = new HashSet<MRUKAnchor>();
        private MRUKAnchor[] objects = Array.Empty<MRUKAnchor>();
        private MRUKAnchor selected;
        private MRUKRoom previewRoom;
        private RoomPlacement placement;
        private List<RoomZone> puzzleZones = new List<RoomZone>();
        private List<RoomZone> horrorZones = new List<RoomZone>();
        private float nextPoll;
        private int roomRevision;
        private bool dirty, preparationOpen, cachedSafety, roomDataChanged;
        private float nextSafetyCheck;
        private float nextRoomChangeCheck;
        public RoomPlan ConfirmedPlan { get; private set; }
        public string Status => roomStatus.text;
        public IReadOnlyList<RoomZone> PuzzlePreview => puzzleZones;
        public IReadOnlyList<RoomZone> HorrorPreview => horrorZones;

        internal bool TryBringCloser(PuzzleRound round, int slot, Transform subject, out RoomZone target) =>
            placement.TryBringCloser(ConfirmedPlan, head, round, slot, subject, out target);

        private void Start()
        {
            placement = new RoomPlacement(settings, head.root);
            provider.Changed += OnDataChanged;
            game.Flow.StateChanged += OnStateChanged;
            OnStateChanged();
        }

        private void OnDestroy()
        {
            if (provider != null)
                provider.Changed -= OnDataChanged;
            if (game != null && game.Flow != null)
                game.Flow.StateChanged -= OnStateChanged;
        }

        private void Update()
        {
            if (!preparationOpen || Time.unscaledTime < nextPoll)
                return;
            nextPoll = Time.unscaledTime + 0.25f;
            Poll();
        }

        private void OnStateChanged()
        {
            if (game.Flow.State == GameState.RoomSetup)
            {
                if (preparationOpen)
                    return;
                ConfirmedPlan = null;
                cachedSafety = false;
                roomDataChanged = false;
                placement.ResetStandingHeight();
                previewRoom = null;
                objects = Array.Empty<MRUKAnchor>();
                selected = null;
                excluded.Clear();
                ResetLocal();
                preparationOpen = dirty = true;
                nextPoll = 0f;
                roomRevision = provider.Revision;
                SetUnavailable("Загрузка комнаты…");
                provider.OpenPreparation();
                return;
            }

            preparationOpen = false;
            CloseTools();
            visualization.Clear();
            if (game.Flow.State == GameState.MainMenu || game.Flow.State == GameState.Results)
            {
                ConfirmedPlan = null;
                ResetLocal();
            }
        }

        private void OnDataChanged()
        {
            if (ConfirmedPlan != null && (provider.ChangedRoom == null || provider.ChangedRoom == ConfirmedPlan.Room))
            {
                roomDataChanged = true;
                cachedSafety = false;
                if (game.Flow.State == GameState.Ready)
                    game.ReturnToSetup();
                else
                    game.Interrupt();
            }
            dirty = true;
            nextPoll = 0f;
        }

        private void Poll()
        {
            bool busy = provider.IsReloading;
            if (reloadRoom != null)
                reloadRoom.interactable = !busy;
            if (scanRoom != null)
                scanRoom.interactable = !busy;
            if (roomRevision != provider.Revision)
            {
                roomRevision = provider.Revision;
                ResetPreview();
            }
            if (busy)
            {
                CloseTools();
                visualization.Clear();
                SetUnavailable(provider.LoadingMessage);
                return;
            }
            if (!game.HasTrackedHead)
            {
                SetUnavailable("Ожидание отслеживания головы.");
                dirty = true;
                return;
            }

            var active = provider.Current(head.position);
            bool needsGeometry = dirty || previewRoom != active;
            var floor = RoomPlacement.PrimaryFloor(active);
            if (floor == null || (needsGeometry && RoomPlacement.GetFloorOutline(floor).Length < 3))
            {
                if (previewRoom != null || objects.Length != 0)
                    ResetPreview();

                SetUnavailable(active != null ? "Не распознан контур пола. Обнови скан." :
                    provider.MissingDataMessage());
                return;
            }

            if (previewRoom != active)
            {
                ResetLocal();
                placement.ResetStandingHeight();
                previewRoom = active;
                selected = null;
                excluded.Clear();
                dirty = true;
            }

            if (!placement.CaptureStandingHeight(active, head.position))
            {
                SetUnavailable("Встань в обычную стойку, чтобы подобрать высоту головоломок.");
                dirty = true;
                return;
            }

            if (!dirty)
                return;
            dirty = false;
            objects = active.Anchors.Where(a => a != null && !a.HasAnyLabel(Label.GLOBAL_MESH)
                && (a.PlaneRect.HasValue || a.VolumeBounds.HasValue)).ToArray();
            if (selectedLocal == null && (selected == null || !objects.Contains(selected)))
                selected = objects.FirstOrDefault(RoomPlacement.IsSurface) ?? objects.FirstOrDefault();
            RebuildZones();
        }

        private void ResetPreview()
        {
            previewRoom = null;
            placement.ResetStandingHeight();
            ResetLocal();
            selected = null;
            excluded.Clear();
            objects = Array.Empty<MRUKAnchor>();
            puzzleZones.Clear();
            horrorZones.Clear();
            visualization.Clear();
            dirty = true;
        }

        public void Reload()
        {
            if (!preparationOpen) return;
            confirm.interactable = false;
            provider.Reload(false);
        }

        public void SpaceSetup()
        {
            if (!preparationOpen) return;
            provider.Reload(true);

        }

        private void Select(MRUKAnchor anchor)
        {
            if (!preparationOpen || anchor == null) return;
            selected = anchor;
            selectedLocal = null;
            RefreshView();
        }

        public void ToggleExclusion()
        {
            if (!preparationOpen || !CanExclude || previewRoom == null) return;
            if (selectedLocal != null)
            {
                if (!ignoredLocal.Remove(selectedLocal.Id)) ignoredLocal.Add(selectedLocal.Id);
                if (selectedLocal.Source != null)
                {
                    if (ignoredLocal.Contains(selectedLocal.Id)) excluded.Add(selectedLocal.Source);
                    else excluded.Remove(selectedLocal.Source);
                }
                ApplyLocal();
                return;
            }
            if (!excluded.Remove(selected))
                excluded.Add(selected);
            RebuildZones();
        }

        private bool CanExclude => selectedLocal != null || IsFurniture(selected);
        private static bool IsFurniture(MRUKAnchor anchor) => anchor != null && anchor.VolumeBounds.HasValue &&
            !anchor.HasAnyLabel(Label.FLOOR | Label.CEILING | Label.WALL_FACE | Label.INNER_WALL_FACE |
                Label.DOOR_FRAME | Label.WINDOW_FRAME | Label.GLOBAL_MESH);

        public void Confirm()
        {
            if (!preparationOpen || editingObject || dirty || !game.HasTrackedHead || !RoomPlacement.CoversAllPlacements(puzzleZones) ||
                previewRoom == null || provider.Current(head.position) != previewRoom)
                return;

            // Перед подтверждением проверяем актуальные коллайдеры.
            for (int i = 0; i < puzzleZones.Count; i++)
            {
                if (placement.TryAdjust(previewRoom, head.position, puzzleZones, i, 0))
                    continue;
                RebuildZones();
                roomStatus.SetText("Проверь новые позиции и подтверди комнату.");
                return;
            }

            var plan = new RoomPlan(previewRoom, puzzleZones, horrorZones, localObjects);
            if (!plan.ContainsHead(head.position))
                return;
            ConfirmedPlan = plan;
            roomDataChanged = false;
            nextSafetyCheck = 0f;
            game.ConfirmPreparedRoom();
        }

        public bool IsConfirmedRoomSafe(bool fresh = false)
        {
            if (ConfirmedPlan == null || roomDataChanged)
                return false;
            if (fresh || Time.unscaledTime >= nextSafetyCheck)
            {
                nextSafetyCheck = Time.unscaledTime + 0.2f;
                cachedSafety = ConfirmedPlan.ContainsHead(head.position);
            }
            return cachedSafety;
        }

        internal bool HasEnteredAnotherRoom()
        {
            if (ConfirmedPlan == null || IsConfirmedRoomSafe() || Time.unscaledTime < nextRoomChangeCheck)
                return false;
            nextRoomChangeCheck = Time.unscaledTime + 0.25f;
            var current = provider.Current(head.position);
            return current != null && current != ConfirmedPlan.Room;
        }

        private void RebuildZones()
        {
            puzzleZones = placement.BuildPuzzles(previewRoom, head, excluded);
            horrorZones = placement.BuildHorror(previewRoom, head.position, puzzleZones, excluded);
            RefreshView();
        }

        private void RefreshView()
        {
            bool fallback = puzzleZones.Any(zone => zone.IsFallback);
            confirm.interactable = RoomPlacement.CoversAllPlacements(puzzleZones);
            repairRoom.interactable = true;
            reloadRoom.gameObject.SetActive(provider.Error != null);
            roomStatus.SetText(provider.Error ?? (!confirm.interactable
                ? "Мало места для задач. Освободи проходы или обнови скан."
                : fallback ? "Будут использованы запасные опоры. Проверь проходы."
                : "Комната найдена"));
            visualization.Draw(SelectableAnchors(), excluded, selected, Array.Empty<RoomZone>(), Array.Empty<RoomZone>(), settings.PuzzleWidth, head.position);
            foreach (var shape in localObjects)
                visualization.DrawLocal(shape, shape == selectedLocal, ignoredLocal.Contains(shape.Id), head.position);
        }

        private void SetUnavailable(string message)
        {
            if (roomStatus.text != message)
                roomStatus.SetText(message);
            repairRoom.interactable = false;
            reloadRoom.gameObject.SetActive(!provider.IsReloading);
            confirm.interactable = false;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class PuzzleDirector : MonoBehaviour
    {
        [SerializeField] private GameFlowController game;
        [SerializeField] private NumericPuzzleView numericPrefab;
        [SerializeField] private NumericPuzzleBank numericBank;
        [SerializeField] private MemoryPuzzleView memoryPrefab;
        [SerializeField] private MemoryPuzzleBank memoryBank;
        [SerializeField] private RadioPuzzleView radioPrefab;
        [SerializeField] private RadioPuzzleBank radioBank;
        [SerializeField] private MazePuzzleView mazePrefab;
        [SerializeField] private MazePuzzleBank mazeBank;
        [SerializeField] private Transform virtualStand;
        [SerializeField] private SymbolPuzzleView symbolPrefab;
        [SerializeField] private SymbolPuzzleBank symbolBank;
        [SerializeField] private bool useFixedSeed;
        [SerializeField] private int fixedSeed = 41;

        private readonly Dictionary<PuzzleInstance, GameObject> views = new();
        private IReadOnlyList<RoomZone> zones;
        private RoomPlan preparedRoom;
        private PuzzleInstance focusedPuzzle;
        private IWatchPuzzleAnswer focusedAnswer;
        private readonly PuzzleAnswerGate answerGate = new();
        private OVRInput.Controller lastActiveInput;
        public PuzzleRound Round { get; private set; }
        public string WatchPuzzleTitle
        {
            get
            {
                if (!TryGetWatchAnswer(out _))
                    return "";
                if (focusedPuzzle.Definition is NumericSequencePuzzle) return "Записка";
                if (focusedPuzzle.Definition is MemoryPuzzleDefinition) return "Память";
                return "Лабиринт";
            }
        }

        public bool WatchAnswerPending => TryGetWatchAnswer(out string value) &&
            answerGate.IsPending(focusedPuzzle.Id, value, Time.unscaledTimeAsDouble);

        internal void Focus(PuzzleInstance puzzle)
        {
            if (!AllowsPuzzleInput || puzzle?.Slot == null || focusedPuzzle == puzzle)
                return;
            focusedPuzzle = puzzle;
            focusedAnswer = views.TryGetValue(puzzle, out var view) ? view.GetComponent<IWatchPuzzleAnswer>() : null;
            answerGate.Clear();
        }

        private bool TryGetWatchAnswer(out string value)
        {
            value = null;
            if (moving || !AllowsPuzzleInput || focusedPuzzle == null || focusedPuzzle.Slot == null ||
                focusedPuzzle.Status != PuzzleStatus.Solving ||
                !views.TryGetValue(focusedPuzzle, out var view) || !view.activeInHierarchy)
                return false;
            value = focusedAnswer?.WatchAnswer;
            return !string.IsNullOrEmpty(value);
        }

        internal bool FocusFromJournal(PuzzleInstance puzzle)
        {
            if (!AllowsPuzzleInput || puzzle == null || !puzzle.Slot.HasValue ||
                (puzzle.Status != PuzzleStatus.Inspected && puzzle.Status != PuzzleStatus.Solving))
                return false;

            if (!views.TryGetValue(puzzle, out var view) || !view.activeInHierarchy)
                return false;

            Focus(puzzle);
            if (view.TryGetComponent<MemoryPuzzleView>(out var memory))
            {
                memory.StartFromJournal();
                return puzzle.Status == PuzzleStatus.Solving;
            }
            if (puzzle.Status == PuzzleStatus.Inspected)
            {
                if (view.TryGetComponent<NumericPuzzleView>(out var numeric))
                    numeric.BeginSolving();
                else if (view.TryGetComponent<PrototypePuzzleView>(out var other))
                    other.BeginSolving();
            }
            return puzzle.Status == PuzzleStatus.Solving;
        }

        internal void RestoreFromJournal(PuzzleInstance puzzle)
        {
            if (!TryGetSolvingView(puzzle, out var view))
                return;
            if (view.TryGetComponent<NumericPuzzleView>(out var numeric))
                numeric.ResetFragments();
            else if (view.TryGetComponent<MemoryPuzzleView>(out var memory))
                memory.ResetPieces();
            else if (view.TryGetComponent<MazePuzzleView>(out var maze))
                maze.ResetToken();
        }

        internal bool ChooseMemoryPieceFromJournal(PuzzleInstance puzzle)
        {
            if (!TryGetSolvingView(puzzle, out var view) || !view.TryGetComponent<MemoryPuzzleView>(out var memory))
                return false;
            return memory.ChoosePieceFromJournal();
        }

        private bool TryGetSolvingView(PuzzleInstance puzzle, out GameObject view)
        {
            view = null;
            return AllowsPuzzleInput && puzzle != null && puzzle.Slot.HasValue && puzzle.Status == PuzzleStatus.Solving &&
                views.TryGetValue(puzzle, out view) && view.activeInHierarchy;
        }

        internal void AddVisiblePuzzleBounds(List<Bounds> bounds)
        {
            foreach (var view in views.Values)
            {
                if (!view.activeInHierarchy)
                    continue;

                Bounds puzzleBounds = default;
                bool hasBounds = false;
                foreach (var renderer in view.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!renderer.enabled)
                        continue;
                    if (hasBounds)
                        puzzleBounds.Encapsulate(renderer.bounds);
                    else
                    {
                        puzzleBounds = renderer.bounds;
                        hasBounds = true;
                    }
                }
                if (hasBounds)
                    bounds.Add(puzzleBounds);
            }
        }

        public void PressWatchAnswer() => PressContextAnswer(true);

        internal void CancelWatchAnswer() => answerGate.CancelWatch();

        private void Update()
        {
            var activeInput = OVRInput.GetActiveController();
            if (activeInput != lastActiveInput)
            {
                lastActiveInput = activeInput;
                answerGate.Clear();
            }
            if (!TryGetWatchAnswer(out string value) ||
                !answerGate.IsPending(focusedPuzzle.Id, value, Time.unscaledTimeAsDouble))
                answerGate.Clear();

            bool rightPress = OVRInput.GetDown(OVRInput.RawButton.A, OVRInput.Controller.RTouch);
            bool leftPress = OVRInput.GetDown(OVRInput.RawButton.X, OVRInput.Controller.LTouch);
            if (!rightPress && !leftPress)
                return;
            if (!(rightPress && OVRInput.GetControllerPositionTracked(OVRInput.Controller.RTouch)) &&
                !(leftPress && OVRInput.GetControllerPositionTracked(OVRInput.Controller.LTouch)))
            {
                answerGate.Clear();
                game.LogInputAction("A/X отклонено: контроллер не отслеживается.");
                return;
            }
            if (OVRInput.Get(OVRInput.RawAxis1D.LHandTrigger, OVRInput.Controller.LTouch) > 0.25f ||
                OVRInput.Get(OVRInput.RawAxis1D.RHandTrigger, OVRInput.Controller.RTouch) > 0.25f ||
                OVRInput.Get(OVRInput.RawAxis1D.LIndexTrigger, OVRInput.Controller.LTouch) > 0.25f ||
                OVRInput.Get(OVRInput.RawAxis1D.RIndexTrigger, OVRInput.Controller.RTouch) > 0.25f)
            {
                answerGate.Clear();
                game.LogInputAction("A/X отклонено: удерживается триггер.");
                return;
            }
            PressContextAnswer(false);
        }

        private void PressContextAnswer(bool fromWatch)
        {
            if (!TryGetWatchAnswer(out string value))
            {
                answerGate.Clear();
                game.LogInputAction("Подтверждение отклонено: нет готового ответа.");
                return;
            }

            double now = Time.unscaledTimeAsDouble;
            if (!answerGate.Press(focusedPuzzle.Id, value, fromWatch, now))
            {
                game.LogInputAction("Ответ ожидает отдельного подтверждения.");
                return;
            }
            var outcome = Confirm(focusedPuzzle, Guid.NewGuid().ToString("N"), PuzzleDecision.Answer, value);
            game.LogInputAction(outcome.HasValue ? "Ответ передан на проверку." : "Ответ отклонён игровым состоянием.");
        }
        public event Action<PuzzleInstance> Discovered;
        public event Action<PuzzleInstance, string, AnswerOutcome> Confirmed;
        public event Action PuzzlesChanged;

        internal bool TryGetPuzzlePosition(PuzzleInstance puzzle, out Vector3 position)
        {
            if (views.TryGetValue(puzzle, out var view) && view != null)
            {
                position = view.transform.position;
                return true;
            }
            position = default;
            return false;
        }

        internal void LogInputAction(string action) => game.LogInputAction(action);

        internal bool AllowsPuzzleInput => Round != null && Round.AcceptsInput && game.CanPlay;

        internal bool CanPrepare(RoomPlan plan) => plan != null && RoomPlacement.CoversAllPlacements(plan.Puzzles)
            && numericPrefab != null && numericBank != null && symbolPrefab != null && symbolBank != null
            && memoryPrefab != null && memoryBank != null && radioPrefab != null && radioBank != null
            && mazePrefab != null && mazeBank != null;

        internal bool Prepare(RoomPlan plan)
        {
            if (!CanPrepare(plan) || game.Flow.State != GameState.Ready)
                return false;
            zones = plan.Puzzles;
            preparedRoom = plan;
            int seed = useFixedSeed ? fixedSeed : Guid.NewGuid().GetHashCode();
            try
            {
                List<PuzzleDefinition> definitions = numericBank.Create(seed);
                definitions.AddRange(memoryBank.Create());
                definitions.AddRange(radioBank.Create());
                definitions.AddRange(mazeBank.Create());
                definitions.AddRange(symbolBank.Create());
                Round = new PuzzleRound(game.Flow, seed, zones.Select(zone => zone.Placement).ToArray(), definitions);
                return true;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException || exception is OverflowException)
            {
                Debug.LogError($"Не удалось подготовить банк задач: {exception.Message}", numericBank);
                return false;
            }
        }

        private void Start() => game.Flow.StateChanged += OnStateChanged;
        private void OnDestroy() => game.Flow.StateChanged -= OnStateChanged;

        internal bool Inspect(PuzzleInstance puzzle)
        {
            if (!game.CanPlay)
                return false;
            bool newlyDiscovered = puzzle.Status == PuzzleStatus.Available;
            if (!Round.Inspect(puzzle))
                return false;
            Focus(puzzle);
            if (newlyDiscovered)
                Discovered?.Invoke(puzzle);
            return true;
        }

        internal void BeginSolving(PuzzleInstance puzzle)
        {
            if (game.CanPlay && Round.BeginSolving(puzzle))
                PuzzlesChanged?.Invoke();
        }

        internal AnswerOutcome? Confirm(PuzzleInstance puzzle, string id, PuzzleDecision decision, string answer)
        {
            if (moving || !game.CanPlay)
                return null;
            var outcome = Round.Confirm(puzzle, id, decision, answer, Time.realtimeSinceStartupAsDouble);
            if (outcome.HasValue)
            {
                Confirmed?.Invoke(puzzle, $"{Round.AttemptId}/{id}", outcome.Value);
                if (game.Flow.State == GameState.Playing)
                    SyncViews();
            }
            return outcome;
        }

        internal void Rotate()
        {
            if (game.CanPlay && Round.RotateSingleSlot())
                SyncViews();
        }

        private void OnStateChanged()
        {
            answerGate.Clear();
            if (game.Flow.State != GameState.Playing)
            {
                focusedPuzzle = null;
                focusedAnswer = null;
            }
            if (Round == null)
                return;
            if (game.Flow.State == GameState.Playing)
            {
                Round.FillSlots();
                SyncViews();
                return;
            }

            if (game.Flow.State == GameState.RoomSetup)
            {
                ClearRound();
                return;
            }

            foreach (var view in views.Values)
                view.SetActive(false);
        }

        internal void ClearRound()
        {
            foreach (var view in views.Values)
            {
                view.SetActive(false);
                Destroy(view);
            }
            focusedPuzzle = null;
            focusedAnswer = null;
            answerGate.Clear();
            views.Clear();
            Round = null;
            zones = null;
            preparedRoom = null;
        }

        private Transform moving;

        internal bool BringCloser(PuzzleInstance puzzle, out string message)
        {
            message = "Сейчас недоступно";
            if (!AllowsPuzzleInput || moving || puzzle?.Slot == null || preparedRoom == null ||
                !views.TryGetValue(puzzle, out var view) || !view.activeInHierarchy)
                return false;

            var root = view.transform;
            foreach (var grab in root.GetComponentsInChildren<Oculus.Interaction.Grabbable>())
            {
                if (grab.SelectingPoints?.Count > 0)
                {
                    message = "Отпусти деталь";
                    return false;
                }
            }

            int slot = puzzle.Slot.Value;
            if (!game.RoomSetup.TryBringCloser(Round, slot, root, out var target))
            {
                message = "Нет места. Повернись";
                return false;
            }

            answerGate.Clear();
            if (view.TryGetComponent<PrototypePuzzleView>(out var controls))
                controls.CancelConfirmation();
            if (target.IsFallback && !zones[slot].IsFallback)
                AddStand(root, target);
            preparedRoom.MoveSlot(slot, target);
            Vector3 end = target.Center;
            if (puzzle.Definition is NumericSequencePuzzle)
                end = WallPosition(target, numericPrefab.transform);
            else if (puzzle.Definition is SymbolPuzzleDefinition)
                end = WallPosition(target, symbolPrefab.transform);
            StartCoroutine(Approach(root, end, target.Rotation));
            message = "";
            return true;
        }

        private System.Collections.IEnumerator Approach(Transform root, Vector3 end, Quaternion rotation)
        {
            moving = root;
            var grips = root.GetComponentsInChildren<Oculus.Interaction.GrabInteractable>()
                .Where(grip => grip.enabled).ToArray();
            var handGrips = root.GetComponentsInChildren<Oculus.Interaction.HandGrab.HandGrabInteractable>()
                .Where(grip => grip.enabled).ToArray();
            foreach (var grip in grips) grip.enabled = false;
            foreach (var grip in handGrips) grip.enabled = false;

            // Анимируем только проверенный участок перед игроком, не проносим предмет сквозь мебель.
            Vector3 start = end - rotation * Vector3.forward * RoomPlacement.Slide;
            float elapsed = 0;
            while (root && root.gameObject.activeInHierarchy && elapsed < .32f && game.CanPlay)
            {
                float t = Mathf.SmoothStep(0, 1, elapsed / .32f);
                root.SetPositionAndRotation(Vector3.Lerp(start, end, t), rotation);
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            if (root) root.SetPositionAndRotation(end, rotation);
            foreach (var grip in grips) if (grip) grip.enabled = true;
            foreach (var grip in handGrips) if (grip) grip.enabled = true;
            moving = null;
        }

        private void SyncViews()
        {
            foreach (var puzzle in Round.Puzzles)
            {
                views.TryGetValue(puzzle, out var view);
                if (puzzle.Slot is int slot)
                {
                    var zone = zones[slot];
                    if (view == null)
                    {
                        view = SpawnView(puzzle, zone);
                        views.Add(puzzle, view);
                    }
                    view.SetActive(true);
                }
                else if (view != null)
                {
                    view.SetActive(false);
                    if (puzzle.Status == PuzzleStatus.Solved || puzzle.Status == PuzzleStatus.Rejected)
                    {
                        views.Remove(puzzle);
                        Destroy(view);
                    }
                }
            }
            PuzzlesChanged?.Invoke();
        }

        private GameObject SpawnView(PuzzleInstance puzzle, RoomZone zone)
        {
            const bool canRotate = false;
            if (puzzle.Definition is MemoryPuzzleDefinition)
            {
                MemoryPuzzleView memory = Instantiate(memoryPrefab, zone.Center, zone.Rotation, transform);
                memory.Bind(this, puzzle, canRotate);
                return memory.gameObject;
            }

            if (puzzle.Definition is RadioPuzzleDefinition)
            {
                RadioPuzzleView radio = Instantiate(radioPrefab, zone.Center, zone.Rotation, transform);
                AddStand(radio.transform, zone);
                radio.Bind(this, puzzle, canRotate);
                return radio.gameObject;
            }

            if (puzzle.Definition is MazePuzzleDefinition)
            {
                MazePuzzleView maze = Instantiate(mazePrefab, zone.Center, zone.Rotation, transform);
                AddStand(maze.transform, zone);
                maze.Bind(this, puzzle, canRotate);
                return maze.gameObject;
            }

            if (puzzle.Definition is SymbolPuzzleDefinition)
            {
                SymbolPuzzleView symbols = Instantiate(symbolPrefab, WallPosition(zone, symbolPrefab.transform), zone.Rotation, transform);
                symbols.Bind(this, puzzle, canRotate);
                return symbols.gameObject;
            }

            NumericPuzzleView number = Instantiate(numericPrefab, WallPosition(zone, numericPrefab.transform), zone.Rotation, transform);
            number.Bind(this, puzzle, canRotate);
            return number.gameObject;
        }

        private static Vector3 WallPosition(RoomZone zone, Transform prefab)
        {
            float back = float.PositiveInfinity;
            foreach (var mesh in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mesh.sharedMesh == null)
                    continue;
                var bounds = mesh.sharedMesh.bounds;
                var matrix = prefab.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
                float backExtent = Mathf.Abs(matrix.m20) * bounds.extents.x +
                    Mathf.Abs(matrix.m21) * bounds.extents.y + Mathf.Abs(matrix.m22) * bounds.extents.z;
                back = Mathf.Min(back, matrix.MultiplyPoint3x4(bounds.center).z - backExtent);
            }
            if (float.IsPositiveInfinity(back))
                return zone.Center;

            // Один настенный слот подходит моделям с разным положением точки привязки.
            return zone.Center - zone.Rotation * Vector3.forward * (zone.WallBackDepth + back);
        }

        private void AddStand(Transform puzzle, RoomZone zone)
        {
            if (!zone.IsFallback || !virtualStand || preparedRoom == null)
                return;
            Transform floor = RoomPlacement.PrimaryFloor(preparedRoom.Room).transform;
            float height = zone.Center.y - RoomPlacementSettings.FloorHeightAt(floor.position, floor.forward, zone.Center);
            Transform stand = Instantiate(virtualStand, puzzle, false);
            stand.localScale = new Vector3(1f, height, 1f);
        }

    }
}

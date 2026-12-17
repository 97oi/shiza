using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class MemoryPuzzleView : MonoBehaviour, IWatchPuzzleAnswer
    {
        private enum Axis { X, Y, Z }

        private struct Placement
        {
            public bool Installed;
            public GridCell Origin;
            public int Rotation;
        }

        [SerializeField] private Transform grid;
        [SerializeField] private GameObject editorPreview;
        [SerializeField] private Transform sample;
        [SerializeField] private Transform tray;
        [SerializeField] private Transform[] trayPoints;
        [SerializeField] private Transform solidCell;
        [SerializeField] private Transform gridLine;
        [SerializeField] private MemoryPiece piecePrefab;
        [SerializeField] private TMP_Text status;
        [SerializeField] private TMP_Text rayStatus;
        [SerializeField] private GameObject intro;
        [SerializeField] private GameObject ready;
        [SerializeField] private GameObject assemblyControls;
        [SerializeField] private GameObject rayControls;
        [SerializeField] private GameObject confirmation;
        [SerializeField] private Button inspect;
        [SerializeField] private Button solve;
        [SerializeField] private Button show;
        [SerializeField] private Button answer;
        [SerializeField] private Button reset;
        [SerializeField] private Button rotateSlot;
        [SerializeField] private Button removeRay;
        [SerializeField] private float recoverDistance = .38f;

        private static readonly Quaternion[] rotations = CreateRotations();
        private readonly MemoryPreview preview = new();
        private PuzzleDirector director;
        private PuzzleInstance puzzle;
        private MemoryPuzzleDefinition definition;
        private MemoryAssembly assembly;
        private MemoryPiece[] pieces;
        private Placement[] placements;
        private bool canRotateSlot;
        private int selected = -1;
        private int pieceCursor = -1;
        private GridCell candidate;
        private int candidateRotation;
        private Axis axis;
        private string confirmationId;


        internal void Bind(PuzzleDirector owner, PuzzleInstance instance, bool rotate)
        {
            director = owner;
            puzzle = instance;
            definition = (MemoryPuzzleDefinition)instance.Definition;
            assembly = new MemoryAssembly(definition);
            canRotateSlot = rotate;
            pieces = new MemoryPiece[definition.Pieces.Count];
            placements = new Placement[pieces.Length];

            editorPreview.SetActive(false);
            tray.gameObject.SetActive(false);
            sample.gameObject.SetActive(false);
            for (int i = 0; i < pieces.Length; i++)
            {
                MemoryPiece piece = Instantiate(piecePrefab, tray);
                piece.name = $"piece {i + 1}";
                piece.Build(definition.Pieces[i], solidCell, definition.CellSize, trayPoints[i].localPosition);
                pieces[i] = piece;
            }

            foreach (GridCell cell in definition.Target)
            {
                Transform part = Instantiate(solidCell, sample);
                part.localPosition = Vector(cell) * definition.CellSize;
                part.localScale = Vector3.one * definition.CellSize;
            }

            BuildGrid();
            Refresh();
        }

        internal static Vector3 Vector(GridCell cell) => new(cell.X, cell.Y, cell.Z);

        private bool CanUse => director != null && director.AllowsPuzzleInput;
        private bool CanEdit => CanUse && puzzle.Status == PuzzleStatus.Solving && preview.Started &&
            !preview.Showing && confirmationId == null;

        public string WatchAnswer => CanEdit && !AnyHeld() && selected < 0 && assembly.Complete
            ? assembly.Answer : null;

        public void FocusAndInspect()
        {
            if (!CanUse)
                return;
            director.Focus(puzzle);
            Inspect();
        }

        public void Inspect()
        {
            if (CanUse)
                director.Inspect(puzzle);
            Refresh();
        }

        public void BeginSolving()
        {
            if (CanUse)
                director.BeginSolving(puzzle);
            Refresh();
        }

        public void ShowSample()
        {
            if (!CanUse || puzzle.Status != PuzzleStatus.Solving || preview.Showing || AnyHeld() || confirmationId != null)
                return;
            CancelRay();
            preview.Show(definition.PreviewSeconds);
            Refresh();
        }

        internal void StartFromJournal()
        {
            BeginSolving();
            ShowSample();
        }

        public void ResetPieces()
        {
            if (!CanEdit || AnyHeld())
                return;
            CancelRay();
            for (int i = 0; i < pieces.Length; i++)
            {
                assembly.Remove(i);
                placements[i] = default;
                pieces[i].ReturnHome();
            }

            Refresh();
        }

        public void RequestConfirmation()
        {
            if (!CanEdit || AnyHeld() || selected >= 0 || !assembly.Complete)
                return;
            confirmationId = Guid.NewGuid().ToString("N");
            Refresh();
        }

        public void CancelConfirmation()
        {
            confirmationId = null;
            Refresh();
        }

        public void Confirm()
        {
            if (!CanUse || confirmationId == null)
                return;

            string id = confirmationId;
            confirmationId = null;
            director.Confirm(puzzle, id, PuzzleDecision.Answer, assembly.Answer);
            Refresh();
        }

        public void RotateSlot()
        {
            if (CanUse && !AnyHeld() && !preview.Showing)
                director.Rotate();
        }

        public void ChoosePiece() => ChoosePieceFromJournal();

        internal bool ChoosePieceFromJournal()
        {
            if (!CanEdit || AnyHeld())
                return false;
            CancelRay();
            director.Focus(puzzle);
            pieceCursor = (pieceCursor + 1) % pieces.Length;
            selected = pieceCursor;
            candidate = placements[selected].Origin;
            candidateRotation = placements[selected].Rotation;
            axis = Axis.X;
            UpdateRayPose();
            return true;
        }

        public void CycleAxis()
        {
            if (!CanEdit || selected < 0)
                return;
            axis = (Axis)(((int)axis + 1) % 3);
            Refresh();
        }

        public void StepForward() => Step(1);
        public void StepBackward() => Step(-1);

        private void Step(int direction)
        {
            if (!CanEdit || selected < 0)
                return;
            GridCell delta = AxisVector() * direction;
            GridCell next = candidate + delta;
            if (MemoryGrid.Contains(definition.Size, next))
                candidate = next;
            UpdateRayPose();
        }

        public void TurnRay()
        {
            if (!CanEdit || selected < 0)
                return;
            Quaternion turn = Quaternion.AngleAxis(90, Vector(AxisVector()));
            candidateRotation = NearestRotation(turn * rotations[candidateRotation]);
            UpdateRayPose();
        }

        public void PlaceRay()
        {
            if (!CanEdit || selected < 0)
                return;
            director.Focus(puzzle);
            if (TryInstall(selected, candidate, candidateRotation))
                selected = -1;
            Refresh();
        }

        public void RemoveRay()
        {
            if (!CanEdit || selected < 0 || !placements[selected].Installed)
                return;

            int index = selected;
            selected = -1;
            assembly.Remove(index);
            placements[index] = default;
            pieces[index].ReturnHome();
            Refresh();
        }

        public void CancelRay()
        {
            if (selected < 0)
                return;
            Restore(selected);
            selected = -1;
            Refresh();
        }

        private GridCell AxisVector()
        {
            if (axis == Axis.X)
                return new GridCell(1, 0, 0);
            if (axis == Axis.Y)
                return new GridCell(0, 1, 0);
            return new GridCell(0, 0, 1);
        }

        private void UpdateRayPose()
        {
            SetPose(selected, candidate, candidateRotation);
            Refresh();
        }

        private void Update()
        {
            if (director == null || !preview.Showing)
                return;

            preview.Tick(Time.unscaledDeltaTime, CanUse);
            if (!preview.Showing)
                Refresh();
        }

        private void LateUpdate()
        {
            if (pieces == null || !tray.gameObject.activeSelf)
                return;

            bool editable = CanEdit && selected < 0;
            bool changed = false;
            for (int i = 0; i < pieces.Length; i++)
            {
                MemoryPiece piece = pieces[i];
                bool held = piece.Held;
                if (held && !piece.WasHeld && editable)
                {
                    // Освобождаем ячейки сразу при захвате. Предыдущая поза нужна при потере трекинга.
                    director.Focus(puzzle);
                    assembly.Remove(i);
                    piece.WasHeld = true;
                    changed = true;
                }
                else if (piece.WasHeld && (!held || !editable))
                {
                    piece.WasHeld = false;
                    if (editable)
                        Release(i);
                    else
                        Restore(i);
                    changed = true;
                }
            }

            if (changed)
                Refresh();
        }

        private void OnDisable()
        {
            if (pieces == null)
                return;

            for (int i = 0; i < pieces.Length; i++)
            {
                if (!pieces[i].WasHeld)
                    continue;
                pieces[i].WasHeld = false;
                Restore(i);
            }
            if (selected >= 0)
            {
                Restore(selected);
                selected = -1;
            }
            confirmationId = null;
        }

        private void OnEnable()
        {
            if (director != null)
                Refresh();
        }

        private bool AnyHeld()
        {
            if (pieces == null)
                return false;
            foreach (MemoryPiece piece in pieces)
                if (piece.Held || piece.WasHeld)
                    return true;
            return false;
        }

        private void Release(int index)
        {
            MemoryPiece piece = pieces[index];
            Vector3 local = grid.InverseTransformPoint(piece.transform.position) / definition.CellSize;
            GridCell origin = MemoryGrid.Snap(local.x, local.y, local.z);
            Quaternion localRotation = Quaternion.Inverse(grid.rotation) * piece.transform.rotation;
            bool nearGrid = InSnapRange(local.x) && InSnapRange(local.y) && InSnapRange(local.z);
            placements[index] = default;
            if (nearGrid && TryInstall(index, origin, NearestRotation(localRotation)))
                return;

            Vector3 localBoard = transform.InverseTransformPoint(piece.transform.position);
            if (!nearGrid)
            {
                bool lost = localBoard.sqrMagnitude > recoverDistance * recoverDistance || localBoard.y < -.035f;
                director.LogInputAction(lost ? "Память: потерянная деталь возвращена." : "Память: деталь вне сетки.");
            }
            piece.ReturnHome();
        }

        private bool InSnapRange(float coordinate) => coordinate >= -.65f && coordinate <= definition.Size - .35f;

        private bool TryInstall(int index, GridCell cell, int rotation)
        {
            if (!assembly.TryPlace(index, cell, rotation))
            {
                director.LogInputAction("Память: ячейки недоступны для установки.");
                return false;
            }

            placements[index] = new Placement { Installed = true, Origin = cell, Rotation = rotation };
            SetPose(index, cell, rotation);
            return true;
        }

        private void Restore(int index)
        {
            Placement placement = placements[index];
            if (placement.Installed && assembly.TryPlace(index, placement.Origin, placement.Rotation))
                SetPose(index, placement.Origin, placement.Rotation);
            else
            {
                assembly.Remove(index);
                placements[index] = default;
                pieces[index].ReturnHome();
            }
        }

        private void SetPose(int index, GridCell cell, int rotation)
        {
            pieces[index].transform.SetPositionAndRotation(grid.TransformPoint(Vector(cell) * definition.CellSize),
                grid.rotation * rotations[rotation]);
        }

        private void Refresh()
        {
            if (director == null)
                return;

            bool solving = puzzle.Status == PuzzleStatus.Solving;
            bool showing = solving && preview.Showing;
            bool working = solving && preview.Started && !showing;
            bool confirming = confirmationId != null;
            intro.SetActive(true);
            inspect.gameObject.SetActive(true);
            solve.gameObject.SetActive(false);
            ready.SetActive(false);
            sample.gameObject.SetActive(showing);
            tray.gameObject.SetActive(working);
            assemblyControls.SetActive(false);
            rayControls.SetActive(working && selected >= 0 && !confirming);
            confirmation.SetActive(confirming);
            rotateSlot.gameObject.SetActive(canRotateSlot && !showing && !confirming && selected < 0);
            show.interactable = !AnyHeld();
            answer.gameObject.SetActive(false);
            reset.interactable = !AnyHeld();
            removeRay.interactable = selected >= 0 && placements[selected].Installed;
            foreach (MemoryPiece piece in pieces)
                piece.SetGrab(working && selected < 0 && !confirming);

            status.gameObject.SetActive(false);

            if (selected >= 0)
                rayStatus.SetText($"Ось {axis}");
        }

        private void BuildGrid()
        {
            float cell = definition.CellSize;
            float length = cell * definition.Size;
            float min = -cell * .5f;
            float center = min + length * .5f;
            for (int a = 0; a <= definition.Size; a++)
                for (int b = 0; b <= definition.Size; b++)
                {
                    float u = min + a * cell;
                    float v = min + b * cell;
                    AddLine(new Vector3(center, u, v), new Vector3(length, 0, 0));
                    AddLine(new Vector3(u, center, v), new Vector3(0, length, 0));
                    AddLine(new Vector3(u, v, center), new Vector3(0, 0, length));
                }
        }

        private void AddLine(Vector3 center, Vector3 extent)
        {
            const float width = .0015f;
            Transform line = Instantiate(gridLine, grid);
            line.localPosition = center;
            line.localScale = new Vector3(Mathf.Max(width, extent.x), Mathf.Max(width, extent.y),
                Mathf.Max(width, extent.z));
        }

        private static int NearestRotation(Quaternion value)
        {
            int best = 0;
            float bestDot = -1;
            for (int i = 0; i < rotations.Length; i++)
            {
                float dot = Mathf.Abs(Quaternion.Dot(value, rotations[i]));
                if (dot > bestDot)
                {
                    best = i;
                    bestDot = dot;
                }
            }
            return best;
        }

        private static Quaternion[] CreateRotations()
        {
            var values = new Quaternion[GridRotation.All.Count];
            for (int i = 0; i < values.Length; i++)
            {
                GridRotation rotation = GridRotation.All[i];
                values[i] = Quaternion.LookRotation(Vector(rotation.Forward), Vector(rotation.Up));
            }
            return values;
        }
    }
}

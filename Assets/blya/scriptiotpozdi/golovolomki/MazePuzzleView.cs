using Oculus.Interaction;
using UnityEngine;

namespace Schizophasia
{
    public sealed class MazePuzzleView : PrototypePuzzleView
    {
        [SerializeField] private Transform field;
        [SerializeField] private Transform editorPreview;
        [SerializeField] private Transform wallPrefab;
        [SerializeField] private Transform startMarker;
        [SerializeField] private Transform exitMarker;
        [SerializeField] private Grabbable token;
        [SerializeField] private Behaviour controllerGrab;
        [SerializeField] private Behaviour handGrab;
        [SerializeField, Min(.02f)] private float fieldWidth = .23f;

        private MazeTravel travel;
        private float cell;
        private Vector3 origin;
        protected override string Title => "Лабиринт";
        protected override string Hint => travel.ReachedExit ? "Выход достигнут" : "Проведи фишку к выходу";
        protected override string Answer => travel != null && travel.ReachedExit ? "exit" : "";
        protected override bool UsesWatch => true;
        protected override bool Busy => token.SelectingPoints?.Count > 0;

        protected override void Initialize(PuzzleDefinition data)
        {
            var maze = (MazePuzzleDefinition)data;
            travel = new MazeTravel(maze);
            editorPreview.gameObject.SetActive(false);
            cell = fieldWidth / Mathf.Max(maze.Width, maze.Height);
            origin = new Vector3(-(maze.Width - 1) * cell / 2, .023f, -(maze.Height - 1) * cell / 2);
            startMarker.localPosition = Point(maze.Start.X, maze.Start.Y, -.008f);
            exitMarker.localPosition = Point(maze.Exit.X, maze.Exit.Y, -.008f);
            startMarker.localScale = exitMarker.localScale = new Vector3(cell * .77f, .002f, cell * .77f);
            for (int y = 0; y < maze.Height; y++)
            {
                for (int x = 0; x < maze.Width; x++)
                {
                    if (maze.IsOpen(x, y))
                        continue;
                    Transform wall = Instantiate(wallPrefab, field);
                    wall.localPosition = Point(x, y, .001f);
                    wall.localScale = new Vector3(cell, .027f, cell);
                }
            }
            SetToken();
        }

        public void Step(int direction)
        {
            if (!CanEdit || Busy)
                return;
            Focus();
            switch (direction)
            {
                case 0: travel.MoveCell(0, -1); break;
                case 1: travel.MoveCell(-1, 0); break;
                case 2: travel.MoveCell(1, 0); break;
                case 3: travel.MoveCell(0, 1); break;
            }
            SetToken();
            Changed();
        }

        public void ResetToken()
        {
            if (!CanEdit || Busy)
                return;
            travel.Reset();
            SetToken();
            Changed();
        }

        private void LateUpdate()
        {
            if (travel == null)
                return;
            bool reached = travel.ReachedExit;
            if (Busy && CanEdit)
            {
                Focus();
                Vector3 target = (field.InverseTransformPoint(token.transform.position) - origin) / cell;
                travel.Move(target.x, target.z);
            }
            // Фишка всегда остаётся на доске, включая захват и потерю трекинга.
            SetToken();
            if (reached != travel.ReachedExit)
                Changed();
        }

        private Vector3 Point(float x, float y, float height = 0) => origin + new Vector3(x * cell, height, y * cell);

        private void SetToken() => token.transform.SetPositionAndRotation(field.TransformPoint(Point(travel.X, travel.Y)), field.rotation);

        protected override void RefreshControls()
        {
            controllerGrab.enabled = CanEdit;
            handGrab.enabled = CanEdit;
        }
    }
}

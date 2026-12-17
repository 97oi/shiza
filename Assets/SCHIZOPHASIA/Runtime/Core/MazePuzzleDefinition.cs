using System;
using System.Collections.Generic;

namespace Schizophasia
{
    public sealed class MazePuzzleDefinition : PuzzleDefinition
    {
        private readonly string[] rows;
        public int Width { get; }
        public int Height { get; }
        public (int X, int Y) Start { get; }
        public (int X, int Y) Exit { get; }

        public MazePuzzleDefinition(string id, string[] map)
            : this(id, ReadMap(map))
        {
        }

        private MazePuzzleDefinition(string id, (string[] Rows, (int, int) Start, (int, int) Exit) map)
            : base(id, PathExists(map.Rows, map.Start, map.Exit))
        {
            rows = map.Rows;
            Start = map.Start;
            Exit = map.Exit;
            Width = rows[0].Length;
            Height = rows.Length;
        }

        public bool IsOpen(int x, int y) => IsOpen(rows, x, y);
        internal override bool Accepts(string answer) => answer == "exit";

        private static bool IsOpen(string[] map, int x, int y) =>
            y >= 0 && y < map.Length && x >= 0 && x < map[y].Length && map[y][x] != '#';

        private static (string[], (int, int), (int, int)) ReadMap(string[] input)
        {
            if (input == null || input.Length < 3 || input.Length > 7 || input[0] == null ||
                input[0].Length < 3 || input[0].Length > 7)
                throw new ArgumentException("Ожидается поле от 3 до 7 ячеек.");

            (int, int)? start = null;
            (int, int)? exit = null;
            for (int y = 0; y < input.Length; y++)
            {
                if (input[y] == null || input[y].Length != input[0].Length)
                    throw new ArgumentException("Строки лабиринта должны иметь одинаковую ширину.");
                for (int x = 0; x < input[y].Length; x++)
                {
                    char cell = input[y][x];
                    if (cell == 'S' && start == null)
                        start = (x, y);
                    else if (cell == 'E' && exit == null)
                        exit = (x, y);
                    else if (cell != '.' && cell != '#')
                        throw new ArgumentException("Допустимы #, ., один S и один E.");
                }
            }

            if (start == null || exit == null)
                throw new ArgumentException("Лабиринту нужны старт и выход.");
            return ((string[])input.Clone(), start.Value, exit.Value);
        }

        private static bool PathExists(string[] map, (int, int) start, (int, int) goal)
        {
            var queue = new Queue<(int X, int Y)>();
            var visited = new HashSet<(int, int)> { start };
            var directions = new (int X, int Y)[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                (int x, int y) = queue.Dequeue();
                if ((x, y) == goal)
                    return true;
                foreach ((int dx, int dy) in directions)
                    if (IsOpen(map, x + dx, y + dy) && visited.Add((x + dx, y + dy)))
                        queue.Enqueue((x + dx, y + dy));
            }
            return false;
        }
    }

    public sealed class MazeTravel
    {
        private readonly MazePuzzleDefinition maze;
        public float X { get; private set; }
        public float Y { get; private set; }
        public bool ReachedExit => (Cell(X), Cell(Y)) == maze.Exit;

        public MazeTravel(MazePuzzleDefinition maze)
        {
            this.maze = maze;
            Reset();
        }

        public void Reset() => (X, Y) = maze.Start;
        public void MoveCell(int x, int y) => Move(Cell(X) + x, Cell(Y) + y);
        private static int Cell(float position) => (int)Math.Floor(position + .5f);

        public bool Move(float targetX, float targetY)
        {
            targetX = Math.Clamp(targetX, -1f, maze.Width);
            targetY = Math.Clamp(targetY, -1f, maze.Height);
            float dx = targetX - X, dy = targetY - Y;
            int x = Cell(X), y = Cell(Y);
            int stepX = Math.Sign(dx), stepY = Math.Sign(dy);
            float incrementX = stepX == 0 ? float.PositiveInfinity : 1 / Math.Abs(dx);
            float incrementY = stepY == 0 ? float.PositiveInfinity : 1 / Math.Abs(dy);
            float nextX = stepX == 0 ? float.PositiveInfinity : (x + .5f * stepX - X) / dx;
            float nextY = stepY == 0 ? float.PositiveInfinity : (y + .5f * stepY - Y) / dy;

            // Проверяем каждую пересечённую границу, даже если рука перепрыгнула через несколько клеток.
            while (Math.Min(nextX, nextY) <= 1)
            {
                float distance = Math.Min(nextX, nextY);
                bool crossesX = nextX <= nextY + .00001f;
                bool crossesY = nextY <= nextX + .00001f;
                int newX = x + (crossesX ? stepX : 0), newY = y + (crossesY ? stepY : 0);
                if (!maze.IsOpen(newX, newY) ||
                    (crossesX && crossesY && (!maze.IsOpen(newX, y) || !maze.IsOpen(x, newY))))
                {
                    float stop = Math.Max(0, distance - .002f);
                    X += dx * stop;
                    Y += dy * stop;
                    return false;
                }

                x = newX;
                y = newY;
                if (crossesX)
                    nextX += incrementX;
                if (crossesY)
                    nextY += incrementY;
            }

            X = targetX;
            Y = targetY;
            return true;
        }
    }
}

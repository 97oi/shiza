using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class JournalView : MonoBehaviour
    {
        [SerializeField] private GameFlowController game;
        [SerializeField] private PuzzleDirector director;
        [SerializeField] private BeltJournal belt;
        [SerializeField] private GameObject closedBook;
        [SerializeField] private GameObject openBook;
        [SerializeField] private GameObject notes;
        [SerializeField] private GameObject actions;
        [SerializeField] private GameObject confirmPanel;
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text body;
        [SerializeField] private TMP_Text instruction;
        [SerializeField] private TMP_Text feedback;
        [SerializeField] private Button previous;
        [SerializeField] private Button next;
        [SerializeField] private Toggle checkedStep;
        [SerializeField] private Toggle sawMismatch;
        [SerializeField] private Button restore;
        [SerializeField] private Button choosePiece;

        private readonly JournalEntries entries = new();
        private JournalEntries.Entry pending;
        private string confirmationId;
        private string trainingHint;
        private TMP_Text firstObservation;
        private TMP_Text secondObservation;
        private TMP_Text restoreLabel;
        private TMP_Text solveLabel;
        public event Action PageTurned;
        public int EntryCount => entries.Count;

        private void Start()
        {
            firstObservation = checkedStep.GetComponentInChildren<TMP_Text>(true);
            secondObservation = sawMismatch.GetComponentInChildren<TMP_Text>(true);
            restoreLabel = restore != null ? restore.GetComponentInChildren<TMP_Text>(true) : null;
            var solve = actions.transform.Find("solve");
            solveLabel = solve == null ? null : solve.GetComponentInChildren<TMP_Text>(true);
            director.Discovered += Record;
            director.PuzzlesChanged += Refresh;
            game.Flow.StateChanged += OnStateChanged;
            SetOpen(false);
        }

        private void OnDestroy()
        {
            if (director != null)
            {
                director.Discovered -= Record;
                director.PuzzlesChanged -= Refresh;
            }
            if (game != null && game.Flow != null)
                game.Flow.StateChanged -= OnStateChanged;
        }

        public void SetOpen(bool open)
        {
            if (!open)
                Cancel();
            openBook.SetActive(open);
            closedBook.SetActive(!open);
            Refresh();
        }

        public void Previous() => Move(-1);
        public void Next() => Move(1);

        internal void ShowTraining(string hint)
        {
            trainingHint = hint;
            Refresh();
        }

        public void SetCheckedStep(bool value)
        {
            if (entries.Current is { } entry)
                entry.CheckedStep = value;
        }

        public void SetSawMismatch(bool value)
        {
            if (entries.Current is { } entry)
                entry.SawMismatch = value;
        }

        public void SolveCurrent()
        {
            game.LogInputAction("Журнал: вызвано действие решения.");
            var entry = entries.Current;
            if (!CanUseEntry(entry))
            {
                game.LogInputAction("Журнал: текущая запись недоступна.");
                return;
            }
            if (!director.FocusFromJournal(entry.Puzzle))
            {
                game.LogInputAction("Журнал: не удалось активировать задачу.");
                return;
            }
            belt.Return();
        }

        public void BringCloser()
        {
            var entry = entries.Current;
            if (!CanUseEntry(entry)) return;
            if (director.BringCloser(entry.Puzzle, out string message))
                belt.Return();
            else
                feedback.SetText(message);
        }

        public void RestoreCurrent()
        {
            var entry = entries.Current;
            if (CanUseEntry(entry))
                director.RestoreFromJournal(entry.Puzzle);
        }

        public void ChoosePiece()
        {
            var entry = entries.Current;
            if (CanUseEntry(entry) && director.ChooseMemoryPieceFromJournal(entry.Puzzle))
                belt.Return();
        }

        public void RequestRejection()
        {
            var entry = entries.Current;
            if (!CanUseEntry(entry))
                return;

            pending = entry;
            confirmationId = Guid.NewGuid().ToString("N");
            feedback.SetText("");
            Refresh();
        }

        public void Confirm()
        {
            var entry = pending;
            string id = confirmationId;
            if (entry == null || id == null)
                return;
            pending = null;
            confirmationId = null;
            var outcome = director.Confirm(entry.Puzzle, id, PuzzleDecision.Reject, null);
            feedback.SetText(outcome == AnswerOutcome.Incorrect ? "Ошибка −30 с" : "");
            Refresh();
        }

        public void Cancel()
        {
            pending = null;
            confirmationId = null;
            feedback.SetText("");
            Refresh();
        }

        private void Move(int direction)
        {
            if (!entries.Move(direction))
                return;
            Cancel();
            PageTurned?.Invoke();
        }

        private void Record(PuzzleInstance puzzle)
        {
            if (entries.Record(puzzle))
                Cancel();
        }

        private void OnStateChanged()
        {
            if (game.Flow.State == GameState.RoomSetup || game.Flow.State == GameState.MainMenu)
                entries.Clear();
            Cancel();
        }

        private bool HasEntryActions(JournalEntries.Entry entry) =>
            openBook.activeSelf && pending == null && entry != null && entry.Puzzle.Slot.HasValue &&
            game.Flow.State == GameState.Playing;

        private bool CanUseEntry(JournalEntries.Entry entry) =>
            openBook.activeInHierarchy && HasEntryActions(entry) && game.CanPlay;

        private void Refresh()
        {
            var entry = entries.Current;
            bool confirming = pending != null;
            title.SetText(entry == null ? "Журнал" : $"Запись {entries.Page - 1}\n{PuzzleTitle(entry.Puzzle.Definition)}");
            body.SetText(Condition(entry));
            instruction.SetText(Instructions(entry));
            notes.SetActive(entry != null && !confirming);
            actions.SetActive(HasEntryActions(entry));
            confirmPanel.SetActive(confirming);
            previous.interactable = entries.Page > 0;
            next.interactable = entries.Page < entries.LastPage;
            var definition = entry?.Puzzle.Definition;
            bool solving = entry?.Puzzle.Status == PuzzleStatus.Solving;
            bool memory = definition is MemoryPuzzleDefinition;
            if (solveLabel != null)
                solveLabel.SetText(!solving ? "Решать" : memory ? "Повторить образец" : "Продолжить");

            bool canRestore = solving &&
                (definition is NumericSequencePuzzle || memory || definition is MazePuzzleDefinition);
            if (restore != null)
                restore.gameObject.SetActive(canRestore);
            if (restoreLabel != null)
                restoreLabel.SetText(definition is MazePuzzleDefinition ? "Фишку на старт" : "Вернуть детали");
            if (choosePiece != null)
                choosePiece.gameObject.SetActive(solving && memory);

            var observations = Observations(definition);
            if (firstObservation != null)
                firstObservation.SetText(observations.First);
            if (secondObservation != null)
                secondObservation.SetText(observations.Second);

            if (entry?.Puzzle.Status == PuzzleStatus.Solved)
                feedback.SetText("Решено");
            else if (entry?.Puzzle.Status == PuzzleStatus.Rejected)
                feedback.SetText("Распознано как ложное");
            checkedStep.SetIsOnWithoutNotify(entry?.CheckedStep ?? false);
            sawMismatch.SetIsOnWithoutNotify(entry?.SawMismatch ?? false);
        }

        private static (string First, string Second) Observations(PuzzleDefinition definition)
        {
            switch (definition)
            {
                case NumericSequencePuzzle: return ("Закономерность", "Проверка фрагментов");
                case MemoryPuzzleDefinition: return ("Объём образца", "Формы деталей");
                case RadioPuzzleDefinition: return ("Порядок сигналов", "Цвета на пульте");
                case MazePuzzleDefinition: return ("Развилки проверены", "Проход к выходу");
                case SymbolPuzzleDefinition: return ("Соответствие знаков", "Проверка колец");
                default: return ("", "");
            }
        }

        private static string PuzzleTitle(PuzzleDefinition definition)
        {
            return definition switch
            {
                MemoryPuzzleDefinition => "Пространственная память",
                RadioPuzzleDefinition => "Радиоприёмник",
                MazePuzzleDefinition => "Лабиринт",
                SymbolPuzzleDefinition => "Символьный механизм",
                _ => "Числовая записка"
            };
        }

        private string Condition(JournalEntries.Entry entry)
        {
            if (entry == null)
                return entries.Page == 0 ? trainingHint ?? "Осмотри головоломку, чтобы добавить запись." :
                    "Здесь хранятся условия и наблюдения.";
            switch (entry.Puzzle.Definition)
            {
                case NumericSequencePuzzle number:
                    return number.Rule;
                case MemoryPuzzleDefinition memory:
                    return $"Сетка {memory.Size} × {memory.Size} × {memory.Size}. Деталей: {memory.Pieces.Count}. Запомни фигуру за {memory.PreviewSeconds:0.#} с.";
                case RadioPuzzleDefinition radio:
                    return $"Число сигналов — {radio.Sample.Count}. Цвет вспышки совпадает с цветом кнопки.";
                case MazePuzzleDefinition maze:
                    return $"Поле {maze.Width} × {maze.Height}. Цель — зелёная клетка. Проверь, есть ли к ней проход.";
                case SymbolPuzzleDefinition symbols:
                    var rows = new System.Text.StringBuilder();
                    for (int i = 0; i < symbols.Mapping.Count; i++)
                    {
                        if (i > 0) rows.AppendLine();
                        rows.Append(SymbolPuzzleDefinition.SymbolName(i)).Append(" → ")
                            .Append(SymbolPuzzleDefinition.SymbolName(symbols.Mapping[i]));
                    }
                    return rows.ToString();
                default:
                    return "";
            }
        }

        private string Instructions(JournalEntries.Entry entry)
        {
            if (entry == null)
                return entries.Page == 0 ? "Перелистывай за уголки разворота." :
                    "Отмечай наблюдения справа. Ответ собирай на самой головоломке.";
            return entry.Puzzle.Definition switch
            {
                NumericSequencePuzzle => "Присоедини фрагмент к записке. Подтверди ответ на часах или кнопкой A/X.",
                MemoryPuzzleDefinition => "Собери фигуру из всех деталей. Для нового показа выбери «Повторить образец». Подтверди дважды на часах или A/X.",
                RadioPuzzleDefinition => "Нажми «Образец», затем повтори порядок цветов. Проверь наличие нужных клавиш. Нажми кнопку ответа на пульте дважды.",
                MazePuzzleDefinition => "Проведи фишку по дорожке, не пересекая стены. Подтверди выход дважды на часах или A/X.",
                SymbolPuzzleDefinition => "Прочитай знаки слева направо. По таблице выставь кольца от внешнего к внутреннему. Нажми центральную кнопку дважды.",
                _ => ""
            };
        }
    }
}

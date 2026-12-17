using UnityEngine;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class FirstRoundTraining : MonoBehaviour
    {
        private const string CompletedKey = "Schizophasia.Training.JournalAndWatch.v1";
        [SerializeField] private GameFlowController game;
        [SerializeField] private BeltJournal belt;
        [SerializeField] private JournalView journal;
        [SerializeField] private WristWatch watch;
        private readonly TrainingProgress progress = new();
        private bool practiced;

        public bool CanStart => progress.Step == TrainingStep.Ready;
        public bool CompletedBefore { get; private set; }
        public string Instruction
        {
            get
            {
                if (practiced)
                    return "Готово. Можно нажать «Далее».";
                switch (progress.Step)
                {
                    case TrainingStep.OpenJournal:
                        return "Открой журнал на поясе. На контроллере также можно нажать B/Y.";
                    case TrainingStep.SetHeight:
                        return "Высота журнала задаётся в настройках управления на планшете. Нажми «Далее».";
                    case TrainingStep.TurnPage:
                        return "Осмотри лучом. В журнале нажми «Приблизить», если предмет далеко. Для решения нажми «Решать».";
                    case TrainingStep.InspectWatch:
                        return "Коснись названия задачи другой рукой. На «Ещё раз» коснись повторно. На контроллере дважды нажми A/X.";
                    default:
                        return "";
                }
            }
        }

        private void Start()
        {
            CompletedBefore = PlayerPrefs.GetInt(CompletedKey, 0) != 0;
            game.Flow.StateChanged += OnStateChanged;
            belt.Opened += Opened;
            journal.PageTurned += PageTurned;
            watch.Inspected += WatchInspected;
        }

        private void OnDestroy()
        {
            if (game != null && game.Flow != null) game.Flow.StateChanged -= OnStateChanged;
            if (belt != null) belt.Opened -= Opened;
            if (journal != null) journal.PageTurned -= PageTurned;
            if (watch != null) watch.Inspected -= WatchInspected;
        }

        public void Replay()
        {
            if (game.Flow.State != GameState.Ready)
                return;
            belt.Return();
            progress.Reset(false);
            practiced = false;
            UpdateViews();
        }

        public void Next()
        {
            if (game.Flow.State != GameState.Ready || CanStart)
                return;
            var current = progress.Step;
            if (!progress.Advance())
                return;
            if (current == TrainingStep.TurnPage || current == TrainingStep.InspectWatch)
                belt.Return();
            practiced = false;
            UpdateViews();
        }

        public void Skip()
        {
            if (game.Flow.State != GameState.Ready)
                return;
            progress.Skip();
            practiced = false;
            belt.Return();
            UpdateViews();
        }

        private void Opened() => RecordPractice(TrainingStep.OpenJournal);
        private void PageTurned() => RecordPractice(TrainingStep.TurnPage);
        private void WatchInspected() => RecordPractice(TrainingStep.InspectWatch);

        private void RecordPractice(TrainingStep step)
        {
            // Жест даёт обратную связь. Страницы обучения переключает основная панель.
            if (game.Flow.State == GameState.Ready && progress.Step == step)
                practiced = true;
        }

        private void OnStateChanged()
        {
            if (game.Flow.State == GameState.Ready)
            {
                progress.Reset(CompletedBefore);
                practiced = false;
            }
            if (game.Flow.State == GameState.Playing && CanStart && !CompletedBefore)
            {
                CompletedBefore = true;
                PlayerPrefs.SetInt(CompletedKey, 1);
                PlayerPrefs.Save();
            }
            UpdateViews();
        }

        private void UpdateViews()
        {
            bool ready = game.Flow.State == GameState.Ready;
            string journalHint = null;
            if (ready && !CanStart)
                journalHint = Instruction;
            journal.ShowTraining(journalHint);
            watch.OfferIntroduction(ready && progress.Step == TrainingStep.InspectWatch);
        }
    }
}

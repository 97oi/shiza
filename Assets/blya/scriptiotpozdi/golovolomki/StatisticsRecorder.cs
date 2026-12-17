using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class StatisticsRecorder : MonoBehaviour
    {
        [SerializeField] private GameFlowController game;
        [SerializeField] private PuzzleDirector director;
        [SerializeField] private string outputFolder = "statistics";
        private readonly Queue<AttemptRecord> unsaved = new();
        private AttemptHistory history;
        private double nextRetry;
        private string reportedAttempt;

        public AttemptRecord LastCompleted { get; private set; }
        public string OutputDirectory => Path.Combine(Application.persistentDataPath, outputFolder);

        private void Start()
        {
            director.Discovered += RecordDiscovery;
            director.Confirmed += RecordConfirmation;
            RecoverTemporaryFiles();
        }

        private void OnDestroy()
        {
            if (director != null)
            {
                director.Discovered -= RecordDiscovery;
                director.Confirmed -= RecordConfirmation;
            }
        }

        private void Update()
        {
            if (unsaved.Count > 0 && Time.unscaledTimeAsDouble >= nextRetry)
                SavePending();
        }

        internal void Complete()
        {
            if (director.Round == null || director.Round.AttemptId == LastCompleted?.attemptId)
                return;
            var attempt = CurrentHistory()?.Complete(game.Flow);
            if (attempt == null)
                return;
            LastCompleted = attempt;
            history = null;
            unsaved.Enqueue(attempt);
            SavePending();
        }

        private AttemptHistory CurrentHistory()
        {
            var round = director.Round;
            if (round == null)
                return null;
            if (history == null || history.AttemptId != round.AttemptId)
                history = new AttemptHistory(round);
            return history;
        }

        private void RecordDiscovery(PuzzleInstance puzzle) =>
            CurrentHistory()?.Record(puzzle.Id + "/discover", puzzle, "Discovered", game.Flow.Clock.ActiveElapsed);

        private void RecordConfirmation(PuzzleInstance puzzle, string id, AnswerOutcome outcome) =>
            CurrentHistory()?.Record(id, puzzle, outcome.ToString(), game.Flow.Clock.ActiveElapsed);

        internal void RecordHorror(string kind) =>
            CurrentHistory()?.RecordHorror(kind, game.Flow.Clock.ActiveElapsed);

        private void SavePending()
        {
            while (unsaved.Count > 0)
            {
                var attempt = unsaved.Peek();
                try
                {
                    AttemptHistory.WriteOnce(OutputDirectory, attempt.attemptId, JsonUtility.ToJson(attempt, true));
                    unsaved.Dequeue();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    nextRetry = Time.unscaledTimeAsDouble + 5;
                    if (reportedAttempt != attempt.attemptId)
                    {
                        Debug.LogWarning($"[SCHIZOPHASIA] Не удалось сохранить статистику: {exception.Message}", this);
                        reportedAttempt = attempt.attemptId;
                    }
                    return;
                }
            }
        }

        private void RecoverTemporaryFiles()
        {
            string directory = OutputDirectory;
            if (!Directory.Exists(directory))
                return;
            try
            {
                foreach (string temporary in Directory.EnumerateFiles(directory, "*.json.*.tmp"))
                {
                    string[] parts = Path.GetFileName(temporary).Split('.');
                    if (parts.Length != 4 || !Guid.TryParseExact(parts[0], "N", out _))
                        continue;
                    try
                    {
                        string json = File.ReadAllText(temporary);
                        var attempt = JsonUtility.FromJson<AttemptRecord>(json);
                        if (attempt?.attemptId != parts[0] || attempt.schemaVersion != 1 || attempt.events == null ||
                            !Enum.TryParse(attempt.outcome, out GameState outcome) ||
                            (outcome != GameState.Victory && outcome != GameState.Defeat && outcome != GameState.Interrupted))
                            continue;
                        AttemptHistory.WriteOnce(directory, attempt.attemptId, json);
                        File.Delete(temporary);
                    }
                    catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
                    {
                        Debug.LogWarning($"[SCHIZOPHASIA] Не удалось восстановить статистику: {exception.Message}", this);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"[SCHIZOPHASIA] Не удалось восстановить статистику: {exception.Message}", this);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Schizophasia
{
    [Serializable]
    public sealed class AttemptRecord
    {
        public int schemaVersion = 1;
        public string attemptId;
        public int seed;
        public string outcome;
        public double activeSeconds;
        public double remainingSeconds;
        public double penaltySeconds;
        public int required;
        public int solved;
        public int rejected;
        public int errors;
        public AttemptEvent[] events;

    }

    [Serializable]
    public sealed class AttemptEvent
    {
        public string eventId;
        public string puzzleId;
        public string templateId;
        public string kind;
        public double atActiveSeconds;
    }

    public sealed class AttemptHistory
    {
        private readonly PuzzleRound round;
        private readonly HashSet<string> eventIds = new(StringComparer.Ordinal);
        private readonly List<AttemptEvent> events = new();
        private AttemptRecord result;

        public AttemptHistory(PuzzleRound round) => this.round = round ?? throw new ArgumentNullException(nameof(round));
        public string AttemptId => round.AttemptId;

        public bool Record(string eventId, PuzzleInstance puzzle, string kind, double at)
        {
            if (result != null || puzzle == null || string.IsNullOrWhiteSpace(eventId) ||
                !puzzle.Id.StartsWith(AttemptId + "/", StringComparison.Ordinal) || !eventIds.Add(eventId))
                return false;
            events.Add(new AttemptEvent
            {
                eventId = eventId,
                puzzleId = puzzle.Id,
                templateId = puzzle.Definition.TemplateId,
                kind = kind,
                atActiveSeconds = at
            });
            return true;
        }

        public bool RecordHorror(string kind, double at)
        {
            if (result != null || string.IsNullOrWhiteSpace(kind))
                return false;
            events.Add(new AttemptEvent
            {
                eventId = AttemptId + "/horror/" + events.Count,
                kind = kind,
                atActiveSeconds = at
            });
            return true;
        }

        public AttemptRecord Complete(GameFlowModel flow)
        {
            if (!flow.Outcome.HasValue)
                return null;
            return result ??= new AttemptRecord
            {
                attemptId = AttemptId,
                seed = round.Seed,
                outcome = flow.Outcome.Value.ToString(),
                activeSeconds = flow.Clock.ActiveElapsed,
                remainingSeconds = flow.Clock.Remaining,
                penaltySeconds = flow.Clock.PenaltySeconds,
                required = flow.RequiredSolutions,
                solved = flow.Solved,
                rejected = flow.Rejected,
                errors = flow.Errors,
                events = events.ToArray()
            };
        }

        public static string WriteOnce(string directory, string attemptId, string content)
        {
            if (!Guid.TryParseExact(attemptId, "N", out _))
                throw new ArgumentException("Expected an attempt GUID.", nameof(attemptId));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, $"{attemptId}.json");
            if (File.Exists(path))
                return path;
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var data = Encoding.UTF8.GetBytes(content);
                    stream.Write(data, 0, data.Length);
                    stream.Flush(flushToDisk: true);
                }
                try
                {
                    File.Move(temporary, path);
                }
                catch (IOException) when (File.Exists(path))
                {
                    // Результат с тем же ID уже сохранён.
                }
                return path;
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }
    }
}

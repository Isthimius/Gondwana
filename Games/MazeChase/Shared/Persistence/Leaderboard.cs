using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gondwana.Games.MazeChase;

internal sealed record ScoreEntry(string Initials, long Score, int Level, DateOnly Date);

[JsonSerializable(typeof(List<ScoreEntry>))]
internal sealed partial class ScoresJson : JsonSerializerContext
{
}

internal sealed class Leaderboard
{
    private readonly IScoreStore _store;
    private readonly List<ScoreEntry> _entries = [];
    internal IReadOnlyList<ScoreEntry> Entries => _entries;
    internal long Best => _entries.FirstOrDefault()?.Score ?? 0;
    internal bool Temporary { get; private set; }

    internal Leaderboard(IScoreStore store)
    {
        _store = store;

        try
        {
            if (store.Read() is not { Length: > 0 } json)
                return;

            var entries = JsonSerializer.Deserialize(json, ScoresJson.Default.ListScoreEntry);

            if (entries is not null)
                _entries.AddRange(entries.Where(e => e is { Initials.Length: 3, Level: > 0, Score: > 0 } &&
                    e.Initials.All(char.IsAsciiLetterUpper) && e.Date != default)
                    .OrderByDescending(e => e.Score).Take(Rules.LeaderboardSize));
        }
        catch (Exception exception)
        {
            Trace.TraceWarning("Could not read local scores: {0}", exception.Message);
            Temporary = true;
        }
    }

    internal bool Qualifies(long score) =>
        score > 0 && (_entries.Count < Rules.LeaderboardSize || score > _entries[^1].Score);

    internal void Add(string initials, long score, int level)
    {
        if (!Qualifies(score))
            return;

        var entry = new ScoreEntry(initials, score, level, DateOnly.FromDateTime(DateTime.Now));
        int rank = _entries.FindIndex(e => e.Score < score);
        _entries.Insert(rank < 0 ? _entries.Count : rank, entry);

        if (_entries.Count > Rules.LeaderboardSize)
            _entries.RemoveAt(Rules.LeaderboardSize);

        try
        {
            _store.Write(JsonSerializer.Serialize(_entries, ScoresJson.Default.ListScoreEntry));
            Temporary = false;
        }
        catch (Exception exception)
        {
            Trace.TraceWarning("Keeping scores in memory: {0}", exception.Message);
            Temporary = true;
        }
    }
}

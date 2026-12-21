namespace Finder.Core.History;

/// <summary>
/// „Často používané" priečinky pre ponuku ikony na paneli úloh (ako Prieskumník): z histórie otvárania,
/// častejšie a novšie návštevy majú vyššie skóre (polčas 14 dní). Pripnuté (obľúbené) sa vynechajú.
/// </summary>
public static class FrequentFolders
{
    public static readonly TimeSpan HalfLife = TimeSpan.FromDays(14);

    public static IReadOnlyList<string> Rank(IEnumerable<HistoryEntry> history, IEnumerable<string> exclude, int max, DateTimeOffset now)
    {
        var skip = new HashSet<string>(exclude.Select(Key), StringComparer.OrdinalIgnoreCase);
        var scores = new Dictionary<string, (double Score, string Path, DateTimeOffset Last)>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in history)
        {
            if (entry.Kind != HistoryKind.Folder || string.IsNullOrWhiteSpace(entry.Path)) continue;
            var key = Key(entry.Path);
            if (skip.Contains(key)) continue;
            var age = Math.Max(0, (now - entry.Time).TotalDays);
            var weight = Math.Pow(0.5, age / HalfLife.TotalDays);
            scores[key] = scores.TryGetValue(key, out var s)
                ? (s.Score + weight, entry.Time >= s.Last ? entry.Path : s.Path, entry.Time >= s.Last ? entry.Time : s.Last)
                : (weight, entry.Path, entry.Time);
        }
        return scores.Values.OrderByDescending(s => s.Score).ThenByDescending(s => s.Last)
            .Take(max).Select(s => s.Path).ToList();
    }

    private static string Key(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        return trimmed.Length == 2 && trimmed[1] == ':' ? trimmed + "\\" : trimmed;
    }
}

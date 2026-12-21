namespace Finder.Core.Operations;

/// <summary>Naposledy použité cieľové priečinky pre „Kopírovať do" a „Presunúť do": najnovší prvý, bez duplikátov.</summary>
public static class RecentDestinations
{
    public const int Max = 5;

    public static List<string> Add(IEnumerable<string>? recent, string folder, int max = Max)
    {
        var normalized = Normalize(folder);
        var result = new List<string> { normalized };
        foreach (var path in recent ?? Enumerable.Empty<string>())
        {
            if (result.Count >= max) break;
            if (!string.Equals(Normalize(path), normalized, StringComparison.OrdinalIgnoreCase)) result.Add(path);
        }
        return result;
    }

    /// <summary>Bez koncového lomítka (okrem koreňa disku „C:\").</summary>
    public static string Normalize(string folder)
    {
        var trimmed = folder.TrimEnd('\\', '/');
        if (trimmed.Length == 0) return folder;
        return trimmed.Length == 2 && trimmed[1] == ':' ? trimmed + "\\" : trimmed;
    }
}

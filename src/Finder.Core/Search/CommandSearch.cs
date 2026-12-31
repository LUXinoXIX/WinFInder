namespace Finder.Core.Search;

/// <summary>Hľadanie v palete príkazov: všetky slová musia byť v názve (bez diakritiky a veľkosti písmen), začiatky slov idú skôr.</summary>
public static class CommandSearch
{
    public static IReadOnlyList<T> Rank<T>(IEnumerable<T> commands, Func<T, string> title, string query)
    {
        var terms = SearchText.Terms(query);
        if (terms.Length == 0) return commands.ToList();
        return commands
            .Select(c => (Command: c, Score: Score(SearchText.Normalize(title(c)), terms)))
            .Where(c => c.Score >= 0)
            .OrderBy(c => c.Score)
            .Select(c => c.Command)
            .ToList();
    }

    /// <summary>0 = názov sa začína hľadaným, potom začiatky slov, potom stred slova; -1 = nesedí.</summary>
    private static int Score(string name, string[] terms)
    {
        var score = 0;
        for (var i = 0; i < terms.Length; i++)
        {
            var at = name.IndexOf(terms[i], StringComparison.Ordinal);
            if (at < 0) return -1;
            if (at == 0) score += i;
            else if (name.Contains(" " + terms[i], StringComparison.Ordinal)) score += 10;
            else score += 100;
        }
        return score;
    }
}

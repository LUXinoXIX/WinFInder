namespace Finder.Core.Navigation;

/// <summary>
/// Filter v priečinku: „zmluva 2025" = názov obsahuje všetky slová, „*.pdf" = maska (* ľubovoľný text, ? jeden znak).
/// Veľké/malé písmená a diakritika sa nerozlišujú, rovnako ako pri skoku písaním.
/// </summary>
public static class NameFilter
{
    public static bool Matches(string name, string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) return true;
        var text = TypeSelect.Normalize(name);
        foreach (var word in TypeSelect.Normalize(filter).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var mask = word.Contains('*') || word.Contains('?');
            if (!(mask ? MatchesMask(text, word) : text.Contains(word, StringComparison.Ordinal))) return false;
        }
        return true;
    }

    private static bool MatchesMask(string text, string mask)
    {
        int t = 0, m = 0, star = -1, mark = 0;
        while (t < text.Length)
        {
            if (m < mask.Length && mask[m] == '*')
            {
                star = m++;
                mark = t;
            }
            else if (m < mask.Length && (mask[m] == '?' || mask[m] == text[t]))
            {
                m++;
                t++;
            }
            else if (star >= 0)
            {
                m = star + 1;
                t = ++mark;
            }
            else
            {
                return false;
            }
        }
        while (m < mask.Length && mask[m] == '*') m++;
        return m == mask.Length;
    }
}

namespace Finder.Core.Integration;

/// <summary>Skupina v ponuke pri dialógu Otvoriť / Uložiť ako.</summary>
public enum DialogTargetGroup
{
    /// <summary>Priečinok aktívnej karty posledného aktívneho okna Findra (skratka Ctrl+G).</summary>
    Current,
    /// <summary>Ostatné otvorené karty vo všetkých oknách.</summary>
    Tabs,
    /// <summary>Obľúbené z ľavého panela.</summary>
    Pinned,
    /// <summary>Často používané podľa histórie.</summary>
    Frequent,
}

public sealed record DialogTarget(DialogTargetGroup Group, string Path);

/// <summary>
/// Ponuka priečinkov pre systémový dialóg Otvoriť / Uložiť ako (ako Listary, Directory Opus): aktuálny priečinok
/// Findra, otvorené karty, pripnuté a často používané. Každý priečinok len raz (v prvej skupine, kde sa vyskytne),
/// len skutočné priečinky na disku alebo v sieti (dialóg nevie prejsť na „Tento počítač" ani do ZIP).
/// </summary>
public static class DialogTargets
{
    public const int MaxPerGroup = 10;

    public static List<DialogTarget> Build(string? current, IEnumerable<string?> tabs, IEnumerable<string> pinned,
        IEnumerable<string> frequent, Func<string, bool>? usable = null)
    {
        usable ??= IsTypeable;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<DialogTarget>();
        void Add(DialogTargetGroup group, IEnumerable<string?> paths)
        {
            var count = 0;
            foreach (var path in paths)
            {
                if (count == MaxPerGroup) break;
                if (string.IsNullOrWhiteSpace(path) || !IsTypeable(path) || !usable(path)) continue;
                if (!seen.Add(Normalize(path))) continue;
                result.Add(new DialogTarget(group, path));
                count++;
            }
        }
        Add(DialogTargetGroup.Current, [current]);
        Add(DialogTargetGroup.Tabs, tabs);
        Add(DialogTargetGroup.Pinned, pinned);
        Add(DialogTargetGroup.Frequent, frequent);
        return result;
    }

    /// <summary>Cesta, ktorú sa dá napísať do poľa Názov súboru: C:\… alebo \\server\share\…, nie shell: a nie vnútro ZIP.</summary>
    public static bool IsTypeable(string path)
    {
        var rooted = path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && path[2] == '\\'
                     || path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith(@"\\?\", StringComparison.Ordinal);
        if (!rooted) return false;
        var parts = path.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return !parts.Any(p => p.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
    }

    private static string Normalize(string path) => path.Length > 3 ? path.TrimEnd('\\') : path;
}

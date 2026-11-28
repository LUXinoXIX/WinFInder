namespace Finder.Core.Sidebar;

/// <summary>
/// Poradie položiek v ľavom paneli (ako vo Finderi: dajú sa presúvať v rámci svojej skupiny)
/// a zoznam Obľúbených (dá sa doň potiahnuť ľubovoľný priečinok). Kľúče sú cesty alebo „tag:Názov".
/// </summary>
public static class SidebarLists
{
    private static readonly StringComparer Keys = StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// Zoradí aktuálne položky podľa uloženého poradia; nové (napr. práve pripojený disk) idú na koniec v pôvodnom poradí.
    /// </summary>
    public static List<string> Apply(IEnumerable<string> current, IReadOnlyList<string>? saved)
    {
        var items = current.ToList();
        if (saved is null || saved.Count == 0) return items;
        var rank = new Dictionary<string, int>(Keys);
        for (var i = 0; i < saved.Count; i++) rank.TryAdd(saved[i], i);
        return items
            .Select((key, index) => (key, index))
            .OrderBy(p => rank.TryGetValue(p.key, out var r) ? r : int.MaxValue)
            .ThenBy(p => p.index)
            .Select(p => p.key)
            .ToList();
    }

    /// <summary>Presunie položku na pozíciu <paramref name="index"/> (index v zozname pred presunom, 0…Count).</summary>
    public static List<string> Move(IReadOnlyList<string> items, string key, int index)
    {
        var list = items.ToList();
        var from = list.FindIndex(k => Keys.Equals(k, key));
        if (from < 0) return list;
        list.RemoveAt(from);
        if (index > from) index--;
        list.Insert(Math.Clamp(index, 0, list.Count), key);
        return list;
    }

    /// <summary>
    /// Pridá priečinky do Obľúbených na pozíciu <paramref name="index"/>; ak tam už sú, len ich presunie.
    /// </summary>
    public static List<string> Insert(IReadOnlyList<string> items, IEnumerable<string> paths, int index)
    {
        var list = items.ToList();
        index = Math.Clamp(index, 0, list.Count);
        foreach (var raw in paths)
        {
            var path = Normalize(raw);
            var existing = list.FindIndex(k => Keys.Equals(Normalize(k), path));
            if (existing >= 0)
            {
                list.RemoveAt(existing);
                if (existing < index) index--;
            }
            list.Insert(index++, path);
        }
        return list;
    }

    public static List<string> Remove(IReadOnlyList<string> items, string key) =>
        items.Where(k => !Keys.Equals(Normalize(k), Normalize(key))).ToList();

    /// <summary>Bez koncovej lomky (okrem koreňa disku „C:\").</summary>
    public static string Normalize(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        return trimmed.Length == 2 && trimmed[1] == ':' ? trimmed + "\\" : trimmed.Length == 0 ? path : trimmed;
    }
}

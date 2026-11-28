namespace Finder.Core.Navigation;

/// <summary>Spôsob radenia (pole a smer).</summary>
public sealed record SortChoice(SortField Field, bool Descending)
{
    public static readonly SortChoice ByName = new(SortField.Name, false);
    public static readonly SortChoice NewestFirst = new(SortField.Modified, true);

    public string Serialize() => $"{Field}|{(Descending ? "desc" : "asc")}";

    public static SortChoice? Parse(string? text)
    {
        var parts = text?.Split('|');
        if (parts is not [var field, var direction] || !Enum.TryParse<SortField>(field, ignoreCase: true, out var parsed)) return null;
        return new SortChoice(parsed, direction.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Radenie podľa priečinka (ako vo Finderi, kde si každý priečinok pamätá zobrazenie):
/// Stiahnuté predvolene od najnovších, ostatné podľa abecedy; ručná zmena sa zapamätá pre daný priečinok.
/// </summary>
public static class FolderSort
{
    public static SortChoice Default(string? folder, string? downloads) =>
        folder is not null && downloads is not null && NavigationHistory.Same(folder, downloads) ? SortChoice.NewestFirst : SortChoice.ByName;

    public static SortChoice For(string? folder, IReadOnlyDictionary<string, string> saved, string? downloads)
    {
        if (folder is not null && saved.TryGetValue(Key(folder), out var text) && SortChoice.Parse(text) is { } choice) return choice;
        return Default(folder, downloads);
    }

    /// <summary>Zapamätá voľbu; ak sa rovná predvolenej, záznam sa zmaže (nastavenia ostanú malé).</summary>
    public static void Remember(IDictionary<string, string> saved, string folder, SortChoice choice, string? downloads)
    {
        if (choice == Default(folder, downloads)) saved.Remove(Key(folder));
        else saved[Key(folder)] = choice.Serialize();
    }

    public static string Key(string folder) => folder.TrimEnd('\\', '/').ToLowerInvariant();
}

namespace Finder.Core.Appearance;

/// <param name="Color">#RRGGBB, null = pôvodná farba vzhľadu.</param>
/// <param name="Symbol">Emoji alebo znak na priečinku, null = žiadny.</param>
public sealed record FolderStyle(string? Color, string? Symbol);

/// <summary>Farby a symboly priečinkov. Drží ich len Finder (do priečinka sa nič nezapisuje); pri premenovaní a presune idú s ním.</summary>
public sealed class FolderStyles
{
    public static IReadOnlyList<(string Name, string Color)> Palette { get; } =
    [
        ("Červená", "#E5605A"), ("Oranžová", "#F0914A"), ("Zelená", "#5DB56B"), ("Tyrkysová", "#3FB0AC"),
        ("Modrá", "#4F9BE8"), ("Fialová", "#A077DB"), ("Ružová", "#E57BB0"), ("Sivá", "#96A0AB"),
    ];

    public static IReadOnlyList<string> Symbols { get; } =
        ["★", "♥", "✔", "⚙", "🏠", "💼", "💰", "📷", "🎵", "🎬", "📚", "🎓", "✈", "🚗", "🛒", "🏥", "🔒", "🎮", "⚽", "🐾", "🎁", "💡", "✉", "☕"];

    private readonly Dictionary<string, FolderStyle> _items = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Zmenil sa vzhľad niektorého priečinka.</summary>
    public event EventHandler? Changed;

    public FolderStyles(IEnumerable<KeyValuePair<string, FolderStyle>>? items = null)
    {
        foreach (var (path, style) in items ?? []) _items[Key(path)] = style;
    }

    public IReadOnlyDictionary<string, FolderStyle> Items => _items;

    public FolderStyle? Get(string path) => _items.Count == 0 ? null : _items.GetValueOrDefault(Key(path));

    /// <summary>Nastaví farbu a symbol; obe null = pôvodný vzhľad.</summary>
    public void Set(IEnumerable<string> paths, Func<FolderStyle, FolderStyle> change)
    {
        foreach (var path in paths)
        {
            var style = change(Get(path) ?? new FolderStyle(null, null));
            if (style is { Color: null, Symbol: null }) _items.Remove(Key(path));
            else _items[Key(path)] = style;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Priečinok sa premenoval alebo presunul: vzhľad ide s ním aj s podpriečinkami.</summary>
    public void Move(string from, string to) => Rebase(from, to);

    public void Remove(string path) => Rebase(path, null);

    private void Rebase(string from, string? to)
    {
        var root = Key(from);
        var affected = _items.Where(i => i.Key.Equals(root, StringComparison.OrdinalIgnoreCase) || i.Key.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)).ToList();
        if (affected.Count == 0) return;
        foreach (var (path, _) in affected) _items.Remove(path);
        if (to is not null)
            foreach (var (path, style) in affected) _items[Key(to) + path[root.Length..]] = style;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string Key(string path) => path.TrimEnd('\\');
}

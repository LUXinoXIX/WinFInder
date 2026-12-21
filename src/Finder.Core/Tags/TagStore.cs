using System.Text.Json;

namespace Finder.Core.Tags;

/// <summary>Štítok ako vo Finderi: názov a farba (kľúč farby, napr. "Red").</summary>
public sealed record Tag(string Name, string Color);

/// <summary>
/// Štítky súborov a priečinkov. Najjednoduchšie riešenie: jeden JSON súbor aplikácie (cesta → názvy štítkov).
/// Nemení súbory (nič sa nesťahuje z OneDrive, funguje aj na sieti a FAT). Premenovanie a presun cez aplikáciu
/// štítky prenesie (<see cref="Move"/>); pri zmenách mimo aplikácie sa štítok stratí.
/// </summary>
public sealed class TagStore
{
    private readonly Dictionary<string, SortedSet<string>> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Tag> _tags;

    public static IReadOnlyList<Tag> DefaultTags { get; } = new[]
    {
        new Tag(N("Červená"), "Red"),
        new Tag(N("Oranžová"), "Orange"),
        new Tag(N("Žltá"), "Yellow"),
        new Tag(N("Zelená"), "Green"),
        new Tag(N("Modrá"), "Blue"),
        new Tag(N("Fialová"), "Purple"),
        new Tag(N("Sivá"), "Gray"),
    };

    public TagStore(IEnumerable<Tag>? tags = null) => _tags = (tags ?? DefaultTags).ToList();

    public IReadOnlyList<Tag> Tags => _tags;

    public event EventHandler? Changed;

    /// <summary>Štítky jednej položky zmenil používateľ (nie <see cref="Import"/>): UI ich zapíše aj k súboru.</summary>
    public event EventHandler<string>? ItemTagsChanged;

    /// <summary>Názvy štítkov položky (pre zápis k súboru).</summary>
    public IReadOnlyList<string> NamesOf(string path) =>
        _items.TryGetValue(Key(path), out var names) ? names.ToList() : Array.Empty<string>();

    /// <summary>
    /// Štítky prečítané zo súboru (zapísané skôr, napr. pred presunom mimo aplikácie). Doplní chýbajúce, známe štítky;
    /// nič nezapisuje späť. True, ak sa niečo zmenilo.
    /// </summary>
    public bool Import(string path, IEnumerable<string> names)
    {
        var known = names.Where(n => _tags.Any(t => t.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();
        if (known.Count == 0) return false;
        var key = Key(path);
        if (_items.ContainsKey(key)) return false;   // aplikácia už má štítky položky (sú novšie)
        _items[key] = new SortedSet<string>(known, StringComparer.OrdinalIgnoreCase);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public IReadOnlyList<Tag> GetTags(string path)
    {
        if (!_items.TryGetValue(Key(path), out var names)) return Array.Empty<Tag>();
        return _tags.Where(t => names.Contains(t.Name)).ToList();
    }

    public bool Has(string path, string tag) => _items.TryGetValue(Key(path), out var names) && names.Contains(tag);

    /// <summary>Pridá alebo odoberie štítok (ako klik na farebný krúžok vo Finderi).</summary>
    public void Toggle(string path, string tag)
    {
        var key = Key(path);
        if (!_items.TryGetValue(key, out var names)) _items[key] = names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!names.Remove(tag)) names.Add(tag);
        if (names.Count == 0) _items.Remove(key);
        Changed?.Invoke(this, EventArgs.Empty);
        ItemTagsChanged?.Invoke(this, key);
    }

    /// <summary>Položky so štítkom (pre ľavý panel → Štítky).</summary>
    public IReadOnlyList<string> PathsWith(string tag) =>
        _items.Where(p => p.Value.Contains(tag)).Select(p => p.Key).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Premenovanie / presun: štítky idú s položkou (aj s obsahom priečinka).</summary>
    public void Move(string oldPath, string newPath)
    {
        var from = Key(oldPath);
        var to = Key(newPath);
        var changed = false;
        foreach (var key in _items.Keys.ToList())
        {
            string target;
            if (key.Equals(from, StringComparison.OrdinalIgnoreCase)) target = to;
            else if (key.StartsWith(from + "\\", StringComparison.OrdinalIgnoreCase)) target = to + key[from.Length..];
            else continue;
            _items[target] = _items[key];
            _items.Remove(key);
            changed = true;
        }
        if (changed) Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Položka bola zmazaná.</summary>
    public void Remove(string path)
    {
        var key = Key(path);
        var removed = _items.Keys.Where(k => k.Equals(key, StringComparison.OrdinalIgnoreCase)
                                             || k.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var k in removed) _items.Remove(k);
        if (removed.Count > 0) Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string Key(string path) => path.Length > 3 ? path.TrimEnd('\\') : path;

    // ------------------------------------------------------------ uloženie

    private sealed record Data(List<Tag> Tags, Dictionary<string, string[]> Items);

    public string Serialize() => JsonSerializer.Serialize(
        new Data(_tags, _items.ToDictionary(p => p.Key, p => p.Value.ToArray())),
        new JsonSerializerOptions { WriteIndented = true });

    public static TagStore Deserialize(string json)
    {
        var data = JsonSerializer.Deserialize<Data>(json);
        var store = new TagStore(data?.Tags is { Count: > 0 } tags ? tags : null);
        if (data?.Items is { } items)
            foreach (var (path, names) in items)
                if (names.Length > 0) store._items[Key(path)] = new SortedSet<string>(names, StringComparer.OrdinalIgnoreCase);
        return store;
    }
}

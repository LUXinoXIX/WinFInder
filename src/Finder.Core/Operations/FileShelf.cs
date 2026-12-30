namespace Finder.Core.Operations;

/// <summary>Položka zásobníka: plná cesta a či je to priečinok (aby sa kvôli ikone nemuselo siahať na disk).</summary>
public sealed record ShelfItem(string Path, bool IsDirectory)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Name => FileShelf.NameOf(Path);
}

/// <summary>
/// Zásobník súborov (ako Drop Stack v Path Finderi): súbory a priečinky pozbierané z rôznych miest, ktoré sa potom
/// naraz skopírujú, presunú alebo zabalia. Drží len cesty, súbory ostávajú na svojom mieste.
/// </summary>
public sealed class FileShelf
{
    private readonly List<ShelfItem> _items = new();

    public IReadOnlyList<ShelfItem> Items => _items;
    public int Count => _items.Count;

    public event EventHandler? Changed;

    public FileShelf(IEnumerable<ShelfItem>? items = null)
    {
        foreach (var item in items ?? Enumerable.Empty<ShelfItem>())
            if (item is not null && !string.IsNullOrWhiteSpace(item.Path) && !Contains(item.Path)) _items.Add(item);
    }

    public bool Contains(string path) => _items.Any(i => Same(i.Path, path));

    /// <summary>Pridá položky na koniec (už pridané vynechá). Vráti, koľko pribudlo.</summary>
    public int Add(IEnumerable<ShelfItem> items)
    {
        var added = 0;
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Path) || Contains(item.Path)) continue;
            _items.Add(item);
            added++;
        }
        if (added > 0) Changed?.Invoke(this, EventArgs.Empty);
        return added;
    }

    public void Remove(IEnumerable<string> paths)
    {
        var gone = paths.ToList();
        if (_items.RemoveAll(i => gone.Any(p => Same(i.Path, p))) > 0) Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Odoberie položky aj všetko, čo ležalo v nich (zmazaný alebo zo zásobníka presunutý priečinok).</summary>
    public void RemoveTree(IEnumerable<string> paths)
    {
        var gone = paths.ToList();
        if (_items.RemoveAll(i => gone.Any(p => IsSameOrInside(i.Path, p))) > 0) Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        if (_items.Count == 0) return;
        _items.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Súbory alebo priečinky sa premenovali alebo presunuli: cesta v zásobníku (aj vnútri priečinka) ide s nimi.
    /// Celá operácia naraz, aby výmena názvov (A→B, B→A) neurobila z dvoch položiek jednu.
    /// </summary>
    public void Relocate(IReadOnlyCollection<(string From, string To)> moves)
    {
        var changed = false;
        for (var i = 0; i < _items.Count; i++)
        {
            var path = _items[i].Path;
            var (from, to) = moves.FirstOrDefault(m => IsSameOrInside(path, m.From));
            if (from is null) continue;
            _items[i] = _items[i] with { Path = Trim(to) + Trim(path)[Trim(from).Length..] };
            changed = true;
        }
        if (changed) Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Položky bez tých, ktoré ležia vnútri iného priečinka zásobníka (idú s ním, nesmú sa preniesť dvakrát).</summary>
    public IReadOnlyList<ShelfItem> TopLevel() =>
        _items.Where(i => !_items.Any(o => o.IsDirectory && !Same(o.Path, i.Path) && IsSameOrInside(i.Path, o.Path))).ToList();

    /// <summary>
    /// Čo a pod akým názvom preniesť do <paramref name="folder"/>. Položky, ktoré v ňom už sú, sa vynechajú.
    /// Rovnaké názvy z rôznych priečinkov dostanú číslo („foto (2).jpg"), aby sa navzájom neprepísali; na súbor,
    /// ktorý v cieli bol už predtým, sa opýta Windows ako vždy.
    /// </summary>
    public static IReadOnlyList<(string Path, string Name)> Plan(IEnumerable<ShelfItem> items, string folder, IEnumerable<string> existing)
    {
        var pending = items.Where(i => !Same(ParentOf(i.Path), folder)).ToList();
        var taken = new HashSet<string>(existing.Concat(pending.Select(i => i.Name)), StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plan = new List<(string, string)>();
        foreach (var item in pending)
        {
            var name = used.Contains(item.Name) ? UniqueName(item.Name, item.IsDirectory, taken) : item.Name;
            used.Add(name);
            taken.Add(name);
            plan.Add((item.Path, name));
        }
        return plan;
    }

    /// <summary>„foto.jpg" → „foto (2).jpg", prvý voľný; priečinok bez delenia na príponu.</summary>
    public static string UniqueName(string name, bool isDirectory, IReadOnlySet<string> taken)
    {
        if (!taken.Contains(name)) return name;
        var dot = isDirectory ? -1 : name.LastIndexOf('.');
        var (stem, extension) = dot > 0 ? (name[..dot], name[dot..]) : (name, "");
        for (var i = 2; ; i++)
        {
            var candidate = $"{stem} ({i}){extension}";
            if (!taken.Contains(candidate)) return candidate;
        }
    }

    internal static string NameOf(string path)
    {
        var trimmed = Trim(path);
        return trimmed[(trimmed.LastIndexOf('\\') + 1)..];
    }

    private static string ParentOf(string path)
    {
        var trimmed = Trim(path);
        var slash = trimmed.LastIndexOf('\\');
        return slash < 0 ? "" : trimmed[..slash];
    }

    private static string Trim(string path) => path.TrimEnd('\\');

    private static bool Same(string a, string b) => string.Equals(Trim(a), Trim(b), StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrInside(string path, string folder) =>
        Same(path, folder) || path.StartsWith(Trim(folder) + "\\", StringComparison.OrdinalIgnoreCase);
}

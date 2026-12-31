namespace Finder.Core.Operations;

/// <summary>Operácia so súbormi, ktorá sa dá vrátiť (Ctrl+Z). Cesty sú plné.</summary>
public abstract record FileChange
{
    /// <summary>Text do ponuky: „Späť: …".</summary>
    public abstract string Title { get; }
}

/// <summary>Presun (aj ťahaním): <c>From</c> → <c>To</c> (plná nová cesta).</summary>
public sealed record Moved(IReadOnlyList<(string From, string To)> Items) : FileChange
{
    public override string Title => Items.Count == 1 ? F("Presunúť „{0}“", Name(Items[0].From)) : Plural(Items.Count, "Presunúť {0} položku", "Presunúť {0} položky", "Presunúť {0} položiek");
    internal static string Name(string path) => path.TrimEnd('\\').Split('\\')[^1];
}

/// <summary>Nové položky (kópia, duplikát, nový priečinok / súbor, odkaz). Späť = do Koša.</summary>
public sealed record Created(IReadOnlyList<string> Paths, string Verb) : FileChange
{
    public override string Title => Paths.Count == 1 ? $"{Verb} „{Moved.Name(Paths[0])}“" : Plural(Paths.Count, "{1} {0} položku", "{1} {0} položky", "{1} {0} položiek", Verb);
}

public sealed record Renamed(string From, string To) : FileChange
{
    public override string Title => F("Premenovať „{0}“", Moved.Name(To));
}

/// <summary>Do Koša. Späť = obnoviť z Koša na pôvodné miesto.</summary>
public sealed record Recycled(IReadOnlyList<string> OriginalPaths) : FileChange
{
    public override string Title => OriginalPaths.Count == 1 ? F("Zmazať „{0}“", Moved.Name(OriginalPaths[0])) : Plural(OriginalPaths.Count, "Zmazať {0} položku", "Zmazať {0} položky", "Zmazať {0} položiek");
}

/// <summary>Otočené obrázky o 90°. Späť = otočiť naopak.</summary>
public sealed record Rotated(IReadOnlyList<string> Paths, bool Clockwise) : FileChange
{
    public override string Title => Paths.Count == 1 ? F("Otočiť „{0}“", Moved.Name(Paths[0])) : Plural(Paths.Count, "Otočiť {0} položku", "Otočiť {0} položky", "Otočiť {0} položiek");
}

/// <summary>
/// Zásobník Späť a Opakovať (posledných 50 operácií, len v tejto relácii, ako vo Finderi).
/// Nová operácia zahodí to, čo sa dalo opakovať.
/// </summary>
public sealed class UndoStack
{
    public const int Capacity = 50;
    private readonly LinkedList<FileChange> _items = new();
    private readonly LinkedList<FileChange> _redo = new();

    public int Count => _items.Count;
    public FileChange? Peek => _items.First?.Value;

    /// <summary>Čo urobí Opakovať (Ctrl+Y). Null = nič.</summary>
    public FileChange? PeekRedo => _redo.First?.Value;

    /// <summary>Nová operácia používateľa.</summary>
    public void Push(FileChange change)
    {
        if (IsEmpty(change)) return;
        _redo.Clear();
        Add(_items, change);
    }

    public FileChange? Pop() => Take(_items);

    public FileChange? PopRedo() => Take(_redo);

    /// <summary>Operácia sa práve vrátila (Späť): dá sa zopakovať. Null = nič sa nevrátilo.</summary>
    public void PushUndone(FileChange? change)
    {
        if (change is not null && !IsEmpty(change)) Add(_redo, change);
    }

    /// <summary>Operácia sa práve zopakovala: dá sa znova vrátiť a ostatné sa dajú ďalej opakovať.</summary>
    public void PushRedone(FileChange? change)
    {
        if (change is not null && !IsEmpty(change)) Add(_items, change);
    }

    private static bool IsEmpty(FileChange change) =>
        change is Moved { Items.Count: 0 } or Created { Paths.Count: 0 } or Recycled { OriginalPaths.Count: 0 } or Rotated { Paths.Count: 0 };

    private static void Add(LinkedList<FileChange> list, FileChange change)
    {
        list.AddFirst(change);
        while (list.Count > Capacity) list.RemoveLast();
    }

    private static FileChange? Take(LinkedList<FileChange> list)
    {
        var first = list.First;
        if (first is null) return null;
        list.RemoveFirst();
        return first.Value;
    }

    /// <summary>
    /// Časť operácie, ktorá podľa disku naozaj platí (<paramref name="applied"/>) alebo je naozaj vrátená (!applied).
    /// Používateľ mohol vrátenie zrušiť alebo súbory medzitým zmizli: také položky sa nedajú opakovať. Null = nezostalo nič.
    /// </summary>
    public static FileChange? Confirm(FileChange change, bool applied, Func<string, bool> exists)
    {
        FileChange? result = change switch
        {
            Moved m => new Moved(m.Items.Where(i => exists(applied ? i.To : i.From)).ToList()),
            Renamed r => exists(applied ? r.To : r.From) ? r : null,
            Created c => c with { Paths = c.Paths.Where(p => exists(p) == applied).ToList() },
            Rotated r => r with { Paths = r.Paths.Where(exists).ToList() },
            Recycled r => new Recycled(r.OriginalPaths.Where(p => exists(p) != applied).ToList()),
            _ => null,
        };
        return result is null || IsEmpty(result) ? null : result;
    }

    /// <summary>Opačná operácia (čo urobiť pri Späť). Pre <see cref="Recycled"/> a <see cref="Created"/> ju vykoná UI (Kôš).</summary>
    public static FileChange Inverse(FileChange change) => change switch
    {
        Moved m => new Moved(m.Items.Select(i => (i.To, i.From)).ToList()),
        Renamed r => new Renamed(r.To, r.From),
        Created c => new Recycled(c.Paths),
        Rotated r => new Rotated(r.Paths, !r.Clockwise),
        Recycled r => new Created(r.OriginalPaths, T("Obnoviť")),
        _ => throw new ArgumentOutOfRangeException(nameof(change)),
    };

    /// <summary>
    /// Z obsahu cieľového priečinka pred a po operácii: čo pribudlo (kópia s novým názvom „X (2)" sa takto nájde tiež).
    /// </summary>
    public static IReadOnlyList<string> Added(string folder, IEnumerable<string> before, IEnumerable<string> after)
    {
        var old = new HashSet<string>(before, StringComparer.OrdinalIgnoreCase);
        var dir = folder.TrimEnd('\\');
        return after.Where(n => !old.Contains(n)).Select(n => $"{dir}\\{n}").ToList();
    }
}

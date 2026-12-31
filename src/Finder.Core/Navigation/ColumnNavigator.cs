using Finder.Core.Models;
using Finder.Core.Providers;

namespace Finder.Core.Navigation;

/// <summary>
/// Model stĺpcového zobrazenia (Miller columns), správanie podľa design/README.md:
/// <list type="bullet">
/// <item>Prvý stĺpec je <see cref="RootPath"/>, teda miesto, ktoré používateľ otvoril (nie koreň disku).</item>
/// <item>Výber priečinka v stĺpci N zruší stĺpce vpravo od N a pridá stĺpec s jeho obsahom; výber súboru stĺpec nepridá.</item>
/// <item>Každá nová operácia zruší predchádzajúcu, ktorá ešte beží (rýchle kliky, šípky). Zrušená operácia
///       vyhodí <see cref="OperationCanceledException"/> a stav nezmení.</item>
/// </list>
/// Changed sa vyvolá na vlákne volajúceho (UI vlákno, ak metódu volá UI).
/// </summary>
public sealed class ColumnNavigator
{
    private readonly IFolderProvider _provider;
    private IComparer<FileSystemItem> _comparer;
    private readonly List<Column> _columns = new();
    private readonly NavigationHistory _history = new();
    private CancellationTokenSource? _pending;
    private int _running;

    public ColumnNavigator(IFolderProvider provider, IComparer<FileSystemItem>? comparer = null)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _comparer = comparer ?? ItemComparer.FoldersFirstByName;
    }

    public bool IncludeHidden { get; set; }

    /// <summary>Zoradenie položiek vo všetkých stĺpcoch. Po zmene zavolať <see cref="RefreshAsync"/>.</summary>
    public IComparer<FileSystemItem> Comparer
    {
        get => _comparer;
        set => _comparer = value ?? ItemComparer.FoldersFirstByName;
    }
    /// <summary>
    /// Zoradenie podľa priečinka (ako vo Finderi): ak je nastavené, každý stĺpec sa radí podľa svojho priečinka
    /// a <see cref="Comparer"/> platí len ako záloha. Po zmene voľby pre priečinok zavolať <see cref="RefreshAsync"/>.
    /// </summary>
    public Func<string, IComparer<FileSystemItem>?>? ComparerFor { get; set; }

    public IReadOnlyList<Column> Columns => _columns;
    public event EventHandler? Changed;

    /// <summary>Koreň zobrazenia = cesta prvého stĺpca.</summary>
    public string? RootPath => _columns.Count == 0 ? null : _columns[0].Path;

    /// <summary>Aktuálny priečinok = cesta posledného stĺpca.</summary>
    public string? CurrentPath => _columns.Count == 0 ? null : _columns[^1].Path;

    /// <summary>Položka pre náhľadový panel: vybraná položka posledného stĺpca, inak vybraný priečinok z predchádzajúceho.</summary>
    public FileSystemItem? PreviewItem
    {
        get
        {
            if (_columns.Count == 0) return null;
            var last = _columns[^1];
            if (last.Selected is not null) return last.Selected;
            return _columns.Count > 1 ? _columns[^2].Selected : null;
        }
    }

    /// <summary>Priečinok so zapnutým filtrom; null = žiadny. Zruší sa sám, keď sa priečinok prestane zobrazovať.</summary>
    public string? FilterPath { get; private set; }
    public string FilterText { get; private set; } = "";

    /// <summary>Stĺpec so zapnutým filtrom.</summary>
    public Column? FilteredColumn => FilterPath is { } path ? _columns.FirstOrDefault(c => NavigationHistory.Same(c.Path, path)) : null;

    /// <summary>
    /// Filter v zobrazenom priečinku (<see cref="NameFilter"/>); prázdny text ukáže všetko, <paramref name="path"/> null filter vypne.
    /// Z disku sa nič nečíta. Ak filter skryje vybranú položku, výber sa zruší, aby sa nepracovalo s niečím, čo nevidno.
    /// </summary>
    public void SetFilter(string? path, string text = "")
    {
        FilterPath = path;
        FilterText = path is null ? "" : text;
        RaiseChanged();
    }

    private void RaiseChanged()
    {
        if (FilteredColumn is null)
        {
            FilterPath = null;
            FilterText = "";
        }
        for (var i = 0; i < _columns.Count; i++)
        {
            var column = _columns[i];
            var wanted = FilterPath is { } path && NavigationHistory.Same(column.Path, path) && !string.IsNullOrWhiteSpace(FilterText) ? FilterText : null;
            if (column.Filter == wanted) continue;
            var hadSelection = column.Selected is not null;
            _columns[i] = column.WithFilter(wanted);
            if (hadSelection && _columns[i].Selected is null) _columns.RemoveRange(i + 1, _columns.Count - i - 1);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Práve beží načítavanie (výber, otvorenie, obnovenie).</summary>
    public bool IsBusy => _running > 0;

    public bool CanGoBack => _history.CanGoBack;
    public bool CanGoForward => _history.CanGoForward;
    public bool CanGoUp => CurrentPath is not null && PathSegments.Parent(CurrentPath) is not null;

    /// <summary>
    /// Otvorí <paramref name="path"/>. Prvý stĺpec bude <paramref name="root"/> (ak je predkom cesty alebo ňou samou),
    /// inak samotná cesta. Ľavý panel volá OpenAsync(miesto) a prvý stĺpec je obsah toho miesta.
    /// </summary>
    public Task OpenAsync(string path, string? root = null, CancellationToken cancellationToken = default) =>
        OpenCoreAsync(path, root, record: true, cancellationToken);

    /// <summary>
    /// Vyberie položku v stĺpci. Priečinok pridá stĺpec s obsahom, súbor nie. Stĺpce vpravo sa zrušia.
    /// Opätovný výber už vybraného priečinka ponechá jeho stĺpec, zruší v ňom výber a stĺpce za ním (šípka ←).
    /// </summary>
    public async Task SelectAsync(int columnIndex, FileSystemItem? item, CancellationToken cancellationToken = default)
    {
        _running++;
        try
        {
            await SelectCoreAsync(columnIndex, item, cancellationToken);
        }
        finally
        {
            _running--;
        }
    }

    private async Task SelectCoreAsync(int columnIndex, FileSystemItem? item, CancellationToken cancellationToken)
    {
        if (columnIndex < 0 || columnIndex >= _columns.Count)
            throw new ArgumentOutOfRangeException(nameof(columnIndex));

        var token = BeginOperation(cancellationToken);
        var column = _columns[columnIndex];

        if (item is { IsDirectory: true } && Equals(column.Selected, item) && columnIndex + 1 < _columns.Count
            && NavigationHistory.Same(_columns[columnIndex + 1].Path, item.FullPath))
        {
            _columns.RemoveRange(columnIndex + 2, _columns.Count - columnIndex - 2);
            _columns[columnIndex + 1].Selected = null;
            _columns[columnIndex + 1].MultiSelection = null;
            column.MultiSelection = null;
            RaiseChanged();
            return;
        }

        Column? child = null;
        if (item is { IsDirectory: true })
        {
            try
            {
                child = await LoadColumnAsync(item.FullPath, token);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                // Ako Finder: priečinok ostane vybraný a vpravo je prázdny stĺpec so správou, nie dialóg.
                child = new Column(item.FullPath, Array.Empty<FileSystemItem>(), ex is UnauthorizedAccessException
                    ? T("Nemáte povolenie na zobrazenie obsahu tohto priečinka.")
                    : ex.Message);
            }
        }

        // Kým sa načítavalo, mohla prísť novšia operácia alebo sa stĺpce zmenili.
        token.ThrowIfCancellationRequested();
        if (columnIndex >= _columns.Count || !ReferenceEquals(_columns[columnIndex], column))
            throw new OperationCanceledException(token);

        column.Selected = item;
        column.MultiSelection = null;
        _columns.RemoveRange(columnIndex + 1, _columns.Count - columnIndex - 1);
        if (child is not null)
        {
            _columns.Add(child);
            _history.Visit(child.Path, RootPath);
        }
        RaiseChanged();
    }

    /// <summary>
    /// Výber viacerých položiek v stĺpci (Ctrl/Shift + klik). Stĺpce vpravo sa zrušia, náhľad ukáže počet.
    /// Jedna (alebo žiadna) položka = bežný <see cref="SelectAsync"/>. <paramref name="primary"/> = posledná kliknutá.
    /// </summary>
    public Task SelectManyAsync(int columnIndex, IReadOnlyList<FileSystemItem> items, FileSystemItem? primary = null,
        CancellationToken cancellationToken = default)
    {
        if (items.Count <= 1) return SelectAsync(columnIndex, items.Count == 1 ? items[0] : null, cancellationToken);
        if (columnIndex < 0 || columnIndex >= _columns.Count)
            throw new ArgumentOutOfRangeException(nameof(columnIndex));

        BeginOperation(cancellationToken);   // zruší rozbehnutý výber (napr. prvý klik pred Ctrl+klikom)
        var column = _columns[columnIndex];
        var ordered = column.Items.Where(items.Contains).ToList();   // v poradí stĺpca
        column.MultiSelection = ordered;
        column.Selected = primary is not null && ordered.Contains(primary) ? primary : ordered[^1];
        _columns.RemoveRange(columnIndex + 1, _columns.Count - columnIndex - 1);
        RaiseChanged();
        return Task.CompletedTask;
    }

    public async Task GoBackAsync(CancellationToken cancellationToken = default)
    {
        var path = _history.Back();
        if (path is not null) await OpenCoreAsync(path, _history.CurrentRoot, record: false, cancellationToken);
    }

    public async Task GoForwardAsync(CancellationToken cancellationToken = default)
    {
        var path = _history.Forward();
        if (path is not null) await OpenCoreAsync(path, _history.CurrentRoot, record: false, cancellationToken);
    }

    /// <summary>
    /// Nadradený priečinok. Ak je aktuálny priečinok hlbšie než koreň, koreň ostáva (zmizne posledný stĺpec).
    /// Ak je aktuálny priečinok koreň, koreň sa posunie o úroveň vyššie.
    /// </summary>
    public Task GoUpAsync(CancellationToken cancellationToken = default)
    {
        var current = CurrentPath;
        var parent = current is null ? null : PathSegments.Parent(current);
        if (parent is null) return Task.CompletedTask;
        var root = RootPath is { } r && !NavigationHistory.Same(r, current!) ? r : parent;
        return OpenCoreAsync(parent, root, record: true, cancellationToken);
    }

    /// <summary>Znovu načíta aktuálny stav (napr. po prepnutí skrytých položiek). Výber sa zachová, ak položky ešte existujú.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        _running++;
        try
        {
            await RefreshCoreAsync(cancellationToken);
        }
        finally
        {
            _running--;
        }
    }

    private async Task RefreshCoreAsync(CancellationToken cancellationToken)
    {
        if (_columns.Count == 0) return;
        var token = BeginOperation(cancellationToken);
        var snapshot = _columns.ToList();
        var fresh = new List<Column>(snapshot.Count);
        foreach (var old in snapshot)
        {
            Column column;
            try
            {
                column = await LoadColumnAsync(old.Path, token);
            }
            catch (Exception ex) when (fresh.Count > 0 && ex is UnauthorizedAccessException or IOException)
            {
                column = new Column(old.Path, Array.Empty<FileSystemItem>(), ex.Message);
            }
            if (old.Selected is { } selected)
                column.Selected = column.Items.FirstOrDefault(x => x.FullPath == selected.FullPath)   // na serveri môže byť README aj readme
                                  ?? column.Items.FirstOrDefault(x => NavigationHistory.Same(x.FullPath, selected.FullPath));
            if (old.MultiSelection is { } many)
            {
                var kept = column.Items.Where(x => many.Any(m => NavigationHistory.Same(m.FullPath, x.FullPath))).ToList();
                if (kept.Count > 1)
                {
                    column.MultiSelection = kept;
                    column.Selected ??= kept[^1];
                    fresh.Add(column);
                    break;
                }
            }
            fresh.Add(column);
            if (column.Selected is null) break;
        }
        token.ThrowIfCancellationRequested();
        _columns.Clear();
        _columns.AddRange(fresh);
        RaiseChanged();
    }

    private async Task OpenCoreAsync(string path, string? root, bool record, CancellationToken cancellationToken)
    {
        _running++;
        try
        {
            await OpenInnerAsync(path, root, record, cancellationToken);
        }
        finally
        {
            _running--;
        }
    }

    private async Task OpenInnerAsync(string path, string? root, bool record, CancellationToken cancellationToken)
    {
        var token = BeginOperation(cancellationToken);
        var segments = PathSegments.Split(path);
        var start = RootIndex(segments, root);
        var fresh = new List<Column>(segments.Count - start);

        for (var i = start; i < segments.Count; i++)
        {
            var column = await LoadColumnAsync(segments[i].FullPath, token);
            if (i < segments.Count - 1)
            {
                var next = segments[i + 1].FullPath;
                column.Selected = column.Items.FirstOrDefault(x => x.FullPath == next)
                                  ?? column.Items.FirstOrDefault(x => NavigationHistory.Same(x.FullPath, next));
            }
            fresh.Add(column);
        }

        token.ThrowIfCancellationRequested();
        _columns.Clear();
        _columns.AddRange(fresh);
        FilterPath = null;   // otvorenie miesta ukáže jeho celý obsah
        if (record) _history.Visit(segments[^1].FullPath, fresh[0].Path);
        RaiseChanged();
    }

    /// <summary>Index časti cesty, ktorá je koreňom. Ak root nie je predkom cesty, koreň je samotná cesta.</summary>
    private static int RootIndex(IReadOnlyList<PathSegment> segments, string? root)
    {
        if (root is null) return segments.Count - 1;
        for (var i = 0; i < segments.Count; i++)
            if (NavigationHistory.Same(segments[i].FullPath, root)) return i;
        return segments.Count - 1;
    }

    private CancellationToken BeginOperation(CancellationToken outer)
    {
        // Starý zdroj sa len zruší, nie uvoľní: jeho token môže ešte držať bežiaca operácia.
        _pending?.Cancel();
        _pending = CancellationTokenSource.CreateLinkedTokenSource(outer);
        return _pending.Token;
    }

    private async Task<Column> LoadColumnAsync(string path, CancellationToken cancellationToken)
    {
        var items = new List<FileSystemItem>();
        await foreach (var item in _provider.EnumerateAsync(path, IncludeHidden, cancellationToken)
                           .WithCancellation(cancellationToken))
        {
            items.Add(item);
        }
        items.Sort(ComparerFor?.Invoke(path) ?? _comparer);
        return new Column(path, items);
    }
}

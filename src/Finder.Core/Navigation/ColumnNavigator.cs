using Finder.Core.Models;
using Finder.Core.Providers;

namespace Finder.Core.Navigation;

/// <summary>
/// Model stĺpcového zobrazenia: stĺpec pre každý priečinok na ceste, výber v každom stĺpci,
/// história (späť/dopredu) a "hore". Bez UI, plne testovateľné.
/// Pozor: Changed sa vyvolá na vlákne, z ktorého sa volala metóda (UI vlákno, ak ju volá UI).
/// </summary>
public sealed class ColumnNavigator
{
    private readonly IFolderProvider _provider;
    private readonly IComparer<FileSystemItem> _comparer;
    private readonly List<Column> _columns = new();
    private readonly NavigationHistory _history = new();

    public ColumnNavigator(IFolderProvider provider, IComparer<FileSystemItem>? comparer = null)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _comparer = comparer ?? ItemComparer.FoldersFirstByName;
    }

    public bool IncludeHidden { get; set; }
    public IReadOnlyList<Column> Columns => _columns;
    public event EventHandler? Changed;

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

    public bool CanGoBack => _history.CanGoBack;
    public bool CanGoForward => _history.CanGoForward;
    public bool CanGoUp => CurrentPath is not null && PathSegments.Parent(CurrentPath) is not null;

    public Task OpenAsync(string path, CancellationToken cancellationToken = default) =>
        OpenCoreAsync(path, record: true, cancellationToken);

    public async Task SelectAsync(int columnIndex, FileSystemItem? item, CancellationToken cancellationToken = default)
    {
        if (columnIndex < 0 || columnIndex >= _columns.Count)
            throw new ArgumentOutOfRangeException(nameof(columnIndex));

        Column? child = null;
        if (item is { IsDirectory: true })
            child = await LoadColumnAsync(item.FullPath, cancellationToken);

        _columns[columnIndex].Selected = item;
        _columns.RemoveRange(columnIndex + 1, _columns.Count - columnIndex - 1);
        if (child is not null)
        {
            _columns.Add(child);
            _history.Visit(child.Path);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task GoBackAsync(CancellationToken cancellationToken = default)
    {
        var path = _history.Back();
        if (path is not null) await OpenCoreAsync(path, record: false, cancellationToken);
    }

    public async Task GoForwardAsync(CancellationToken cancellationToken = default)
    {
        var path = _history.Forward();
        if (path is not null) await OpenCoreAsync(path, record: false, cancellationToken);
    }

    public Task GoUpAsync(CancellationToken cancellationToken = default)
    {
        var parent = CurrentPath is null ? null : PathSegments.Parent(CurrentPath);
        return parent is null ? Task.CompletedTask : OpenCoreAsync(parent, record: true, cancellationToken);
    }

    private async Task OpenCoreAsync(string path, bool record, CancellationToken cancellationToken)
    {
        var segments = PathSegments.Split(path);
        var fresh = new List<Column>(segments.Count);

        for (var i = 0; i < segments.Count; i++)
        {
            var column = await LoadColumnAsync(segments[i].FullPath, cancellationToken);
            if (i < segments.Count - 1)
            {
                var next = segments[i + 1].FullPath;
                column.Selected = column.Items.FirstOrDefault(x =>
                    string.Equals(x.FullPath.TrimEnd('\\'), next, StringComparison.OrdinalIgnoreCase));
            }
            fresh.Add(column);
        }

        _columns.Clear();
        _columns.AddRange(fresh);
        if (record) _history.Visit(segments[^1].FullPath);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task<Column> LoadColumnAsync(string path, CancellationToken cancellationToken)
    {
        var items = new List<FileSystemItem>();
        await foreach (var item in _provider.EnumerateAsync(path, IncludeHidden, cancellationToken)
                           .WithCancellation(cancellationToken))
        {
            items.Add(item);
        }
        items.Sort(_comparer);
        return new Column(path, items);
    }
}

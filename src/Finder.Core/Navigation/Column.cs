using Finder.Core.Models;

namespace Finder.Core.Navigation;

/// <summary>Jeden stĺpec v stĺpcovom zobrazení (Miller columns).</summary>
public sealed class Column
{
    public Column(string path, IReadOnlyList<FileSystemItem> items, string? error = null)
    {
        Path = path;
        Items = items;
        Error = error;
        AllItems = items;
    }

    /// <summary>Ten istý stĺpec, v ktorom vidno len položky zodpovedajúce filtru (null = všetky). Skrytá položka nie je vybraná.</summary>
    internal Column WithFilter(string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) filter = null;
        var column = new Column(Path, filter is null ? AllItems : AllItems.Where(i => NameFilter.Matches(i.Name, filter)).ToList(), Error)
        {
            AllItems = AllItems,
            Filter = filter,
        };
        var kept = MultiSelection?.Where(column.Items.Contains).ToList();
        column.MultiSelection = kept is { Count: > 1 } ? kept : null;
        column.Selected = Selected is { } one && column.Items.Contains(one) ? one : kept?.LastOrDefault();
        return column;
    }

    public string Path { get; }
    public IReadOnlyList<FileSystemItem> Items { get; }

    /// <summary>Celý obsah priečinka, aj položky skryté filtrom.</summary>
    public IReadOnlyList<FileSystemItem> AllItems { get; private init; }

    /// <summary>Filter, podľa ktorého sú <see cref="Items"/> vybrané; null = všetky.</summary>
    public string? Filter { get; private init; }
    public bool IsFiltered => Filter is not null;

    public FileSystemItem? Selected { get; internal set; }

    /// <summary>
    /// Viac vybraných položiek (Ctrl/Shift + klik). Null = len <see cref="Selected"/>. Pri viacerých je
    /// <see cref="Selected"/> posledná kliknutá a stĺpce vpravo nie sú (ako vo Finderi).
    /// </summary>
    public IReadOnlyList<FileSystemItem>? MultiSelection { get; internal set; }

    /// <summary>Všetky vybrané položky stĺpca (žiadna, jedna alebo viac).</summary>
    public IReadOnlyList<FileSystemItem> SelectedItems =>
        MultiSelection ?? (Selected is { } one ? new[] { one } : Array.Empty<FileSystemItem>());

    /// <summary>Priečinok sa nedal načítať (prístup zamietnutý, odpojený disk…). Stĺpec je prázdny a ukáže túto správu.</summary>
    public string? Error { get; }
}

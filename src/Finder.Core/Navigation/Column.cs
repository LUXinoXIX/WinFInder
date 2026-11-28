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
    }

    public string Path { get; }
    public IReadOnlyList<FileSystemItem> Items { get; }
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

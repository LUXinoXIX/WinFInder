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

    /// <summary>Priečinok sa nedal načítať (prístup zamietnutý, odpojený disk…). Stĺpec je prázdny a ukáže túto správu.</summary>
    public string? Error { get; }
}

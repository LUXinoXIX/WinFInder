using Finder.Core.Models;

namespace Finder.Core.Navigation;

/// <summary>Jeden stĺpec v stĺpcovom zobrazení (Miller columns).</summary>
public sealed class Column
{
    public Column(string path, IReadOnlyList<FileSystemItem> items)
    {
        Path = path;
        Items = items;
    }

    public string Path { get; }
    public IReadOnlyList<FileSystemItem> Items { get; }
    public FileSystemItem? Selected { get; internal set; }
}

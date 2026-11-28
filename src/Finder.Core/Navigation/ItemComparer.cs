using Finder.Core.Models;

namespace Finder.Core.Navigation;

/// <summary>Priečinky hore, potom podľa názvu. TODO: prirodzené zoradenie (File2 pred File10) cez StrCmpLogicalW vo Finder.Shell.</summary>
public sealed class ItemComparer : IComparer<FileSystemItem>
{
    public static ItemComparer FoldersFirstByName { get; } = new();

    public int Compare(FileSystemItem? x, FileSystemItem? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;
        if (x.IsDirectory != y.IsDirectory) return x.IsDirectory ? -1 : 1;
        return StringComparer.CurrentCultureIgnoreCase.Compare(x.Name, y.Name);
    }
}

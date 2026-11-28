using Finder.Core.Models;

namespace Finder.Core.Navigation;

/// <summary>Spôsob zoradenia (menu Zoradiť ▾).</summary>
public enum SortField
{
    Name,
    Kind,
    Modified,
    Size,
}

/// <summary>
/// Priečinky hore (ako vo Finderi s „Priečinky navrchu"), potom podľa zvoleného poľa; pri zhode podľa názvu.
/// Pri zoradení podľa dátumu sú priečinky a súbory spolu, čisto podľa dátumu (želanie používateľa, ako Finder so skupinami).
/// TODO: prirodzené zoradenie (File2 pred File10) cez StrCmpLogicalW vo Finder.Shell.
/// </summary>
public sealed class ItemComparer : IComparer<FileSystemItem>
{
    public static ItemComparer FoldersFirstByName { get; } = new(SortField.Name, descending: false);

    public ItemComparer(SortField field, bool descending)
    {
        Field = field;
        Descending = descending;
    }

    public SortField Field { get; }
    public bool Descending { get; }

    public int Compare(FileSystemItem? x, FileSystemItem? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;
        if (x.IsDirectory != y.IsDirectory && Field != SortField.Modified) return x.IsDirectory ? -1 : 1;

        var result = Field switch
        {
            SortField.Kind => StringComparer.OrdinalIgnoreCase.Compare(Extension(x.Name), Extension(y.Name)),
            SortField.Modified => x.Modified.CompareTo(y.Modified),
            SortField.Size => x.Size.CompareTo(y.Size),
            _ => 0,
        };
        if (result == 0) result = StringComparer.CurrentCultureIgnoreCase.Compare(x.Name, y.Name);
        return Descending ? -result : result;
    }

    private static string Extension(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot <= 0 ? "" : name[(dot + 1)..];
    }
}

using Finder.Core.Models;
using Finder.Core.Navigation;

namespace FinderApp;

/// <summary>Obal jedného stĺpca pre UI. Výber rieši MainWindow (cez ColumnNavigator), nie táto trieda.</summary>
public sealed class ColumnVM
{
    public ColumnVM(Column column, int index)
    {
        Column = column;
        Index = index;
    }

    public Column Column { get; }
    public int Index { get; }
    public IReadOnlyList<FileSystemItem> Items => Column.Items;

    public FileSystemItem? Selected
    {
        get => Column.Selected;
        set { /* výber spracúva MainWindow.OnColumnSelectionChanged */ }
    }
}

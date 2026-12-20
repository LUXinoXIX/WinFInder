using System.ComponentModel;
using System.Windows.Controls;
using Finder.Core.Models;
using Finder.Core.Navigation;

namespace FinderApp;

/// <summary>
/// Obal jedného stĺpca pre UI. Výber v ListBoxe NIE je viazaný na model: nastavuje ho MainWindow
/// (podľa <see cref="Column.Selected"/>) a zmeny od používateľa posiela do ColumnNavigatora.
/// </summary>
public sealed class ColumnVM : INotifyPropertyChanged
{
    private bool _isActive;
    private double _width;

    public ColumnVM(Column column, int index, double width)
    {
        Column = column;
        Index = index;
        _width = width;
    }

    /// <summary>Šírka stĺpca (mení sa ťahaním okraja, ako vo Finderi).</summary>
    public double Width
    {
        get => _width;
        set
        {
            if (Math.Abs(_width - value) < 0.1) return;
            _width = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Width)));
        }
    }

    /// <summary>Názov priečinka stĺpca (hlavička v štýle Kompaktný).</summary>
    public string Title { get; init; } = "";

    public Column Column { get; }
    public int Index { get; }
    public IReadOnlyList<FileSystemItem> Items => Column.Items;
    public bool HasError => Column.Error is not null;

    /// <summary>ListBox, ktorý stĺpec zobrazuje (nastaví sa po jeho načítaní).</summary>
    public ListBox? List { get; set; }

    /// <summary>Aktívny stĺpec (má fokus): výber akcentovou farbou, v ostatných sivou.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value) return;
            _isActive = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActive)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Finder.Core.Models;

namespace FinderApp;

/// <summary>
/// Zobrazenia Zoznam, Ikony a Galéria jedného panela. Okno má dve (ľavý a pravý panel), takže každý panel môže mať iné zobrazenie.
/// Čo sa v nich ukáže, riadi MainWindow (MainWindow.Views.cs).
/// </summary>
public partial class PaneViews : UserControl
{
    /// <summary>Panel, v ktorom sa práve nepracuje: výber je sivý. Dedí sa na riadky a dlaždice.</summary>
    public static readonly DependencyProperty InactiveProperty = DependencyProperty.RegisterAttached(
        "Inactive", typeof(bool), typeof(PaneViews), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetInactive(DependencyObject element) => (bool)element.GetValue(InactiveProperty);
    public static void SetInactive(DependencyObject element, bool value) => element.SetValue(InactiveProperty, value);

    private bool _narrow;
    private bool _userSized;

    public PaneViews()
    {
        InitializeComponent();
        DetailsList.SizeChanged += (_, _) => FitColumns();
        DetailsList.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, e) =>
        {
            if (e.OriginalSource is Thumb { TemplatedParent: GridViewColumnHeader }) _userSized = true;
        }));
    }

    /// <summary>Súbor, ktorého náhľad Galéria ukazuje (nenačítava sa znova pri každom obnovení), a zrušenie jeho načítania.</summary>
    internal FileSystemItem? GalleryItem { get; set; }
    internal CancellationTokenSource? GalleryCts { get; set; }

    /// <summary>Panel má len polovicu okna: stĺpce Zoznamu sa zúžia, aby bolo vidieť všetky. Ručne nastavené šírky ostanú.</summary>
    internal void SetNarrow(bool narrow)
    {
        if (_narrow == narrow) return;
        _narrow = narrow;
        _userSized = false;
        FitColumns();
    }

    private void FitColumns()
    {
        if (_userSized) return;
        DateColumn.Width = _narrow ? 125 : 150;
        SizeColumn.Width = _narrow ? 75 : 90;
        KindColumn.Width = _narrow ? 105 : 160;
        NameColumn.Width = _narrow ? Math.Max(150, DetailsList.ActualWidth - 125 - 75 - 105 - 20) : 300;
    }
}

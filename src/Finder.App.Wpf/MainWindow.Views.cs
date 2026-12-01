using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Finder.Core.Models;

namespace FinderApp;

/// <summary>
/// Zobrazenia Ikony / Zoznam / Galéria. Ukazujú obsah jedného stĺpca modelu (<see cref="_viewColumn"/>),
/// výber ide do ColumnNavigatora rovnako ako v stĺpcoch, takže náhľad, cestná lišta a akcie fungujú rovnako.
/// </summary>
public partial class MainWindow
{
    private enum ViewMode
    {
        Columns,
        List,
        Icons,
        Gallery,
    }

    private ViewMode _view = ViewMode.Columns;
    private int _viewColumn;
    private bool _resetViewColumn = true;
    private bool _syncingAltView;
    private CancellationTokenSource? _galleryCts;

    private Selector? AltList => _view switch
    {
        ViewMode.List => DetailsList,
        ViewMode.Icons => IconsList,
        ViewMode.Gallery => GalleryStrip,
        _ => null,
    };

    private void OnViewChecked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag } || !Enum.TryParse<ViewMode>(tag, out var mode)) return;
        SetView(mode);
    }

    private void SetView(ViewMode mode)
    {
        if (ColumnsScroll is null) return;   // počas InitializeComponent
        _view = mode;
        if (_searchActive) EndSearch(restoreFocus: false);
        ColumnsScroll.Visibility = mode == ViewMode.Columns ? Visibility.Visible : Visibility.Collapsed;
        DetailsList.Visibility = mode == ViewMode.List ? Visibility.Visible : Visibility.Collapsed;
        IconsList.Visibility = mode == ViewMode.Icons ? Visibility.Visible : Visibility.Collapsed;
        GalleryHost.Visibility = mode == ViewMode.Gallery ? Visibility.Visible : Visibility.Collapsed;
        _resetViewColumn = true;

        if (mode == ViewMode.Columns)
        {
            FocusColumn(_activeIndex);
            return;
        }
        UpdateAltView();
        Dispatcher.BeginInvoke(() => FocusAltView(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Volá sa po každej zmene modelu.</summary>
    private void UpdateAltView()
    {
        if (_view == ViewMode.Columns || AltList is not { } list || _nav.Columns.Count == 0) return;

        // Po navigácii (ľavý panel, späť, hore) ukázať najhlbší priečinok; inak ostať v priečinku, kde sa vyberá.
        var last = _nav.Columns.Count - 1;
        if (_resetViewColumn)
        {
            _viewColumn = last;
            _resetViewColumn = false;
        }
        _viewColumn = Math.Clamp(_viewColumn, 0, last);
        var column = _nav.Columns[_viewColumn];
        SetActiveColumn(_viewColumn);

        _syncingAltView = true;
        try
        {
            // Zoznam má pri zoradení podľa dátumu oddeľovače (Dnes, Včera, …); Ikony a Galéria nie.
            DateGrouping.SetItems(list, column.Items, list == DetailsList ? CurrentGroup : Finder.Core.Navigation.GroupMode.None, _sortDescending, driveGroups: list == DetailsList);
            SetSelection(list, column.SelectedItems);
        }
        finally
        {
            _syncingAltView = false;
        }
        if (column.Selected is { } selected)
        {
            if (list is ListBox box) box.ScrollIntoView(selected);
        }
        if (_view == ViewMode.Gallery) _ = UpdateGalleryAsync(column.Selected);
    }

    private void FocusAltView()
    {
        if (AltList is not ListBox list) return;
        if (list.SelectedItem is { } selected && list.ItemContainerGenerator.ContainerFromItem(selected) is ListBoxItem row) row.Focus();
        else list.Focus();
    }

    private void OnAltViewSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingAltView || sender is not Selector selector || _viewColumn >= _nav.Columns.Count) return;
        if (TrySelectMany(selector, _viewColumn, e)) return;
        if (selector.SelectedItem is not FileSystemItem item) return;
        var current = _nav.Columns[_viewColumn];
        if (Equals(current.Selected, item) && current.MultiSelection is null) return;
        var index = _viewColumn;
        SetActiveColumn(index);
        _ = RunAsync(() => _nav.SelectAsync(index, item));
    }

    private void OnAltViewDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is Selector { SelectedItem: FileSystemItem item } && e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement((ItemsControl)sender, source) is not null)
            _ = EnterOrOpenAsync(item);
    }

    private void OnAltViewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not Selector selector || e.OriginalSource is TextBox) return;
        if (e.Key == Key.Enter && selector.SelectedItem is FileSystemItem item)
        {
            e.Handled = true;
            _ = EnterOrOpenAsync(item);
        }
        else if (e.Key == Key.Back || (e.Key == Key.Up && Keyboard.Modifiers == ModifierKeys.Control))
        {
            e.Handled = true;
            if (_viewColumn > 0)
            {
                var parent = _viewColumn - 1;
                _viewColumn = parent;
                _ = RunAsync(() => _nav.SelectAsync(parent, _nav.Columns[parent].Selected));
            }
            else
            {
                Navigate(() => _nav.GoUpAsync());
            }
        }
    }

    /// <summary>Priečinok: vojsť dovnútra (zobrazenie ukáže jeho obsah). Súbor: otvoriť.</summary>
    private async Task EnterOrOpenAsync(FileSystemItem item)
    {
        if (!item.IsDirectory)
        {
            OpenItem(item);
            return;
        }
        var index = _viewColumn;
        await RunAsync(() => _nav.SelectAsync(index, item));
        if (index + 1 < _nav.Columns.Count)
        {
            _viewColumn = index + 1;
            UpdateAltView();
            FocusAltView();
        }
    }

    private void OnAltViewContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement element || _viewColumn >= _nav.Columns.Count) return;
        var folder = _nav.Columns[_viewColumn].Path;
        var overItem = e.OriginalSource is DependencyObject source && element is ItemsControl items
                       && ItemsControl.ContainerFromElement(items, source) is not null;
        var item = overItem || e.CursorLeft < 0 ? (element as Selector)?.SelectedItem as FileSystemItem : null;
        element.ContextMenu = item is null ? BuildBackgroundMenu(folder)
            : _nav.Columns[_viewColumn].MultiSelection is { Count: > 1 } many ? BuildMultiMenu(many)
            : BuildItemMenu(item, folder);
    }

    private async Task UpdateGalleryAsync(FileSystemItem? item)
    {
        _galleryCts?.Cancel();
        _galleryCts = new CancellationTokenSource();
        var token = _galleryCts.Token;

        GalleryImage.Source = null;
        GalleryText.Visibility = Visibility.Collapsed;
        GalleryFolder.Visibility = item is { IsDirectory: true } ? Visibility.Visible : Visibility.Collapsed;
        GalleryFolder.Item = item;
        if (item is null || item.IsDirectory) return;

        var result = await PreviewLoader.LoadAsync(item, maxPixels: 1600, maxTextChars: 8000, token);
        if (token.IsCancellationRequested) return;
        if (result?.Image is { } image) GalleryImage.Source = image;
        else if (result?.Text is { } text)
        {
            GalleryText.Text = text;
            GalleryText.Visibility = Visibility.Visible;
        }
    }

    /// <summary>Oddeľovače podľa dátumu pri zoradení podľa dátumu zmeny (ako Finder).</summary>
    /// <summary>Zoskupenie (Zoradiť ▾ → Zoskupiť podľa). Auto = podľa dátumu, keď sa radí podľa dátumu.</summary>
    private Finder.Core.Navigation.GroupMode CurrentGroup =>
        Finder.Core.Navigation.ItemGroups.Effective(
            Enum.TryParse<Finder.Core.Navigation.GroupMode>(App.Settings.GroupBy, out var mode) ? mode : Finder.Core.Navigation.GroupMode.Auto,
            _sortField);

    /// <summary>Klik na hlavičku stĺpca v zobrazení Zoznam zoradí (znova = opačné poradie), ako vo Finderi.</summary>
    private void OnListHeaderClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader { Column.Header: string header }) return;
        // Hlavičky sú preložené (XAML): porovnať s prekladom.
        var field = header == T("Dátum zmeny") ? Finder.Core.Navigation.SortField.Modified
            : header == T("Veľkosť") ? Finder.Core.Navigation.SortField.Size
            : header == T("Druh") ? Finder.Core.Navigation.SortField.Kind
            : Finder.Core.Navigation.SortField.Name;
        ApplySort(field, field == _sortField && !_sortDescending);
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Finder.Core.Models;

namespace FinderApp;

/// <summary>
/// Zobrazenia Ikony / Zoznam / Galéria (prvky sú v PaneViews.xaml, každý panel má svoje aj vlastné zobrazenie).
/// Ukazujú obsah jedného stĺpca modelu (<see cref="PaneState.ViewColumn"/>),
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

    /// <summary>Zobrazenie aktívneho panela.</summary>
    private ViewMode _view => _tab.Active.View;

    private int _viewColumn
    {
        get => _tab.Active.ViewColumn;
        set => _tab.Active.ViewColumn = value;
    }

    private bool _resetViewColumn
    {
        set => _tab.Active.ResetViewColumn = value;
    }

    private bool _syncingAltView;

    /// <summary>Tlačidlo zobrazenia sa nastavuje podľa panela, nie klikom.</summary>
    private bool _syncingViewButton;

    private Selector? AltList => AltListOf(_tab.Active);

    private Selector? AltListOf(PaneState pane) => pane.View switch
    {
        ViewMode.List => ViewOf(pane).Views.DetailsList,
        ViewMode.Icons => ViewOf(pane).Views.IconsList,
        ViewMode.Gallery => ViewOf(pane).Views.GalleryStrip,
        _ => null,
    };

    /// <summary>Priečinok, ktorý panel ukazuje: v stĺpcoch najhlbší, inak zobrazený (vybraný podpriečinok nie je otvorený).</summary>
    private static string? ShownPath(PaneState pane) =>
        pane.View != ViewMode.Columns && !pane.ResetViewColumn && pane.ViewColumn < pane.Nav.Columns.Count
            ? pane.Nav.Columns[pane.ViewColumn].Path
            : pane.Nav.CurrentPath;

    private static int ShownItemCount(PaneState pane)
    {
        var columns = pane.Nav.Columns;
        if (columns.Count == 0) return 0;
        return columns[pane.View != ViewMode.Columns && pane.ViewColumn < columns.Count ? pane.ViewColumn : columns.Count - 1].Items.Count;
    }

    private void InitPaneViews(PaneViews views)
    {
        foreach (var list in new ListBox[] { views.DetailsList, views.IconsList, views.GalleryStrip })
        {
            list.SelectionChanged += OnAltViewSelectionChanged;
            list.MouseDoubleClick += OnAltViewDoubleClick;
            list.PreviewKeyDown += OnAltViewKeyDown;
            list.ContextMenuOpening += OnAltViewContextMenuOpening;
        }
        foreach (var list in new ListBox[] { views.DetailsList, views.IconsList })
        {
            list.PreviewMouseLeftButtonDown += OnListPreviewMouseDown;
            list.PreviewMouseDown += OnListMiddleClick;
        }
        views.DetailsList.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnListHeaderClick));
    }

    private void OnViewChecked(object sender, RoutedEventArgs e)
    {
        if (_syncingViewButton || sender is not RadioButton { Tag: string tag } || !Enum.TryParse<ViewMode>(tag, out var mode)) return;
        SetView(mode);
    }

    /// <summary>Zmení zobrazenie aktívneho panela; druhý panel si nechá svoje.</summary>
    private void SetView(ViewMode mode)
    {
        if (ColumnsScroll is null || _tab is null) return;   // počas InitializeComponent
        _tab.Active.View = mode;
        _resetViewColumn = true;
        if (_searchActive) EndSearch(restoreFocus: false);
        UpdateDualLayout();
        UpdateAltView();
        UpdatePaneChrome();
        FocusContent();
    }

    /// <summary>Tlačidlá zobrazenia ukazujú zobrazenie aktívneho panela.</summary>
    private void SyncViewButton()
    {
        _syncingViewButton = true;
        try
        {
            ViewButton(_view).IsChecked = true;
        }
        finally
        {
            _syncingViewButton = false;
        }
    }

    private RadioButton ViewButton(ViewMode mode) => mode switch
    {
        ViewMode.List => ViewListButton,
        ViewMode.Icons => ViewIconsButton,
        ViewMode.Gallery => ViewGalleryButton,
        _ => ViewColumnsButton,
    };

    /// <summary>V každom paneli je viditeľné len jeho zobrazenie (pri hľadaní žiadne).</summary>
    private void ShowPaneViews()
    {
        foreach (var pane in _tab.Panes)
        {
            var view = ViewOf(pane);
            view.Scroll.Visibility = Shown(ViewMode.Columns);
            view.Views.DetailsList.Visibility = Shown(ViewMode.List);
            view.Views.IconsList.Visibility = Shown(ViewMode.Icons);
            view.Views.GalleryHost.Visibility = Shown(ViewMode.Gallery);

            UpdateEmptyText(pane);

            Visibility Shown(ViewMode mode) => pane.View == mode && !_searchActive ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void UpdateEmptyText(PaneState pane)
    {
        var text = ViewOf(pane).Views.EmptyText;
        var column = pane.View == ViewMode.Columns || _searchActive ? null : pane.Nav.Columns.ElementAtOrDefault(pane.ViewColumn);
        text.Visibility = column is { Items.Count: 0 } ? Visibility.Visible : Visibility.Collapsed;
        if (column is not null) text.Text = column.Error ?? (column.IsFiltered ? T("Filtru nič nezodpovedá") : T("Prázdny priečinok"));
    }

    /// <summary>Volá sa po každej zmene modelu.</summary>
    private void UpdateAltView() => UpdateAltView(_tab.Active);

    private void UpdateAltView(PaneState pane)
    {
        if (!_tab.Panes.Contains(pane) || AltListOf(pane) is not { } list) return;
        var columns = pane.Nav.Columns;
        if (columns.Count == 0)
        {
            // Panel sa ešte len načítava: nesmie v ňom ostať obsah inej karty.
            _syncingAltView = true;
            DateGrouping.Reset(list);
            _syncingAltView = false;
            return;
        }

        // Po navigácii (ľavý panel, späť, hore) ukázať najhlbší priečinok; inak ostať v priečinku, kde sa vyberá.
        var last = columns.Count - 1;
        if (pane.ResetViewColumn)
        {
            pane.ViewColumn = last;
            pane.ResetViewColumn = false;
        }
        pane.ViewColumn = Math.Clamp(pane.ViewColumn, 0, last);
        var column = columns[pane.ViewColumn];
        if (ReferenceEquals(pane, _tab.Active)) SetActiveColumn(pane.ViewColumn);
        UpdateEmptyText(pane);

        _syncingAltView = true;
        try
        {
            // Zoznam má pri zoradení podľa dátumu oddeľovače (Dnes, Včera, …); Ikony a Galéria nie.
            DateGrouping.SetItems(list, column.Items, pane.View == ViewMode.List ? GroupFor(column.Path) : Finder.Core.Navigation.GroupMode.None, SortFor(column.Path).Descending, driveGroups: pane.View == ViewMode.List);
            if (!SameSelection(list, column.SelectedItems)) SetSelection(list, column.SelectedItems);
        }
        finally
        {
            _syncingAltView = false;
        }
        // Klik do druhého panela: obsah sa pod myšou nesmie posunúť.
        if (column.Selected is { } selected && !_keepPaneScroll && list is ListBox box) box.ScrollIntoView(selected);
        if (pane.View == ViewMode.Gallery) _ = UpdateGalleryAsync(ViewOf(pane).Views, column.Selected);
    }

    private void FocusAltView()
    {
        if (AltList is not ListBox list) return;
        if (list.SelectedItem is { } selected && list.ItemContainerGenerator.ContainerFromItem(selected) is ListBoxItem row) row.Focus();
        else list.Focus();
    }

    private void OnAltViewSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingAltView || sender is not Selector selector || !ReferenceEquals(selector, AltList) || _viewColumn >= _nav.Columns.Count) return;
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
        var pane = _tab.Active;   // počas načítania môže používateľ prejsť do druhého panela
        var index = pane.ViewColumn;
        await RunAsync(() => pane.Nav.SelectAsync(index, item));
        if (index + 1 < pane.Nav.Columns.Count)
        {
            pane.ViewColumn = index + 1;
            if (pane.Nav.FilterPath is not null) pane.Nav.SetFilter(null);   // filter patril priečinku, z ktorého sa odišlo
            UpdateAltView(pane);
            UpdatePaneChrome();
            UpdateTabStrip();
            if (ReferenceEquals(pane, _tab.Active)) FocusAltView();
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

    private static async Task UpdateGalleryAsync(PaneViews views, FileSystemItem? item)
    {
        if (item is not null && Equals(item, views.GalleryItem)) return;   // rovnaký súbor: náhľad neblikne
        views.GalleryItem = item;
        views.GalleryCts?.Cancel();
        views.GalleryCts = new CancellationTokenSource();
        var token = views.GalleryCts.Token;

        views.GalleryImage.Source = null;
        views.GalleryText.Visibility = Visibility.Collapsed;
        views.GalleryFolder.Visibility = item is { IsDirectory: true } ? Visibility.Visible : Visibility.Collapsed;
        views.GalleryFolder.Item = item;
        if (item is null || item.IsDirectory) return;

        var result = await PreviewLoader.LoadAsync(item, maxPixels: 1600, maxTextChars: 8000, token);
        if (token.IsCancellationRequested) return;
        if (result?.Image is { } image) views.GalleryImage.Source = image;
        else if (result?.Text is { } text)
        {
            views.GalleryText.Text = text;
            views.GalleryText.Visibility = Visibility.Visible;
        }
    }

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

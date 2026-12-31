using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Core.Operations;
using Finder.Core.Remote;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Dva panely vedľa seba (Ctrl+Shift+S, pravý klik na prázdne miesto alebo na kartu). Každý panel má vlastný
/// ColumnNavigator (stĺpce, výber, história) a hlavičku s cestou. Pracuje sa vždy v aktívnom paneli (modrý pásik hore):
/// ľavý panel, Späť, cestná lišta aj skratky platia preň. Kliknutie alebo Tab prepne panel.
/// Pod aktívnym panelom sú tlačidlá Kopírovať / Presunúť do druhého. Náhľad je pri dvoch paneloch skrytý.
/// </summary>
public partial class MainWindow
{
    /// <summary>Stav jedného panela karty.</summary>
    private sealed class PaneState
    {
        public required ColumnNavigator Nav { get; init; }
        public int ActiveIndex { get; set; } = int.MaxValue;
        public List<double> ColumnWidths { get; } = new();
    }

    /// <summary>Prvky okna, v ktorých sa panel zobrazuje (ľavý, pravý); prepnutie karty ich použije znova.</summary>
    private sealed class PaneView
    {
        public required ScrollViewer Scroll { get; init; }
        public required ItemsControl Host { get; init; }
        public ObservableCollection<ColumnVM> Vms { get; } = new();

        public Border Header { get; } = new() { Height = 32, BorderThickness = new Thickness(0, 0, 0, 1), Visibility = Visibility.Collapsed };
        public Border Stripe { get; } = new() { Height = 3, VerticalAlignment = VerticalAlignment.Top };
        public ScrollViewer CrumbScroll { get; } = new()
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(10, 3, 6, 0),
            Focusable = false,
        };
        public StackPanel Crumbs { get; } = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        public Border Bar { get; } = new() { Height = 44, BorderThickness = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed };
        public TextBlock BarText { get; } = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
        public StackPanel BarButtons { get; } = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        public Button Copy { get; } = new() { Focusable = false, Height = 28, Margin = new Thickness(8, 0, 0, 0) };
        public Button Move { get; } = new() { Focusable = false, Height = 28, Margin = new Thickness(8, 0, 0, 0) };

        /// <summary>Riadok filtra pod hlavičkou panela (MainWindow.Filter.cs).</summary>
        public FilterBar Filter { get; } = new();

        /// <summary>Cesta, pre ktorú je hlavička postavená (tlačidlá sa pri kliknutí nesmú prestavať pod myšou).</summary>
        public string? CrumbsFor { get; set; }
    }

    private PaneView _leftPane = null!;
    private PaneView _rightPane = null!;

    /// <summary>Prepnutie panela kliknutím: obsah sa neposunie, aby klik trafil riadok pod myšou.</summary>
    private bool _keepPaneScroll;

    private PaneView ActivePane => _tab is { Right: not null, RightActive: true } ? _rightPane : _leftPane;

    private PaneView ViewOf(PaneState pane) => ReferenceEquals(pane, _tab.Right) ? _rightPane : _leftPane;

    private ColumnNavigator NavOf(ColumnVM vm) =>
        _tab.Right is { } right && _rightPane.Vms.Contains(vm) ? right.Nav : _tab.Left.Nav;

    private void InitPanes()
    {
        _leftPane = CreatePaneView(ColumnsScroll, ColumnsHost, PanesGrid);
        _rightPane = CreatePaneView(ColumnsScroll2, ColumnsHost2, RightPaneGrid);
    }

    private PaneView CreatePaneView(ScrollViewer scroll, ItemsControl host, Grid grid)
    {
        var view = new PaneView { Scroll = scroll, Host = host };
        host.ItemsSource = view.Vms;
        scroll.SizeChanged += (_, e) => { if (e.WidthChanged) FillColumns(view); };

        view.Header.SetResourceReference(Border.BackgroundProperty, "FinderToolbarBrush");
        view.Header.SetResourceReference(Border.BorderBrushProperty, "FinderBorderBrush");
        view.CrumbScroll.Content = view.Crumbs;
        var header = new Grid();
        header.Children.Add(view.CrumbScroll);
        header.Children.Add(view.Stripe);
        view.Header.Child = header;
        InitFilterBar(view.Filter);
        var top = new StackPanel();
        top.Children.Add(view.Header);
        top.Children.Add(view.Filter.Root);
        grid.Children.Add(top);

        view.Bar.SetResourceReference(Border.BackgroundProperty, "FinderToolbarBrush");
        view.Bar.SetResourceReference(Border.BorderBrushProperty, "FinderBorderBrush");
        view.BarText.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        view.Copy.Style = (Style)FindResource("AccentButton");
        view.Move.Style = (Style)FindResource("OutlineButton");
        view.Copy.Click += (_, _) => _ = TransferToOtherPaneAsync(move: false);
        view.Move.Click += (_, _) => _ = TransferToOtherPaneAsync(move: true);
        view.BarButtons.Children.Add(view.Copy);
        view.BarButtons.Children.Add(view.Move);
        var bar = new DockPanel { Margin = new Thickness(12, 0, 8, 0) };
        DockPanel.SetDock(view.BarButtons, Dock.Right);
        bar.Children.Add(view.BarButtons);
        bar.Children.Add(view.BarText);
        view.Bar.Child = bar;
        Grid.SetRow(view.Bar, 2);
        grid.Children.Add(view.Bar);

        // Klik kamkoľvek do panela (riadok, prázdne miesto, hlavička) ho najprv urobí aktívnym; klik potom pokračuje normálne.
        foreach (var element in new UIElement[] { scroll, view.Header, view.Filter.Root, view.Bar })
        {
            element.PreviewMouseDown += (_, _) => ActivateView(view);
            element.PreviewGotKeyboardFocus += (_, _) => ActivateView(view);
        }
        return view;
    }

    private void ActivateView(PaneView view)
    {
        if (_tab.Other is not { } other || !ReferenceEquals(ViewOf(other), view)) return;
        _keepPaneScroll = true;
        try
        {
            SwitchPane(other, focus: false);
        }
        finally
        {
            _keepPaneScroll = false;
        }
        // Klik na prázdne miesto alebo hlavičku fokus nepresunie: klávesnica musí ísť do nového panela.
        Dispatcher.BeginInvoke(() =>
        {
            if (ReferenceEquals(ActivePane, view) && !view.Host.IsKeyboardFocusWithin && !_searchActive && Keyboard.FocusedElement is not TextBox)
                FocusColumn(_activeIndex);
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Aktívny bude iný panel tej istej karty.</summary>
    private void SwitchPane(PaneState target, bool focus)
    {
        if (ReferenceEquals(target, _tab.Active)) return;
        SaveTabState();
        foreach (var vm in _vms) vm.IsActive = false;
        _tab.RightActive = ReferenceEquals(target, _tab.Right);
        _nav = _tab.Nav;
        _activeIndex = _tab.Active.ActiveIndex;
        _focusActiveAfterChange = focus;
        OnNavigatorChanged();
    }

    // ---------------------------------------------------------------- zapnutie a vypnutie

    private MenuItem DualPaneItem() =>
        Item(_tab.Right is null ? T("Dva panely") : T("Jeden panel"), "Ctrl+Shift+S", ToggleDualPane);

    private void ToggleDualPane()
    {
        if (_searchActive) EndSearch(restoreFocus: false);
        if (_tab.Right is not null)
        {
            CloseSecondPane();
            return;
        }
        if (_nav.CurrentPath is not { } path) return;
        // Druhý panel otvorí miesto, kde bol naposledy, inak rovnaký priečinok (ako nová karta).
        var (second, root) = _tab.LastSecond ?? (path, _nav.RootPath);
        OpenSecondPane(second, root, fallback: (path, _nav.RootPath));
    }

    private void OpenSecondPane(string path, string? root, (string Path, string? Root)? fallback = null) =>
        _ = RunAsync(() => OpenSecondPaneAsync(path, root, fallback));

    private async Task OpenSecondPaneAsync(string path, string? root, (string Path, string? Root)? fallback = null)
    {
        SaveTabState();
        _tab.SingleView = _view;
        var pane = CreatePane();
        _tab.Right = pane;
        _tab.RightActive = false;
        _rightPane.Vms.Clear();
        if (ViewColumnsButton.IsChecked == true) SetView(ViewMode.Columns);
        else ViewColumnsButton.IsChecked = true;
        OnNavigatorChanged();
        try
        {
            await pane.Nav.OpenAsync(path, root);
        }
        catch (Exception ex) when (fallback is not null && ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Naposledy otvorené miesto už neexistuje (odpojený disk).
            await pane.Nav.OpenAsync(fallback!.Value.Path, fallback.Value.Root);
        }
    }

    /// <summary>Ostane panel, v ktorom sa práve pracuje; druhý sa zapamätá, takže ho rovnaká skratka vráti.</summary>
    private void CloseSecondPane()
    {
        if (_tab.Other is not { } other) return;
        SaveTabState();
        if (other.Nav.CurrentPath is { } path) _tab.LastSecond = (path, other.Nav.RootPath);
        var keep = _tab.Active;
        _tab.Left = keep;
        _tab.Right = null;
        _tab.RightActive = false;
        _tab.View = _tab.SingleView;
        ActivateTab(_tab);
    }

    /// <summary>Šírky, hlavičky a viditeľnosť panelov podľa aktívnej karty (a hľadania, ktoré zaberie celú plochu).</summary>
    private void UpdateDualLayout()
    {
        if (_leftPane is null || _tab is null) return;
        var dual = _tab.Right is not null;
        var show = dual && !_searchActive;
        var shown = show ? Visibility.Visible : Visibility.Collapsed;

        if (show != (RightPane.Visibility == Visibility.Visible))
        {
            LeftPaneColumn.Width = new GridLength(1, GridUnitType.Star);
            RightPaneColumn.Width = show ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            LeftPaneColumn.MinWidth = RightPaneColumn.MinWidth = show ? 160 : 0;
        }
        RightPane.Visibility = PanesSplitter.Visibility = shown;
        foreach (var view in new[] { _leftPane, _rightPane }) view.Header.Visibility = view.Bar.Visibility = shown;

        foreach (var pane in _tab.Panes) UpdateFilterBar(pane);
        if (!dual) _rightPane.Filter.Root.Visibility = Visibility.Collapsed;

        // Náhľad ustúpi druhému panelu; vráti sa so svojou šírkou.
        if (dual == (PreviewPane.Visibility == Visibility.Visible))
        {
            if (dual)
            {
                _previewWidth = PreviewColumn.Width;
                PreviewColumn.MinWidth = 0;
                PreviewColumn.Width = new GridLength(0);
            }
            else
            {
                PreviewColumn.Width = _previewWidth;
                PreviewColumn.MinWidth = 200;
            }
            PreviewPane.Visibility = PreviewSplitter.Visibility = dual ? Visibility.Collapsed : Visibility.Visible;
        }

        // Cestu ukazuje hlavička každého panela; dva panely majú vždy stĺpce.
        UpdateDualButton();
        AddressToggle.IsEnabled = !dual;
        AddressHost.Visibility = !dual && AddressToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        FolderNameText.Visibility = !dual && AddressToggle.IsChecked != true ? Visibility.Visible : Visibility.Collapsed;
        ViewIconsButton.IsEnabled = ViewListButton.IsEnabled = ViewGalleryButton.IsEnabled = !dual;
        foreach (var button in new[] { ViewIconsButton, ViewListButton, ViewGalleryButton }) button.Opacity = dual ? 0.4 : 1;
    }

    private GridLength _previewWidth = new(280);

    // ---------------------------------------------------------------- obsah panelov

    /// <summary>Zmenil sa panel, v ktorom sa nepracuje (otvorenie, obnovenie): stĺpce so sivým výberom.</summary>
    private void OnOtherPaneChanged()
    {
        if (_tab.Other is not { } other) return;
        var view = ViewOf(other);
        var count = view.Vms.Count;
        SyncColumns(other);
        foreach (var vm in view.Vms) vm.IsActive = false;
        UpdatePaneChrome();
        UpdateFilterBar(other);
        WatchColumns();
        UpdateTabStrip();
        if (view.Vms.Count != count) Dispatcher.BeginInvoke(() => view.Scroll.ScrollToRightEnd(), DispatcherPriority.Loaded);
    }

    /// <summary>Obnoví oba panely (po operácii so súbormi sa môže zmeniť zdroj aj cieľ).</summary>
    private Task RefreshPanesAsync()
    {
        if (_tab.Other is { } other) _ = RunAsync(() => other.Nav.RefreshAsync());
        return _nav.RefreshAsync();
    }

    /// <summary>Hlavičky s cestou, modrý pásik aktívneho panela a lišta s tlačidlami.</summary>
    private void UpdatePaneChrome()
    {
        if (_tab.Other is not { } other) return;
        foreach (var pane in _tab.Panes)
        {
            var view = ViewOf(pane);
            var active = ReferenceEquals(pane, _tab.Active);
            if (active) view.Stripe.SetResourceReference(Border.BackgroundProperty, "FinderAccentBrush");
            else view.Stripe.Background = Brushes.Transparent;
            BuildPaneCrumbs(view, pane);
            view.Crumbs.Opacity = active ? 1 : 0.65;
            view.BarButtons.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        }

        var items = SelectedItems;
        var target = other.Nav.CurrentPath;
        var paths = items.Select(i => i.FullPath).ToList();
        var allowed = target is not null && ReadOnlyPlace(target, isFolder: true) is null
                      && !paths.Any(VirtualFolderProvider.IsInRecycleBin) && !items.Any(i => i.IsDevice);
        var right = PaneTransfer.TargetIsOnRight(_tab.RightActive, Loc.IsRightToLeft);
        var bar = ActivePane;
        bar.BarText.Text = items.Count switch
        {
            0 => ItemCount(_nav.Columns.Count == 0 ? 0 : _nav.Columns[^1].Items.Count),
            1 => items[0].Name,
            _ => ItemCount(items.Count),
        };
        bar.Copy.Content = right ? T("Kopírovať vpravo") : T("Kopírovať vľavo");
        bar.Move.Content = right ? T("Presunúť vpravo") : T("Presunúť vľavo");
        bar.Copy.ToolTip = bar.Move.ToolTip = target is null ? null : F("Do priečinka „{0}“", PaneName(other.Nav));
        Enable(bar.Copy, allowed && PaneTransfer.CanCopy(paths, target));
        Enable(bar.Move, allowed && PaneTransfer.CanMove(paths, target));

        ViewOf(other).BarText.Text = ItemCount(other.Nav.Columns.Count == 0 ? 0 : other.Nav.Columns[^1].Items.Count);

        static void Enable(Button button, bool on)
        {
            button.IsEnabled = on;
            button.Opacity = on ? 1 : 0.4;
        }
    }

    private static string PaneName(ColumnNavigator nav) =>
        nav.CurrentPath is { } path ? DisplayName(PathSegments.Split(path)[^1]) : T("Nová karta");

    /// <summary>Hlavička panela: disk › … › nadradený › priečinok. Klik na časť cesty ju v tomto paneli otvorí.</summary>
    private void BuildPaneCrumbs(PaneView view, PaneState pane)
    {
        var path = pane.Nav.CurrentPath;
        var key = path + "|" + pane.Nav.RootPath;
        if (view.CrumbsFor == key) return;
        view.CrumbsFor = key;
        view.Crumbs.Children.Clear();
        view.Header.ToolTip = path is null || VirtualPlaces.IsVirtual(path) ? null : RemotePath.Display(path);
        if (path is null) return;

        var icon = MakeIcon("FolderGeometry", stroke: false);
        icon.Margin = new Thickness(0, 0, 4, 0);
        view.Crumbs.Children.Add(icon);
        var root = pane.Nav.RootPath;
        var segments = PathSegments.Split(path);
        for (var i = 0; i < segments.Count; i++)
        {
            if (i > 0) view.Crumbs.Children.Add(Chevron(8));
            if (segments.Count > 4 && i == 1)
            {
                view.Crumbs.Children.Add(new TextBlock { Text = "…", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 5, 0) });
                i = segments.Count - 3;   // ďalej už len posledné dva priečinky
                continue;
            }
            var segment = segments[i];
            var last = i == segments.Count - 1;
            var target = root is not null && IsSameOrInside(segment.FullPath, root) ? root : segment.FullPath;
            var button = new Button
            {
                Style = (Style)FindResource("CrumbButton"),
                Content = new TextBlock { Text = DisplayName(segment), FontWeight = last ? FontWeights.SemiBold : FontWeights.Normal },
            };
            button.Click += (_, _) => Navigate(() => pane.Nav.OpenAsync(segment.FullPath, target));
            view.Crumbs.Children.Add(button);
        }
        Dispatcher.BeginInvoke(() => view.CrumbScroll.ScrollToRightEnd(), DispatcherPriority.Loaded);
    }

    // ---------------------------------------------------------------- kopírovanie medzi panelmi

    /// <summary>Vybrané položky aktívneho panela skopíruje alebo presunie do priečinka druhého panela (dá sa vrátiť cez Ctrl+Z).</summary>
    internal async Task TransferToOtherPaneAsync(bool move)
    {
        if (_tab.Other?.Nav.CurrentPath is not { } target) return;
        var paths = SelectedItems.Select(i => i.FullPath).ToList();
        if (!(move ? PaneTransfer.CanMove(paths, target) : PaneTransfer.CanCopy(paths, target))) return;
        if (InArchive(target, isFolder: true)) return;
        if (move && paths.Any(p => InArchive(p, isFolder: false))) return;
        if (move) await MoveIntoAsync(paths, target);
        else await CopyIntoAsync(paths, target);
        FocusColumn(_activeIndex);   // stĺpce sa po operácii načítali znova: šípky majú fungovať ďalej
    }

    // ---------------------------------------------------------------- screenshoty a test v CI

    private async Task OpenDualForOptionsAsync(string folder, string? select)
    {
        var path = VirtualPlaces.IsVirtual(folder) ? folder : RemotePath.IsRemote(folder) ? RemotePath.Normalize(folder) : Path.GetFullPath(folder, Path.GetFullPath(App.Options.StartPath ?? "."));
        await RunAsync(() => OpenSecondPaneAsync(path, null));
        if (select is null || _tab.Right is not { } right) return;
        SwitchPane(right, focus: true);
        await RunAsync(() => RevealAsync(select));
        SwitchPane(_tab.Left, focus: true);
    }

    private string DescribePanes() => _tab.Right is null
        ? " panes=1"
        : $" panes=2 active={(_tab.RightActive ? "right" : "left")} left={_tab.Left.Nav.CurrentPath} right={_tab.Right.Nav.CurrentPath}"
          + $" focus-in-active={ActivePane.Host.IsKeyboardFocusWithin}";

    /// <summary>Stred riadka s týmto názvom na obrazovke (najprv v paneli, v ktorom sa nepracuje).</summary>
    internal Point? RowCenterForKeyTest(string name)
    {
        var panes = _tab.Other is { } other ? new[] { other, _tab.Active } : new[] { _tab.Active };
        foreach (var vm in panes.SelectMany(p => ViewOf(p).Vms))
        {
            if (vm.Items.FirstOrDefault(i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } item) continue;
            if (vm.List?.ItemContainerGenerator.ContainerFromItem(item) is not ListBoxItem row) continue;
            return row.PointToScreen(new Point(Math.Min(60, row.ActualWidth / 2), row.ActualHeight / 2));
        }
        return null;
    }
}

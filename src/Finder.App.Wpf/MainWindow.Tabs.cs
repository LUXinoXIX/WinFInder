using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using Finder.Core.Navigation;
using Finder.Core.Tabs;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Karty ako vo Finderi: Ctrl+T nová karta (s rovnakým priečinkom), Ctrl+W zavrie kartu, Ctrl+Shift+T ju znovu otvorí, Ctrl+Tab / Ctrl+Shift+Tab
/// prepína, stredné tlačidlo myši na karte ju zavrie, na priečinku ho otvorí na novej karte.
/// Každá karta má vlastný ColumnNavigator (stĺpce, výber, história) a vlastné zobrazenie.
/// </summary>
public partial class MainWindow
{
    private sealed class TabState
    {
        public required PaneState Left { get; set; }

        /// <summary>Druhý panel (Ctrl+Shift+S), null = jeden panel. Pozri MainWindow.DualPane.cs.</summary>
        public PaneState? Right { get; set; }
        public bool RightActive { get; set; }

        public PaneState Active => RightActive && Right is { } right ? right : Left;
        public PaneState? Other => Right is null ? null : RightActive ? Left : Right;
        public IEnumerable<PaneState> Panes => Right is { } right ? new[] { Left, right } : new[] { Left };

        /// <summary>Navigátor aktívneho panela.</summary>
        public ColumnNavigator Nav => Active.Nav;
        public List<double> ColumnWidths => Active.ColumnWidths;
        public ViewMode View { get; set; } = ViewMode.Columns;

        /// <summary>Zobrazenie pred zapnutím dvoch panelov (vráti sa po ich vypnutí).</summary>
        public ViewMode SingleView { get; set; } = ViewMode.Columns;

        /// <summary>Miesto naposledy zavretého druhého panela (otvorí sa znova).</summary>
        public (string Path, string? Root)? LastSecond { get; set; }
    }

    private readonly TabList<TabState> _tabs = new();
    private bool _tabStripHooked;
    private TabState _tab = null!;

    private TabState CreateTab() => new() { Left = CreatePane() };

    private PaneState CreatePane()
    {
        var nav = new ColumnNavigator(CreateProvider(new Finder.Core.Archives.ZipFolderProvider(new VirtualFolderProvider(new FileSystemProvider()))), new ItemComparer(_sortField, _sortDescending))
        {
            IncludeHidden = HiddenToggle?.IsChecked == true,
            ComparerFor = ComparerFor,
        };
        var pane = new PaneState { Nav = nav };
        nav.Changed += (_, _) =>
        {
            if (ReferenceEquals(_tab.Active, pane)) OnNavigatorChanged();
            else if (ReferenceEquals(_tab.Other, pane)) OnOtherPaneChanged();
            else UpdateTabStrip();
        };
        return pane;
    }

    /// <summary>Prvá karta (z konštruktora, pred načítaním).</summary>
    private void InitTabs()
    {
        _tab = _tabs.Add(CreateTab());
        _nav = _tab.Nav;
    }

    private void OnNewTabClick(object sender, RoutedEventArgs e) => NewTab(_nav.CurrentPath, _nav.RootPath);

    /// <summary>Nová karta za aktívnou. Bez cesty otvorí rovnaké miesto ako aktívna karta (Finder: nová karta = rovnaký priečinok).</summary>
    private void NewTab(string? path, string? root = null, int? index = null)
    {
        SaveTabState();
        var tab = index is { } place ? _tabs.Insert(place, CreateTab()) : _tabs.Add(CreateTab());
        ActivateTab(tab);
        var target = path ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Navigate(() => tab.Nav.OpenAsync(target, root));
    }

    /// <summary>Naposledy zavreté karty a okná, spoločné pre všetky okná (Ctrl+Shift+T).</summary>
    private static readonly ClosedTabs _closedTabs = new();

    /// <summary>Karty okna prešli do iného okna (zlúčenie): okno sa nezapisuje ako zavreté.</summary>
    private bool _tabsMovedAway;

    /// <summary>Ctrl+Shift+T: znovu otvorí naposledy zavretú kartu (na jej mieste) alebo okno. Zmazané priečinky preskočí.</summary>
    private async Task ReopenClosedTabAsync()
    {
        while (_closedTabs.Take() is { } closed)
        {
            if (await ExistingSessionAsync(new() { closed.Session }, servers: true) is not [var window, ..]) continue;
            if (closed.Index is { } index)
            {
                NewTab(window.Tabs[0].Path, window.Tabs[0].Root, index);
                ApplyViewName(window.Tabs[0].View);
                RestoreSecondPane(window.Tabs[0]);
            }
            else
            {
                OpenRestoredWindow(window, this);
            }
            return;
        }
    }

    private void CloseTab(int index, bool remember = true)
    {
        if (_tabs.Count == 1)
        {
            SystemCommands.CloseWindow(this);
            return;
        }
        var closingActive = index == _tabs.ActiveIndex;
        if (closingActive) SaveTabState();
        if (remember && index >= 0 && index < _tabs.Count && SessionOf(_tabs.Tabs[index]) is { } session)
            _closedTabs.AddTab(session, index);
        _tabs.Close(index);
        if (closingActive) ActivateTab(_tabs.Active!);
        else UpdateTabStrip();
    }

    private void SelectTab(int index)
    {
        if (index == _tabs.ActiveIndex || index < 0 || index >= _tabs.Count) return;
        SaveTabState();
        _tabs.Activate(index);
        ActivateTab(_tabs.Active!);
    }

    private void SaveTabState()
    {
        if (_tab is null) return;
        _tab.Active.ActiveIndex = _activeIndex;
        _tab.View = _view;
    }

    /// <summary>Prepne okno na kartu: iné stĺpce, výber, zobrazenie, história.</summary>
    private void ActivateTab(TabState tab)
    {
        if (_searchActive) EndSearch(restoreFocus: false);
        _tab = tab;
        _nav = tab.Nav;
        _leftPane.Vms.Clear();
        _rightPane.Vms.Clear();
        _activeIndex = tab.Active.ActiveIndex;
        _resetViewColumn = true;
        _focusActiveAfterChange = true;
        var viewButton = tab.View switch
        {
            ViewMode.List => ViewListButton,
            ViewMode.Icons => ViewIconsButton,
            ViewMode.Gallery => ViewGalleryButton,
            _ => ViewColumnsButton,
        };
        if (viewButton.IsChecked == true) SetView(tab.View);
        else viewButton.IsChecked = true;   // OnViewChecked → SetView
        OnNavigatorChanged();
        OnOtherPaneChanged();
    }

    /// <summary>Šírka karty: ako v prehliadači sa karty zužujú, aby sa zmestili (miesto pred tlačidlami okna ostane voľné).</summary>
    private double TabWidth()
    {
        var host = (FrameworkElement?)TabArea.Parent;
        var available = (host?.ActualWidth ?? 0) - 18 /* ikona */ - 22 - 48 /* tlačidlo + */ - 72 /* voľné miesto */ - 140 /* tlačidlá okna */;
        if (available <= 0 || _tabs.Count == 0) return 240;
        return Math.Clamp(available / _tabs.Count - 2, 72, 240);
    }

    internal void UpdateTabStrip()
    {
        if (!_tabStripHooked && TabArea.Parent is FrameworkElement bar)
        {
            _tabStripHooked = true;
            bar.SizeChanged += (_, _) => UpdateTabStrip();
        }
        HookTabDrag();
        TabStrip.Children.Clear();
        for (var i = 0; i < _tabs.Count; i++) TabStrip.Children.Add(TabButton(_tabs.Tabs[i], i, i == _tabs.ActiveIndex));
    }

    private FrameworkElement TabButton(TabState tab, int index, bool active)
    {
        var path = tab.Nav.CurrentPath;
        var title = path is null ? T("Nová karta") : string.Join(" | ", tab.Panes.Select(p => PaneName(p.Nav)));

        var close = new Button
        {
            Style = (Style)FindResource("FlatButton"),
            MinWidth = 22,
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            Margin = new Thickness(8, 0, 0, 0),
            ToolTip = T("Zavrieť kartu (Ctrl+W)"),
            Content = new TextBlock { Text = "", FontFamily = new FontFamily(GlyphFont), FontSize = 9 },
            Focusable = false,
        };
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        close.Click += (_, _) => CloseTab(_tabs.IndexOf(tab));
        DockPanel.SetDock(close, Dock.Right);

        var icon = new Path
        {
            Data = (Geometry)FindResource("FolderGeometry"),
            Width = 16,
            Height = 14,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(0, 0, 9, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        icon.SetResourceReference(Shape.FillProperty, "FinderFolderBrush");
        DockPanel.SetDock(icon, Dock.Left);

        var text = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        if (active) text.FontWeight = FontWeights.SemiBold;

        var panel = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(close);
        panel.Children.Add(icon);
        panel.Children.Add(text);

        panel.Margin = new Thickness(12, 0, 6, 0);
        var content = new Grid();
        content.Children.Add(panel);
        if (active && App.Settings.EffectiveTabStyle is "accent" or "both")
        {
            // Modrý pásik hore na aktívnej karte (voliteľné, pravý klik na pruh kariet).
            var stripe = new Border
            {
                Height = 3,
                CornerRadius = new CornerRadius(1.5),
                Margin = App.Settings.EffectiveTabStripeBottom ? new Thickness(10, 0, 10, 2) : new Thickness(10, 0, 10, 0),
                VerticalAlignment = App.Settings.EffectiveTabStripeBottom ? VerticalAlignment.Bottom : VerticalAlignment.Top,
            };
            stripe.SetResourceReference(Border.BackgroundProperty, "FinderAccentBrush");
            content.Children.Add(stripe);
        }

        var border = new Border
        {
            Height = 34,
            Width = TabWidth(),
            CornerRadius = new CornerRadius(8, 8, 0, 0),
            Margin = new Thickness(0, 0, 2, 0),
            Child = content,
            ToolTip = path,
            Background = Brushes.Transparent,
        };
        if (active) border.SetResourceReference(Border.BackgroundProperty, "FinderToolbarBrush");
        else
        {
            border.MouseEnter += (_, _) => border.SetResourceReference(Border.BackgroundProperty, "FinderHoverBrush");
            border.MouseLeave += (_, _) => border.Background = Brushes.Transparent;
        }
        WindowChrome.SetIsHitTestVisibleInChrome(border, true);
        border.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source && IsInside(source, close)) return;
            SelectTab(_tabs.IndexOf(tab));
            // Ťahanie karty: mimo okna ju vytrhne do nového okna (ako v prehliadači). Zachytáva pás kariet,
            // lebo tlačidlá kariet sa pri prepnutí prestavajú.
            _tabDrag = tab;
            _tabDragStart = e.GetPosition(this);
            TabStrip.CaptureMouse();
            e.Handled = true;
        };
        border.ContextMenu = new ContextMenu();
        border.ContextMenuOpening += (_, _) => border.ContextMenu = TabMenu(tab);
        border.MouseUp += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Middle) return;
            CloseTab(_tabs.IndexOf(tab));
            e.Handled = true;
        };
        return border;
    }

    private TabState? _tabDrag;
    private Point _tabDragStart;
    private bool _tabDragHooked;

    /// <summary>Raz: sledovanie ťahania karty na páse kariet.</summary>
    private void HookTabDrag()
    {
        if (_tabDragHooked) return;
        _tabDragHooked = true;
        TabStrip.MouseMove += OnTabStripMouseMove;
        TabStrip.MouseLeftButtonUp += (_, _) => EndTabDrag();
        TabStrip.LostMouseCapture += (_, _) => _tabDrag = null;
    }

    private void EndTabDrag()
    {
        _tabDrag = null;
        if (TabStrip.IsMouseCaptured) TabStrip.ReleaseMouseCapture();
    }

    private void OnTabStripMouseMove(object sender, MouseEventArgs e)
    {
        if (_tabDrag is not { } tab || e.LeftButton != MouseButtonState.Pressed) return;
        var position = e.GetPosition(this);
        var delta = position - _tabDragStart;
        if (_tabs.Count == 1)
        {
            // Jediná karta: ťahanie posúva okno (ako v Chrome).
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            EndTabDrag();
            if (WindowState == WindowState.Normal) DragMove();
            return;
        }
        const double margin = 40;
        var outside = position.Y < -margin || position.Y > TabArea.ActualHeight + 2 * margin
                      || position.X < -margin || position.X > ActualWidth + margin;
        if (!outside) return;
        EndTabDrag();
        TearOffTab(tab);
    }

    /// <summary>Karta do nového okna pod kurzorom; okno ide s myšou, kým sa tlačidlo nepustí.</summary>
    private void TearOffTab(TabState tab)
    {
        var index = _tabs.IndexOf(tab);
        if (index < 0 || _tabs.Count < 2) return;
        var session = SessionOf(tab);
        var request = new Finder.Core.Integration.LaunchRequest(session?.Path, null, session?.Root);
        CloseTab(index, remember: false);
        var cursor = PointToScreen(Mouse.GetPosition(this));
        var dpi = VisualTreeHelper.GetDpi(this);
        var window = new MainWindow(request)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Width = WindowState == WindowState.Normal ? ActualWidth : RestoreBounds.Width,
            Height = WindowState == WindowState.Normal ? ActualHeight : RestoreBounds.Height,
            Left = cursor.X / dpi.DpiScaleX - 120,
            Top = cursor.Y / dpi.DpiScaleY - 18,
            _restoreWindow = session is null ? null : new WindowSession([session]),
        };
        window.Show();
        window.Activate();
        if (Mouse.LeftButton == MouseButtonState.Pressed)
        {
            try
            {
                window.DragMove();
            }
            catch (InvalidOperationException)
            {
                // tlačidlo sa medzitým pustilo
            }
            // Pustená nad pásom kariet iného okna: karta sa pridá tam (ako v prehliadači a vo Finderi).
            window.DockIntoWindowUnderCursor();
        }
    }

    /// <summary>Okno s jednou kartou pustené nad pásom kariet iného okna: karta prejde tam a toto okno sa zavrie.</summary>
    private void DockIntoWindowUnderCursor()
    {
        if (_tabs.Count != 1) return;
        var cursor = PointToScreen(Mouse.GetPosition(this));
        foreach (var other in Application.Current.Windows.OfType<MainWindow>())
        {
            if (ReferenceEquals(other, this) || !other.IsVisible || other.WindowState == WindowState.Minimized) continue;
            var local = other.TabArea.PointFromScreen(cursor);
            if (local.X < 0 || local.Y < -8 || local.X > other.ActualWidth || local.Y > other.TabArea.ActualHeight + 8) continue;
            if (SessionOf(_tab) is { } session) other.OpenTabSession(session);
            other.Activate();
            _tabsMovedAway = true;
            Close();
            return;
        }
    }

    /// <summary>Zlúčiť všetky okná: karty ostatných okien prejdú do tohto (v poradí), ostatné okná sa zavrú.</summary>
    private void MergeAllWindows()
    {
        var others = Application.Current.Windows.OfType<MainWindow>().Where(w => !ReferenceEquals(w, this)).ToList();
        if (others.Count == 0) return;
        var keep = _tabs.ActiveIndex;
        foreach (var other in others)
        {
            other.SaveTabState();
            foreach (var tab in other._tabs.Tabs.ToList())
                if (SessionOf(tab) is { } session) OpenTabSession(session);
            other._tabsMovedAway = true;
            other.Close();
        }
        SelectTab(keep);
        Activate();
    }

    /// <summary>Pravý klik na kartu: ako v menu Okno vo Finderi.</summary>
    private ContextMenu TabMenu(TabState tab)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item(T("Nová karta"), "Ctrl+T", () => NewTab(tab.Nav.CurrentPath, tab.Nav.RootPath), "\uE8A7"));
        var move = Item(T("Presunúť kartu do nového okna"), null, () => TearOffTabToNewWindow(tab), "\uE737");
        move.IsEnabled = _tabs.Count > 1;
        menu.Items.Add(move);
        var merge = Item(T("Zlúčiť všetky okná"), null, MergeAllWindows, "\uE8A9");
        merge.IsEnabled = Application.Current.Windows.OfType<MainWindow>().Count() > 1;
        menu.Items.Add(merge);
        if (ReferenceEquals(tab, _tab)) menu.Items.Add(DualPaneItem());
        menu.Items.Add(ReopenTabItem());
        menu.Items.Add(new Separator());
        var closeOthers = Item(T("Zavrieť ostatné karty"), null, () =>
        {
            for (var i = _tabs.Count - 1; i >= 0; i--)
                if (!ReferenceEquals(_tabs.Tabs[i], tab)) CloseTab(i);
        });
        closeOthers.IsEnabled = _tabs.Count > 1;
        menu.Items.Add(closeOthers);
        menu.Items.Add(Item(T("Zavrieť kartu"), "Ctrl+W", () => CloseTab(_tabs.IndexOf(tab)), "\uE711"));
        return menu;
    }

    private MenuItem ReopenTabItem()
    {
        var item = Item(T("Znovu otvoriť zavretú kartu"), "Ctrl+Shift+T", () => _ = ReopenClosedTabAsync(), "\uE7A7");
        item.IsEnabled = _closedTabs.Count > 0;
        return item;
    }

    private void TearOffTabToNewWindow(TabState tab)
    {
        var index = _tabs.IndexOf(tab);
        if (index < 0 || _tabs.Count < 2) return;
        var session = SessionOf(tab);
        CloseTab(index, remember: false);
        new MainWindow(new Finder.Core.Integration.LaunchRequest(session?.Path, null, session?.Root))
        {
            _restoreWindow = session is null ? null : new WindowSession([session]),
        }.ShowCascaded(this);
    }

    private static bool IsInside(DependencyObject element, DependencyObject ancestor)
    {
        for (var current = element; current is not null; current = VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current))
            if (ReferenceEquals(current, ancestor)) return true;
        return false;
    }

    /// <summary>Skratky kariet. Vracia true, ak sa kláves spracoval.</summary>
    private bool HandleTabShortcut(Key key, bool ctrl, bool shift)
    {
        if (!ctrl) return false;
        switch (key)
        {
            case Key.T when shift:
                _ = ReopenClosedTabAsync();
                return true;
            case Key.T:
                NewTab(_nav.CurrentPath, _nav.RootPath);
                return true;
            case Key.W:
                CloseTab(_tabs.ActiveIndex);
                return true;
            case Key.Tab:
                SaveTabState();
                _tabs.ActivateNext(shift ? -1 : 1);
                ActivateTab(_tabs.Active!);
                return true;
            case >= Key.D1 and <= Key.D9 when !shift:
                SelectTab(key == Key.D9 ? _tabs.Count - 1 : key - Key.D1);
                return true;
        }
        return false;
    }

    /// <summary>Stredné tlačidlo myši na priečinku: otvoriť na novej karte (ako v Prieskumníkovi).</summary>
    private void OnListMiddleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || sender is not ItemsControl list || e.OriginalSource is not DependencyObject source) return;
        if (ItemsControl.ContainerFromElement(list, source) is FrameworkElement { DataContext: Finder.Core.Models.FileSystemItem { IsDirectory: true } folder })
        {
            e.Handled = true;
            NewTab(folder.FullPath);
        }
    }
}

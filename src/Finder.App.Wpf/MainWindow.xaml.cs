using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Shell;
using Path = System.IO.Path;
using Path_ = System.Windows.Shapes.Path;
using PathSegment = Finder.Core.Navigation.PathSegment;

namespace FinderApp;

public partial class MainWindow : Window
{
    private const string AppTitle = "Finder pre Windows";
    private const string GlyphFont = "Segoe Fluent Icons, Segoe MDL2 Assets";
    /// <summary>Kultúra jazyka aplikácie (čísla, dátumy, veľké/malé písmená).</summary>
    private static CultureInfo Sk => Loc.Culture;

    /// <summary>Navigátor aktívnej karty (každá karta má vlastný, pozri MainWindow.Tabs.cs).</summary>
    private ColumnNavigator _nav = null!;

    /// <summary>Stĺpce aktívneho panela (pri dvoch paneloch ľavého alebo pravého, pozri MainWindow.DualPane.cs).</summary>
    private ObservableCollection<ColumnVM> _vms => ActivePane.Vms;

    /// <summary>Výber nastavuje kód (z modelu), nie používateľ: SelectionChanged sa ignoruje.</summary>
    private bool _syncingSelection;

    /// <summary>Index aktívneho stĺpca (akcentový výber, klávesnica).</summary>
    private int _activeIndex;

    /// <summary>Po najbližšej zmene presunúť klávesnicový fokus do aktívneho stĺpca.</summary>
    private bool _focusActiveAfterChange;

    private string _driveSignature = "";

    /// <summary>Ďalšie okno (Ctrl+N, Win+E, priečinok z plochy): čo otvoriť. Null = prvé okno (riadia ho prepínače z príkazového riadka).</summary>
    private readonly Finder.Core.Integration.LaunchRequest? _windowRequest;

    /// <summary>Ďalšie okno v tom istom procese (ako Cmd+N vo Finderi / Ctrl+N v Prieskumníkovi).</summary>
    public MainWindow(Finder.Core.Integration.LaunchRequest request) : this()
    {
        _windowRequest = request;
    }

    /// <summary>Otvorí nové okno s priečinkom; posunuté od <paramref name="from"/> ako v Prieskumníkovi.</summary>
    public static MainWindow OpenWindow(Finder.Core.Integration.LaunchRequest request, Window? from)
    {
        var window = new MainWindow(request);
        window.ShowCascaded(from);
        return window;
    }

    /// <summary>Zobrazí okno posunuté od <paramref name="from"/> (ako Ctrl+N v Prieskumníkovi) a dá ho do popredia.</summary>
    private void ShowCascaded(Window? from)
    {
        if (from is { WindowState: WindowState.Normal })
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = from.ActualWidth;
            Height = from.ActualHeight;
            var area = SystemParameters.WorkArea;
            Left = from.Left + 32 + Width > area.Right ? area.Left + 32 : from.Left + 32;
            Top = from.Top + 32 + Height > area.Bottom ? area.Top + 32 : from.Top + 32;
        }
        Show();
        Activate();
        Topmost = true;   // Activate z pozadia (iný proces) Windows niekedy len rozbliká panel úloh
        Topmost = false;
    }

    public MainWindow()
    {
        InitializeComponent();
        if (Loc.IsRightToLeft) FlowDirection = FlowDirection.RightToLeft;
        InitPanes();
        InitTabs();
        ApplyStyleLayout();
        InitMoreBar();
        InitSearch();
        InitRename();
        PreviewMouseWheel += WheelScroll.OnPreviewMouseWheel;   // o chlp pomalšie rolovanie v zoznamoch

        SourceInitialized += (_, _) =>
        {
            ApplyWindowTheme();
            // Ďalšie okno (Ctrl+N, vytrhnutá karta): v Parallels sa druhé okno s WindowChrome vykreslilo len po kúskoch
            // (rovnako ako Quick Look). Softvérové vykresľovanie to rieši; prvé okno ostáva na GPU.
            if (_windowRequest is not null && PresentationSource.FromVisual(this) is System.Windows.Interop.HwndSource source)
                source.CompositionTarget.RenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        };
        StateChanged += (_, _) => OnWindowStateChanged();
        // Disky sa pri aktivovaní okna len skontrolujú; panel sa prestavia iba keď sa zmenia
        // (prestavanie pri každom aktivovaní zahodilo prvý klik do ľavého panela).
        Activated += (_, _) =>
        {
            if (DriveSignature() != _driveSignature) BuildSidebar();
        };
        Loaded += async (_, _) => await OnLoadedAsync();
        InitActions();
        InitSidebarDrop();
        if (App.Options.SectionOrder is { } sectionOrder)
            App.Settings.SidebarOrder[GroupSections] = sectionOrder.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        if (App.Options.Favorites.Count > 0)
            App.Settings.Favorites = DefaultFavorites().Concat(App.Options.Favorites.Select(f => Path.GetFullPath(f, Path.GetFullPath(App.Options.StartPath ?? ".")))).ToList();
        InitItemDrag();
        InitDropTargets();
        PreviewKeyDown += OnWindowPreviewKeyDown;
        InitTypeSelect();
        InitSession();
        InitDialogSources();
        InitUpdates();
        InitShelf();
    }

    private async Task OnLoadedAsync()
    {
        if (_windowRequest is { } request)
        {
            // Ďalšie okno: prepínače z príkazového riadka (--search, --about, screenshot…) patria len prvému oknu.
            BuildSidebar();
            _focusActiveAfterChange = true;
            await RunAsync(() => _nav.OpenAsync(request.Folder ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), request.Root));
            if (request.Select is { } name) await RunAsync(() => RevealAsync(name));
            if (_restoreWindow is { } restoreWindow) await RestoreTabsAsync(restoreWindow);
            return;
        }

        var options = App.Options;
        if (options.ScreenshotPath is not null)
        {
            // CI beží na malej obrazovke (1024 × 768) a okno by sa zmenšilo. Obsah má preto pevný
            // rozmer dizajnu (1200 × 760); RenderTargetBitmap vykreslí celý prvok, aj keď presahuje okno.
            RootBorder.Width = 1200;
            RootBorder.Height = 760;
            RootBorder.HorizontalAlignment = HorizontalAlignment.Left;
            RootBorder.VerticalAlignment = VerticalAlignment.Top;
        }
        if (options.NoAddressBar)
        {
            AddressToggle.IsChecked = false;
            OnAddressToggleClick(AddressToggle, new RoutedEventArgs());
        }

        BuildSidebar();
        // „Nový ›" číta registre; pripraviť vopred, aby sa kontextové menu otvorilo hneď.
        _ = ShellThread.Default.RunAsync(() => ShellNew.GetItems().Count);
        var start = options.StartPath is { } open
            ? VirtualPlaces.IsVirtual(open) ? open : Finder.Core.Remote.RemotePath.IsRemote(open) ? Finder.Core.Remote.RemotePath.Normalize(open) : Path.GetFullPath(open)
            : App.Launch?.Folder ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // Obnovenie okien a kariet z minula (spustenie bez priečinka, ako Finder).
        var session = await SessionToRestoreAsync();
        string? startRoot = null;
        if (session.Count > 0) (start, startRoot) = (session[0].Tabs[0].Path, session[0].Tabs[0].Root);
        _focusActiveAfterChange = true;
        await RunAsync(() => _nav.OpenAsync(start, startRoot));
        if (options.SortByDate) ApplySort(SortField.Modified, descending: true);

        if (options.SelectPath is { } select)
            await RunAsync(() => RevealAsync(select));
        else if (options.StartPath is null && App.Launch?.Select is { } launchSelect)
            await RunAsync(() => RevealAsync(launchSelect));
        if (options.SortByDateHere) ApplySort(SortField.Modified, descending: true);

        switch (options.View)
        {
            case "list": ViewListButton.IsChecked = true; break;
            case "icons": ViewIconsButton.IsChecked = true; break;
            case "gallery": ViewGalleryButton.IsChecked = true; break;
        }

        if (session.Count > 0)
        {
            await RestoreTabsAsync(session[0]);
            RestoreOtherWindows(session);
            Activate();
        }
        if (options.Filter is { } filter) ShowFilter(filter);
        if (options.Dual is { } dual) await OpenDualForOptionsAsync(dual, options.DualSelect);

        for (var i = 1; i < options.Tabs; i++)
        {
            NewTab(_nav.CurrentPath, _nav.RootPath);
            await Task.Delay(300);
        }
        if (options.Search is { } query)
        {
            if (options.SearchContents) MatchContents.IsChecked = true;
            SearchBox.Text = query;
            _searchDelay.Stop();
            StartSearch();
        }

        if (options.About) AboutDialog.Show(RootGrid);
        if (options.Licenses) LicensesDialog.Show(RootGrid);
        if (options.Settings) ShowSettings();
        if (options.QuickLook) ToggleQuickLook();
        if (options.Usage is { } usage && ShowDiskUsage(_nav.CurrentPath) is { } usageWindow)
        {
            await usageWindow.Loading;
            if (usage == "files") usageWindow.ShowLargestFiles();
        }
        foreach (var entry in options.FolderStyles?.Split('|') ?? [])
            if (entry.Split('=', ',') is [var folderName, var folderColor, var folderSymbol] && _nav.CurrentPath is { } styleRoot)
                App.FolderStyles.Set([Path.Combine(_nav.RootPath ?? styleRoot, folderName)], _ => new(folderColor is "" ? null : folderColor, folderSymbol is "" ? null : folderSymbol));
        foreach (var entry in options.Workspaces?.Split(';') ?? [])
            if (entry.Split('=', 2) is [var workspaceName, var workspaceTabs] && Finder.Core.Tabs.SessionState.Parse(workspaceTabs) is [var workspaceWindow, ..])
                App.Settings.Workspaces = Finder.Core.Tabs.Workspaces.Save(App.Settings.Workspaces, workspaceName, workspaceWindow);
        if (options.Duplicates is { } duplicates && _nav.CurrentPath is { } duplicatesRoot && ShowDuplicates(duplicatesRoot) is { } duplicatesWindow)
        {
            await duplicatesWindow.Loading;
            if (duplicates != "list") duplicatesWindow.SelectCopies();
            if (duplicates == "delete") await duplicatesWindow.DeleteSelectedAsync();
        }
        if (options.Compare is { } compare && _nav.CurrentPath is { } compareLeft && ShowCompare(compareLeft, compare) is { } compareWindow)
        {
            await compareWindow.Loading;
            compareWindow.Check(e => e.Kind == Finder.Core.Storage.CompareKind.OnlyLeft);
            if (options.CompareCopy) await compareWindow.CopyAsync(toRight: true);
        }
        if (options.Info) ShowInfoWindows(SelectedItems);
        if (options.SidebarEnd && SidebarPanel.Parent is ScrollViewer sidebarScroll)
        {
            sidebarScroll.UpdateLayout();
            sidebarScroll.ScrollToEnd();
            sidebarScroll.UpdateLayout();
        }
        if (options.RemoteDialog is { } remoteDialog && options.ScreenshotPath is { } dialogPng)
        {
            await SaveRemoteDialogScreenshotAsync(remoteDialog, dialogPng);
            return;
        }
        if (options.ImageTest is { } imageFolder && options.ScreenshotPath is { } imageShot)
        {
            await ImageTest.RunAsync(imageFolder, imageShot);
            await RunAsync(() => _nav.RefreshAsync());
        }
        if (options.SendKeys is { } keys && options.ScreenshotPath is { } keysShot) await KeyTest.RunAsync(this, keys, keysShot);
        if (options.DialogTest && options.ScreenshotPath is { } dialogShot)
        {
            await Task.Delay(1500);
            await DialogSwitcher.RunTestAsync(dialogShot);
            return;
        }
        if (options.ViewOptionsShot && options.ScreenshotPath is { } optionsShot)
        {
            try
            {
                await Task.Delay(2000);
                var popup = ShowViewOptions(SortButton);
                await Task.Delay(800);
                await ComposeScreenshotAsync(optionsShot, popup.Child as FrameworkElement);
            }
            finally
            {
                Application.Current.Shutdown();
            }
            return;
        }
        if (options.ToolTipText is { } tip && options.ScreenshotPath is { } tipShot)
        {
            await SaveToolTipScreenshotAsync(tip, tipShot);
            return;
        }
        if (options.ContextMenu is { } submenu && options.ScreenshotPath is { } menuShot)
        {
            await SaveContextMenuScreenshotAsync(submenu, menuShot);
            return;
        }
        if (options.ScreenshotPath is { } screenshot) await SaveScreenshotAsync(screenshot);
    }

    /// <summary>Stav pre test skratiek: počet kariet a čo má fokus.</summary>
    internal string DescribeForKeyTest() =>
        $"tabs={_tabs.Count} focus={Keyboard.FocusedElement?.GetType().Name ?? "none"}"
        + (Keyboard.FocusedElement is FrameworkElement { Name: { Length: > 0 } name } ? $"({name})" : "")
        + $" selected={ActiveItem?.Name ?? "none"} shelf={App.Shelf.Count}({(ShelfPanel.IsVisible ? "open" : "closed")}) undo={_undo.Peek?.Title ?? "none"} redo={_undo.PeekRedo?.Title ?? "none"}"
        + $" folder={_nav.CurrentPath} items={_nav.Columns.LastOrDefault()?.Items.Count}"
        + (_nav.FilterPath is null ? "" : $" filter={_nav.FilterText}") + DescribePanes();

    /// <summary>Ďalšie spustenie Findra (dvojklik na priečinok, Win+E…): nová karta a okno do popredia.</summary>
    /// <summary>Ďalšie spustenie Findra (Win+E, priečinok z plochy, „Otvoriť priečinok"): nové okno, ako v Prieskumníkovi.</summary>
    public static void OpenFromOtherInstance(string[] args, Window? from)
    {
        var request = Finder.Core.Integration.LaunchRequest.Parse(args, File.Exists) ?? new Finder.Core.Integration.LaunchRequest(null, null);
        OpenWindow(request, from);
    }

    /// <summary>Otvorí priečinok (v novej karte) a vyberie v ňom položku.</summary>
    private async Task OpenRequestAsync(Finder.Core.Integration.LaunchRequest request, bool newTab)
    {
        if (_searchActive) EndSearch(restoreFocus: false);
        var folder = request.Folder ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (newTab)
        {
            SaveTabState();
            ActivateTab(_tabs.Add(CreateTab()));
        }
        _activeIndex = int.MaxValue;
        _focusActiveAfterChange = _view == ViewMode.Columns;
        _resetViewColumn = true;
        await RunAsync(() => _nav.OpenAsync(folder));
        if (request.Select is { } name) await RunAsync(() => RevealAsync(name));
    }

    /// <summary>Vyberie položku podľa relatívnej cesty od koreňa (napr. "Projekty\logo.png"), stĺpec po stĺpci.</summary>
    private async Task RevealAsync(string relativePath)
    {
        var parts = relativePath.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            var index = _nav.Columns.Count - 1;
            if (part.Contains('|'))
            {
                // --select "Priečinok/a.txt|b.txt": výber viacerých (screenshoty)
                var names = part.Split('|');
                var many = _nav.Columns[index].Items.Where(i => names.Contains(i.Name, StringComparer.OrdinalIgnoreCase)).ToList();
                SetActiveColumn(index);
                _focusActiveAfterChange = true;
                await _nav.SelectManyAsync(index, many);
                break;
            }
            var item = _nav.Columns[index].Items.FirstOrDefault(
                i => i.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
            if (item is null) break;
            SetActiveColumn(index);
            _focusActiveAfterChange = true;
            await _nav.SelectAsync(index, item);
        }
    }

    // ---------------------------------------------------------------- navigácia

    private static async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            // Novšia operácia (rýchly klik, šípka) zrušila túto. Stav ostáva podľa novšej.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or System.Security.SecurityException or InvalidOperationException)
        {
            if (App.Options.ScreenshotPath is not null)
                Console.Error.WriteLine(ex.Message);   // v CI nesmie zostať visieť dialóg
            else
                MessageBox.Show(ex.Message, AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnNavigatorChanged()
    {
        SyncViewOptions();
        SyncColumns();
        SetActiveColumn(Math.Clamp(_activeIndex, 0, Math.Max(0, _vms.Count - 1)));

        BackButton.IsEnabled = _nav.CanGoBack;
        ForwardButton.IsEnabled = _nav.CanGoForward;
        UpButton.IsEnabled = _nav.CanGoUp;

        var path = _nav.CurrentPath;
        var name = path is null ? "" : DisplayName(PathSegments.Split(path)[^1]);
        FolderNameText.Text = name;
        UpdateTabStrip();
        Title = path is null ? AppTitle : $"{name} – {AppTitle}";

        BuildAddressCrumbs();
        BuildPathBar();
        WatchColumns();
        ImportFileTags();
        UpdateAltView();
        UpdateQuickLook();
        UpdatePreview();
        UpdateSidebarSelection();
        UpdateStatus();
        UpdatePlaceToolbar();
        UpdatePaneChrome();
        UpdateFilterBar(_tab.Active);
        UpdateMoreBar();
        ScheduleFolderHistory(path);

        if (_focusActiveAfterChange)
        {
            _focusActiveAfterChange = false;
            FocusColumn(_activeIndex);
        }
        if (_keepPaneScroll) return;   // klik do druhého panela: obsah sa pod myšou nesmie posunúť
        var scroll = ActivePane.Scroll;
        Dispatcher.BeginInvoke((Action)(() => scroll.ScrollToRightEnd()), DispatcherPriority.Loaded);
    }

    /// <summary>Zosúladí stĺpce v UI s modelom. Nezmenené stĺpce ostanú (zachová sa posun), výber sa nastaví z modelu.</summary>
    private void SyncColumns() => SyncColumns(_tab.Active);

    private void SyncColumns(PaneState pane)
    {
        var columns = pane.Nav.Columns;
        var vms = ViewOf(pane).Vms;
        var same = 0;
        while (same < vms.Count && same < columns.Count && ReferenceEquals(vms[same].Column, columns[same])) same++;
        while (vms.Count > same) vms.RemoveAt(vms.Count - 1);
        for (var i = same; i < columns.Count; i++) vms.Add(new ColumnVM(columns[i], i, WidthFor(pane, i)) { Title = DisplayName(PathSegments.Split(columns[i].Path)[^1]) });
        FillColumns(ViewOf(pane));
        foreach (var vm in vms)
        {
            if (vm.List is { } list) DateGrouping.SetItems(list, vm.Items, GroupFor(vm.Column.Path), SortFor(vm.Column.Path).Descending);
            ApplySelection(vm);
        }
    }

    private void ApplySelection(ColumnVM vm)
    {
        if (vm.List is not { } list) return;
        var selected = vm.Column.Selected;
        if (SameSelection(list, vm.Column.SelectedItems)) return;

        _syncingSelection = true;
        try
        {
            SetSelection(list, vm.Column.SelectedItems);
        }
        finally
        {
            _syncingSelection = false;
        }
        if (selected is not null) list.ScrollIntoView(selected);
    }

    private void SetActiveColumn(int index)
    {
        var changed = _activeIndex != index;
        _activeIndex = index;
        foreach (var vm in _vms) vm.IsActive = vm.Index == index;
        SyncFolderSort();
        if (!changed) return;
        UpdatePaneChrome();   // lišta medzi panelmi ukazuje výber aktívneho stĺpca
        UpdateMoreBar();
    }

    private void OnBackClick(object sender, RoutedEventArgs e) => Navigate(() => _nav.GoBackAsync());
    private void OnForwardClick(object sender, RoutedEventArgs e) => Navigate(() => _nav.GoForwardAsync());
    private void OnUpClick(object sender, RoutedEventArgs e) => Navigate(() => _nav.GoUpAsync());
    private void OnRefreshClick(object sender, RoutedEventArgs e) => RefreshAll();

    /// <summary>
    /// Obnoviť (tlačidlo, F5, menu): znova načíta stĺpce, výsledky hľadania aj disky v paneli.
    /// Ikona sa otočí, aby bolo vidieť, že sa niečo stalo, aj keď sa obsah nezmenil (zmeny sa inak načítajú samé).
    /// </summary>
    private void RefreshAll()
    {
        var spin = new System.Windows.Media.RotateTransform();
        RefreshGlyph.RenderTransform = spin;
        spin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(450))
            {
                EasingFunction = new System.Windows.Media.Animation.QuadraticEase(),
            });
        if (!App.Options.DemoDrives && DriveSignature() != _driveSignature) BuildSidebar();
        if (_searchActive && _searchTag is null)
        {
            StartSearch();
            return;
        }
        _ = RunAsync(RefreshPanesAsync);
    }

    /// <summary>Navigácia, po ktorej je aktívny posledný stĺpec (späť, dopredu, hore, ľavý panel, cesta).</summary>
    private void Navigate(Func<Task> action)
    {
        _activeIndex = int.MaxValue;
        _focusActiveAfterChange = _view == ViewMode.Columns;
        _resetViewColumn = true;
        _ = RunAsync(action);
    }

    private void OnHiddenToggleClick(object sender, RoutedEventArgs e)
    {
        foreach (var pane in _tabs.Tabs.SelectMany(t => t.Panes))
        {
            pane.Nav.IncludeHidden = HiddenToggle.IsChecked == true;
            _ = RunAsync(() => pane.Nav.RefreshAsync());
        }
    }

    private void OnThemeClick(object sender, RoutedEventArgs e)
    {
        App.SetTheme(!App.IsDark);
        ApplyWindowTheme();
    }

    // ---------------------------------------------------------------- titulný riadok

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void OnMaximizeClick(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    private void OnWindowStateChanged()
    {
        // Maximalizované okno s WindowChrome presahuje obrazovku o okraj; vnútro sa posunie dovnútra.
        RootBorder.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "" : "";
        MaximizeButton.ToolTip = WindowState == WindowState.Maximized ? T("Obnoviť") : T("Maximalizovať");
    }

    // ---------------------------------------------------------------- adresný riadok

    private void OnAddressToggleClick(object sender, RoutedEventArgs e)
    {
        var on = AddressToggle.IsChecked == true;
        AddressHost.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        FolderNameText.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Breadcrumby od koreňa stĺpcov po aktuálny priečinok (ako v dizajne: Dokumenty › Projekty › …).</summary>
    private void BuildAddressCrumbs()
    {
        AddressCrumbs.Children.Clear();
        if (_nav.CurrentPath is not { } path || _nav.RootPath is not { } root) return;

        var segments = PathSegments.Split(path);
        var start = segments.Count - 1;
        for (var i = 0; i < segments.Count; i++)
        {
            if (SamePath(segments[i].FullPath, root))
            {
                start = i;
                break;
            }
        }

        for (var i = start; i < segments.Count; i++)
        {
            if (i > start) AddressCrumbs.Children.Add(Chevron(9));
            var segment = segments[i];
            var button = new Button
            {
                Style = (Style)FindResource("CrumbButton"),
                Content = new TextBlock
                {
                    Text = DisplayName(segment),
                    FontWeight = i == segments.Count - 1 ? FontWeights.SemiBold : FontWeights.Normal,
                },
            };
            button.Click += (_, _) => Navigate(() => _nav.OpenAsync(segment.FullPath, root));
            AddressCrumbs.Children.Add(button);
        }
    }

    private void OnAddressHostClick(object sender, MouseButtonEventArgs e)
    {
        if (AddressBox.Visibility == Visibility.Visible) return;
        AddressCrumbs.Visibility = Visibility.Collapsed;
        AddressBox.Visibility = Visibility.Visible;
        AddressBox.Text = Finder.Core.Remote.RemotePath.Display(_nav.CurrentPath ?? "");
        AddressBox.Focus();
        AddressBox.SelectAll();
    }

    private void EndAddressEdit()
    {
        AddressBox.Visibility = Visibility.Collapsed;
        AddressCrumbs.Visibility = Visibility.Visible;
    }

    private void OnAddressLostFocus(object sender, KeyboardFocusChangedEventArgs e) => EndAddressEdit();

    private void OnAddressKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            FocusColumn(_activeIndex);
            EndAddressEdit();
        }
        else if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            _ = CompleteAddressAsync();
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            var text = Environment.ExpandEnvironmentVariables(GoToPath.Expand(AddressBox.Text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
            FocusColumn(_activeIndex);
            EndAddressEdit();
            _focusActiveAfterChange = true;
            OpenTyped(text);
        }
    }

    // ---------------------------------------------------------------- stĺpce

    private void OnColumnListLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ListBox { Tag: ColumnVM vm } list) return;
        vm.List = list;
        DateGrouping.SetItems(list, vm.Items, GroupFor(vm.Column.Path), SortFor(vm.Column.Path).Descending);
        ApplySelection(vm);
        if (vm.Index == _activeIndex && _vms.Contains(vm) && list.IsKeyboardFocusWithin == false && IsActive)
            Dispatcher.BeginInvoke(() =>
            {
                // Pri písaní filtra (a hľadania) sa stĺpec vymení, ale fokus musí ostať v poli.
                if (Keyboard.FocusedElement is not TextBox { IsVisible: true }) FocusColumn(vm.Index);
            }, DispatcherPriority.Loaded);
    }

    private void OnColumnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection) return;
        if (sender is not ListBox { Tag: ColumnVM vm } list) return;
        if (vm.Index >= _nav.Columns.Count || !ReferenceEquals(_nav.Columns[vm.Index], vm.Column)) return;
        if (TrySelectMany(list, vm.Index, e)) return;
        if (list.SelectedItem is not FileSystemItem item) return;
        if (Equals(vm.Column.Selected, item) && vm.Column.MultiSelection is null) return;

        SetActiveColumn(vm.Index);
        _ = RunAsync(() => _nav.SelectAsync(vm.Index, item));
    }

    private void OnColumnGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is ListBox { Tag: ColumnVM vm }) SetActiveColumn(vm.Index);
    }

    private void OnColumnKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not ListBox { Tag: ColumnVM vm } list || e.OriginalSource is TextBox) return;

        switch (e.Key)
        {
            case Key.Right:
                e.Handled = true;
                EnterColumn(vm.Index + 1);
                break;
            case Key.Left:
                e.Handled = true;
                if (vm.Index > 0)
                {
                    var parent = _vms[vm.Index - 1];
                    SetActiveColumn(parent.Index);
                    _focusActiveAfterChange = true;
                    _ = RunAsync(() => _nav.SelectAsync(parent.Index, parent.Column.Selected));
                }
                break;
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.None:
                e.Handled = true;
                if (list.SelectedItem is FileSystemItem { IsDirectory: false } file) OpenItem(file);
                else if (list.SelectedItem is FileSystemItem { IsDirectory: true }) EnterColumn(vm.Index + 1);
                break;
        }
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Otvorený dialóg O aplikácii: skratky okna nefungujú, Esc / Enter ho zavrie.
        if (AboutDialog.IsOpen(RootGrid))
        {
            if (e.Key is Key.Escape or Key.Enter) AboutDialog.Close(RootGrid);
            else if (Keyboard.FocusedElement is TextBox { Tag: LicensesDialog.TextTag }) return;   // posúvanie, výber a kopírovanie textu licencií
            e.Handled = e.Key != Key.Tab;
            return;
        }
        if (Keyboard.FocusedElement is TextBox box)
        {
            if (box.IsVisible)
            {
                // Písanie v adresnom riadku, hľadaní alebo pri premenovaní: kláves patrí textu,
                // okrem príkazov okna (nová karta, nové okno…), ktoré vo Finderi fungujú vždy.
                if (IsWindowCommand(e) && HandleShortcut(e)) e.Handled = true;
                return;
            }
            // Skrytý textový box (zavretý adresný riadok) si nechal fokus: vrátiť ho do stĺpca.
            FocusColumn(_activeIndex);
        }
        if (HandleShortcut(e)) e.Handled = true;
    }

    /// <summary>Príkaz okna z Quick Look (Ctrl+T, Ctrl+N…): vykoná ho okno Findra.</summary>
    internal bool TryWindowCommand(KeyEventArgs e) => IsWindowCommand(e) && HandleShortcut(e);

    /// <summary>Skratky, ktoré fungujú aj počas písania textu: karty, okná, Ctrl+J, Ctrl+L, Ctrl+F.</summary>
    private static bool IsWindowCommand(KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        if (!mods.HasFlag(ModifierKeys.Control) || mods.HasFlag(ModifierKeys.Alt)) return false;
        var shift = mods.HasFlag(ModifierKeys.Shift);
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        return key switch
        {
            Key.T or Key.N or Key.W or Key.Tab or Key.J or Key.K or Key.L or Key.F => true,
            Key.M or Key.G or Key.S or Key.E => shift,
            >= Key.D1 and <= Key.D9 => !shift,
            _ => false,
        };
    }

    /// <summary>Šípka → : fokus do otvoreného stĺpca a výber prvej položky.</summary>
    private void EnterColumn(int index)
    {
        if (index >= _vms.Count) return;
        var target = _vms[index];
        SetActiveColumn(index);
        if (target.Column.Selected is null && target.Items.Count > 0)
        {
            _focusActiveAfterChange = true;
            _ = RunAsync(() => _nav.SelectAsync(index, target.Items[0]));
        }
        else
        {
            FocusColumn(index);
        }
    }

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox list || e.OriginalSource is not DependencyObject source) return;
        if (ItemsControl.ContainerFromElement(list, source) is ListBoxItem { DataContext: FileSystemItem { IsDirectory: false } file })
            OpenItem(file);
    }

    private void FocusColumn(int index)
    {
        Dispatcher.BeginInvoke((Action)(() =>
        {
            if (index < 0 || index >= _vms.Count || _vms[index].List is not { } list) return;
            if (list.SelectedItem is { } selected)
            {
                list.ScrollIntoView(selected);
                if (list.ItemContainerGenerator.ContainerFromItem(selected) is ListBoxItem row)
                {
                    row.Focus();
                    return;
                }
            }
            list.Focus();
        }), DispatcherPriority.Loaded);
    }

    /// <summary>Otvorí súbor ako Prieskumník (SmartScreen, UAC pri inštalátoroch, pracovný priečinok = priečinok súboru).</summary>
    private async Task<bool> OpenFile(FileSystemItem file)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        // Mimo UI vlákna: SmartScreen / UAC / kontrola antivírusom trvajú aj desiatky sekúnd, okno nesmie zamrznúť.
        var error = await ShellLaunch.OpenAsync(Hwnd, file.FullPath);
        if (error == 0) return true;
        // „Zrušené" po viac ako sekunde: používateľ zavrel SmartScreen alebo UAC. Hneď: Windows výzvu vôbec neukázal.
        if (error == ShellLaunch.ErrorCancelled && watch.ElapsedMilliseconds > 1500) return false;
        var ex = new System.ComponentModel.Win32Exception(error);
        App.LogError(new InvalidOperationException($"ShellExecuteEx „{file.FullPath}“ zlyhalo ({error}, {watch.ElapsedMilliseconds} ms), skúša sa Prieskumník", ex));
        // Náhrada: nechať súbor otvoriť Prieskumník (rovnako ako dvojklik v ňom – stiahnuté .exe, SmartScreen, UAC).
        if (OpenThroughExplorer(file.FullPath)) return true;
        // 5 / 32 / 225: nový stiahnutý súbor ešte kontroluje antivírus (Defender ho na chvíľu zamkne), alebo ho drží iný program.
        var hint = error is 5 or 32 or 225 ? "\n\n" + T("Súbor práve kontroluje antivírus alebo ho používa iný program. Skúste to o chvíľu znova.") : "";
        MessageBox.Show(this, F("Súbor sa nedá otvoriť:\n{0}\n\n{1}", file.FullPath, ex.Message) + hint, AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private static bool OpenThroughExplorer(string path)
    {
        try
        {
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(explorer)
            {
                UseShellExecute = false,
                ArgumentList = { path },
                WorkingDirectory = Path.GetDirectoryName(path) ?? "",
            });
            return process is not null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            App.LogError(ex);
            return false;
        }
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (CurrentItem is { } item) OpenItem(item);
    }

    // ---------------------------------------------------------------- dolná cestná lišta

    private void BuildPathBar()
    {
        PathBar.Children.Clear();
        // Pri hľadaní ukazuje cestu vybraného výsledku (ako Finder).
        var current = CurrentItem;
        var path = _searchActive
            ? current is null ? null : current.IsDirectory ? current.FullPath : Path.GetDirectoryName(current.FullPath)
            : _nav.CurrentPath;
        if (path is null) return;

        var segments = PathSegments.Split(path);
        var file = current is { IsDirectory: false } f ? f : null;
        var root = _nav.RootPath;

        for (var i = 0; i < segments.Count; i++)
        {
            if (i > 0) PathBar.Children.Add(Chevron(8));
            var segment = segments[i];
            var isLast = i == segments.Count - 1 && file is null;
            var icon = i == 0 ? MakeIcon("DriveGeometry", stroke: true) : MakeIcon("FolderGeometry", stroke: false);
            var button = PathButton(icon, DisplayName(segment), isLast);
            var target = root is not null && IsSameOrInside(segment.FullPath, root) ? root : segment.FullPath;
            button.Click += (_, _) =>
            {
                if (_searchActive) EndSearch(restoreFocus: false);
                Navigate(() => _nav.OpenAsync(segment.FullPath, target));
            };
            PathBar.Children.Add(button);
        }

        if (file is not null)
        {
            PathBar.Children.Add(Chevron(8));
            PathBar.Children.Add(PathButton(MakeIcon("FileGeometry", stroke: true), file.Name, current: true));
        }
        Dispatcher.BeginInvoke((Action)(() => PathBarScroll.ScrollToRightEnd()), DispatcherPriority.Loaded);
    }

    private Button PathButton(FrameworkElement icon, string text, bool current)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        icon.Margin = new Thickness(0, 0, 6, 0);
        content.Children.Add(icon);
        content.Children.Add(new TextBlock
        {
            Text = text,
            FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
        });
        var button = new Button { Style = (Style)FindResource("PathButton"), Content = content };
        if (current) button.SetResourceReference(BackgroundProperty, "FinderSelectionInactiveBrush");
        return button;
    }

    private Path_ MakeIcon(string geometryKey, bool stroke)
    {
        var path = new Path_
        {
            Data = (Geometry)FindResource(geometryKey),
            Width = 15,
            Height = 13,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (stroke)
        {
            path.StrokeThickness = 1;
            path.SetResourceReference(Shape.StrokeProperty, "FinderTextSecondaryBrush");
        }
        else
        {
            path.SetResourceReference(Shape.FillProperty, "FinderFolderBrush");
        }
        return path;
    }

    private TextBlock Chevron(double size)
    {
        var chevron = new TextBlock
        {
            Text = Glyphs.Forward,
            FontFamily = new FontFamily(GlyphFont),
            FontSize = size,
            Margin = new Thickness(3, 0, 3, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        chevron.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        return chevron;
    }

    /// <summary>„1 z 6 vybratá · 142 GB voľných" (dizajn), resp. počet položiek, ak nie je nič vybraté.</summary>
    private void UpdateStatus()
    {
        if (_searchActive)
        {
            var total = _searchResults.Count;
            var found = SearchList.SelectedItems.Count;
            StatusText.Text = found > 0 ? F("{0} z {1}", found, ResultCount(total)) : ResultCount(total);
            return;
        }
        if (_nav.Columns.Count == 0)
        {
            StatusText.Text = "";
            return;
        }

        var last = _nav.Columns[^1];
        var count = last.Items.Count;
        var picked = last.SelectedItems.Count;
        var text = picked switch
        {
            0 => ItemCount(count),
            _ => Plural(picked, "{0} z {1} vybratá", "{0} z {1} vybraté", "{0} z {1} vybratých", count),
        };
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(last.Path)!);
            if (drive.IsReady) text += F(" · {0} voľných", FormatSize(drive.AvailableFreeSpace, decimals: false));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
        }
        StatusText.Text = text;
    }

    private static string ItemCount(int count) => Plural(count, "{0} položka", "{0} položky", "{0} položiek");

    // ---------------------------------------------------------------- ľavý panel

    private static string DriveSignature()
    {
        try
        {
            return string.Join("|", DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => d.Name + d.VolumeLabel + d.DriveType))
                + "#" + NetworkLocations.Signature()   // pridané / odstránené sieťové umiestnenie
                + "#" + string.Join("|", WslDistros.Names());   // nainštalovaná / odstránená distribúcia WSL
        }
        catch (IOException)
        {
            return "";
        }
    }

    private void BuildSidebar()
    {
        _driveSignature = DriveSignature();
        SidebarPanel.Children.Clear();
        _sidebarItems.Clear();
        _section = null;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        _sectionHeaders.Clear();
        // Sekcie sa dajú presúvať ťahaním nadpisu (ako vo Finderi); poradie sa pamätá.
        var drives = SidebarDrives();
        var builders = new Dictionary<string, Action>
        {
            [SectionFavorites] = AddFavoritesSection,
            [SectionCloud] = AddCloudSection,
            [SectionPlaces] = () => AddPlacesSection(home, drives),
            [SectionRemovable] = () => AddRemovableSection(drives),
            [SectionNetwork] = () => AddNetworkSection(drives),
        };
        foreach (var id in Finder.Core.Sidebar.SidebarLists.WithDefaults(DefaultSectionOrder, App.Settings.SidebarOrder.GetValueOrDefault(GroupSections)))
            builders[id]();
        // Linux (WSL), Kôš a pod ním Štítky vždy naspodku ľavého panela; nepresúvajú sa s ostatnými sekciami.
        var bin = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };   // vlastný panel: výber v ľavom paneli hľadá tlačidlá v paneloch sekcií
        SidebarPanel.Children.Add(bin);
        _section = bin;
        AddLinuxEntry();
        AddEntry(RecycleBinGlyph, T("Kôš"), VirtualPlaces.RecycleBin);
        AddTagsSection();

        UpdateSidebarSelection();
    }

    private void AddFavoritesSection()
    {
        AddHeader(T("Obľúbené"), SectionFavorites);
        foreach (var path in App.Settings.Favorites ?? DefaultFavorites())
        {
            var (glyph, title) = FavoriteLook(path);
            AddEntry(glyph, title, path, group: GroupFavorites);
        }
        // Uložené hľadania (inteligentné priečinky), ako vo Finderi medzi Obľúbenými.
        foreach (var saved in App.Settings.SavedSearches.ToList())
        {
            var button = AddEntry("\uE721", saved.Name, null, onClick: () => RunSavedSearch(saved),
                toolTip: F("Uložené hľadanie: {0}", (saved.Text.Length > 0 ? saved.Text : saved.Name)));
            if (button is null) continue;
            button.DataContext = "search:" + saved.Name;
            var menu = new ContextMenu();
            menu.Items.Add(Item(T("Odstrániť z ľavého panela"), null, () =>
            {
                App.Settings.SavedSearches.Remove(saved);
                App.Settings.Save();
                BuildSidebar();
            }, "\uE74D"));
            button.ContextMenu = menu;
        }
    }

    private void AddPlacesSection(string home, List<SidebarDrive> drives)
    {
        AddHeader(T("Miesta"), SectionPlaces);
        AddEntry("", Environment.UserName.ToUpper(Sk), home);
        AddPcDrives(drives);
    }

    private void AddTagsSection()
    {
        AddHeader(T("Štítky"));
        var tags = App.Tags.Tags.ToDictionary(t => "tag:" + t.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var key in Finder.Core.Sidebar.SidebarLists.Apply(tags.Keys, App.Settings.SidebarOrder.GetValueOrDefault(GroupTags)))
            AddTag(tags[key]);
    }

    private const string ChevronDown = "";
    private const string ChevronRight = "";
    private StackPanel? _section;

    /// <summary>Nadpis sekcie; klik ju zbalí / rozbalí (ako vo Finderi). Stav sa pamätá.</summary>
    private void AddHeader(string text, string? id = null)
    {
        var collapsed = App.Settings.CollapsedSections.Contains(text);
        var section = new StackPanel { Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible };
        var header = new Button
        {
            Style = (Style)FindResource("SidebarHeader"),
            Content = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold },
            Tag = collapsed ? ChevronRight : ChevronDown,
            ToolTip = collapsed ? T("Zobraziť") : T("Skryť"),
        };
        header.Click += (_, _) =>
        {
            var hide = section.Visibility == Visibility.Visible;
            section.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
            header.Tag = hide ? ChevronRight : ChevronDown;
            header.ToolTip = hide ? T("Zobraziť") : T("Skryť");
            App.Settings.CollapsedSections.Remove(text);
            if (hide) App.Settings.CollapsedSections.Add(text);
            App.Settings.Save();
        };
        SidebarPanel.Children.Add(header);
        SidebarPanel.Children.Add(section);
        _section = section;
        if (id is not null) RegisterSectionHeader(header, section, id);
    }

    private void AddSidebarItem(UIElement element) => (_section?.Children ?? SidebarPanel.Children).Add(element);

    private IEnumerable<Button> SidebarButtons() =>
        SidebarPanel.Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<Button>());

    private Button? AddEntry(string glyph, string title, string? path, bool indent = false, Action? onClick = null, string? toolTip = null,
        string? group = null, FrameworkElement? trailing = null, bool mustExist = true, string? shape = null)
    {
        if (mustExist && path is not null && !VirtualPlaces.IsVirtual(path) && !FolderExists(path)) return null;

        // Ikona zo symbolov písma, alebo vektorová kresba z App.xaml (tučniak pre Linux; v písme nie je).
        FrameworkElement icon = shape is not null ? new Path_
        {
            Data = (Geometry)FindResource(shape),
            Stretch = Stretch.Uniform,
            Height = 16,
            Width = 18,
            Margin = new Thickness(indent ? 18 : 0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        } : new TextBlock
        {
            Text = glyph,
            FontFamily = new FontFamily(GlyphFont),
            FontSize = 15,
            Width = 18,
            Margin = new Thickness(indent ? 18 : 0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        icon.SetResourceReference(shape is not null ? System.Windows.Shapes.Shape.FillProperty : TextBlock.ForegroundProperty, "FinderSidebarIconBrush");

        var content = new DockPanel { LastChildFill = true };
        if (trailing is not null)
        {
            DockPanel.SetDock(trailing, Dock.Right);
            content.Children.Add(trailing);   // napr. tlačidlo Vysunúť pri USB disku (ako ⏏ vo Finderi)
        }
        var label = new StackPanel { Orientation = Orientation.Horizontal };
        label.Children.Add(icon);
        label.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        content.Children.Add(label);

        var button = new Button
        {
            Content = content,
            Style = (Style)FindResource("SidebarButton"),
            ToolTip = toolTip ?? path,
            DataContext = path,   // Tag sa používa na zvýraznenie aktívnej položky
        };
        if (path is null && onClick is not null) button.Click += (_, _) => onClick();
        else if (path is null) button.IsHitTestVisible = false;
        else
        {
            button.Click += (_, _) =>
            {
                if (_searchActive) EndSearch(restoreFocus: false);
                Navigate(() => _nav.OpenAsync(path));
            };
            // Stredné tlačidlo: na novej karte.
            button.MouseUp += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Middle) return;
                e.Handled = true;
                NewTab(path);
            };
        }
        AddSidebarItem(button);
        if (group is not null && path is not null) RegisterSidebarItem(button, group, path);
        return button;
    }

    /// <summary>Štítok v ľavom paneli: klik ukáže všetky položky s ním.</summary>
    private void AddTag(Finder.Core.Tags.Tag tag)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        var dot = TagDots.Dot(tag, size: 10);
        dot.Margin = new Thickness(4, 0, 14, 0);
        dot.StrokeThickness = 0;
        content.Children.Add(dot);
        content.Children.Add(new TextBlock { Text = T(tag.Name), VerticalAlignment = VerticalAlignment.Center });
        var button = new Button
        {
            Content = content,
            Style = (Style)FindResource("SidebarButton"),
            ToolTip = F("Všetky položky so štítkom {0}", T(tag.Name)),
            DataContext = "tag:" + tag.Name,
        };
        button.Click += (_, _) => ShowTagged(tag.Name);
        AddSidebarItem(button);
        RegisterSidebarItem(button, GroupTags, "tag:" + tag.Name);
    }

    /// <summary>Zvýrazní položku ľavého panela, ktorá je koreňom zobrazenia (alebo jeho najbližším predkom), resp. štítok.</summary>
    private void UpdateSidebarSelection()
    {
        var root = _nav.RootPath ?? "";
        Button? best = null;
        var bestLength = -1;

        foreach (var button in SidebarButtons())
        {
            button.Tag = null;
            if (button.DataContext is not string path) continue;
            if (path.StartsWith("search:", StringComparison.Ordinal))
            {
                if (_searchActive && _savedSearchActive is not null && path == "search:" + _savedSearchActive)
                {
                    best = button;
                    bestLength = int.MaxValue;
                }
                continue;
            }
            if (path.StartsWith("tag:", StringComparison.Ordinal))
            {
                if (_searchActive && _searchTag is not null && path == "tag:" + _searchTag)
                {
                    best = button;
                    bestLength = int.MaxValue;
                }
                continue;
            }
            if (_searchActive && (_searchTag is not null || _savedSearchActive is not null)) continue;
            var normalized = path.TrimEnd('\\');
            if (IsSameOrInside(root, path) && normalized.Length > bestLength)
            {
                best = button;
                bestLength = normalized.Length;
            }
        }

        if (best is not null) best.Tag = "active";
    }

    /// <summary>Pravý klik na ľavý panel: vzhľad panela a zobrazenie zbalených sekcií.</summary>
    private void OnSidebarContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var menu = new ContextMenu();
        var header = Item(T("Vzhľad panela"), null, null);
        header.IsEnabled = false;
        menu.Items.Add(header);
        var current = App.Settings.EffectiveSidebarStyle;
        void Add(string title, string style) =>
            menu.Items.Add(Item(title, null, () => SetAppearance(sidebar: style), current == style ? "\uE73E" : null));
        Add(T("Sivý panel, sivý výber"), "gray");
        Add(T("Sivý panel, modrý výber"), "gray-blue");
        Add(T("Modrý panel"), "blue");
        if (App.Settings.CollapsedSections.Count > 0)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(T("Rozbaliť všetky sekcie"), null, () =>
            {
                App.Settings.CollapsedSections.Clear();
                App.Settings.Save();
                BuildSidebar();
            }, "\uE70D"));
        }
        ((FrameworkElement)sender).ContextMenu = menu;
    }

    /// <summary>Pravý klik na pruh kariet: vzhľad kariet.</summary>
    private void OnTabBarContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var menu = new ContextMenu();
        var header = Item(T("Vzhľad kariet"), null, null);
        header.IsEnabled = false;
        menu.Items.Add(header);
        var current = App.Settings.EffectiveTabStyle;
        void Add(string title, string style) =>
            menu.Items.Add(Item(title, null, () => SetAppearance(tabs: style), current == style ? "\uE73E" : null));
        Add(T("Bez zvýraznenia"), "plain");
        Add(T("Tmavší pruh kariet"), "dark");
        Add(T("Modrý pásik na aktívnej karte"), "accent");
        Add(T("Oboje"), "both");
        menu.Items.Add(new Separator());
        var bottom = App.Settings.EffectiveTabStripeBottom;
        var stripeTop = Item(T("Pásik hore"), null, () => SetAppearance(stripeBottom: false), bottom ? null : "\uE73E");
        var stripeBottom = Item(T("Pásik dole"), null, () => SetAppearance(stripeBottom: true), bottom ? "\uE73E" : null);
        stripeTop.IsEnabled = stripeBottom.IsEnabled = current is "accent" or "both";
        menu.Items.Add(stripeTop);
        menu.Items.Add(stripeBottom);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(T("Nová karta"), "Ctrl+T", () => NewTab(_nav.CurrentPath, _nav.RootPath), "\uE710"));
        menu.Items.Add(ReopenTabItem());
        ((FrameworkElement)sender).ContextMenu = menu;
    }

    private void SetAppearance(string? sidebar = null, string? tabs = null, bool? stripeBottom = null)
    {
        if (sidebar is not null) App.Settings.SidebarStyle = sidebar;
        if (tabs is not null) App.Settings.TabStyle = tabs;
        if (stripeBottom is not null) App.Settings.TabStripeBottom = stripeBottom;
        App.Settings.Save();
        RefreshAppearanceEverywhere();
    }

    /// <summary>Nový vzhľad sa prejaví vo všetkých oknách naraz.</summary>
    internal static void RefreshAppearanceEverywhere()
    {
        App.ApplyAppearance();
        foreach (var window in Application.Current.Windows.OfType<MainWindow>())
        {
            window.ApplyStyleLayout();
            window.ApplyWindowTheme();
            window.UpdateTabStrip();
        }
    }

    // ---------------------------------------------------------------- miesta (ikona v adresnom riadku)

    /// <summary>
    /// Ikona v adresnom riadku: zoznam nadradených priečinkov (ako klik na ikonu v titulku Findera) a miesta systému:
    /// disky, bežné priečinky a virtuálne miesta (Tento počítač, Sieť a Kôš vo Finderi; Ovládací panel a Nastavenia v systéme).
    /// </summary>
    private void OnPlacesClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = PlacesButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Open(string path)
        {
            if (_searchActive) EndSearch(restoreFocus: false);
            Navigate(() => _nav.OpenAsync(path));
        }
        MenuItem Folder(string title, string path, string glyph, bool bold = false)
        {
            var item = Item(title, null, () => Open(path), glyph);
            if (bold) item.FontWeight = FontWeights.SemiBold;
            item.ToolTip = Finder.Core.Remote.RemotePath.Display(path);
            return item;
        }

        if (_nav.CurrentPath is { } current)
        {
            var segments = PathSegments.Split(current);
            for (var i = segments.Count - 1; i >= 0; i--)
                menu.Items.Add(Folder(DisplayName(segments[i]), segments[i].FullPath, i == 0 ? "" : "", bold: i == segments.Count - 1));
            menu.Items.Add(new Separator());
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        void AddKnown(string title, string? path, string glyph)
        {
            if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) menu.Items.Add(Folder(title, path, glyph));
        }
        AddKnown(Environment.UserName.ToUpper(Sk), home, "");
        AddKnown(T("Plocha"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "");
        AddKnown(T("Dokumenty"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "");
        AddKnown(T("Stiahnuté"), KnownFolders.GetPath(KnownFolders.Downloads), "");
        AddKnown(T("Obrázky"), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "");
        AddKnown(T("Hudba"), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "");
        AddKnown(T("Videá"), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "");

        var pc = Item(T("Tento počítač"), null, null, "");
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.IsReady) pc.Items.Add(Folder(DriveLabel(drive), drive.RootDirectory.FullName, ""));
            }
            catch (IOException)
            {
            }
        }
        pc.Items.Insert(0, Item(T("Zobraziť všetky disky"), null, () => Open(VirtualPlaces.ThisPc), "\uE977"));
        pc.Items.Insert(1, new Separator());
        menu.Items.Add(new Separator());
        menu.Items.Add(pc);
        menu.Items.Add(Item(T("Sieť"), null, () => Open(VirtualPlaces.Network), "\uE968"));
        if (WslDistros.Names().Count > 0) menu.Items.Add(Item("Linux", null, () => Open(VirtualPlaces.Linux), "\uE756"));
        menu.Items.Add(Item(T("Kôš"), null, () => Open(VirtualPlaces.RecycleBin), RecycleBinGlyph));
        menu.Items.Add(Item(T("Ovládací panel"), null, () => OpenPlace(ShellPlaces.ControlPanel), ""));
        menu.Items.Add(Item(T("Nastavenia"), null, () => OpenPlace(ShellPlaces.Settings), ""));
        menu.IsOpen = true;
    }

    private void OpenPlace(string location)
    {
        try
        {
            ShellPlaces.Open(location);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            ShowError(ex.Message);
        }
    }

    // ---------------------------------------------------------------- pomocné

    /// <summary>Položka pre náhľad, cestnú lištu a Otvoriť: výsledok hľadania, inak výber v stĺpcoch.</summary>
    private FileSystemItem? CurrentItem => _searchActive ? SearchSelection : _nav.PreviewItem;

    /// <summary>
    /// Existuje priečinok? Cesta v distribúcii WSL sa neoveruje a považuje sa za existujúcu: overenie by distribúciu
    /// spustilo len kvôli ľavému panelu alebo ponuke. Ak už neexistuje, ukáže sa chyba pri otvorení.
    /// </summary>
    internal static bool FolderExists(string path) => VirtualPlaces.IsInLinux(path) || Directory.Exists(path);

    private static bool SamePath(string a, string b) =>
        string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrInside(string path, string ancestor)
    {
        var p = path.TrimEnd('\\');
        var a = ancestor.TrimEnd('\\');
        return p.Equals(a, StringComparison.OrdinalIgnoreCase)
               || p.StartsWith(a + "\\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Názov časti cesty; disk ako „Windows (C:)".</summary>
    private static string DisplayName(PathSegment segment)
    {
        if (segment.FullPath.Length > 3 || !segment.Name.EndsWith(':')) return segment.Name;
        try
        {
            return DriveLabel(new DriveInfo(segment.FullPath));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return segment.Name;
        }
    }

    private static string DriveLabel(DriveInfo drive)
    {
        var letter = drive.Name.TrimEnd('\\');
        var label = drive.IsReady && !string.IsNullOrWhiteSpace(drive.VolumeLabel) ? drive.VolumeLabel : T("Miestny disk");
        return Ltr($"{label} ({letter})");
    }

    internal static string FormatSize(long bytes, bool decimals = true)
    {
        string[] units = { "B", "kB", "MB", "GB", "TB" };
        double value = bytes;
        var i = 0;
        while (value >= 1024 && i < units.Length - 1)
        {
            value /= 1024;
            i++;
        }
        if (i == 0) return $"{bytes} B";
        return (decimals && value < 100 ? value.ToString("0.#", Sk) : value.ToString("0", Sk)) + " " + units[i];
    }

    // ---------------------------------------------------------------- screenshot (CI)

    /// <summary>Uloží obsah okna do PNG (2× ako dizajn) a ukončí aplikáciu. Slúži na porovnanie s design/png.</summary>
    private async Task SaveScreenshotAsync(string path)
    {
        try
        {
            await Task.Delay(3000);   // počkať na rozloženie, náhľad a miniatúry
            if (_quickLook is not null)
            {
                _quickLook.Left = 0;   // celé okno na (malej) obrazovke CI
                _quickLook.Top = 0;
                _quickLook.Topmost = true;
                await Task.Delay(4000);   // preview handler (prevhost.exe) sa spúšťa dlhšie
                SaveScreenRegion(_quickLook, path);
                return;
            }
            if (OwnedWindows.OfType<InfoWindow>().FirstOrDefault() is { } info)
            {
                info.Left = 0;
                info.Top = 0;
                info.Topmost = true;
                await Task.Delay(1500);
                SaveScreenRegion(info, path);
                return;
            }
            if (OwnedWindows.OfType<ToolWindow>().FirstOrDefault() is { } usage)
            {
                usage.Left = 0;
                usage.Top = 0;
                usage.Topmost = true;
                await Task.Delay(1500);
                SaveScreenRegion(usage, path);
                return;
            }
            // Vnútorný Grid (nie okno): má celý rozmer 1200 × 760, okno by ho orezalo.
            var root = RootGrid;
            var size = new Size(RootBorder.Width, RootBorder.Height);
            UpdateLayout();
            ColumnsScroll.ScrollToRightEnd();
            PathBarScroll.ScrollToRightEnd();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            UpdateLayout();

            const double scale = 2.0;
            var width = (int)Math.Ceiling(size.Width * scale);
            var height = (int)Math.Ceiling(size.Height * scale);
            var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(root);

            // Sprava doľava: RenderTargetBitmap vykreslí zrkadlený obsah aj so zrkadlením okna, výsledok je prevrátený.
            BitmapSource image = Loc.IsRightToLeft ? new TransformedBitmap(bitmap, new ScaleTransform(-1, 1)) : bitmap;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));

            var full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await using var stream = File.Create(full);
            encoder.Save(stream);
        }
        finally
        {
            Application.Current.Shutdown();
        }
    }

    /// <summary>
    /// Screenshot okna priamo z obrazovky: preview handler kreslí do natívneho okna iného procesu,
    /// ktoré RenderTargetBitmap nevidí.
    /// </summary>
    private static void SaveScreenRegion(Window window, string path)
    {
        window.Topmost = true;
        window.UpdateLayout();
        var hwnd = new WindowInteropHelper(window).Handle;
        GetWindowRect(hwnd, out var rect);
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        var screen = GetDC(IntPtr.Zero);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height);
        var old = SelectObject(memory, bitmap);
        try
        {
            BitBlt(memory, 0, 0, width, height, screen, rect.Left, rect.Top, 0x00CC0020 /* SRCCOPY */);
            SelectObject(memory, old);
            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            var full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            using var stream = File.Create(full);
            encoder.Save(stream);
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out ScreenRect rect);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dest, int x, int y, int width, int height, IntPtr src, int sx, int sy, int rop);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);

    // ---------------------------------------------------------------- vzhľad okna (DWM)

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void ApplyWindowTheme()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var dark = App.IsDark ? 1 : 0;
        DwmSetWindowAttribute(handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
        var round = 2;   // DWMWCP_ROUND: zaoblené rohy okna ako vo Windows 11
        DwmSetWindowAttribute(handle, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, sizeof(int));
        ApplyBackdrop(handle);
    }
}

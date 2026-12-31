using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Core.Search;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>
/// Hľadanie ako vo Finderi: písanie do poľa Hľadať (Ctrl+F) prepne obsah na výsledky z aktuálneho priečinka
/// a podpriečinkov (alebo z celého používateľského priečinka). Výber ukáže náhľad a cestu dole, dvojklik otvorí,
/// Ctrl+R / „Zobraziť v priečinku" prejde na položku. Esc hľadanie zruší. Ľavý panel → Štítky ukáže položky so štítkom.
/// </summary>
public partial class MainWindow
{
    private readonly ObservableCollection<FileSystemItem> _searchResults = new();
    private readonly DispatcherTimer _searchDelay = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private CancellationTokenSource? _searchCts;
    private bool _searchActive;
    private string? _searchFolder;
    private string? _searchTag;

    private void InitSearch()
    {
        SearchList.ItemsSource = _searchResults;
        _searchDelay.Tick += (_, _) =>
        {
            _searchDelay.Stop();
            StartSearch();
        };
    }

    /// <summary>Vybraná položka vo výsledkoch hľadania (ak je hľadanie zapnuté).</summary>
    private FileSystemItem? SearchSelection => _searchActive ? SearchList.SelectedItem as FileSystemItem : null;

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        var empty = SearchBox.Text.Length == 0;
        SearchPlaceholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        SearchClear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        _searchDelay.Stop();
        if (string.IsNullOrWhiteSpace(SearchBox.Text))
        {
            if (_searchActive && _searchTag is null) EndSearch(restoreFocus: false);
            return;
        }
        _searchTag = null;
        _savedSearchActive = null;
        _searchDelay.Start();
    }

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                EndSearch(restoreFocus: true);
                break;
            case Key.Enter:
                e.Handled = true;
                _searchDelay.Stop();
                StartSearch();
                break;
            case Key.Down when _searchActive && _searchResults.Count > 0:
                e.Handled = true;
                SearchList.SelectedIndex = Math.Max(0, SearchList.SelectedIndex);
                FocusSearchList();
                break;
        }
    }

    private void OnSearchClearClick(object sender, RoutedEventArgs e) => EndSearch(restoreFocus: true);

    private void FocusSearchBox()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnSearchScopeChanged(object sender, RoutedEventArgs e)
    {
        if (_searchActive && _searchTag is null) StartSearch();
    }

    /// <summary>Spustí (alebo znova spustí) hľadanie podľa textu a rozsahu.</summary>
    private void StartSearch()
    {
        var text = SearchBox.Text.Trim();
        var query = SearchQuery.Parse(text, _searchKind, _searchDate, MatchContents.IsChecked == true);
        if (query.IsEmpty) return;

        _searchFolder ??= _nav.CurrentPath;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var root = ScopeHome.IsChecked == true ? home : _searchFolder ?? home;
        if (VirtualPlaces.IsVirtual(root) || VirtualPlaces.IsUncServer(root)) root = home;   // Tento počítač, Sieť, Kôš: hľadať v domovskom priečinku
        ShowSearchHost();

        BeginResults(out var token);
        var search = new FileSearch(new Finder.Core.Remote.RemoteFolderProvider(new FileSystemProvider(), RemoteServers.Connections));
        var includeHidden = HiddenToggle.IsChecked == true;
        // Obsah v indexovanom priečinku: index Windows (aj Word, Excel, PDF). Inde (sieť, iné disky): text súborov bez indexu.
        var useIndex = query.Contents && query.Terms.Length > 0 && WindowsSearchIndex.IsLikelyIndexed(root);
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => SearchQuery.Parse(w).Terms.Length == 1).ToList();
        var queue = new ConcurrentQueue<FileSystemItem>();
        var done = false;
        // Len názvy a len ak Everything beží: výsledok je okamžitý aj pre celý disk. Inak sa prechádzajú priečinky.
        var tryEverything = App.Settings.UseEverything && !query.Contents && query.Terms.Length > 0 && !Finder.Core.Remote.RemotePath.IsRemote(root);
        var viaEverything = false;

        // Výsledky sa zbierajú mimo UI vlákna a pridávajú po dávkach (UI ostane plynulé aj pri tisíckach zhôd).
        var flush = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
        flush.Tick += (_, _) =>
        {
            if (token.IsCancellationRequested)
            {
                flush.Stop();
                return;
            }
            var count = 0;
            while (count < 500 && queue.TryDequeue(out var item))
            {
                _searchResults.Add(item);
                count++;
            }
            if (_searchResults.Count > 0 && SearchList.SelectedItem is null && App.Options.ScreenshotPath is not null)
                SearchList.SelectedIndex = 0;
            var finished = Volatile.Read(ref done) && queue.IsEmpty;
            UpdateStatus();
            SearchStatus.Text = finished ? ResultCount(_searchResults.Count) + (Volatile.Read(ref viaEverything) ? " · Everything" : "") : F("Hľadá sa… {0}", ResultCount(_searchResults.Count));
            SearchEmpty.Visibility = finished && _searchResults.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (finished) flush.Stop();
        };
        flush.Start();

        _ = Task.Run(async () =>
        {
            try
            {
                var indexed = useIndex ? await WindowsSearchIndex.QueryAsync(root, words, 5000, token) : null;
                if (indexed is not null)
                {
                    var now = DateTimeOffset.Now;
                    foreach (var path in indexed)
                    {
                        token.ThrowIfCancellationRequested();
                        if (ItemFromPath(path) is { } item && (includeHidden || !item.IsHidden) && query.MatchesFilters(item, now))
                            queue.Enqueue(item);
                    }
                }
                else if (tryEverything && await EverythingSearch.QueryAsync(root, query.Terms, token) is { } instant && instant.Total == instant.Paths.Count)
                {
                    Volatile.Write(ref viaEverything, true);
                    var now = DateTimeOffset.Now;
                    var count = 0;
                    foreach (var path in Finder.Core.Search.EverythingProtocol.Select(root, query, instant.Paths, includeHidden ? null : IsHiddenFolder))
                    {
                        token.ThrowIfCancellationRequested();
                        if (ItemFromPath(path) is not { } item || (!includeHidden && item.IsHidden) || !query.MatchesFilters(item, now)) continue;
                        queue.Enqueue(item);
                        if (++count >= 5000) break;
                    }
                }
                else
                {
                    await foreach (var item in search.SearchAsync(root, query, includeHidden, cancellationToken: token))
                        queue.Enqueue(item);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
            }
            finally
            {
                Volatile.Write(ref done, true);
            }
        }, token);
    }

    /// <summary>Ľavý panel → Štítky: položky so štítkom (rovnaký zoznam ako výsledky hľadania).</summary>
    private void ShowTagged(string tag)
    {
        _searchTag = tag;
        _searchDelay.Stop();
        SearchBox.TextChanged -= OnSearchTextChanged;
        SearchBox.Text = "";
        SearchPlaceholder.Visibility = Visibility.Visible;
        SearchClear.Visibility = Visibility.Visible;
        SearchBox.TextChanged += OnSearchTextChanged;

        ShowSearchHost();
        ScopeFolder.Visibility = ScopeHome.Visibility = Visibility.Collapsed;
        SetFilterVisibility(Visibility.Collapsed);
        BeginResults(out _);
        foreach (var path in App.Tags.PathsWith(tag))
            if (ItemFromPath(path) is { } item) _searchResults.Add(item);
        SearchStatus.Text = F("Štítok „{0}“ · {1}", T(tag), ResultCount(_searchResults.Count));
        SearchEmpty.Visibility = _searchResults.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateSidebarSelection();
    }

    private void BeginResults(out CancellationToken token)
    {
        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        token = _searchCts.Token;
        _searchResults.Clear();
        SearchEmpty.Visibility = Visibility.Collapsed;
        SearchStatus.Text = T("Hľadá sa…");
    }

    private void ShowSearchHost()
    {
        if (!_searchActive)
        {
            _searchActive = true;
            ColumnsScroll.Visibility = DetailsList.Visibility = IconsList.Visibility = GalleryHost.Visibility = Visibility.Collapsed;
            SearchHost.Visibility = Visibility.Visible;
            UpdateDualLayout();
        }
        ScopeFolder.Visibility = ScopeHome.Visibility = Visibility.Visible;
        SetFilterVisibility(Visibility.Visible);
        var folder = _searchFolder ?? _nav.CurrentPath;
        ScopeFolder.Content = folder is null ? T("Tento priečinok") : $"„{DisplayName(PathSegments.Split(folder)[^1])}“";
        UpdatePreview();
        BuildPathBar();
    }

    /// <summary>Zruší hľadanie a vráti zobrazenie priečinka.</summary>
    private void EndSearch(bool restoreFocus)
    {
        _searchCts?.Cancel();
        _searchDelay.Stop();
        _searchTag = null;
        SearchBox.TextChanged -= OnSearchTextChanged;
        SearchBox.Text = "";
        SearchBox.TextChanged += OnSearchTextChanged;
        SearchPlaceholder.Visibility = Visibility.Visible;
        SearchClear.Visibility = Visibility.Collapsed;
        if (!_searchActive) return;

        _searchActive = false;
        _searchFolder = null;
        ResetSearchFilters();
        _savedSearchActive = null;
        _searchResults.Clear();
        SearchHost.Visibility = Visibility.Collapsed;
        SearchEmpty.Visibility = Visibility.Collapsed;
        SetView(_view);
        UpdateStatus();
        UpdatePreview();
        BuildPathBar();
        UpdateSidebarSelection();
        if (restoreFocus) FocusColumn(_activeIndex);
    }

    private static string ResultCount(int count) => Plural(count, "{0} výsledok", "{0} výsledky", "{0} výsledkov");

    private void FocusSearchList() => Dispatcher.BeginInvoke(() =>
    {
        if (SearchList.SelectedItem is { } selected && SearchList.ItemContainerGenerator.ContainerFromItem(selected) is ListViewItem row) row.Focus();
        else SearchList.Focus();
    }, DispatcherPriority.Loaded);

    private void OnSearchSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateStatus();
        UpdatePreview();
        BuildPathBar();
        UpdateQuickLook();
    }

    private void OnSearchDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SearchSelection is { } item && e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(SearchList, source) is not null)
            OpenSearchResult(item);
    }

    private void OnSearchListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return;
        if (e.Key == Key.Enter && SearchSelection is { } item)
        {
            e.Handled = true;
            OpenSearchResult(item);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            EndSearch(restoreFocus: true);
        }
    }

    /// <summary>Priečinok: zruší hľadanie a otvorí ho (ako Finder). Súbor: otvorí v aplikácii.</summary>
    private void OpenSearchResult(FileSystemItem item)
    {
        if (!item.IsDirectory)
        {
            OpenItem(item);
            return;
        }
        EndSearch(restoreFocus: false);
        Navigate(() => _nav.OpenAsync(item.FullPath));
    }

    /// <summary>„Zobraziť v priečinku" (Ctrl+R): otvorí nadradený priečinok a vyberie položku.</summary>
    private void RevealInFolder(FileSystemItem item)
    {
        var parent = Path.GetDirectoryName(item.FullPath.TrimEnd('\\'));
        if (parent is null) return;
        EndSearch(restoreFocus: false);
        _activeIndex = 0;
        _focusActiveAfterChange = true;
        _resetViewColumn = true;
        _ = RunAsync(async () =>
        {
            await _nav.OpenAsync(parent);
            var match = _nav.Columns[0].Items.FirstOrDefault(i => SamePath(i.FullPath, item.FullPath));
            if (match is not null)
            {
                _focusActiveAfterChange = true;
                await _nav.SelectAsync(0, match);
            }
        });
    }

    private void OnSearchContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (SearchSelection is not { } item)
        {
            e.Handled = true;
            return;
        }
        SearchList.ContextMenu = SelectedItems is { Count: > 1 } many ? BuildMultiMenu(many)
            : BuildItemMenu(item, Path.GetDirectoryName(item.FullPath) ?? item.FullPath);
    }

    // ---------------------------------------------------------------- filtre a uložené hľadania

    private FileKind? _searchKind;
    private DateRange _searchDate;

    private void SetFilterVisibility(Visibility visibility) =>
        SearchFilterSeparator.Visibility = MatchName.Visibility = MatchContents.Visibility = KindFilterButton.Visibility =
            DateFilterButton.Visibility = SaveSearchButton.Visibility = visibility;

    private void ResetSearchFilters()
    {
        _searchKind = null;
        _searchDate = DateRange.Any;
        MatchName.IsChecked = true;
        UpdateFilterButtons();
    }

    /// <summary>Malé písmeno uprostred vety (nemčina má podstatné mená s veľkým).</summary>
    private static string Lower(string text) => Loc.Language == "de" ? text : text.ToLower(Sk);

    private void UpdateFilterButtons()
    {
        KindFilterButton.Content = F("Druh: {0} ▾", _searchKind is { } k ? Lower(FileKinds.Title(k)) : T("všetko"));
        DateFilterButton.Content = F("Zmenené: {0} ▾", Lower(SearchQuery.Title(_searchDate)));
    }

    private void OnKindFilterClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Add(string title, FileKind? kind)
        {
            var item = Item(title, null, () =>
            {
                _searchKind = kind;
                UpdateFilterButtons();
                StartSearch();
            });
            item.IsChecked = _searchKind == kind;
            menu.Items.Add(item);
        }
        Add(T("Všetko"), null);
        menu.Items.Add(new Separator());
        foreach (var kind in Enum.GetValues<FileKind>().Where(k => k != FileKind.Other)) Add(FileKinds.Title(kind), kind);
        menu.IsOpen = true;
    }

    private void OnDateFilterClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var range in Enum.GetValues<DateRange>())
        {
            var item = Item(SearchQuery.Title(range), null, () =>
            {
                _searchDate = range;
                UpdateFilterButtons();
                StartSearch();
            });
            item.IsChecked = _searchDate == range;
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    /// <summary>Uložiť hľadanie: objaví sa v ľavom paneli (pod Obľúbenými) a klik ho spustí znova, ako inteligentný priečinok.</summary>
    private void OnSaveSearchClick(object sender, RoutedEventArgs e)
    {
        var text = SearchBox.Text.Trim();
        if (SearchQuery.Parse(text, _searchKind, _searchDate).IsEmpty) return;
        var suggested = text.Length > 0 ? text : _searchKind is { } k ? FileKinds.Title(k) : T("Hľadanie");
        var name = RenameDialog.Ask(this, suggested, isDirectory: true, title: T("Uložiť hľadanie"), label: T("Názov v ľavom paneli:"), okText: T("Uložiť"));
        if (name is null) return;
        App.Settings.SavedSearches.RemoveAll(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        App.Settings.SavedSearches.Add(new SavedSearch
        {
            Name = name,
            Text = text,
            Root = ScopeHome.IsChecked == true ? null : _searchFolder,
            Contents = MatchContents.IsChecked == true,
            Kind = _searchKind?.ToString(),
            Modified = _searchDate == DateRange.Any ? null : _searchDate.ToString(),
        });
        App.Settings.Save();
        BuildSidebar();
    }

    private void RunSavedSearch(SavedSearch saved)
    {
        if (_searchActive) EndSearch(restoreFocus: false);
        _searchFolder = saved.Root is { } root && (VirtualPlaces.IsVirtual(root) || Directory.Exists(root)) ? root : null;
        _searchKind = Enum.TryParse<FileKind>(saved.Kind, out var kind) ? kind : null;
        _searchDate = Enum.TryParse<DateRange>(saved.Modified, out var date) ? date : DateRange.Any;
        UpdateFilterButtons();

        SearchBox.TextChanged -= OnSearchTextChanged;
        SearchBox.Text = saved.Text;
        SearchPlaceholder.Visibility = saved.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchClear.Visibility = Visibility.Visible;
        SearchBox.TextChanged += OnSearchTextChanged;

        // Rozsah a názov/obsah bez opakovaného spustenia (Checked volá StartSearch len pri aktívnom hľadaní).
        if (_searchFolder is null) ScopeHome.IsChecked = true;
        else ScopeFolder.IsChecked = true;
        if (saved.Contents) MatchContents.IsChecked = true;
        else MatchName.IsChecked = true;
        StartSearch();
        _savedSearchActive = saved.Name;
        UpdateSidebarSelection();
    }

    /// <summary>Názov uloženého hľadania, ktoré je práve zobrazené (zvýraznenie v ľavom paneli).</summary>
    private string? _savedSearchActive;

    /// <summary>Položka zo zadanej cesty (štítky, výsledky indexu). Null, ak neexistuje alebo je neprístupná.</summary>
    private static bool IsHiddenFolder(string path)
    {
        try
        {
            return File.GetAttributes(path).HasFlag(FileAttributes.Hidden);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static FileSystemItem? ItemFromPath(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                var info = new DirectoryInfo(path);
                return new FileSystemItem(info.Name.Length > 0 ? info.Name : path, path, true, 0, info.LastWriteTimeUtc,
                    info.Attributes.HasFlag(FileAttributes.Hidden), Attributes: (int)info.Attributes);
            }
            if (File.Exists(path))
            {
                var info = new FileInfo(path);
                return new FileSystemItem(info.Name, path, false, info.Length, info.LastWriteTimeUtc,
                    info.Attributes.HasFlag(FileAttributes.Hidden), Attributes: (int)info.Attributes);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return null;
    }
}

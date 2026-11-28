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
        var query = SearchBox.Text.Trim();
        if (query.Length == 0) return;

        _searchFolder ??= _nav.CurrentPath;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var root = ScopeHome.IsChecked == true ? home : _searchFolder ?? home;
        if (VirtualPlaces.IsVirtual(root) || VirtualPlaces.IsUncServer(root)) root = home;   // Tento počítač, Sieť, Kôš: hľadať v domovskom priečinku
        ShowSearchHost();

        BeginResults(out var token);
        var search = new FileSearch(new FileSystemProvider());
        var includeHidden = HiddenToggle.IsChecked == true;
        var queue = new ConcurrentQueue<FileSystemItem>();
        var done = false;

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
            SearchStatus.Text = finished ? ResultCount(_searchResults.Count) : $"Hľadá sa… {ResultCount(_searchResults.Count)}";
            SearchEmpty.Visibility = finished && _searchResults.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (finished) flush.Stop();
        };
        flush.Start();

        _ = Task.Run(async () =>
        {
            try
            {
                await foreach (var item in search.SearchAsync(root, query, includeHidden, cancellationToken: token))
                    queue.Enqueue(item);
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
        BeginResults(out _);
        foreach (var path in App.Tags.PathsWith(tag))
        {
            try
            {
                if (Directory.Exists(path))
                {
                    var info = new DirectoryInfo(path);
                    _searchResults.Add(new FileSystemItem(info.Name.Length > 0 ? info.Name : path, path, true, 0, info.LastWriteTimeUtc));
                }
                else if (File.Exists(path))
                {
                    var info = new FileInfo(path);
                    _searchResults.Add(new FileSystemItem(info.Name, path, false, info.Length, info.LastWriteTimeUtc));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
        SearchStatus.Text = $"Štítok „{tag}“ · {ResultCount(_searchResults.Count)}";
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
        SearchStatus.Text = "Hľadá sa…";
    }

    private void ShowSearchHost()
    {
        if (!_searchActive)
        {
            _searchActive = true;
            ColumnsScroll.Visibility = DetailsList.Visibility = IconsList.Visibility = GalleryHost.Visibility = Visibility.Collapsed;
            SearchHost.Visibility = Visibility.Visible;
        }
        ScopeFolder.Visibility = ScopeHome.Visibility = Visibility.Visible;
        var folder = _searchFolder ?? _nav.CurrentPath;
        ScopeFolder.Content = folder is null ? "Tento priečinok" : $"„{DisplayName(PathSegments.Split(folder)[^1])}“";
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

    private static string ResultCount(int count) => count switch
    {
        1 => "1 výsledok",
        >= 2 and <= 4 => $"{count} výsledky",
        _ => $"{count} výsledkov",
    };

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
}

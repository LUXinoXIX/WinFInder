using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Finder.Core.Models;
using Finder.Core.Storage;

namespace FinderApp;

/// <summary>
/// „Čo zaberá miesto" (tlačidlo Miesto v druhom riadku lišty): obsah priečinka od najväčšieho s podielom, dvojklik vojde
/// dovnútra. Druhá záložka ukáže najväčšie súbory v celom strome. Okno nič nemaže, len ukáže položku vo Findri.
/// Počíta <see cref="DiskUsage"/> na pozadí, jeden prechod stačí pre všetky podpriečinky.
/// </summary>
public partial class DiskUsageWindow : Window
{
    private const double BarFullWidth = 134;   // stĺpec 150 mínus okraje

    /// <summary>Riadok zoznamu.</summary>
    public sealed record Row(string Name, string? Path, string Detail, bool IsDirectory, double BarWidth, string SizeText, string PercentText, FileSystemItem? Item)
    {
        internal UsageEntry? Entry { get; init; }
    }

    private readonly string _root;
    private readonly Action<FileSystemItem> _reveal;
    private CancellationTokenSource? _cts;
    private UsageResult? _result;
    private UsageEntry? _folder;

    /// <summary>Prvé počítanie (screenshoty naň čakajú).</summary>
    internal Task Loading { get; }

    public DiskUsageWindow(Window owner, string root, Action<FileSystemItem> reveal)
    {
        if (Loc.IsRightToLeft) FlowDirection = FlowDirection.RightToLeft;
        InitializeComponent();
        Owner = owner;
        _root = root;
        _reveal = reveal;
        // Ako Quick Look: softvérové vykresľovanie, aby sa okno v Parallels nevykreslilo čierne.
        SourceInitialized += (_, _) =>
        {
            if (PresentationSource.FromVisual(this) is System.Windows.Interop.HwndSource source)
                source.CompositionTarget.RenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape && (e.Key != Key.W || Keyboard.Modifiers != ModifierKeys.Control)) return;
            e.Handled = true;
            Close();
        };
        Closed += (_, _) => _cts?.Cancel();
        Loading = ScanAsync();
    }

    private static string FolderName(string path) => Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } name ? name : path;

    private async Task ScanAsync()
    {
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        var keep = _folder?.Path ?? _root;
        List.ItemsSource = null;
        UpButton.IsEnabled = FoldersTab.IsEnabled = FilesTab.IsEnabled = false;
        RefreshButton.Content = T("Zrušiť");
        FolderText.Text = FolderName(_root);
        PathText.Text = _root;
        TotalText.Text = CountText.Text = BusyFolder.Text = NoteText.Text = "";
        BusyText.Text = T("Počíta sa…");
        BusyPanel.Visibility = Visibility.Visible;
        var progress = new Progress<UsageProgress>(p =>
        {
            if (cts != _cts || cts.IsCancellationRequested || _result is not null) return;
            BusyText.Text = T("Počíta sa…") + " " + MainWindow.FormatSize(p.Size) + " · " + FileCount(p.Files);
            BusyFolder.Text = p.Folder;
        });
        _result = null;
        try
        {
            var result = await DiskUsage.ScanAsync(_root, progress, cts.Token);
            if (cts != _cts) return;
            _result = result;
            _folder = Find(result.Root, keep) ?? result.Root;
            BusyPanel.Visibility = Visibility.Collapsed;
            FoldersTab.IsEnabled = FilesTab.IsEnabled = true;
            ShowRows();
        }
        catch (OperationCanceledException)
        {
            if (cts != _cts) return;
            BusyText.Text = T("Počítanie sa zrušilo.");
            BusyFolder.Text = "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (cts != _cts) return;
            BusyText.Text = ex.Message;
            BusyFolder.Text = "";
        }
        RefreshButton.Content = T("Spočítať znova");
        _cts = null;
    }

    /// <summary>Po novom počítaní ostať v tom istom priečinku.</summary>
    private static UsageEntry? Find(UsageEntry entry, string path)
    {
        while (!entry.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
        {
            var next = entry.Children.FirstOrDefault(c => c.IsDirectory && (path + Path.DirectorySeparatorChar)
                .StartsWith(Path.TrimEndingDirectorySeparator(c.Path) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            if (next is null) return null;
            entry = next;
        }
        return entry;
    }

    private static string FileCount(int count) => Plural(count, "{0} súbor", "{0} súbory", "{0} súborov");

    private void ShowRows(UsageEntry? select = null)
    {
        if (_result is not { } result || _folder is not { } folder) return;
        var files = FilesTab.IsChecked == true;
        if (files) folder = result.Root;
        FolderText.Text = FolderName(folder.Path);
        PathText.Text = folder.Path;
        TotalText.Text = MainWindow.FormatSize(folder.Size);
        CountText.Text = FileCount(folder.Files);
        UpButton.IsEnabled = !files && folder.Parent is not null;

        var entries = files ? result.LargestFiles : folder.Children;
        var largest = Math.Max(1, Math.Max(entries.Count == 0 ? 0 : entries[0].Size, files ? 0 : folder.OtherSize));
        var rows = entries.Select(e => MakeRow(e.Name, e, e.Size,
            files ? Path.GetRelativePath(result.Root.Path, Path.GetDirectoryName(e.Path)!) is var where && where == "." ? FolderName(result.Root.Path) : where
                : e.IsDirectory ? FileCount(e.Files) : "")).ToList();
        if (!files && folder.OtherFiles > 0)
        {
            var other = MakeRow(T("Ostatné menšie súbory"), null, folder.OtherSize, FileCount(folder.OtherFiles));
            var index = rows.FindIndex(r => r.Entry!.Size < folder.OtherSize);
            rows.Insert(index < 0 ? rows.Count : index, other);
        }
        List.ItemsSource = rows;
        List.SelectedItem = rows.FirstOrDefault(r => r.Entry is not null && r.Entry == select) ?? rows.FirstOrDefault();
        if (List.SelectedItem is { } selected) List.ScrollIntoView(selected);
        Dispatcher.BeginInvoke(() =>
        {
            if (List.SelectedItem is { } item && List.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem container) container.Focus();
        }, System.Windows.Threading.DispatcherPriority.Loaded);

        var notes = new List<string>();
        if (result.OnlineOnly > 0) notes.Add(Plural(result.OnlineOnly, "{0} súbor je len online a miesto nezaberá.", "{0} súbory sú len online a miesto nezaberajú.", "{0} súborov je len online a miesto nezaberá."));
        if (result.Skipped > 0) notes.Add(Plural(result.Skipped, "Do {0} priečinka sa nedalo pozrieť.", "Do {0} priečinkov sa nedalo pozrieť.", "Do {0} priečinkov sa nedalo pozrieť."));
        NoteText.Text = notes.Count > 0 ? string.Join(" ", notes) : files ? "" : T("Dvojklik na priečinok ukáže, čo je v ňom.");

        Row MakeRow(string name, UsageEntry? entry, long size, string detail)
        {
            var share = folder.Size == 0 ? 0 : (double)size / folder.Size;
            return new Row(name, entry?.Path, detail, entry is { IsDirectory: true }, Math.Max(size > 0 ? 2 : 0, BarFullWidth * size / largest), MainWindow.FormatSize(size),
                share is > 0 and < 0.01 ? "< 1 %" : share.ToString("0 %", Loc.Culture),
                entry is null ? null : new FileSystemItem(entry.Name, entry.Path, entry.IsDirectory, entry.Size, DateTimeOffset.MinValue)) { Entry = entry };
        }
    }

    private void Enter(Row? row)
    {
        if (row?.Entry is { IsDirectory: true } entry)
        {
            _folder = entry;
            ShowRows();
        }
        else if (row?.Item is not null)
        {
            Reveal(row);
        }
    }

    private void GoUp()
    {
        if (!UpButton.IsEnabled || _folder is not { Parent: { } parent } from) return;
        _folder = parent;
        ShowRows(from);
    }

    private void Reveal(Row? row)
    {
        if (row?.Item is { } item) _reveal(item);
    }

    private void OnUpClick(object sender, RoutedEventArgs e) => GoUp();
    private void OnTabClick(object sender, RoutedEventArgs e) => ShowRows();
    private void OnRevealClick(object sender, RoutedEventArgs e) => Reveal(List.SelectedItem as Row);
    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => RevealButton.IsEnabled = List.SelectedItem is Row { Item: not null };

    private void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        if (_cts is { } running) running.Cancel();
        else _ = ScanAsync();
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(List, source) is ListBoxItem { DataContext: Row row }) Enter(row);
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Right)
        {
            if (e.Key == Key.Right && List.SelectedItem is not Row { IsDirectory: true }) return;
            e.Handled = true;
            Enter(List.SelectedItem as Row);
        }
        else if (e.Key is Key.Back or Key.Left)
        {
            e.Handled = true;
            GoUp();
        }
    }

    /// <summary>Screenshot v CI: záložka Najväčšie súbory.</summary>
    internal void ShowLargestFiles()
    {
        FilesTab.IsChecked = true;
        ShowRows();
    }
}

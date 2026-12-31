using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Finder.Core.Models;
using Finder.Core.Storage;

namespace FinderApp;

/// <summary>Nadpis skupiny rovnakých súborov.</summary>
public sealed record DuplicateHeader(string Name, string WastedText)
{
    public bool IsHeader => true;
}

/// <summary>Jeden súbor zo skupiny.</summary>
public sealed class DuplicateRow(DuplicateGroup group, DuplicateFile file, string root) : CheckRow
{
    public bool IsHeader => false;
    public DuplicateFile File { get; } = file;
    public string Name => File.Name;
    public string Folder { get; } = Path.GetRelativePath(root, Path.GetDirectoryName(file.Path)!) is var where && where == "." ? root : where;
    public string DateText { get; } = MainWindow.FormatDate(file.Modified);
    public FileSystemItem Item { get; } = new(file.Name, file.Path, false, file.Size, file.Modified);
    internal DuplicateGroup Group { get; } = group;
}

/// <summary>
/// „Duplikáty" (druhý riadok lišty): súbory s rovnakým obsahom po skupinách, od tých, ktoré zaberajú najviac navyše.
/// Na začiatku nie je vybrané nič. Z každej skupiny vždy ostane aspoň jeden súbor, pred zmazaním sa to overí ešte raz na disku
/// (<see cref="DuplicateFinder.SafeToDelete"/>). Maže hlavné okno do Koša, takže funguje Späť.
/// </summary>
public partial class DuplicatesWindow : ToolWindow
{
    private readonly string _root;
    private readonly Action<FileSystemItem> _reveal;
    private readonly Func<IReadOnlyList<string>, Task> _delete;
    private List<DuplicateGroup> _groups = [];
    private List<DuplicateRow> _rows = [];
    private bool _updating;

    public DuplicatesWindow(Window owner, string root, Action<FileSystemItem> reveal, Func<IReadOnlyList<string>, Task> delete)
    {
        InitializeComponent();
        Owner = owner;
        _root = root;
        _reveal = reveal;
        _delete = delete;
        FolderText.Text = FolderName(root);
        PathText.Text = root;
        Loading = ScanAsync();
    }

    /// <summary>Priečinky programov: rovnaké súbory v nich nie sú kópie na zmazanie.</summary>
    private static string[] ProgramFolders() => new[]
    {
        Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData,
    }.Select(Environment.GetFolderPath).Where(p => p.Length > 0).ToArray();

    private async Task ScanAsync()
    {
        var cts = Running = new CancellationTokenSource();
        _groups = [];
        ShowRows();
        RefreshButton.Content = T("Zrušiť");
        TotalText.Text = CountText.Text = NoteText.Text = "";
        BusyText.Text = T("Hľadajú sa súbory…");
        BusyPanel.Visibility = Visibility.Visible;
        var progress = new Progress<DuplicateProgress>(p =>
        {
            if (cts != Running || cts.IsCancellationRequested) return;
            BusyText.Text = (p.ToCompare == 0 ? T("Hľadajú sa súbory…") : T("Porovnáva sa obsah…")) + " " + FileCount(p.Files);
            BusyBar.Visibility = p.ToCompare == 0 ? Visibility.Collapsed : Visibility.Visible;
            BusyBar.Value = p.ToCompare == 0 ? 0 : (double)p.Compared / p.ToCompare;
        });
        try
        {
            var result = await DuplicateFinder.ScanAsync(_root, ProgramFolders(), progress, cts.Token);
            Running = null;
            _groups = result.Groups.ToList();
            BusyText.Text = T("Žiadne duplikáty sa nenašli.");
            ShowRows();
            var notes = new List<string>();
            if (_groups.Count > 0) notes.Add(T("Z každej skupiny vždy ostane aspoň jeden súbor."));
            if (result.OnlineOnly > 0) notes.Add(Plural(result.OnlineOnly, "{0} súbor je len online, preto sa neporovnal.", "{0} súbory sú len online, preto sa neporovnali.", "{0} súborov je len online, preto sa neporovnali."));
            if (result.Skipped > 0) notes.Add(Plural(result.Skipped, "{0} položka sa nedala prečítať.", "{0} položky sa nedali prečítať.", "{0} položiek sa nedalo prečítať."));
            NoteText.Text = string.Join(" ", notes);
        }
        catch (OperationCanceledException)
        {
            BusyText.Text = T("Hľadanie sa zrušilo.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BusyText.Text = ex.Message;
        }
        Running = null;
        BusyBar.Visibility = Visibility.Collapsed;
        RefreshButton.Content = T("Hľadať znova");
    }

    private void ShowRows()
    {
        var selected = _rows.Where(r => r.IsChecked).Select(r => r.File.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var items = new List<object>();
        _rows = [];
        foreach (var group in _groups)
        {
            items.Add(new DuplicateHeader(
                Plural(group.Files.Count, "{0} rovnaký súbor", "{0} rovnaké súbory", "{0} rovnakých súborov") + " · " + F("každý {0}", MainWindow.FormatSize(group.Size)),
                F("navyše {0}", MainWindow.FormatSize(group.Wasted))));
            foreach (var file in group.Files)
            {
                var row = new DuplicateRow(group, file, _root) { CheckedChanged = _ => OnCheckedChanged() };
                _rows.Add(row);
                items.Add(row);
            }
        }
        _updating = true;
        foreach (var row in _rows) row.IsChecked = selected.Contains(row.File.Path);
        _updating = false;
        List.ItemsSource = items;
        BusyPanel.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TotalText.Text = items.Count == 0 ? "" : F("Navyše {0}", MainWindow.FormatSize(_groups.Sum(g => g.Wasted)));
        CountText.Text = items.Count == 0 ? "" : Plural(_groups.Count, "{0} skupina", "{0} skupiny", "{0} skupín");
        OnCheckedChanged();
    }

    /// <summary>Posledný nevybraný súbor skupiny sa vybrať nedá.</summary>
    private void OnCheckedChanged()
    {
        if (_updating) return;
        foreach (var group in _rows.GroupBy(r => r.Group))
        {
            var free = group.Count(r => !r.IsChecked);
            foreach (var row in group) row.CanCheck = row.IsChecked || free > 1;
        }
        var selected = _rows.Where(r => r.IsChecked).ToList();
        SelectedText.Text = selected.Count == 0 ? "" : F("Vybrané: {0} · {1}", FileCount(selected.Count), MainWindow.FormatSize(selected.Sum(r => r.File.Size)));
        DeleteButton.IsEnabled = selected.Count > 0;
        SelectButton.IsEnabled = _rows.Count > 0;
        SelectButton.Content = selected.Count > 0 ? T("Zrušiť výber") : T("Vybrať všetky okrem najstarších");
    }

    /// <summary>V každej skupine ostane prvý (najstarší) súbor nevybraný.</summary>
    internal void SelectCopies()
    {
        _updating = true;
        foreach (var row in _rows) row.IsChecked = false;
        foreach (var row in _rows) row.CanCheck = true;
        foreach (var row in _rows) row.IsChecked = row.File != row.Group.Files[0];
        _updating = false;
        OnCheckedChanged();
    }

    private void OnSelectClick(object sender, RoutedEventArgs e)
    {
        if (!_rows.Any(r => r.IsChecked))
        {
            SelectCopies();
            return;
        }
        _updating = true;
        foreach (var row in _rows) row.IsChecked = false;
        _updating = false;
        OnCheckedChanged();
    }

    private async void OnDeleteClick(object sender, RoutedEventArgs e) => await DeleteSelectedAsync();

    internal async Task DeleteSelectedAsync()
    {
        var selected = _rows.Where(r => r.IsChecked).Select(r => r.File.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (selected.Count == 0 || !IsEnabled) return;
        var groups = _groups;
        IsEnabled = false;
        try
        {
            var safe = await Task.Run(() => DuplicateFinder.SafeToDelete(groups, selected));
            if (safe.Count > 0) await _delete(safe);
            _groups = await Task.Run(() => groups.Select(g => g with { Files = g.Files.Where(f => File.Exists(f.Path)).ToList() }).Where(g => g.Files.Count > 1).ToList());
            if (safe.Count < selected.Count) NoteText.Text = T("Niektoré súbory sa medzitým zmenili, preto ostali na mieste.");
        }
        finally
        {
            IsEnabled = true;
        }
        BusyText.Text = T("Žiadne ďalšie duplikáty.");
        if (_groups.Count == 0 && NoteText.Text == T("Z každej skupiny vždy ostane aspoň jeden súbor.")) NoteText.Text = "";
        ShowRows();
    }

    private void Reveal(DuplicateRow? row)
    {
        if (row is not null) _reveal(row.Item);
    }

    private void OnRevealClick(object sender, RoutedEventArgs e) => Reveal(List.SelectedItem as DuplicateRow);
    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => RevealButton.IsEnabled = List.SelectedItem is DuplicateRow;

    private void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        if (Running is { } running) running.Cancel();
        else _ = ScanAsync();
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(List, source) is ListBoxItem { DataContext: DuplicateRow row }
            && !CompareWindow.IsInCheckBox(source)) Reveal(row);
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (List.SelectedItem is not DuplicateRow row || e.Key is not (Key.Space or Key.Enter)) return;
        e.Handled = true;
        if (e.Key == Key.Space) row.IsChecked = !row.IsChecked;
        else Reveal(row);
    }
}

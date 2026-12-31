using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Finder.Core.Models;
using Finder.Core.Storage;

namespace FinderApp;

/// <summary>Údaje o položke na jednej strane.</summary>
public sealed record CompareCell(string Text, string Detail, bool Newer, bool Missing);

public sealed class CompareRow(CompareEntry entry) : CheckRow
{
    public CompareEntry Entry { get; } = entry;
    public string Name { get; } = Path.GetFileName(entry.RelativePath);
    public string Folder { get; } = Path.GetDirectoryName(entry.RelativePath) ?? "";
    public CompareCell Left { get; } = Cell(entry.Left, entry.Kind == CompareKind.LeftNewer);
    public CompareCell Right { get; } = Cell(entry.Right, entry.Kind == CompareKind.RightNewer);
    public FileSystemItem Item { get; } = MakeItem(entry.Left ?? entry.Right!);

    private static FileSystemItem MakeItem(CompareSide side) => new(Path.GetFileName(side.Path), side.Path, side.IsDirectory, side.Size, side.Modified);

    private static CompareCell Cell(CompareSide? side, bool newer) => side is null
        ? new CompareCell(T("chýba"), "", false, true)
        : new CompareCell(MainWindow.FormatDate(side.Modified) + (newer ? " · " + T("novší") : ""), side.IsDirectory ? T("Priečinok") : MainWindow.FormatSize(side.Size), newer, false);
}

/// <summary>
/// „Porovnať" (druhý riadok lišty): čo v jednom z dvoch priečinkov chýba alebo je iné. Zaškrtnuté položky sa dajú skopírovať na druhú
/// stranu; novší súbor sa starším neprepíše a nič sa nemaže. Namiesto „vľavo/vpravo" sa píše názov priečinka (platí aj pri písaní sprava).
/// </summary>
public partial class CompareWindow : ToolWindow
{
    private readonly string _left;
    private readonly string _right;
    private readonly string _leftName;
    private readonly string _rightName;
    private readonly Action<FileSystemItem> _reveal;
    private readonly Func<IReadOnlyList<(string Path, string Folder, string Name)>, Task> _copy;
    private List<CompareRow> _rows = [];
    private bool _updating;

    public CompareWindow(Window owner, string left, string right, Action<FileSystemItem> reveal, Func<IReadOnlyList<(string Path, string Folder, string Name)>, Task> copy)
    {
        InitializeComponent();
        Owner = owner;
        (_left, _right, _reveal, _copy) = (left, right, reveal, copy);
        (_leftName, _rightName) = (FolderName(left), FolderName(right));
        LeftName.Text = _leftName;
        RightName.Text = _rightName;
        LeftPath.Text = left;
        RightPath.Text = right;
        // Dva priečinky s rovnakým názvom (Fotky na disku a na zálohe) rozlíši celá cesta.
        if (_leftName.Equals(_rightName, StringComparison.OrdinalIgnoreCase)) (_leftName, _rightName) = (left, right);
        // Hebrejčina a arabčina: značka smeru za latinským názvom, inak sa úvodzovka a počet v zátvorke prehodia.
        if (Loc.IsRightToLeft) (_leftName, _rightName) = (_leftName + "\u200F", _rightName + "\u200F");
        Loading = ScanAsync();
    }

    internal static bool IsInCheckBox(DependencyObject source)
    {
        for (var current = source; current is Visual; current = VisualTreeHelper.GetParent(current))
            if (current is CheckBox) return true;
        return false;
    }

    private async Task ScanAsync()
    {
        var cts = Running = new CancellationTokenSource();
        _rows = [];
        ShowRows();
        RefreshButton.Content = T("Zrušiť");
        NoteText.Text = "";
        BusyText.Text = T("Porovnáva sa…");
        BusyPanel.Visibility = Visibility.Visible;
        var progress = new Progress<CompareProgress>(p =>
        {
            if (cts == Running && !cts.IsCancellationRequested) BusyText.Text = T("Porovnáva sa…") + " " + FileCount(p.Files);
        });
        try
        {
            var result = await FolderCompare.CompareAsync(_left, _right, progress, cts.Token);
            Running = null;
            _rows = result.Entries.Select(e => new CompareRow(e)
            {
                CheckedChanged = _ => OnCheckedChanged(),
                CanCheck = e.CanCopy(toRight: true) || e.CanCopy(toRight: false),
            }).ToList();
            BusyText.Text = T("Priečinky sú rovnaké.");
            AllTab.IsChecked = true;
            ShowRows();
            var notes = new List<string> { Plural(result.Same, "{0} rovnaký súbor", "{0} rovnaké súbory", "{0} rovnakých súborov") + "." };
            if (_rows.Count > 0) notes.Add(T("Novší súbor sa starším nikdy neprepíše."));
            if (result.Skipped > 0) notes.Add(Plural(result.Skipped, "Do {0} priečinka sa nedalo pozrieť.", "Do {0} priečinkov sa nedalo pozrieť.", "Do {0} priečinkov sa nedalo pozrieť."));
            NoteText.Text = string.Join(" ", notes);
        }
        catch (OperationCanceledException)
        {
            BusyText.Text = T("Porovnanie sa zrušilo.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BusyText.Text = ex.Message;
        }
        Running = null;
        RefreshButton.Content = T("Porovnať znova");
    }

    private static bool IsDifferent(CompareRow row) => row.Entry.Kind is not (CompareKind.OnlyLeft or CompareKind.OnlyRight);

    private void ShowRows()
    {
        SetTab(AllTab, T("Všetko"), _rows.Count);
        SetTab(MissingRightTab, F("Chýba v „{0}“", _rightName), _rows.Count(r => r.Entry.Kind == CompareKind.OnlyLeft));
        SetTab(MissingLeftTab, F("Chýba v „{0}“", _leftName), _rows.Count(r => r.Entry.Kind == CompareKind.OnlyRight));
        SetTab(DifferentTab, T("Líši sa"), _rows.Count(IsDifferent));
        List.ItemsSource = Visible().ToList();
        BusyPanel.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        OnCheckedChanged();

        static void SetTab(RadioButton tab, string text, int count)
        {
            tab.Content = new TextBlock { Text = $"{text} ({count.ToString(Loc.Culture)})", MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis };
            tab.IsEnabled = count > 0;
        }
    }

    private IEnumerable<CompareRow> Visible() =>
        MissingRightTab.IsChecked == true ? _rows.Where(r => r.Entry.Kind == CompareKind.OnlyLeft)
        : MissingLeftTab.IsChecked == true ? _rows.Where(r => r.Entry.Kind == CompareKind.OnlyRight)
        : DifferentTab.IsChecked == true ? _rows.Where(IsDifferent)
        : _rows;

    /// <summary>Kopíruje sa len to, čo je zaškrtnuté a zároveň vidno v otvorenej záložke.</summary>
    private List<CompareEntry> Selected(bool toRight) => Visible().Where(r => r.IsChecked && r.Entry.CanCopy(toRight)).Select(r => r.Entry).ToList();

    private void OnCheckedChanged()
    {
        if (_updating) return;
        SetButton(ToRightButton, _rightName, Selected(toRight: true).Count);
        SetButton(ToLeftButton, _leftName, Selected(toRight: false).Count);
        SelectButton.IsEnabled = _rows.Count > 0;
        SelectButton.Content = Visible().Any(r => r.IsChecked) ? T("Zrušiť výber") : T("Vybrať všetko");

        static void SetButton(Button button, string folder, int count)
        {
            var text = F("Kopírovať do „{0}“", folder);
            button.ToolTip = text;
            button.Content = new TextBlock { Text = count > 0 ? $"{text} ({count.ToString(Loc.Culture)})" : text, TextTrimming = TextTrimming.CharacterEllipsis };
            button.IsEnabled = count > 0;
        }
    }

    internal void Check(Func<CompareEntry, bool> which)
    {
        _updating = true;
        foreach (var row in Visible()) row.IsChecked = which(row.Entry);
        _updating = false;
        OnCheckedChanged();
    }

    private void OnSelectClick(object sender, RoutedEventArgs e)
    {
        var clear = Visible().Any(r => r.IsChecked);
        Check(_ => !clear);
    }

    private async void OnToRightClick(object sender, RoutedEventArgs e) => await CopyAsync(toRight: true);
    private async void OnToLeftClick(object sender, RoutedEventArgs e) => await CopyAsync(toRight: false);

    internal async Task CopyAsync(bool toRight)
    {
        var target = toRight ? _right : _left;
        var items = Selected(toRight).Select(e => ((toRight ? e.Left : e.Right)!.Path, Path.GetDirectoryName(Path.Combine(target, e.RelativePath))!, Path.GetFileName(e.RelativePath))).ToList();
        if (items.Count == 0 || !IsEnabled) return;
        IsEnabled = false;
        try
        {
            await _copy(items);
        }
        finally
        {
            IsEnabled = true;
        }
        await ScanAsync();   // čo sa skopírovalo, zo zoznamu zmizne
    }

    private void Reveal(CompareRow? row)
    {
        if (row is not null) _reveal(row.Item);
    }

    private void OnTabClick(object sender, RoutedEventArgs e) => ShowRows();

    private void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        if (Running is { } running) running.Cancel();
        else _ = ScanAsync();
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(List, source) is ListBoxItem { DataContext: CompareRow row }
            && !IsInCheckBox(source)) Reveal(row);
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (List.SelectedItem is not CompareRow row || e.Key is not (Key.Space or Key.Enter)) return;
        e.Handled = true;
        if (e.Key == Key.Space) row.IsChecked = !row.IsChecked;
        else Reveal(row);
    }
}

using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>
/// Premenovanie priamo v riadku ako vo Finderi: klik na názov už vybranej položky (a chvíľu počkať), alebo F2.
/// Enter potvrdí, Esc zruší, klik inam potvrdí. Nový priečinok / súbor sa hneď ponúkne na premenovanie.
/// Zmena šírky stĺpcov: ťahať okraj (úchyt dole), Alt = všetky stĺpce, dvojklik = podľa najdlhšieho názvu.
/// </summary>
public partial class MainWindow
{
    private const double DefaultColumnWidth = 230;
    private const double MinColumnWidth = 120;
    private const double MaxColumnWidth = 900;

    private readonly DispatcherTimer _renameDelay = new();
    private (ItemsControl List, FileSystemItem Item)? _pendingRename;
    private TextBox? _renameBox;
    private double _defaultColumnWidth = DefaultColumnWidth;

    [DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    private void InitRename()
    {
        // Ako Finder: premenovanie začne až po uplynutí času dvojkliku (dvojklik otvára).
        _renameDelay.Interval = TimeSpan.FromMilliseconds(GetDoubleClickTime() + 80);
        _renameDelay.Tick += (_, _) =>
        {
            _renameDelay.Stop();
            if (_pendingRename is { } pending && ReferenceEquals(SelectedItemOf(pending.List), pending.Item))
                BeginInlineRename(pending.List, pending.Item);
            _pendingRename = null;
        };
    }

    private static object? SelectedItemOf(ItemsControl list) => (list as Selector)?.SelectedItem;

    /// <summary>Klik na názov už vybranej položky v aktívnom zozname spustí (s oneskorením) premenovanie.</summary>
    private void OnListPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _renameDelay.Stop();
        _pendingRename = null;
        if (sender is not ItemsControl list || e.OriginalSource is not DependencyObject source) return;
        if (e.ClickCount != 1 || Keyboard.Modifiers != ModifierKeys.None || !IsActive) return;
        if (source is not TextBlock { Name: "NameText" }) return;
        if (ItemsControl.ContainerFromElement(list, source) is not FrameworkElement { DataContext: FileSystemItem item }) return;
        if (!ReferenceEquals(SelectedItemOf(list), item) || !list.IsKeyboardFocusWithin) return;

        _pendingRename = (list, item);
        _renameDelay.Start();
    }

    /// <summary>F2: v riadku, ak to zobrazenie vie; inak dialóg.</summary>
    private void Rename(FileSystemItem item)
    {
        if (InArchive(item.FullPath, isFolder: false, quiet: true)) return;   // v ZIP sa nepremenúva (ani pomalým klikom)
        var list = _searchActive ? SearchList
            : _view == ViewMode.Columns ? (ItemsControl?)_vms.FirstOrDefault(v => v.Items.Contains(item))?.List
            : AltList;
        if (list is not null && BeginInlineRename(list, item)) return;

        var name = RenameDialog.Ask(this, item.Name, item.IsDirectory);
        if (name is not null && name != item.Name) _ = CommitRenameAsync(item, name);
    }

    private bool BeginInlineRename(ItemsControl list, FileSystemItem item)
    {
        EndInlineRename(commit: true);
        if (list.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement container) return false;
        var box = FindNamed<TextBox>(container, "NameEdit");
        var text = FindNamed<TextBlock>(container, "NameText");
        if (box is null) return false;

        _renameBox = box;
        box.Tag = item;
        box.Text = item.Name;
        box.Visibility = Visibility.Visible;
        if (text is not null) text.Visibility = Visibility.Hidden;
        box.PreviewKeyDown += OnRenameKeyDown;
        box.LostKeyboardFocus += OnRenameLostFocus;
        Dispatcher.BeginInvoke(() =>
        {
            box.Focus();
            var stem = item.IsDirectory ? item.Name.Length : Path.GetFileNameWithoutExtension(item.Name).Length;
            box.Select(0, stem > 0 ? stem : item.Name.Length);
        }, DispatcherPriority.Input);
        return true;
    }

    private void OnRenameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            EndInlineRename(commit: true);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            EndInlineRename(commit: false);
        }
    }

    private void OnRenameLostFocus(object sender, KeyboardFocusChangedEventArgs e) => EndInlineRename(commit: true);

    private void EndInlineRename(bool commit)
    {
        if (_renameBox is not { } box) return;
        _renameBox = null;
        box.PreviewKeyDown -= OnRenameKeyDown;
        box.LostKeyboardFocus -= OnRenameLostFocus;
        box.Visibility = Visibility.Collapsed;
        if (box.Parent is Panel panel)
            foreach (var text in panel.Children.OfType<TextBlock>().Where(t => t.Name == "NameText")) text.Visibility = Visibility.Visible;

        var item = box.Tag as FileSystemItem;
        var name = box.Text.Trim();
        var refocus = box.IsKeyboardFocusWithin;
        if (refocus) FocusCurrentList();
        if (!commit || item is null || name.Length == 0 || name == item.Name) return;
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            ShowError(T("Názov nesmie obsahovať znaky \\ / : * ? \" < > |"));
            return;
        }
        _ = CommitRenameAsync(item, name);
    }

    private void FocusCurrentList()
    {
        if (_searchActive) FocusSearchList();
        else if (_view == ViewMode.Columns) FocusColumn(_activeIndex);
        else FocusAltView();
    }

    /// <summary>Premenuje cez IFileOperation, prenesie štítky a znova vyberie premenovanú položku.</summary>
    private async Task CommitRenameAsync(FileSystemItem item, string name)
    {
        var folder = Path.GetDirectoryName(item.FullPath)!;
        if (Finder.Core.Remote.RemotePath.IsRemote(folder))
        {
            if (await RenameRemoteAsync(folder, new[] { (item.Name, name) }) && !_searchActive) await SelectByNameAsync(folder, name, rename: false);
            return;
        }
        bool done;
        // Premenovanie priečinka so sledovaným podpriečinkom by Windows odmietol: sledovanie uvoľniť (pozri RunShellAsync).
        var windows = Application.Current.Windows.OfType<MainWindow>().ToList();
        foreach (var window in windows) window.ReleaseFileHandles();
        try
        {
            done = await ShellOperations.RenameAsync(Hwnd, item.FullPath, name);
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowError(ex.Message);
            return;
        }
        finally
        {
            foreach (var window in windows) window.WatchColumns();
        }
        if (!done) return;
        RecordRenamed(item.FullPath, Path.Combine(folder, name));
        PathsMoved(new[] { (item.FullPath, Path.Combine(folder, name)) });
        if (_searchActive)
        {
            var index = _searchResults.IndexOf(item);
            if (index >= 0) _searchResults[index] = item with { Name = name, FullPath = Path.Combine(folder, name) };
            return;
        }
        await SelectByNameAsync(folder, name, rename: false);
    }

    /// <summary>Obnoví stĺpce a vyberie položku podľa názvu v priečinku (po vytvorení / premenovaní). Voliteľne hneď premenovanie.</summary>
    private async Task SelectByNameAsync(string folder, string name, bool rename)
    {
        await RunAsync(RefreshPanesAsync);
        var index = -1;
        for (var i = 0; i < _nav.Columns.Count; i++)
            if (SamePath(_nav.Columns[i].Path, folder)) index = i;
        if (index < 0) return;
        var match = Find();
        if (match is null && _nav.FilterPath is not null)
        {
            _nav.SetFilter(null);   // nová položka nesmie ostať skrytá filtrom
            match = Find();
        }
        if (match is null) return;

        SetActiveColumn(index);
        if (_view != ViewMode.Columns) _viewColumn = index;
        _focusActiveAfterChange = true;
        await RunAsync(() => _nav.SelectAsync(index, match));
        if (!rename) return;

        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        var selected = _nav.Columns.Count > index ? _nav.Columns[index].Selected : null;
        if (selected is null) return;
        ItemsControl? list = _view == ViewMode.Columns ? _vms.ElementAtOrDefault(index)?.List : AltList;
        if (list is not null) BeginInlineRename(list, selected);

        // Na serveri môžu byť vedľa seba „Readme" aj „readme": najprv presná zhoda.
        FileSystemItem? Find()
        {
            var names = _nav.Columns.ElementAtOrDefault(index)?.Items;
            return names?.FirstOrDefault(i => i.Name == name) ?? names?.FirstOrDefault(i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static T? FindNamed<T>(DependencyObject root, string name) where T : FrameworkElement
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T element && element.Name == name) return element;
            if (FindNamed<T>(child, name) is { } found) return found;
        }
        return null;
    }

    // ---------------------------------------------------------------- šírka stĺpcov

    private double WidthFor(PaneState pane, int index) =>
        index < pane.ColumnWidths.Count && pane.ColumnWidths[index] > 0 ? pane.ColumnWidths[index] : _defaultColumnWidth;

    /// <summary>Posledný stĺpec vyplní miesto po náhľad (alebo druhý panel), ostatné majú svoju šírku.</summary>
    private void FillColumns(PaneView view)
    {
        var vms = view.Vms;
        var fill = ColumnLayout.LastColumnFill(view.Scroll.ActualWidth, vms.Select(v => v.Width).ToList(), VisualTreeHelper.GetDpi(this).DpiScaleX);
        for (var i = 0; i < vms.Count; i++) vms[i].Fill = i == vms.Count - 1 ? fill : 0;
    }

    private void RememberWidth(int index, double width)
    {
        while (_tab.ColumnWidths.Count <= index) _tab.ColumnWidths.Add(0);
        _tab.ColumnWidths[index] = width;
    }

    private void OnColumnResizeDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ColumnVM vm }) return;
        // Roztiahnutý posledný stĺpec sa dá len rozšíriť; užší by nechal prázdny pás.
        var current = Math.Max(vm.Width, vm.Fill);
        var min = Math.Max(MinColumnWidth, vm.Fill);
        var width = Math.Clamp(current + e.HorizontalChange, min, Math.Max(min, MaxColumnWidth));
        if (width == current) return;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            // Alt (vo Finderi Option): všetky stĺpce rovnako, aj nové.
            _defaultColumnWidth = width;
            _tab.ColumnWidths.Clear();
            foreach (var column in _vms) column.Width = width;
        }
        else
        {
            vm.Width = width;
            RememberWidth(vm.Index, width);
        }
        FillColumns(ActivePane);
    }

    /// <summary>Dvojklik na úchyt: šírka podľa najdlhšieho názvu (Alt = všetky stĺpce).</summary>
    private void OnColumnResizeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ColumnVM vm }) return;
        e.Handled = true;
        var all = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        foreach (var column in all ? _vms.ToList() : new List<ColumnVM> { vm })
        {
            column.Width = FitWidth(column);
            RememberWidth(column.Index, column.Width);
        }
        FillColumns(ActivePane);
    }

    private double FitWidth(ColumnVM vm)
    {
        var typeface = new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double widest = 0;
        foreach (var item in vm.Items.Take(5000))
        {
            var text = new FormattedText(item.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, FontSize, Brushes.Black, dpi);
            widest = Math.Max(widest, text.WidthIncludingTrailingWhitespace);
        }
        // ikona 27 + okraje riadku 30 + šípka/štítky/oblak 36 + posuvník 12
        return Math.Clamp(Math.Ceiling(widest + 105), MinColumnWidth, MaxColumnWidth);
    }
}

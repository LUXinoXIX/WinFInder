using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Finder.Core.Models;
using Finder.Core.Operations;
using Finder.Core.Remote;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Operácie so súbormi so Späť (Ctrl+Z) a pustenie súborov na priečinok / stĺpec (ako vo Finderi):
/// na tom istom disku presun, inak kópia; Ctrl kópia, Shift presun, Alt odkaz. Podržanie nad priečinkom ho otvorí.
/// Všetko ide cez IFileOperation (ShellOperations); Späť je vlastný zásobník tejto relácie.
/// </summary>
public partial class MainWindow
{
    /// <summary>Späť je spoločné pre všetky okná (ako vo Finderi): Ctrl+Z v ktoromkoľvek okne vráti poslednú operáciu.</summary>
    private static readonly UndoStack _undo = new();
    private FrameworkElement? _dropHighlight;
    private DropHighlightAdorner? _dropAdorner;
    private DispatcherTimer? _springTimer;
    private ListBoxItem? _springRow;
    private string? _dropCheckedFolder;
    private bool _dropFolderReadOnly;

    // ---------------------------------------------------------------- operácie so záznamom pre Späť

    private static Task<HashSet<string>> NamesAsync(string folder) => Task.Run(() =>
    {
        try
        {
            return new HashSet<string>(Directory.EnumerateFileSystemEntries(folder).Select(p => Path.GetFileName(p)!),
                StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    });

    /// <summary>Spustí operáciu, ktorá v <paramref name="folder"/> vytvorí položky, a zapíše ich pre Späť.</summary>
    private async Task RecordCreatedAsync(string folder, string verb, Func<Task<bool>> operation)
    {
        var before = await NamesAsync(folder);
        await RunShellAsync(operation);
        var after = await NamesAsync(folder);
        _undo.Push(new Created(UndoStack.Added(folder, before, after), verb));
    }

    /// <summary>Vráti true, ak kópia dobehla celá (false = používateľ ju zrušil alebo nastala chyba).</summary>
    private async Task<bool> CopyIntoAsync(IReadOnlyList<string> paths, string folder)
    {
        if (AnyRemote(paths, folder)) return (await TransferAsync(paths, folder, move: false)).Count == paths.Count;
        var done = false;
        var plan = HasSameNames(paths) ? await PlanAsync(paths, folder) : null;
        await RecordCreatedAsync(folder, T("Kopírovať"), async () => done = plan is null
            ? await ShellOperations.CopyAsync(Hwnd, paths, folder)
            : await ShellOperations.CopyAsAsync(Hwnd, plan));
        return done;
    }

    /// <param name="fromShelf">Presun zo zásobníka: presunuté položky zo zásobníka zmiznú (inak v ňom ostanú s novou cestou).</param>
    private async Task MoveIntoAsync(IReadOnlyList<string> paths, string folder, bool fromShelf = false)
    {
        if (AnyRemote(paths, folder))
        {
            var transferred = await TransferAsync(paths, folder, move: true);
            if (fromShelf) App.Shelf.RemoveTree(transferred);
            return;
        }
        var plan = HasSameNames(paths) ? await PlanAsync(paths, folder) : null;
        await RunShellAsync(() => plan is null
            ? ShellOperations.MoveAsync(Hwnd, paths, folder)
            : ShellOperations.MoveAsAsync(Hwnd, plan));
        var targets = plan?.Select(p => (From: p.Path, To: Path.Combine(folder, p.Name)))
                      ?? paths.Select(p => (From: p, To: Path.Combine(folder, Path.GetFileName(p.TrimEnd('\\')))));
        var moved = await Task.Run(() => targets.Where(m => !Path.Exists(m.From) && Path.Exists(m.To)).ToList());
        if (fromShelf) App.Shelf.RemoveTree(moved.Select(m => m.From));
        PathsMoved(moved);
        _undo.Push(new Moved(moved));
    }

    /// <summary>Rovnaký názov z rôznych priečinkov (zásobník, výsledky hľadania): v cieli by sa položky prepísali navzájom.</summary>
    private static bool HasSameNames(IReadOnlyList<string> paths) =>
        paths.Select(p => Path.GetFileName(p.TrimEnd('\\'))).Distinct(StringComparer.OrdinalIgnoreCase).Count() < paths.Count;

    private static async Task<List<(string Path, string Folder, string Name)>> PlanAsync(IReadOnlyList<string> paths, string folder)
    {
        var existing = await NamesAsync(folder);
        return await Task.Run(() => FileShelf.Plan(paths.Select(p => new ShelfItem(p, Directory.Exists(p))), folder, existing)
            .Select(p => (p.Path, folder, p.Name)).ToList());
    }

    /// <summary>Súbory zmenili miesto alebo názov: štítky a zásobník idú s nimi.</summary>
    private static void PathsMoved(IReadOnlyCollection<(string From, string To)> moves)
    {
        foreach (var (from, to) in moves)
        {
            App.Tags.Move(from, to);
            App.FolderStyles.Move(from, to);
        }
        App.Shelf.Relocate(moves);
    }

    private async Task LinkIntoAsync(IReadOnlyList<string> paths, string folder)
    {
        var created = new List<string>();
        await RunShellAsync(async () =>
        {
            foreach (var path in paths) created.Add(await ShellOperations.CreateShortcutAsync(path, folder));
            return true;
        });
        _undo.Push(new Created(created, T("Vytvoriť odkaz")));
    }

    private void RecordRenamed(string from, string to) => _undo.Push(new Renamed(from, to));

    private void RecordRecycled(string path)
    {
        if (!Path.Exists(path) && !path.StartsWith(@"\\", StringComparison.Ordinal)) _undo.Push(new Recycled(new[] { path }));
    }

    /// <summary>Späť a Opakovať idú po jednom: rýchle Ctrl+Z, Ctrl+Y počká, kým predchádzajúce skončí.</summary>
    private static readonly SemaphoreSlim UndoGate = new(1, 1);

    /// <summary>Ctrl+Z: vráti poslednú operáciu.</summary>
    private async Task UndoAsync()
    {
        await UndoGate.WaitAsync();
        try
        {
            if (_undo.Pop() is not { } change) return;
            await PerformAsync(UndoStack.Inverse(change));
            _undo.PushUndone(await ConfirmAsync(change, applied: false));
        }
        finally
        {
            UndoGate.Release();
        }
    }

    /// <summary>Ctrl+Y (aj Ctrl+Shift+Z ako na Macu): zopakuje naposledy vrátenú operáciu.</summary>
    private async Task RedoAsync()
    {
        await UndoGate.WaitAsync();
        try
        {
            if (_undo.PopRedo() is not { } change) return;
            await PerformAsync(UndoStack.Inverse(UndoStack.Inverse(change)));
            _undo.PushRedone(await ConfirmAsync(change, applied: true));
        }
        finally
        {
            UndoGate.Release();
        }
    }

    /// <summary>Čo sa podľa disku naozaj vykonalo. Obnovenie z Koša môže dobehnúť o chvíľu neskôr, preto viac pokusov.</summary>
    private static async Task<FileChange?> ConfirmAsync(FileChange change, bool applied)
    {
        for (var attempt = 0; ; attempt++)
        {
            var done = await Task.Run(() => UndoStack.Confirm(change, applied, Path.Exists));
            if (done is not null || attempt == 4) return done;
            await Task.Delay(200);
        }
    }

    /// <summary>Vykoná krok Späť / Opakovať: presun, premenovanie, do Koša (<see cref="Recycled"/>) alebo z Koša (<see cref="Created"/>).</summary>
    private async Task PerformAsync(FileChange action)
    {
        try
        {
            switch (action)
            {
                case Moved back:
                    var items = back.Items.Where(i => Path.Exists(i.From))
                        .Select(i => (i.From, Path.GetDirectoryName(i.To)!, Path.GetFileName(i.To))).ToList();
                    if (items.Count > 0) await RunShellAsync(() => ShellOperations.MoveAsAsync(Hwnd, items));
                    PathsMoved(back.Items.ToList());
                    break;
                case Renamed back when Path.Exists(back.From):
                    await RunShellAsync(() => ShellOperations.RenameAsync(Hwnd, back.From, Path.GetFileName(back.To)));
                    PathsMoved(new[] { (back.From, back.To) });
                    break;
                case Recycled remove:
                    var existing = remove.OriginalPaths.Where(Path.Exists).ToList();
                    if (existing.Count > 0) await RunShellAsync(() => ShellOperations.DeleteAsync(Hwnd, existing));
                    App.Shelf.RemoveTree(await Task.Run(() => existing.Where(p => !Path.Exists(p)).ToList()));
                    break;
                case Rotated back:
                    await RunShellAsync(async () =>
                    {
                        foreach (var path in back.Paths.Where(File.Exists)) await ImageActions.RotateAsync(path, back.Clockwise);
                        return true;
                    });
                    break;
                case Created restore:
                    var physical = await Task.Run(() => restore.Paths.Select(VirtualFolderProvider.FindRecycled).OfType<string>().ToList());
                    if (physical.Count == 0)
                    {
                        ShowError(T("Položku sa v Koši nepodarilo nájsť, takže sa nedá vrátiť."));
                        break;
                    }
                    await VirtualFolderProvider.RecycleBinVerbAsync(Hwnd, physical, "undelete");
                    await RunAsync(RefreshPanesAsync);
                    break;
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException)
        {
            ShowError(ex.Message);
        }
    }

    /// <summary>„Späť: …" a „Opakovať: …" do kontextového menu (prázdne miesto), ak je čo vrátiť alebo zopakovať.</summary>
    private void AddUndoItem(ContextMenu menu)
    {
        if (_undo.Peek is { } last) menu.Items.Add(Item(F("Späť: {0}", last.Title), "Ctrl+Z", () => _ = UndoAsync(), ""));
        if (_undo.PeekRedo is { } next) menu.Items.Add(Item(F("Opakovať: {0}", next.Title), "Ctrl+Y", () => _ = RedoAsync(), "\uE7A6"));
    }

    // ---------------------------------------------------------------- pustenie súborov (drop)

    private void InitDropTargets()
    {
        foreach (var target in new UIElement[] { ColumnsScroll, ColumnsScroll2, LeftViews.DetailsList, LeftViews.IconsList, RightViews.DetailsList, RightViews.IconsList })
        {
            target.AllowDrop = true;
            target.DragOver += OnItemsDragOver;
            target.DragLeave += (_, _) => ClearDropState();
            target.Drop += OnItemsDrop;
        }
    }

    /// <summary>Kam by sa pustilo: priečinok pod myšou (riadok), inak priečinok stĺpca / zobrazenia. Prvok na zvýraznenie.</summary>
    private (string Folder, FrameworkElement Highlight, ListBoxItem? FolderRow)? DropTargetUnder(object source)
    {
        ListBoxItem? row = null;
        for (var node = source as DependencyObject; node is not null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is ListBoxItem { DataContext: FileSystemItem item } r && row is null)
            {
                row = r;
                if (item.IsDirectory) return (item.FullPath, r, r);
            }
            if (node is ListBox { Tag: ColumnVM vm } columnList) return (vm.Column.Path, columnList, null);
            if (node is ListBox list && _tab.Panes.FirstOrDefault(p => ReferenceEquals(AltListOf(p), list)) is { } pane)
                return ShownPath(pane) is { } shown ? (shown, list, null) : null;
        }
        return null;
    }

    private static IReadOnlyList<string>? DroppedFiles(IDataObject data) =>
        data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files ? files : RemotePathsIn(data);

    private DropAction DropActionFor(DragEventArgs e, string folder, IReadOnlyList<string> files)
    {
        // DragOver chodí často: kontrolu disku (ZIP, Kôš) robiť len raz pre cieľ.
        if (!string.Equals(_dropCheckedFolder, folder, StringComparison.OrdinalIgnoreCase))
        {
            _dropCheckedFolder = folder;
            _dropFolderReadOnly = ReadOnlyPlace(folder, isFolder: true) is not null || InArchive(folder, isFolder: true, quiet: true);
        }
        if (_dropFolderReadOnly) return DropAction.None;
        var keys = e.KeyStates;
        var action = DropRules.Decide(files, folder, (keys & DragDropKeyStates.ControlKey) != 0,
            (keys & DragDropKeyStates.ShiftKey) != 0, (keys & DragDropKeyStates.AltKey) != 0);
        // Zdroj (napr. iný program) nemusí dovoliť presun: potom kópia.
        if (action == DropAction.Move && (e.AllowedEffects & DragDropEffects.Move) == 0) action = DropAction.Copy;
        if (action == DropAction.Copy && (e.AllowedEffects & DragDropEffects.Copy) == 0) action = DropAction.None;
        return action;
    }

    private void OnItemsDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (DroppedFiles(e.Data) is not { } files || DropTargetUnder(e.OriginalSource) is not { } target)
        {
            ClearDropState();
            return;
        }
        var action = DropActionFor(e, target.Folder, files);
        e.Effects = action switch
        {
            DropAction.Move => DragDropEffects.Move,
            DropAction.Copy => DragDropEffects.Copy,
            DropAction.Link => DragDropEffects.Link,
            _ => DragDropEffects.None,
        };
        SetDropHighlight(action == DropAction.None ? null : target.Highlight);
        SpringLoad(target.FolderRow);
    }

    private async void OnItemsDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        ClearDropState();
        if (DroppedFiles(e.Data) is not { } files || DropTargetUnder(e.OriginalSource) is not { } target) return;
        var action = DropActionFor(e, target.Folder, files);
        switch (action)
        {
            case DropAction.Move: await MoveIntoAsync(files, target.Folder, fromShelf: e.Data.GetDataPresent(ShelfDragFormat)); break;
            case DropAction.Copy: await CopyIntoAsync(files, target.Folder); break;
            case DropAction.Link: await LinkIntoAsync(files, target.Folder); break;
        }
    }

    private void SetDropHighlight(FrameworkElement? element)
    {
        if (ReferenceEquals(element, _dropHighlight)) return;
        if (_dropAdorner is not null && _dropHighlight is not null)
            AdornerLayer.GetAdornerLayer(_dropHighlight)?.Remove(_dropAdorner);
        _dropAdorner = null;
        _dropHighlight = element;
        if (element is null || AdornerLayer.GetAdornerLayer(element) is not { } layer) return;
        _dropAdorner = new DropHighlightAdorner(element, (Brush)FindResource("FinderAccentBrush"));
        layer.Add(_dropAdorner);
    }

    /// <summary>Ako „spring-loaded folders" vo Finderi: podržanie nad priečinkom počas ťahania ho otvorí v ďalšom stĺpci.</summary>
    private void SpringLoad(ListBoxItem? row)
    {
        if (ReferenceEquals(row, _springRow)) return;
        _springRow = row;
        _springTimer ??= CreateSpringTimer();
        _springTimer.Stop();
        if (row is not null && ItemsControl.ItemsControlFromItemContainer(row) is ListBox { Tag: ColumnVM }) _springTimer.Start();
    }

    private DispatcherTimer CreateSpringTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_springRow is not { DataContext: FileSystemItem item } row) return;
            if (ItemsControl.ItemsControlFromItemContainer(row) is ListBox { Tag: ColumnVM vm })
                _ = RunAsync(() => NavOf(vm).SelectAsync(vm.Index, item));
        };
        return timer;
    }

    private void ClearDropState()
    {
        _dropCheckedFolder = null;
        SetDropHighlight(null);
        SpringLoad(null);
    }

    /// <summary>Zvýraznenie cieľa pustenia: zaoblený rámik vo farbe zvýraznenia.</summary>
    private sealed class DropHighlightAdorner : Adorner
    {
        private readonly Pen _pen;
        private readonly Brush _fill;

        public DropHighlightAdorner(UIElement adorned, Brush accent) : base(adorned)
        {
            IsHitTestVisible = false;
            _pen = new Pen(accent, 2);
            _pen.Freeze();
            var fill = accent.Clone();
            fill.Opacity = 0.12;
            fill.Freeze();
            _fill = fill;
        }

        protected override void OnRender(DrawingContext drawing)
        {
            var size = AdornedElement.RenderSize;
            drawing.DrawRoundedRectangle(_fill, _pen, new Rect(1, 1, Math.Max(0, size.Width - 2), Math.Max(0, size.Height - 2)), 5, 5);
        }
    }
}

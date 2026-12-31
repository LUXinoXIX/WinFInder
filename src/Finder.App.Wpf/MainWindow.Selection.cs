using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Finder.Core.Models;
using Finder.Core.Operations;
using Finder.Core.Remote;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>
/// Výber viacerých položiek (Ctrl/Shift + klik, Shift + šípky, Ctrl+A) ako vo Finderi: v stĺpcoch zmiznú stĺpce vpravo,
/// náhľad ukáže počet a akcie (Kopírovať, Zmazať, Komprimovať, Premenovať N položiek, štítky, ťahanie) platia pre všetky.
/// </summary>
public partial class MainWindow
{
    /// <summary>Všetky vybrané položky v aktívnom zobrazení (žiadna, jedna alebo viac).</summary>
    private IReadOnlyList<FileSystemItem> SelectedItems
    {
        get
        {
            if (_searchActive) return SearchList.SelectedItems.OfType<FileSystemItem>().ToList();
            if (_activeIndex >= 0 && _activeIndex < _nav.Columns.Count && _nav.Columns[_activeIndex].MultiSelection is { } many)
                return many;
            return ActiveItem is { } one ? new[] { one } : Array.Empty<FileSystemItem>();
        }
    }

    /// <summary>Výber v zozname má viac položiek: pošle ho do modelu (stĺpce vpravo sa zrušia).</summary>
    private bool TrySelectMany(Selector selector, int columnIndex, SelectionChangedEventArgs e)
    {
        if (selector is not ListBox list || list.SelectedItems.Count < 2) return false;
        var items = list.SelectedItems.OfType<FileSystemItem>().ToList();
        if (items.Count < 2) return false;
        var primary = e.AddedItems.OfType<FileSystemItem>().LastOrDefault() ?? _nav.Columns[columnIndex].Selected;
        SetActiveColumn(columnIndex);
        _ = RunAsync(() => _nav.SelectManyAsync(columnIndex, items, primary));
        return true;
    }

    private static bool SameSelection(Selector selector, IReadOnlyList<FileSystemItem> wanted)
    {
        if (selector is ListBox { SelectionMode: not SelectionMode.Single } list)
        {
            var current = list.SelectedItems.OfType<FileSystemItem>().ToList();
            return current.Count == wanted.Count && wanted.All(current.Contains);
        }
        return Equals(selector.SelectedItem, wanted.Count == 0 ? null : wanted[^1]);
    }

    private static void SetSelection(Selector selector, IReadOnlyList<FileSystemItem> wanted)
    {
        if (wanted.Count > 1 && selector is ListBox { SelectionMode: not SelectionMode.Single } list)
        {
            list.SelectedItems.Clear();
            foreach (var item in wanted) list.SelectedItems.Add(item);
            return;
        }
        selector.SelectedItem = wanted.Count == 0 ? null : wanted[^1];
    }

    // ---------------------------------------------------------------- akcie pre viac položiek

    private static void SetClipboard(IReadOnlyList<FileSystemItem> items, bool cut)
    {
        if (items.Count == 0) return;
        var data = FileData(items.Select(i => i.FullPath).ToList());
        data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
        Clipboard.SetDataObject(data, copy: true);
    }

    private static void CopyAsPath(IReadOnlyList<FileSystemItem> items)
    {
        if (items.Count > 0) Clipboard.SetText(string.Join(Environment.NewLine, items.Select(i => PathForClipboard(i.FullPath))));
    }

    private async Task DeleteAsync(IReadOnlyList<FileSystemItem> items)
    {
        if (items.Count == 1)
        {
            await DeleteAsync(items[0]);
            return;
        }
        if (items.Count == 0) return;
        if (AnyRemote(items.Select(i => i.FullPath)))
        {
            await DeleteRemoteAsync(items);
            return;
        }
        if (items.Any(i => VirtualFolderProvider.IsInRecycleBin(i.FullPath)))
        {
            foreach (var item in items) await RecycleBinVerbAsync(item, "delete");
            return;
        }
        if (items.Any(i => InArchive(i.FullPath, isFolder: false))) return;
        var paths = items.Select(i => i.FullPath).ToList();
        await RunShellAsync(() => ShellOperations.DeleteAsync(Hwnd, paths));
        var gone = await Task.Run(() => paths.Where(p => !Path.Exists(p)).ToList());
        if (gone.Count == 0) return;
        if (!gone[0].StartsWith(@"\\", StringComparison.Ordinal)) _undo.Push(new Recycled(gone));
        foreach (var path in gone)
        {
            App.Tags.Remove(path);
            App.FolderStyles.Remove(path);
        }
        App.Shelf.RemoveTree(gone);
        if (_searchActive)
            foreach (var item in items.Where(i => gone.Contains(i.FullPath)).ToList()) _searchResults.Remove(item);
    }

    /// <summary>Komprimovať výber do jedného ZIP (cez „Komprimovaný priečinok" Windowsu, ako Prieskumník).</summary>
    private Task CompressAsync(IReadOnlyList<FileSystemItem> items)
    {
        if (items.Any(i => NotOnServer(i.FullPath))) return Task.CompletedTask;
        if (items.Count == 1) return CompressAsync(items[0]);
        var zipTarget = ShellOperations.GetSendToTargets()
            .FirstOrDefault(t => t.Path.EndsWith(".ZFSendToTarget", StringComparison.OrdinalIgnoreCase));
        if (zipTarget is null)
        {
            ShowError(T("Komprimovaný priečinok (ZIP) sa v systéme nenašiel."));
            return Task.CompletedTask;
        }
        var paths = items.Select(i => i.FullPath).ToList();
        return RunShellAsync(async () =>
        {
            await ShellOperations.SendToAsync(Hwnd, zipTarget.Path, paths);
            return true;
        });
    }

    /// <summary>Štítok pre všetky vybrané: ak ho majú všetky, odstráni sa; inak sa pridá tým, ktoré ho nemajú.</summary>
    private static void ToggleTag(IReadOnlyList<FileSystemItem> items, string tag)
    {
        var all = items.All(i => App.Tags.Has(i.FullPath, tag));
        foreach (var item in items)
            if (App.Tags.Has(item.FullPath, tag) == all) App.Tags.Toggle(item.FullPath, tag);
    }

    /// <summary>F2 alebo menu pri viacerých položkách: Premenovať N položiek… (ako Finder).</summary>
    private static async Task<IReadOnlyList<DateTime>> RenameDatesAsync(IReadOnlyList<FileSystemItem> items)
    {
        var dates = new List<DateTime>(items.Count);
        foreach (var item in items)
        {
            var photo = !item.IsDirectory && IsRealFolderPath(item.FullPath) && Finder.Core.Models.FileKinds.Of(item) == Finder.Core.Models.FileKind.Image
                ? await ShellProperties.PhotoDateAsync(item.FullPath) : null;
            dates.Add(photo ?? item.Modified.LocalDateTime);
        }
        return dates;
    }

    private async Task RenameManyAsync(IReadOnlyList<FileSystemItem> items)
    {
        if (items.Count == 0) return;
        if (items.Any(i => InArchive(i.FullPath, isFolder: false) || VirtualFolderProvider.IsInRecycleBin(i.FullPath))) return;
        var folder = Path.GetDirectoryName(items[0].FullPath);
        if (folder is null || items.Any(i => !SamePath(Path.GetDirectoryName(i.FullPath) ?? "", folder))) return;

        var names = items.Select(i => i.Name).ToList();
        var dirs = items.Select(i => i.IsDirectory).ToList();
        var siblings = _nav.Columns.FirstOrDefault(c => SamePath(c.Path, folder))?.AllItems.Select(i => i.Name).ToList()
                       ?? new List<string>();
        if (BatchRenameDialog.Ask(this, names, dirs, siblings, () => RenameDatesAsync(items)) is not { } newNames) return;

        var changes = items.Zip(newNames)
            .Where(p => p.First.Name != p.Second)
            .Select(p => (From: p.First.FullPath, To: Path.Combine(folder, p.Second)))
            .ToList();
        if (changes.Count == 0) return;
        if (RemotePath.IsRemote(folder))
        {
            await RenameRemoteAsync(folder, items.Zip(newNames).Where(p => p.First.Name != p.Second).Select(p => (p.First.Name, p.Second)).ToList());
            return;
        }

        // Výmena názvov medzi vybranými (A→B, B→A): najprv dočasné názvy, potom cieľové.
        var targets = new HashSet<string>(changes.Select(c => c.To), StringComparer.OrdinalIgnoreCase);
        var collide = changes.Any(c => targets.Contains(c.From));
        if (collide)
        {
            var temp = changes.Select((c, i) => (c.From, folder, $"~finder-rename-{Environment.ProcessId}-{i}{Path.GetExtension(c.From)}")).ToList();
            await RunShellAsync(() => ShellOperations.MoveAsAsync(Hwnd, temp));
            var final = temp.Select((t, i) => (Path.Combine(folder, t.Item3), folder, Path.GetFileName(changes[i].To))).ToList();
            await RunShellAsync(() => ShellOperations.MoveAsAsync(Hwnd, final));
        }
        else
        {
            await RunShellAsync(() => ShellOperations.MoveAsAsync(Hwnd,
                changes.Select(c => (c.From, folder, Path.GetFileName(c.To))).ToList()));
        }

        var done = await Task.Run(() => changes.Where(c => Path.Exists(c.To) && (!Path.Exists(c.From) || targets.Contains(c.From))).ToList());
        PathsMoved(done);
        _undo.Push(new Moved(done));
    }

    /// <summary>Kontextové menu pre viac vybraných položiek.</summary>
    private ContextMenu BuildMultiMenu(IReadOnlyList<FileSystemItem> items)
    {
        if (AnyRemote(items.Select(i => i.FullPath))) return BuildRemoteMenu(items);
        var menu = new ContextMenu();
        var count = ItemCount(items.Count);
        var inBin = items.Any(i => VirtualFolderProvider.IsInRecycleBin(i.FullPath));

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 2, 2, 4) };
        if (!inBin)
        {
            row.Children.Add(IconButton(menu, "", T("Vystrihnúť (Ctrl+X)"), () => SetClipboard(items, cut: true)));
            row.Children.Add(IconButton(menu, "", T("Kopírovať (Ctrl+C)"), () => SetClipboard(items, cut: false)));
            row.Children.Add(IconButton(menu, "", F("Premenovať {0}… (F2)", count), () => _ = RenameManyAsync(items)));
        }
        row.Children.Add(IconButton(menu, "", inBin ? T("Zmazať natrvalo") : T("Zmazať (Delete)"), () => _ = DeleteAsync(items)));
        menu.Items.Add(row);
        menu.Items.Add(new Separator());

        var files = items.Where(i => !i.IsDirectory).ToList();
        if (!inBin && files.Count > 0 && files.Count <= 20)
            menu.Items.Add(Item(files.Count == items.Count ? F("Otvoriť {0}", count) : F("Otvoriť súbory ({0})", files.Count), "Enter",
                () => { foreach (var file in files) OpenItem(file); }, ""));
        menu.Items.Add(Item(F("Quick Look ({0})", items.Count), T("Medzerník"), () =>
        {
            if (_quickLook is null) ToggleQuickLook();
        }, ""));
        menu.Items.Add(new Separator());
        if (!inBin)
        {
            menu.Items.Add(Item(F("Premenovať {0}…", count), "F2", () => _ = RenameManyAsync(items), ""));
            if (QuickActionsSubmenu(items) is { } quick) menu.Items.Add(quick);
            if (FolderStyleSubmenu(menu, items) is { } folderStyle) menu.Items.Add(folderStyle);
            menu.Items.Add(Item(F("Komprimovať {0}", count), null, () => _ = CompressAsync(items), ""));
            if (PackSubmenu(items) is { } pack) menu.Items.Add(pack);
            var sendTo = Item(T("Odoslať na"), null, null, "");
            var paths = items.Select(i => i.FullPath).ToList();
            foreach (var target in ShellOperations.GetSendToTargets())
                sendTo.Items.Add(Item(target.Name, null, () => _ = RunShellAsync(async () =>
                {
                    await ShellOperations.SendToAsync(Hwnd, target.Path, paths);
                    return true;
                })));
            if (sendTo.Items.Count == 0) sendTo.IsEnabled = false;
            foreach (var copyMove in CopyMoveSubmenus(items)) menu.Items.Add(copyMove);
            menu.Items.Add(Item(T("Pridať do zásobníka"), "Ctrl+Shift+A", () => AddToShelf(items), "\uE7B8"));
            menu.Items.Add(sendTo);
            menu.Items.Add(new Separator());
        }
        if (!inBin) menu.Items.Add(Item(F("Informácie ({0})", items.Count), "Ctrl+I", () => ShowInfoWindows(items), "\uE946"));
        menu.Items.Add(Item(T("Kopírovať ako cesty"), "Ctrl+Shift+C", () => CopyAsPath(items), ""));
        if (!inBin)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(MultiTagRow(menu, items));
        }
        return menu;
    }

    private FrameworkElement MultiTagRow(ContextMenu menu, IReadOnlyList<FileSystemItem> items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 2, 8, 2) };
        row.Children.Add(new TextBlock { Text = T("Štítky"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
        foreach (var tag in App.Tags.Tags)
        {
            var all = items.All(i => App.Tags.Has(i.FullPath, tag.Name));
            var dot = TagDots.Dot(tag, size: 16);
            dot.StrokeThickness = all ? 2 : 0;
            dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "FinderTextBrush");
            var button = new Button
            {
                Style = (Style)FindResource("FlatButton"),
                MinWidth = 26,
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Content = dot,
                ToolTip = all ? F("Odstrániť štítok {0}", T(tag.Name)) : F("Štítok {0}", T(tag.Name)),
            };
            var name = tag.Name;
            button.Click += (_, _) =>
            {
                menu.IsOpen = false;
                ToggleTag(items, name);
            };
            row.Children.Add(button);
        }
        return row;
    }

    /// <summary>Náhľadový panel pri viacerých položkách: počet a spolu veľkosť (ako Finder).</summary>
    private bool ShowMultiPreview()
    {
        var items = SelectedItems;
        if (items.Count < 2) return false;
        PreviewContent.Visibility = Visibility.Visible;
        PreviewImage.Source = null;
        PreviewImage.Visibility = Visibility.Collapsed;
        PreviewText.Visibility = Visibility.Collapsed;
        PreviewFileIcon.Visibility = Visibility.Collapsed;
        PreviewCloudHint.Visibility = Visibility.Collapsed;
        PreviewFolderIcon.Visibility = Visibility.Visible;
        PreviewFolderIcon.Item = null;
        PreviewRows.Children.Clear();
        PreviewName.Text = ItemCount(items.Count);
        var files = items.Where(i => !i.IsDirectory).ToList();
        var folders = items.Count - files.Count;
        var parts = new List<string>();
        if (files.Count > 0) parts.Add(Plural(files.Count, "{0} súbor", "{0} súbory", "{0} súborov") + " · " + FormatSize(files.Sum(f => f.Size)));
        if (folders > 0) parts.Add(Plural(folders, "{0} priečinok", "{0} priečinky", "{0} priečinkov"));
        PreviewKind.Text = string.Join(", ", parts);
        var modified = items.Where(i => i.Modified.Year >= 1980).Select(i => i.Modified).DefaultIfEmpty().ToList();
        if (modified.Count > 0 && modified[0] != default)
        {
            var first = modified.Min();
            var last = modified.Max();
            AddPreviewRow(T("Zmenené"), first.Date == last.Date ? FormatDate(last) : string.Format(Sk, "{0:d} – {1:d}", first.LocalDateTime, last.LocalDateTime));
        }
        return true;
    }

    // ---------------------------------------------------------------- Informácie (Ctrl+I)

    /// <summary>Okno Informácie pre každú vybranú položku (najviac 10), kaskádovito vedľa hlavného okna.</summary>
    private void ShowInfoWindows(IReadOnlyList<FileSystemItem> items)
    {
        if (items.Count > 0 && NotOnServer(items[0].FullPath)) return;
        var offset = 0;
        foreach (var item in items.Take(10))
        {
            if (VirtualFolderProvider.IsInRecycleBin(item.FullPath) || !Path.IsPathRooted(item.FullPath)) continue;
            var window = new InfoWindow(this, item, (target, name) => _ = CommitRenameAsync(target, name), RevealInFolder);
            var right = WindowState == WindowState.Maximized ? SystemParameters.WorkArea.Right : Left + ActualWidth;
            window.Left = Math.Min(right - 340 + offset, SystemParameters.WorkArea.Right - 330);
            window.Top = (WindowState == WindowState.Maximized ? SystemParameters.WorkArea.Top : Top) + 80 + offset;
            window.Show();
            offset += 24;
        }
    }

    // ---------------------------------------------------------------- štítky pri súbore

    /// <summary>Priečinky, ktorých štítky zo súborov sa už v tejto relácii načítali.</summary>
    private static readonly HashSet<string> TagScannedFolders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Načíta štítky uložené pri súboroch (prúd NTFS) v zobrazených priečinkoch, raz za reláciu: položka presunutá
    /// mimo aplikácie si tak štítok zachová. Na pozadí, len lokálne NTFS mimo OneDrive.
    /// </summary>
    private void ImportFileTags()
    {
        if (App.Options.ScreenshotPath is not null) return;
        foreach (var column in _nav.Columns)
        {
            if (column.Items.Count == 0 || column.Items.Count > 3000 || !TagScannedFolders.Add(column.Path)) continue;
            var items = column.Items.Select(i => i.FullPath).ToList();
            var folder = column.Path;
            _ = Task.Run(() =>
            {
                if (!TagStreams.IsSupported(folder)) return new List<(string, IReadOnlyList<string>)>();
                return items.Select(p => (p, TagStreams.Read(p))).Where(t => t.Item2.Count > 0).ToList();
            }).ContinueWith(task =>
            {
                if (task.Status != TaskStatus.RanToCompletion) return;
                foreach (var (path, names) in task.Result) App.Tags.Import(path, names);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }
}

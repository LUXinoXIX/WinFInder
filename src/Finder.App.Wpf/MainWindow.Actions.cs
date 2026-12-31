using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Core.Remote;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>
/// Akcie nad položkami: kontextové menu (dizajn 03-context-menu.png), klávesové skratky, schránka, Quick Look,
/// Zoradiť, Zdieľať a živé obnovenie priečinkov. Operácie so súbormi idú cez Shell (IFileOperation).
/// </summary>
public partial class MainWindow
{
    private readonly ShellContextMenu _nativeMenu = new();
    private readonly List<FileSystemWatcher> _watchers = new();
    private QuickLookWindow? _quickLook;
    private DispatcherTimerLite? _refreshTimer;
    private SortField _sortField = SortField.Name;
    private bool _sortDescending;

    private IntPtr Hwnd => new WindowInteropHelper(this).Handle;

    private void InitActions()
    {
        foreach (var view in new[] { _leftPane, _rightPane }) ApplyViewOptions(view, new ViewOptions());   // zdroje pre zobrazenie Ikony (veľkosť), kým sa neotvorí priečinok
        SourceInitialized += (_, _) => HwndSource.FromHwnd(Hwnd)?.AddHook(WndProc);
        _refreshTimer = new DispatcherTimerLite(Dispatcher, TimeSpan.FromMilliseconds(400), OnWatchedFolderChanged);
        Closed += (_, _) => DisposeWatchers();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmDeviceChange) OnDeviceChange();
        return _nativeMenu.HandleWindowMessage(msg, wParam, lParam, ref handled);
    }

    // ---------------------------------------------------------------- výber, ku ktorému sa akcia vzťahuje

    /// <summary>Položka vybraná v aktívnom stĺpci (alebo posledná vybraná).</summary>
    private FileSystemItem? ActiveItem => _searchActive ? SearchSelection :
        _activeIndex >= 0 && _activeIndex < _vms.Count && _vms[_activeIndex].Column.Selected is { } selected
            ? selected
            : _nav.PreviewItem;

    /// <summary>Priečinok aktívneho stĺpca (cieľ pre Vložiť a Nový priečinok).</summary>
    private string? ActiveFolder => _searchActive && SearchSelection is { } found ? Path.GetDirectoryName(found.FullPath) :
        _activeIndex >= 0 && _activeIndex < _vms.Count ? _vms[_activeIndex].Column.Path : _nav.CurrentPath;

    // ---------------------------------------------------------------- klávesnica

    /// <summary>Skratky ako vo Finderi / Prieskumníkovi. Vracia true, ak sa kláves spracoval.</summary>
    private bool HandleShortcut(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        var item = ActiveItem;
        if (HandleTabShortcut(key, ctrl, shift)) return true;

        switch (key)
        {
            case Key.F when ctrl && shift:
                ToggleFilter();
                return true;
            case Key.F when ctrl:
                FocusSearchBox();
                return true;
            case Key.R when ctrl && _searchActive:
                if (item is not null) RevealInFolder(item);
                return true;
            case Key.Escape when _searchActive && _quickLook is null:
                EndSearch(restoreFocus: true);
                return true;
            case Key.Space when !ctrl && !alt && !IsTypeSelecting:
                ToggleQuickLook();
                return true;
            case Key.Escape when _quickLook is not null:
                _quickLook.Close();
                return true;
            case Key.Escape when _nav.FilterPath is not null:
                CloseFilter();
                return true;
            case Key.Left or Key.Right or Key.F or Key.R when _quickLook is not null && !ctrl && !alt && !shift:
                // Pri výbere viacerých šípky listujú v Quick Look; F = celá obrazovka, R = otočiť.
                if (_quickLook.HandleKey(key)) return true;
                break;
            case Key.I when ctrl:
                ShowInfoWindows(SelectedItems);
                return true;
            case Key.Enter when alt:
                if (item is not null && !NotOnServer(item.FullPath)) ShellOperations.ShowProperties(Hwnd, item.FullPath);
                return true;
            case Key.F10 when shift:
            case Key.Apps:
                if (item is not null && RemotePath.IsRemote(item.FullPath)) BuildRemoteMenu(SelectedItems).IsOpen = true;
                else if (item is not null) ShowNativeMenu(item, atMouse: false);
                return true;
            case Key.Delete:
                if (item is not null) _ = DeleteAsync(SelectedItems);
                return true;
            case Key.F2:
                RenameSelection();
                return true;
            case Key.F5:
                RefreshAll();
                return true;
            case Key.C when ctrl && shift:
                CopyAsPath(SelectedItems);
                return true;
            case Key.C when ctrl:
                SetClipboard(SelectedItems, cut: false);
                return true;
            case Key.X when ctrl:
                SetClipboard(SelectedItems, cut: true);
                return true;
            case Key.V when ctrl:
                if (PasteTarget is { } folder) _ = PasteAsync(folder);
                return true;
            case Key.D when ctrl:
                if (item is not null) _ = DuplicateAsync(item);
                return true;
            case Key.Y when ctrl && !shift:
            case Key.Z when ctrl && shift:
                _ = RedoAsync();
                return true;
            case Key.A when ctrl && shift:
                AddToShelf(SelectedItems);
                return true;
            case Key.Z when ctrl:
                _ = UndoAsync();
                return true;
            case Key.E when ctrl && shift:
                ToggleMoreBar();
                return true;
            case Key.P when ctrl && shift:
                ShowCommandPalette();
                return true;
            case Key.S when ctrl && shift:
                ToggleDualPane();
                return true;
            case Key.Tab when !ctrl && !alt && _tab.Right is not null && !_searchActive:
                SwitchPane(_tab.Other!, focus: true);
                return true;
            case Key.M when ctrl && shift:
                MergeAllWindows();
                return true;
            case Key.N when ctrl && !shift:
                OpenWindow(new Finder.Core.Integration.LaunchRequest(_nav.CurrentPath is { } here && !_searchActive ? here : null, null), this);
                return true;
            case Key.K when ctrl && !shift:
                ShowConnectDialog();
                return true;
            case Key.J when ctrl:
                ShowViewOptions();
                return true;
            case Key.G when ctrl && shift:
            case Key.L when ctrl:
                GoToFolder();
                return true;
            case Key.N when ctrl && shift:
                if (NewItemFolder is { } parent) _ = NewFolderAsync(parent);
                return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- Quick Look

    private void OnQuickLookClick(object sender, RoutedEventArgs e) => ToggleQuickLook();

    private void ToggleQuickLook()
    {
        if (_quickLook is not null)
        {
            _quickLook.Close();
            return;
        }
        if (ActiveItem is not { } item) return;

        _quickLook = new QuickLookWindow { Owner = this };
        // Náhľad Office v paneli zavrieť: dva náhľady toho istého dokumentu naraz Office nevykreslí. Po zavretí sa vráti.
        ClearPreviewHandler();
        _previewItem = null;
        _quickLook.Closed += (_, _) =>
        {
            _quickLook = null;
            FocusContent();
            UpdatePreview();
        };
        _quickLook.OpenRequested += (_, target) => OpenItem(target);
        ShowInQuickLook(item);
    }

    /// <summary>Jedna položka, alebo celý výber (← → medzi vybranými, ako vo Finderi).</summary>
    private void ShowInQuickLook(FileSystemItem item)
    {
        if (_quickLook is null) return;
        var selected = SelectedItems;
        if (selected.Count > 1)
        {
            var index = selected.ToList().IndexOf(item);
            _quickLook.ShowSet(selected, index < 0 ? 0 : index, Details);
        }
        else
        {
            _quickLook.ShowSingle(item, Details(item));
        }
    }

    /// <summary>Quick Look sleduje výber (šípky v stĺpcoch menia zobrazenú položku).</summary>
    private void UpdateQuickLook()
    {
        if (_quickLook is null || ActiveItem is not { } item) return;
        var selected = SelectedItems;
        // Výber viacerých: Quick Look ostane na položke, kým je vo výbere (← → listuje sám).
        if (selected.Count > 1 && _quickLook.HasSet && _quickLook.Item is { } shown && selected.Contains(shown)
            && selected.All(_quickLook.ContainsInSet)) return;
        // Porovnať obsah, nie inštanciu: obnovenie priečinka nesmie náhľad (Office) spustiť odznova.
        if (selected.Count > 1 || _quickLook.HasSet || !SameFile(_quickLook.Item, item) && !Equals(_quickLook.Item, item)) ShowInQuickLook(item);
    }

    private string Details(FileSystemItem item)
    {
        if (item.IsDirectory)
        {
            var column = _nav.Columns.FirstOrDefault(c => SamePath(c.Path, item.FullPath));
            return column is null ? T("Priečinok") : F("Priečinok · {0}", ItemCount(column.Items.Count));
        }
        var type = ShellInfo.GetTypeName(item.FullPath, isDirectory: false) ?? FallbackTypeName(item.Name);
        return F("{0} · {1} · Zmenené {2}", type, FormatSize(item.Size), FormatDate(item.Modified));
    }

    // ---------------------------------------------------------------- otvorenie

    /// <summary>Otvorí položku: priečinok v okne, odkaz na priečinok tiež v okne (nie v Prieskumníkovi), súbor v aplikácii.</summary>
    private async void OpenItem(FileSystemItem item)
    {
        if (item.IsDirectory)
        {
            Navigate(() => _nav.OpenAsync(item.FullPath));
            return;
        }
        if (RemotePath.IsRemote(item.FullPath))
        {
            try
            {
                var local = await RemoteFiles.DownloadAsync(this, item);
                await OpenFile(item with { FullPath = local });
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ShowError(ex.Message);
            }
            return;
        }
        // Ako na Macu: súbor v Koši sa neotvára (dá sa pozrieť cez Quick Look), najprv ho treba obnoviť.
        if (VirtualFolderProvider.IsInRecycleBin(item.FullPath))
        {
            ShowError(F("„{0}“ je v Koši. Ak ho chcete otvoriť, najprv ho obnovte (pravý klik → Obnoviť).", item.Name));
            return;
        }
        // Archív ako na Macu: dvojklik ho rozbalí vedľa neho a vyberie výsledný priečinok,
        // ak k nemu nie je priradený iný program (7-Zip, WinRAR…). Prezrieť bez rozbalenia: kontextové menu.
        if (IsArchive(item) && ShellInfo.ArchiveOpensInExplorer(Path.GetExtension(item.Name)))
        {
            await ExtractArchiveAsync(item);
            return;
        }
        // Súbor vnútri archívu: rozbaliť do dočasného priečinka a otvoriť (len na čítanie).
        if (!File.Exists(item.FullPath) && Finder.Core.Archives.ZipFolderProvider.Split(item.FullPath, File.Exists) is not null)
        {
            await OpenFromArchiveAsync(item);
            return;
        }
        if (Path.GetExtension(item.Name).Equals(".lnk", StringComparison.OrdinalIgnoreCase)
            && await ShellOperations.ResolveShortcutAsync(item.FullPath) is { } target && Directory.Exists(target))
        {
            Navigate(() => _nav.OpenAsync(target));
            return;
        }
        if (await OpenFile(item)) RecordFileOpened(item.FullPath);
    }

    // ---------------------------------------------------------------- kontextové menu

    /// <summary>Pravý klik vyberie položku pod myšou (ako Finder), aby sa menu vzťahovalo na ňu.</summary>
    private void OnColumnRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox { Tag: ColumnVM vm } list || e.OriginalSource is not DependencyObject source) return;
        SetActiveColumn(vm.Index);
        if (ItemsControl.ContainerFromElement(list, source) is ListBoxItem { DataContext: FileSystemItem item } row)
        {
            row.Focus();
            if (!list.SelectedItems.Contains(item)) list.SelectedItem = item;   // spustí SelectAsync (výber viacerých ostane)
        }
    }

    private void OnColumnContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not ListBox { Tag: ColumnVM vm } list) return;
        var overItem = e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(list, source) is ListBoxItem;
        var item = overItem || e.CursorLeft < 0 ? vm.Column.Selected ?? list.SelectedItem as FileSystemItem : null;
        list.ContextMenu = item is null ? BuildBackgroundMenu(vm.Column.Path)
            : vm.Column.MultiSelection is { Count: > 1 } many ? BuildMultiMenu(many)
            : BuildItemMenu(item, vm.Column.Path);
    }

    private ContextMenu BuildItemMenu(FileSystemItem item, string folder)
    {
        if (VirtualFolderProvider.IsInRecycleBin(item.FullPath)) return BuildRecycleBinMenu(item);
        if (RemotePath.IsRemote(item.FullPath)) return BuildRemoteMenu(new[] { item });
        var menu = new ContextMenu();
        var canPaste = item.IsDirectory && ClipboardHasFiles();

        // Horný rad ikon (bez popiskov, tooltip): Vystrihnúť, Kopírovať, [Vložiť], Premenovať, Zdieľať, Zmazať
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 2, 2, 4) };
        row.Children.Add(IconButton(menu, "", T("Vystrihnúť (Ctrl+X)"), () => SetClipboard(item, cut: true)));
        row.Children.Add(IconButton(menu, "", T("Kopírovať (Ctrl+C)"), () => SetClipboard(item, cut: false)));
        if (canPaste) row.Children.Add(IconButton(menu, "", T("Vložiť (Ctrl+V)"), () => _ = PasteAsync(item.FullPath)));
        row.Children.Add(IconButton(menu, "", T("Premenovať (F2)"), () => Rename(item)));
        row.Children.Add(IconButton(menu, "", T("Zdieľať"), () => Share(item)));
        row.Children.Add(IconButton(menu, "", T("Zmazať (Delete)"), () => _ = DeleteAsync(item)));
        menu.Items.Add(row);
        menu.Items.Add(new Separator());

        menu.Items.Add(Item(T("Otvoriť"), "Enter", () => OpenItem(item), ""));
        if (item.IsDirectory) menu.Items.Add(Item(T("Otvoriť na novej karte"), null, () => NewTab(item.FullPath), "\uE8A7"));
        if (item.IsDirectory) menu.Items.Add(Item(T("Otvoriť v novom okne"), null,
            () => OpenWindow(new Finder.Core.Integration.LaunchRequest(item.FullPath, null), this), "\uE737"));
        if (IsArchive(item))
        {
            menu.Items.Add(Item(T("Rozbaliť sem"), null, () => _ = ExtractArchiveAsync(item), "\uE8B7"));
            menu.Items.Add(Item(T("Prezrieť obsah bez rozbalenia"), null, () => Navigate(() => _nav.OpenAsync(item.FullPath)), "\uE8A1"));
        }
        if (_searchActive) menu.Items.Add(Item(T("Zobraziť v priečinku"), "Ctrl+R", () => RevealInFolder(item), "\uE838"));
        if (!item.IsDirectory)
        {
            var openWith = Item(T("Otvoriť v aplikácii"), null, null, "");
            openWith.Items.Add(Item(T("Vybrať aplikáciu…"), null, () => ShellOperations.ShowOpenWith(Hwnd, item.FullPath)));
            menu.Items.Add(openWith);
        }
        if (TerminalSubmenu(item.IsDirectory ? item.FullPath : Path.GetDirectoryName(item.FullPath) ?? folder) is { } terminal)
            menu.Items.Add(terminal);
        menu.Items.Add(Item("Quick Look", T("Medzerník"), () =>
        {
            if (_quickLook is null) ToggleQuickLook();
        }, ""));
        menu.Items.Add(new Separator());

        // Disk v „Tento počítač": vysunúť USB / odpojiť sieťovú jednotku (ako v Prieskumníkovi).
        if (item.Drive == DriveGroup.Removable)
            menu.Items.Add(EjectItem(() => _ = EjectDriveAsync(item.FullPath)));
        else if (item.Drive == DriveGroup.Network && item.FullPath.TrimEnd('\\').Length == 2)
            menu.Items.Add(Item(T("Odpojiť sieťovú jednotku"), null, () => _ = DisconnectDriveAsync(item.FullPath), "\uE8CD"));
        if (QuickActionsSubmenu(new[] { item }) is { } quick) menu.Items.Add(quick);
        menu.Items.Add(Item(T("Informácie"), "Ctrl+I", () => ShowInfoWindows(new[] { item }), ""));
        menu.Items.Add(Item(T("Duplikovať"), "Ctrl+D", () => _ = DuplicateAsync(item), ""));
        if (CloudFiles.IsInSyncRoot(item.FullPath) && !VirtualFolderProvider.IsInRecycleBin(item.FullPath))
        {
            // Ako v Prieskumníkovi pre OneDrive: pripnúť (stiahne a nechá) alebo uvoľniť miesto (len online).
            var keep = Item(T("Vždy ponechať v tomto zariadení"), null, () => _ = SetPinnedAsync(item, keep: true), "\uEC61");
            keep.IsChecked = item.Cloud == CloudState.AlwaysKeep;
            menu.Items.Add(keep);
            if (item.Cloud != CloudState.OnlineOnly)
                menu.Items.Add(Item(T("Uvoľniť miesto"), null, () => _ = SetPinnedAsync(item, keep: false), "\uE753"));
        }
        menu.Items.Add(Item(T("Komprimovať do ZIP"), null, () => _ = CompressAsync(item), ""));
        if (PackSubmenu(new[] { item }) is { } pack) menu.Items.Add(pack);
        menu.Items.Add(Item(T("Vytvoriť odkaz"), null, () => _ = RecordCreatedAsync(Path.GetDirectoryName(item.FullPath)!, T("Vytvoriť odkaz"), async () =>
        {
            await ShellOperations.CreateShortcutAsync(item.FullPath);
            return true;
        }), ""));

        var sendTo = Item(T("Odoslať na"), null, null, "");
        foreach (var target in ShellOperations.GetSendToTargets())
            sendTo.Items.Add(Item(target.Name, null, () => _ = RunShellAsync(async () =>
            {
                await ShellOperations.SendToAsync(Hwnd, target.Path, new[] { item.FullPath });
                return true;
            })));
        if (sendTo.Items.Count == 0) sendTo.IsEnabled = false;
        foreach (var copyMove in CopyMoveSubmenus(new[] { item })) menu.Items.Add(copyMove);
        if (IsRealFolderPath(item.FullPath)) menu.Items.Add(Item(T("Pridať do zásobníka"), "Ctrl+Shift+A", () => AddToShelf(new[] { item }), "\uE7B8"));
        menu.Items.Add(sendTo);
        menu.Items.Add(new Separator());

        menu.Items.Add(Item(T("Kopírovať ako cestu"), "Ctrl+Shift+C", () => CopyAsPath(item), ""));
        menu.Items.Add(new Separator());
        menu.Items.Add(TagRow(menu, item));
        if (FolderStyleSubmenu(menu, new[] { item }) is { } folderStyle) menu.Items.Add(folderStyle);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(T("Vlastnosti"), "Alt+Enter", () => ShellOperations.ShowProperties(Hwnd, item.FullPath), "\uE946"));   // pôvodné okno Windowsu
        menu.Items.Add(Item(T("Zobraziť ďalšie možnosti"), "Shift+F10", () => ShowNativeMenu(item, atMouse: true), ""));
        return menu;
    }

    /// <summary>Pravý klik na prázdne miesto v stĺpci (zatiaľ nenavrhnuté v dizajne): základné akcie priečinka.</summary>
    private ContextMenu BuildBackgroundMenu(string folder)
    {
        if (RemotePath.IsRemote(folder)) return BuildRemoteBackgroundMenu(folder);
        var menu = new ContextMenu();
        if (folder is VirtualPlaces.ThisPc or VirtualPlaces.Network)
        {
            // Tento počítač / Sieť: nedá sa v nich tvoriť priečinok, ale dá sa pripojiť sieťová jednotka.
            menu.Items.Add(Item(T("Pripojiť sieťovú jednotku…"), null, ConnectNetworkDrive, "\uE8CE"));
            menu.Items.Add(ConnectItem());
            menu.Items.Add(Item(T("Obnoviť"), "F5", RefreshAll, "\uE72C"));
            return menu;
        }
        if (VirtualPlaces.Is(folder, VirtualPlaces.Linux))
        {
            menu.Items.Add(Item(T("Obnoviť"), "F5", RefreshAll, "\uE72C"));   // zoznam distribúcií: nič sa v ňom nevytvára
            return menu;
        }
        menu.Items.Add(Item(T("Nový priečinok"), "Ctrl+Shift+N", () => _ = NewFolderAsync(folder), ""));
        menu.Items.Add(NewSubmenu(folder));
        menu.Items.Add(Item(T("Nové okno"), "Ctrl+N", () => OpenWindow(new Finder.Core.Integration.LaunchRequest(folder, null), this), "\uE737"));
        if (TerminalSubmenu(folder) is { } terminal) menu.Items.Add(terminal);
        var paste = Item(T("Vložiť"), "Ctrl+V", () => _ = PasteAsync(folder), "");
        paste.IsEnabled = ClipboardHasFiles();
        menu.Items.Add(paste);
        menu.Items.Add(new Separator());
        AddUndoItem(menu);
        menu.Items.Add(Item(T("Obnoviť"), "F5", RefreshAll, ""));
        menu.Items.Add(Item(T("Kopírovať ako cestu"), null, () => Clipboard.SetText($"\"{folder}\""), ""));
        menu.Items.Add(Item(T("Vlastnosti"), null, () => ShellOperations.ShowProperties(Hwnd, folder), ""));
        menu.Items.Add(Item(T("Možnosti zobrazenia…"), "Ctrl+J", () => ShowViewOptions(), "\uE771"));
        menu.Items.Add(DualPaneItem());
        menu.Items.Add(Item(T("Filtrovať v priečinku"), "Ctrl+Shift+F", ToggleFilter));
        if (IsRealFolderPath(folder) && !VirtualFolderProvider.IsInRecycleBin(folder)) menu.Items.Add(Item(T("Čo zaberá miesto"), null, () => ShowDiskUsage(folder)));
        return menu;
    }

    private static MenuItem Item(string header, string? gesture, Action? action, string? glyph = null)
    {
        var item = new MenuItem { Header = header, InputGestureText = gesture ?? "" };
        if (glyph is not null)
            item.Icon = new TextBlock { Text = glyph, FontFamily = new FontFamily(GlyphFont), FontSize = 14 };
        if (action is not null) item.Click += (_, _) => action();
        return item;
    }

    private static Button IconButton(ContextMenu menu, string glyph, string tooltip, Action action)
    {
        var button = new Button
        {
            Style = (Style)Application.Current.FindResource("MenuIconButton"),
            Content = glyph,
            ToolTip = tooltip,
        };
        AutomationPropertiesHelper.SetName(button, tooltip);
        button.Click += (_, _) =>
        {
            menu.IsOpen = false;
            action();
        };
        return button;
    }

    /// <summary>Pôvodné menu Windowsu (aj položky 7-Zip, Git, OneDrive…). Shift+F10 alebo „Zobraziť ďalšie možnosti".</summary>
    private void ShowNativeMenu(FileSystemItem item, bool atMouse)
    {
        Point screen;
        if (atMouse && GetCursorPos(out var cursor)) screen = new Point(cursor.X, cursor.Y);
        else
        {
            var anchor = (FrameworkElement?)(_activeIndex < _vms.Count ? _vms[_activeIndex].List : null) ?? this;
            screen = anchor.PointToScreen(new Point(40, 40));
        }

        // Až po zavretí vlastného menu (inak by natívne menu hneď zmizlo).
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                _nativeMenu.Show(Hwnd, new[] { item.FullPath }, (int)screen.X, (int)screen.Y);
            }
            catch (Exception ex) when (ex is COMException or ArgumentException or InvalidCastException)
            {
                ShowError(ex.Message);
            }
            _ = RunAsync(RefreshPanesAsync);
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    // ---------------------------------------------------------------- akcie

    private static void CopyAsPath(FileSystemItem item) => Clipboard.SetText(PathForClipboard(item.FullPath));

    private static bool ClipboardHasFiles()
    {
        try
        {
            return Clipboard.ContainsFileDropList() || Clipboard.ContainsData(RemotePathsFormat);
        }
        catch (COMException)
        {
            return false;
        }
    }

    /// <summary>Do schránky ako v Prieskumníkovi (zoznam súborov + Preferred DropEffect), takže Vložiť funguje aj tam.</summary>
    private static void SetClipboard(FileSystemItem item, bool cut) => SetClipboard(new[] { item }, cut);

    /// <summary>
    /// Kam vloží Ctrl+V: stojím na priečinku → do neho; na súbore → vedľa neho. Pri výbere viacerých položiek
    /// a keď je v schránke práve vybraný priečinok (kópia sama do seba) → do zobrazeného priečinka.
    /// </summary>
    private string? PasteTarget
    {
        get
        {
            if (SelectedItems.Count > 1) return ActiveFolder;
            if (ActiveItem is not { IsDirectory: true } folder) return ActiveFolder;
            if (ClipboardPaths().Any(p => SamePath(p, folder.FullPath)))
                return Path.GetDirectoryName(folder.FullPath.TrimEnd('\\')) ?? ActiveFolder;
            return folder.FullPath;
        }
    }

    private async Task PasteAsync(string folder)
    {
        if (InArchive(folder, isFolder: true)) return;
        var files = ClipboardPaths();
        if (files.Count == 0) return;
        var move = Clipboard.GetData("Preferred DropEffect") is MemoryStream effect && effect.Length >= 4
                   && (BitConverter.ToInt32(effect.ToArray(), 0) & 2) != 0;
        if (move) await MoveIntoAsync(files, folder);
        else await CopyIntoAsync(files, folder);
        if (move) Clipboard.Clear();
    }

    private async Task DeleteAsync(FileSystemItem item)
    {
        if (VirtualFolderProvider.IsInRecycleBin(item.FullPath))
        {
            await RecycleBinVerbAsync(item, "delete");   // v Koši = zmazať natrvalo (Windows sa opýta)
            return;
        }
        if (RemotePath.IsRemote(item.FullPath))
        {
            await DeleteRemoteAsync(new[] { item });
            return;
        }
        if (InArchive(item.FullPath, isFolder: false)) return;
        await RunShellAsync(() => ShellOperations.DeleteAsync(Hwnd, new[] { item.FullPath }));
        if (!Path.Exists(item.FullPath))
        {
            RecordRecycled(item.FullPath);
            App.Tags.Remove(item.FullPath);
            App.FolderStyles.Remove(item.FullPath);
            App.Shelf.RemoveTree(new[] { item.FullPath });
            if (_searchActive) _searchResults.Remove(item);
        }
    }

    // ---------------------------------------------------------------- Nový ›

    private void OnAboutClick(object sender, RoutedEventArgs e) => AboutDialog.Show(RootGrid);

    private void OnSettingsClick(object sender, RoutedEventArgs e) => ShowSettings();

    private void ShowSettings() => SettingsDialog.Show(RootGrid, file => _ = OpenRequestAsync(
        new Finder.Core.Integration.LaunchRequest(Path.GetDirectoryName(file), Path.GetFileName(file)), newTab: true));

    private void OnNewFolderClick(object sender, RoutedEventArgs e)
    {
        var folder = NewItemFolder;
        if (_searchActive) EndSearch(restoreFocus: false);
        if (folder is not null) _ = NewFolderAsync(folder);
    }

    /// <summary>
    /// Kam patrí nový priečinok (tlačidlo, Ctrl+Shift+N): ak stojím na priečinku, vznikne v ňom (ako podpriečinok);
    /// ak stojím na súbore, vznikne vedľa neho; bez výberu v priečinku, ktorý je zobrazený.
    /// </summary>
    private string? NewItemFolder
    {
        get
        {
            var selected = ActiveItem;
            if (selected is not null) return selected.IsDirectory ? selected.FullPath : Path.GetDirectoryName(selected.FullPath);
            if (_searchActive) return _searchFolder ?? _nav.CurrentPath;
            if (_view != ViewMode.Columns)
                return _viewColumn < _nav.Columns.Count ? _nav.Columns[_viewColumn].Path : _nav.CurrentPath;
            if (_activeIndex >= 0 && _activeIndex < _vms.Count) return _vms[_activeIndex].Column.Path;
            return _nav.CurrentPath;
        }
    }

    /// <summary>Nový priečinok a hneď premenovanie v riadku (ako vo Finderi).</summary>
    private async Task NewFolderAsync(string folder)
    {
        if (InArchive(folder, isFolder: true)) return;
        if (RemotePath.IsRemote(folder))
        {
            await NewRemoteFolderAsync(folder);
            return;
        }
        var name = ShellNew.UniqueName(folder, T("Nový priečinok"), "");
        await RecordCreatedAsync(folder, T("Nový priečinok"), () => ShellOperations.NewFolderAsync(Hwnd, folder, name));
        await SelectByNameAsync(folder, name, rename: true);
    }

    /// <summary>„Nový ›": Priečinok + typy súborov zo systému (Textový dokument, Word, Excel…), ako v Prieskumníkovi.</summary>
    private MenuItem NewSubmenu(string folder)
    {
        var menu = Item(T("Nový"), null, null, "");
        menu.Items.Add(Item(T("Priečinok"), "Ctrl+Shift+N", () => _ = NewFolderAsync(folder), ""));
        IReadOnlyList<ShellNewItem> types;
        try
        {
            types = ShellNew.GetItems();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            types = Array.Empty<ShellNewItem>();
        }
        if (types.Count > 0) menu.Items.Add(new Separator());
        foreach (var type in types)
        {
            var entry = Item(type.TypeName, null, () => _ = NewFileAsync(folder, type));
            entry.Icon = new FileIcon
            {
                Width = 16,
                Height = 16,
                DataContext = new FileSystemItem("x" + type.Extension, Path.Combine(folder, "x" + type.Extension), false, 0, DateTimeOffset.Now),
            };
            menu.Items.Add(entry);
        }
        return menu;
    }

    private async Task NewFileAsync(string folder, ShellNewItem type)
    {
        if (InArchive(folder, isFolder: true)) return;
        string? name = null;
        try
        {
            name = await ShellNew.CreateAsync(Hwnd, folder, type);
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowError(ex.Message);
        }
        if (name is null) return;
        _undo.Push(new Finder.Core.Operations.Created(new[] { Path.Combine(folder, name) }, T("Nový súbor")));
        await SelectByNameAsync(folder, name, rename: true);
    }

    // ---------------------------------------------------------------- štítky

    /// <summary>Rad farebných krúžkov v kontextovom menu (ako vo Finderi): klik pridá / odoberie štítok.</summary>
    private FrameworkElement TagRow(ContextMenu menu, FileSystemItem item)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 2, 8, 2) };
        row.Children.Add(new TextBlock { Text = T("Štítky"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
        foreach (var tag in App.Tags.Tags)
        {
            var has = App.Tags.Has(item.FullPath, tag.Name);
            var dot = TagDots.Dot(tag, size: 16);
            dot.StrokeThickness = has ? 2 : 0;
            dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "FinderTextBrush");
            var button = new Button
            {
                Style = (Style)FindResource("FlatButton"),
                MinWidth = 26,
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Content = dot,
                ToolTip = has ? F("Odstrániť štítok {0}", T(tag.Name)) : F("Štítok {0}", T(tag.Name)),
            };
            button.Click += (_, _) =>
            {
                menu.IsOpen = false;
                App.Tags.Toggle(item.FullPath, tag.Name);
            };
            row.Children.Add(button);
        }
        return row;
    }



    /// <summary>Komprimovať do ZIP: rovnako ako Prieskumník cez cieľ „Komprimovaný priečinok" v SendTo.</summary>
    private Task CompressAsync(FileSystemItem item)
    {
        var zipTarget = ShellOperations.GetSendToTargets()
            .FirstOrDefault(t => t.Path.EndsWith(".ZFSendToTarget", StringComparison.OrdinalIgnoreCase));
        if (zipTarget is null)
        {
            ShowError(T("Komprimovaný priečinok (ZIP) sa v systéme nenašiel."));
            return Task.CompletedTask;
        }
        return RunShellAsync(async () =>
        {
            await ShellOperations.SendToAsync(Hwnd, zipTarget.Path, new[] { item.FullPath });
            return true;
        });
    }

    /// <summary>Spustí operáciu Shellu, chybu ukáže, potom obnoví stĺpce (watcher by to urobil tiež, ale s oneskorením).</summary>
    private async Task RunShellAsync(Func<Task<bool>> operation)
    {
        // Sledovanie zmien (FileSystemWatcher) drží priečinky zobrazených stĺpcov otvorené: Windows potom nedovolí
        // presunúť ani zmazať priečinok, v ktorom je sledovaný podpriečinok („budete potrebovať povolenie správcu").
        // Pred operáciou ho uvoľniť vo všetkých oknách (aj náhľad Office), potom obnoviť.
        var windows = Application.Current.Windows.OfType<MainWindow>().ToList();
        foreach (var window in windows) window.ReleaseFileHandles();
        try
        {
            await operation();
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException or InvalidCastException)
        {
            ShowError(ex.Message);
        }
        finally
        {
            foreach (var window in windows) window.WatchColumns();
        }
        await RunAsync(RefreshPanesAsync);
    }

    /// <summary>Zavrie všetko, čím Finder drží priečinky a súbory otvorené (sledovanie zmien, náhľad Office).</summary>
    private void ReleaseFileHandles()
    {
        DisposeWatchers();
        ClearPreviewHandler();
        _previewItem = null;
    }

    /// <summary>OneDrive: Vždy ponechať / Uvoľniť miesto (Cloud Files API), potom obnoviť stav ikoniek.</summary>
    private async Task SetPinnedAsync(FileSystemItem item, bool keep)
    {
        try
        {
            await Task.Run(() => CloudFiles.SetPinned(item.FullPath, keep, item.IsDirectory));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or DllNotFoundException)
        {
            ShowError(F("Nepodarilo sa zmeniť: {0}", ex.Message));
        }
        await RunAsync(RefreshPanesAsync);
    }

    private Task DuplicateAsync(FileSystemItem item) => RemotePath.IsRemote(item.FullPath)
        ? CopyIntoAsync(new[] { item.FullPath }, Path.GetDirectoryName(item.FullPath)!)
        : RecordCreatedAsync(Path.GetDirectoryName(item.FullPath)!, T("Duplikovať"), () => ShellOperations.DuplicateAsync(Hwnd, item.FullPath));

    /// <summary>
    /// Je cesta vnútri archívu (len na čítanie)? Vtedy ukáže hlásenie, aby zmena neskončila nezrozumiteľnou chybou Shellu.
    /// <paramref name="isFolder"/>: cieľový priečinok (aj samotný archív otvorený ako priečinok); inak položka (samotný archív sa meniť dá).
    /// </summary>
    private bool InArchive(string path, bool isFolder, bool quiet = false)
    {
        if (ReadOnlyPlace(path, isFolder) is { } reason)
        {
            if (!quiet) ShowError(reason);
            return true;
        }
        if (RemotePath.IsRemote(path) || Directory.Exists(path)) return false;
        if (!isFolder && File.Exists(path)) return false;
        if (Finder.Core.Archives.ZipFolderProvider.Split(path, File.Exists) is null) return false;
        if (!quiet) ShowError(T("Archív sa dá zatiaľ len prezerať. Ak v ňom chcete niečo meniť, rozbaľte ho."));
        return true;
    }

    private void ShowError(string message)
    {
        if (App.Options.ScreenshotPath is not null) Console.Error.WriteLine(message);
        else MessageBox.Show(this, message, AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    // ---------------------------------------------------------------- Zoradiť ▾, Štítky ▾, Zdieľať

    private void OnSortClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Add(string title, SortField field)
        {
            // Dátum: pri prepnutí najnovšie hore (ako Finder).
            var descending = field == _sortField ? _sortDescending : field == SortField.Modified;
            var item = Item(title, null, () => ApplySort(field, descending), _sortField == field ? "" : null);
            menu.Items.Add(item);
        }
        Add(T("Názov"), SortField.Name);
        Add(T("Druh"), SortField.Kind);
        Add(T("Dátum zmeny"), SortField.Modified);
        Add(T("Veľkosť"), SortField.Size);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(T("Vzostupne"), null, () => ApplySort(_sortField, false), !_sortDescending ? "" : null));
        menu.Items.Add(Item(T("Zostupne"), null, () => ApplySort(_sortField, true), _sortDescending ? "" : null));
        menu.Items.Add(new Separator());
        var group = Item(T("Zoskupiť podľa"), null, null, "\uF168");
        var chosen = Enum.TryParse<GroupMode>(App.Settings.GroupBy, out var g) ? g : GroupMode.Auto;
        // Drive (Tento počítač) je pevné zoskupenie diskov, nie voľba: v menu nemá byť (bola tam prázdna položka).
        foreach (var mode in UserGroupModes)
        {
            var m = mode;
            group.Items.Add(Item(ItemGroups.Title(mode), null, () => ApplyGroup(m), chosen == mode ? "\uE73E" : null));
        }
        menu.Items.Add(group);
        menu.Items.Add(Item(T("Počítať veľkosti priečinkov (Zoznam)"), null, () =>
        {
            App.Settings.CalculateFolderSizes = !App.Settings.CalculateFolderSizes;
            App.Settings.Save();
            FolderSizeText.Refresh();
        }, App.Settings.CalculateFolderSizes ? "\uE73E" : null));
        menu.Items.Add(Item(T("Možnosti zobrazenia…"), "Ctrl+J", () => ShowViewOptions(SortButton), "\uE771"));
        menu.IsOpen = true;
    }

    /// <summary>
    /// Ručná zmena radenia: platí len pre priečinok, v ktorom používateľ práve je (aktívny stĺpec),
    /// a zapamätá sa preň (ako vo Finderi). Ostatné stĺpce cesty si nechajú svoje radenie.
    /// </summary>
    private void ApplySort(SortField field, bool descending)
    {
        _sortField = field;
        _sortDescending = descending;
        if (SortTarget is { } folder)
        {
            Finder.Core.Navigation.FolderSort.Remember(App.Settings.FolderSort, folder, new SortChoice(field, descending), NewestFirstFolders);
            App.Settings.Save();
        }
        _ = RunAsync(RefreshPanesAsync);
    }

    /// <summary>Zoskupenia, ktoré si používateľ môže zvoliť (bez pevného Drive).</summary>
    private static readonly GroupMode[] UserGroupModes = { GroupMode.Auto, GroupMode.None, GroupMode.Date, GroupMode.Kind, GroupMode.Size };

    private void ApplyGroup(GroupMode mode)
    {
        App.Settings.GroupBy = mode == GroupMode.Auto ? null : mode.ToString();
        App.Settings.Save();
        foreach (var pane in _tab.Panes)
        {
            SyncColumns(pane);
            UpdateAltView(pane);
        }
    }

    /// <summary>Priečinok, podľa ktorého sa riadia možnosti zobrazenia: koreň zobrazenia (prvý stĺpec).</summary>
    private string? SortFolder => SortFolderOf(_tab.Active);

    private static string? SortFolderOf(PaneState pane) => pane.Nav.RootPath ?? pane.Nav.CurrentPath;

    /// <summary>Priečinok, ktorého radenie sa mení v menu Zoradiť: aktívny stĺpec (kde používateľ práve je).</summary>
    private string? SortTarget =>
        _activeIndex >= 0 && _activeIndex < _vms.Count ? _vms[_activeIndex].Column.Path : _nav.CurrentPath;

    /// <summary>Priečinky radené predvolene od najnovších: Stiahnuté a Nedávne.</summary>
    private static string?[] NewestFirstFolders =>
        new[] { KnownFolders.GetPath(KnownFolders.Downloads), KnownFolders.GetPath(KnownFolders.Recent), Environment.GetFolderPath(Environment.SpecialFolder.Recent) };

    /// <summary>Radenie daného priečinka: zapamätané, inak Stiahnuté a Nedávne od najnovších, ostatné podľa abecedy.</summary>
    private static SortChoice SortFor(string? folder) =>
        Finder.Core.Navigation.FolderSort.For(folder, App.Settings.FolderSort, NewestFirstFolders);

    /// <summary>Porovnávač pre stĺpec daného priečinka (každý stĺpec sa radí podľa svojho priečinka).</summary>
    private static IComparer<FileSystemItem> ComparerFor(string folder)
    {
        var choice = SortFor(folder);
        return new ItemComparer(choice.Field, choice.Descending);
    }

    /// <summary>Zoskupenie pre stĺpec daného priečinka (Auto = podľa dátumu, keď sa ten priečinok radí podľa dátumu).</summary>
    private Finder.Core.Navigation.GroupMode GroupFor(string? folder) =>
        Finder.Core.Navigation.ItemGroups.Effective(
            Enum.TryParse<Finder.Core.Navigation.GroupMode>(App.Settings.GroupBy, out var mode) ? mode : Finder.Core.Navigation.GroupMode.Auto,
            SortFor(folder).Field);

    /// <summary>Nastaví zobrazené radenie (menu Zoradiť, hlavičky Zoznamu) podľa aktívneho stĺpca.</summary>
    private void SyncFolderSort()
    {
        var wanted = SortFor(SortTarget);
        _sortField = wanted.Field;
        _sortDescending = wanted.Descending;
    }

    /// <summary>Štítky ▾: štítky vybranej položky (✓), klik pridá / odoberie. Bez výberu ukáže položky so štítkom.</summary>
    private void OnTagsClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var item = ActiveItem;
        var selected = SelectedItems;
        var header = Item(item is null ? T("Zobraziť položky so štítkom")
            : selected.Count > 1 ? F("Štítky: {0}", ItemCount(selected.Count)) : F("Štítky: {0}", item.Name), null, null);
        header.IsEnabled = false;
        menu.Items.Add(header);
        foreach (var tag in App.Tags.Tags)
        {
            var name = tag.Name;
            var entry = Item(T(name), null, item is null ? () => ShowTagged(name) : () => ToggleTag(selected, name));
            entry.Icon = TagDots.Dot(tag, size: 12);
            if (item is not null && selected.All(i => App.Tags.Has(i.FullPath, name))) entry.InputGestureText = "✓";
            menu.Items.Add(entry);
        }
        if (item is not null)
        {
            menu.Items.Add(new Separator());
            foreach (var tag in App.Tags.Tags)
            {
                var name = tag.Name;
                var show = Item(F("Zobraziť všetko so štítkom {0}", T(name)), null, () => ShowTagged(name));
                show.Visibility = App.Tags.Has(item.FullPath, name) ? Visibility.Visible : Visibility.Collapsed;
                menu.Items.Add(show);
            }
        }
        menu.IsOpen = true;
    }

    /// <summary>
    /// Zdieľať ▾ (ako vo Finderi ponuka možností): okno Zdieľať Windowsu, príkazy OneDrive a iných rozšírení
    /// (Zdieľať, Kopírovať odkaz, Zobraziť online… – nájdené v pôvodnom menu Windowsu), e-mail, kopírovanie.
    /// </summary>
    private void OnShareClick(object sender, RoutedEventArgs e)
    {
        if (ActiveItem is not { } item)
        {
            ShowError(T("Vyberte položku, ktorú chcete zdieľať."));
            return;
        }
        if (NotOnServer(item.FullPath)) return;
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var header = Item(item.Name, null, null);
        header.IsEnabled = false;
        menu.Items.Add(header);

        if (!item.IsDirectory) menu.Items.Add(Item(T("Zdieľať…"), null, () => Share(item), "\uE72D"));

        var cloud = CloudCommands(item);
        if (cloud.Count > 0)
        {
            menu.Items.Add(new Separator());
            var title = IsInOneDrive(item.FullPath) ? "OneDrive" : T("Ďalšie možnosti");
            var section = Item(title, null, null);
            section.IsEnabled = false;
            menu.Items.Add(section);
            foreach (var command in cloud)
                menu.Items.Add(Item(command.Text, null, () => RunCloudCommand(item, command), IsInOneDrive(item.FullPath) ? "\uE753" : "\uE8A7"));
        }

        menu.Items.Add(new Separator());
        var mail = ShellOperations.GetSendToTargets().FirstOrDefault(t => t.Path.EndsWith(".MAPIMail", StringComparison.OrdinalIgnoreCase));
        if (mail is not null && !item.IsDirectory)
            menu.Items.Add(Item(T("Poslať e-mailom"), null, () => _ = RunShellAsync(async () =>
            {
                await ShellOperations.SendToAsync(Hwnd, mail.Path, new[] { item.FullPath });
                return true;
            }), "\uE715"));
        menu.Items.Add(Item(T("Kopírovať"), "Ctrl+C", () => SetClipboard(item, cut: false), "\uE8C8"));
        menu.Items.Add(Item(T("Kopírovať ako cestu"), "Ctrl+Shift+C", () => CopyAsPath(item), "\uE71B"));
        menu.IsOpen = true;
    }

    private static readonly string[] CloudKeywords = { "zdieľ", "share", "odkaz", "link", "online", "prístup", "access" };

    /// <summary>Príkazy na zdieľanie z rozšírení (OneDrive…), bez Zdieľať Windowsu a bez „Vytvoriť odkaz" (skratka).</summary>
    private IReadOnlyList<ShellContextMenu.Command> CloudCommands(FileSystemItem item)
    {
        try
        {
            return ShellContextMenu.FindCommands(Hwnd, new[] { item.FullPath }, command =>
                command.Verb is not ("Windows.ModernShare" or "link" or "Windows.Share")
                && CloudKeywords.Any(k => command.Text.Contains(k, StringComparison.CurrentCultureIgnoreCase)));
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidCastException)
        {
            return Array.Empty<ShellContextMenu.Command>();
        }
    }

    private void RunCloudCommand(FileSystemItem item, ShellContextMenu.Command command)
    {
        try
        {
            if (!ShellContextMenu.InvokeCommand(Hwnd, new[] { item.FullPath }, command))
                ShowError(F("Príkaz „{0}“ už nie je k dispozícii.", command.Text));
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidCastException)
        {
            ShowError(ex.Message);
        }
    }

    private static bool IsInOneDrive(string path) =>
        new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }
            .Select(Environment.GetEnvironmentVariable)
            .Any(root => !string.IsNullOrEmpty(root) && IsSameOrInside(path, root));

    private void Share(FileSystemItem item)
    {
        if (item.IsDirectory)
        {
            ShowError(T("Zdieľať sa dajú len súbory."));
            return;
        }
        try
        {
            // Rovnaké okno Zdieľať ako v Prieskumníkovi (sloveso Shellu). Rozhranie DataTransferManager pre
            // nebalené aplikácie hlásilo „Access is denied" (UNABLE_TO_MASK_PATH), preto je len záložné.
            ShellContextMenu.InvokeVerb(Hwnd, new[] { item.FullPath }, "Windows.ModernShare");
            return;
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidCastException or NotImplementedException)
        {
        }
        try
        {
            ShareHelper.Share(Hwnd, item.FullPath);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            ShowError(T("Zdieľanie sa nepodarilo spustiť: ") + ex.Message);
        }
    }

    // ---------------------------------------------------------------- živé obnovenie

    /// <summary>Sleduje priečinky zobrazených stĺpcov. Pri zmene (nový súbor, premenovanie…) sa stĺpce obnovia.</summary>
    private void WatchColumns()
    {
        var paths = _tab.Panes.SelectMany(p => p.Nav.Columns).Select(c => c.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (_watchers.Count == paths.Count && _watchers.Select(w => w.Path).SequenceEqual(paths, StringComparer.OrdinalIgnoreCase)) return;

        DisposeWatchers();
        foreach (var path in paths)
        {
            try
            {
                var watcher = new FileSystemWatcher(path)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,   // len pribudnutie, zmazanie, premenovanie (sťahovanie nebliká)
                };
                // OneDrive: stav (stiahnuté, len online, synchronizuje sa) sa mení atribútmi.
                if (CloudFiles.IsInSyncRoot(path))
                {
                    watcher.NotifyFilter |= NotifyFilters.Attributes;
                    watcher.Changed += OnFsEvent;
                }
                watcher.Created += OnFsEvent;
                watcher.Deleted += OnFsEvent;
                watcher.Renamed += OnFsEvent;
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                // Niektoré miesta (sieť, MTP) sledovať nejde; obnoví sa ručne (F5).
            }
        }
    }

    private void OnFsEvent(object sender, FileSystemEventArgs e) => _refreshTimer?.Restart();

    private void OnWatchedFolderChanged()
    {
        if (_tab.Panes.Any(p => p.Nav.IsBusy))
        {
            _refreshTimer?.Restart();   // používateľ práve naviguje: obnoviť až potom
            return;
        }
        // V Zozname a Ikonách sa názov upravuje priamo v riadku: rozpísaný názov fokus nestratí.
        _focusActiveAfterChange = ActivePane.Host.IsKeyboardFocusWithin
                                  || (ActivePane.Views.IsKeyboardFocusWithin && Keyboard.FocusedElement is not TextBox);
        _ = RunAsync(RefreshPanesAsync);
    }

    private void DisposeWatchers()
    {
        foreach (var watcher in _watchers) watcher.Dispose();
        _watchers.Clear();
    }
}

/// <summary>Jednoduchý „debounce": akcia sa spustí na UI vlákne až po <c>delay</c> od posledného Restart().</summary>
internal sealed class DispatcherTimerLite
{
    private readonly System.Windows.Threading.DispatcherTimer _timer;

    public DispatcherTimerLite(System.Windows.Threading.Dispatcher dispatcher, TimeSpan delay, Action action)
    {
        _timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background, dispatcher)
        {
            Interval = delay,
        };
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            action();
        };
    }

    /// <summary>Volateľné z ľubovoľného vlákna.</summary>
    public void Restart() => _timer.Dispatcher.BeginInvoke(() =>
    {
        _timer.Stop();
        _timer.Start();
    });
}

internal static class AutomationPropertiesHelper
{
    public static void SetName(DependencyObject element, string name) =>
        System.Windows.Automation.AutomationProperties.SetName(element, name);
}

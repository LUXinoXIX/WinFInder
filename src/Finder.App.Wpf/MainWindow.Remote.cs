using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Core.Operations;
using Finder.Core.Providers;
using Finder.Core.Remote;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>
/// Servery SFTP / FTPS / FTP: pripojenie (Ctrl+K), uložené servery v ľavom paneli, menu a operácie so súbormi na serveri.
/// IFileOperation ani Shell cesty na serveri nepoznajú, preto ich robí <see cref="FileTransfer"/>. Mazanie na serveri je
/// natrvalo (nemá Kôš) a zmeny na serveri sa nedajú vrátiť cez Späť.
/// </summary>
public partial class MainWindow
{
    private const string ConnectGlyph = "\uE774";

    /// <summary>Cesty na serveri v schránke a pri ťahaní medzi oknami Findra (iné programy ich nepoznajú).</summary>
    private const string RemotePathsFormat = "FinderForWindows.RemotePaths";

    // ---------------------------------------------------------------- pripojenie a ľavý panel

    /// <summary>Okno Pripojiť sa k serveru; po pripojení otvorí priečinok.</summary>
    /// <param name="address">Predvyplnená adresa.</param>
    internal void ShowConnectDialog(string? address = null)
    {
        address ??= _nav.CurrentPath is { } current && RemotePath.IsRemote(current) ? RemotePath.Root(current) : null;
        var dialog = new ConnectDialog(this, address: address);
        if (dialog.ShowDialog() == true) OpenConnected(dialog);
    }

    private void EditServer(RemoteServer server)
    {
        var dialog = new ConnectDialog(this, server);
        if (dialog.ShowDialog() == true) OpenConnected(dialog);
    }

    private void OpenConnected(ConnectDialog dialog)
    {
        RebuildSidebarEverywhere();
        if (dialog.ResultPath is not { } path) return;
        if (_searchActive) EndSearch(restoreFocus: false);
        Navigate(() => _nav.OpenAsync(path));
    }

    /// <summary>Cesta napísaná do adresného riadka. SFTP bez mena používateľa: najprv okno pripojenia.</summary>
    private void OpenTyped(string path)
    {
        if (RemotePath.Parse(path) is { Address: { Protocol: RemoteProtocol.Sftp, User.Length: 0 } }) ShowConnectDialog(path);
        else Navigate(() => _nav.OpenAsync(path));
    }

    private MenuItem ConnectItem() => Item(T("Pripojiť sa k serveru…"), "Ctrl+K", () => ShowConnectDialog(), ConnectGlyph);

    /// <summary>Uložené servery medzi sieťovými umiestneniami (v ukážke pre screenshoty vymyslené).</summary>
    private static List<SidebarDrive> SidebarServers() =>
        (App.Options.DemoDrives ? DemoServers : App.Settings.Servers)
        .Where(s => s.Path is not null)
        .Select(s => new SidebarDrive(DriveGroup.Network, GlyphNetworkDrive, Ltr(s.Name), s.Path!, Ltr(RemotePath.Display(s.Path!)), Location: true))
        .ToList();

    private static readonly List<RemoteServer> DemoServers = new()
    {
        new RemoteServer { Name = "Firemný web", Address = @"sftp:\web@www.example.com", Folder = "/var/www" },
        new RemoteServer { Name = "Zálohy", Address = @"ftps:\zaloha@ftp.example.com" },
    };

    private void AddServerMenu(Button button, string path)
    {
        if (RemotePath.Parse(path)?.Address is not { } address) return;
        var menu = new ContextMenu();
        menu.Items.Add(Item(T("Otvoriť na novej karte"), null, () => NewTab(path), "\uE8A7"));
        menu.Items.Add(Item(T("Otvoriť v novom okne"), null, () => OpenWindow(new Finder.Core.Integration.LaunchRequest(path, null), this), "\uE737"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(T("Upraviť…"), null, () =>
        {
            if (ServerAt(path) is { } server) EditServer(server);
        }, "\uE70F"));
        var disconnect = Item(T("Odpojiť"), null, () => _ = DisconnectServerAsync(address), "\uE8CD");
        menu.Items.Add(disconnect);
        menu.Items.Add(Item(T("Odstrániť z ľavého panela"), null, () => _ = RemoveServerAsync(path, address), "\uE74D"));
        menu.Items.Add(new Separator());
        menu.Items.Add(ConnectItem());
        menu.Opened += (_, _) => disconnect.IsEnabled = App.Options.DemoDrives || RemoteServers.Connections.IsConnected(address);
        button.ContextMenu = menu;
    }

    private static RemoteServer? ServerAt(string path) => App.Settings.Servers.FirstOrDefault(s => s.Path == path);

    private static async Task DisconnectServerAsync(RemoteAddress address)
    {
        await LeaveDriveEverywhereAsync(address.Key);
        await RemoteServers.Connections.DisconnectAsync(address);
    }

    private async Task RemoveServerAsync(string path, RemoteAddress address)
    {
        if (ServerAt(path) is not { } server) return;
        if (MessageBox.Show(this, F("Odstrániť server „{0}“ z ľavého panela? Zabudne sa aj uložené heslo. Súborov na serveri sa to netýka.", server.Name),
                AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        App.Settings.Servers.Remove(server);
        App.Settings.Save();
        if (RemoteServers.Find(address) is null) RemoteServers.ForgetPassword(address);
        RebuildSidebarEverywhere();
        await DisconnectServerAsync(address);
    }

    /// <summary>Priečinok na serveri sa načítava dlhšie ako na disku: kurzor a stavový riadok ukážu, že sa niečo deje.</summary>
    private sealed class BusyProvider(IFolderProvider inner, Action<bool> busy) : IFolderProvider
    {
        public async IAsyncEnumerable<FileSystemItem> EnumerateAsync(string path, bool includeHidden,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (!RemotePath.IsRemote(path))
            {
                await foreach (var item in inner.EnumerateAsync(path, includeHidden, cancellationToken)) yield return item;
                yield break;
            }
            busy(true);
            try
            {
                await foreach (var item in inner.EnumerateAsync(path, includeHidden, cancellationToken)) yield return item;
            }
            finally
            {
                busy(false);
            }
        }
    }

    private int _remoteLoading;

    private IFolderProvider CreateProvider(IFolderProvider local) =>
        new BusyProvider(new RemoteFolderProvider(local, RemoteServers.Connections), busy => Dispatcher.BeginInvoke(() => SetRemoteLoading(busy)));

    private async void SetRemoteLoading(bool busy)
    {
        _remoteLoading += busy ? 1 : -1;
        if (busy) await Task.Delay(300);   // rýchly server: nič nebliká
        if (_remoteLoading > 0)
        {
            Cursor = Cursors.AppStarting;
            StatusText.Text = T("Načítava sa zo servera…");
        }
        else if (Cursor is not null)
        {
            Cursor = null;
            UpdateStatus();
        }
    }

    // ---------------------------------------------------------------- menu položiek na serveri

    private ContextMenu BuildRemoteMenu(IReadOnlyList<FileSystemItem> items)
    {
        var menu = new ContextMenu();
        var single = items.Count == 1 ? items[0] : null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 2, 2, 4) };
        row.Children.Add(IconButton(menu, "\uE8C6", T("Vystrihnúť (Ctrl+X)"), () => SetClipboard(items, cut: true)));
        row.Children.Add(IconButton(menu, "\uE8C8", T("Kopírovať (Ctrl+C)"), () => SetClipboard(items, cut: false)));
        if (single is { IsDirectory: true } && ClipboardHasFiles())
            row.Children.Add(IconButton(menu, "\uE77F", T("Vložiť (Ctrl+V)"), () => _ = PasteAsync(single.FullPath)));
        row.Children.Add(IconButton(menu, "\uE8AC", single is null ? F("Premenovať {0}… (F2)", ItemCount(items.Count)) : T("Premenovať (F2)"), () =>
        {
            if (single is null) _ = RenameManyAsync(items);
            else Rename(single);
        }));
        row.Children.Add(IconButton(menu, "\uE74D", T("Zmazať (Delete)"), () => _ = DeleteAsync(items)));
        menu.Items.Add(row);
        menu.Items.Add(new Separator());

        if (single is not null)
        {
            menu.Items.Add(Item(T("Otvoriť"), "Enter", () => OpenItem(single), "\uE8E5"));
            if (single.IsDirectory)
            {
                menu.Items.Add(Item(T("Otvoriť na novej karte"), null, () => NewTab(single.FullPath), "\uE8A7"));
                menu.Items.Add(Item(T("Otvoriť v novom okne"), null,
                    () => OpenWindow(new Finder.Core.Integration.LaunchRequest(single.FullPath, null), this), "\uE737"));
            }
            if (_searchActive) menu.Items.Add(Item(T("Zobraziť v priečinku"), "Ctrl+R", () => RevealInFolder(single), "\uE838"));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(T("Duplikovať"), "Ctrl+D", () => _ = DuplicateAsync(single), "\uF413"));
        }
        foreach (var copyMove in CopyMoveSubmenus(items)) menu.Items.Add(copyMove);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(single is null ? T("Kopírovať ako cesty") : T("Kopírovať ako cestu"), "Ctrl+Shift+C", () => CopyAsPath(items), "\uE71B"));
        return menu;
    }

    private ContextMenu BuildRemoteBackgroundMenu(string folder)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item(T("Nový priečinok"), "Ctrl+Shift+N", () => _ = NewFolderAsync(folder), "\uE8F4"));
        menu.Items.Add(Item(T("Nové okno"), "Ctrl+N", () => OpenWindow(new Finder.Core.Integration.LaunchRequest(folder, null), this), "\uE737"));
        var paste = Item(T("Vložiť"), "Ctrl+V", () => _ = PasteAsync(folder), "\uE77F");
        paste.IsEnabled = ClipboardHasFiles();
        menu.Items.Add(paste);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(T("Obnoviť"), "F5", RefreshAll, "\uE72C"));
        menu.Items.Add(Item(T("Kopírovať ako cestu"), null, () => Clipboard.SetText(RemotePath.Display(folder)), "\uE71B"));
        menu.Items.Add(Item(T("Možnosti zobrazenia…"), "Ctrl+J", () => ShowViewOptions(), "\uE771"));
        if (RemotePath.Parse(folder)?.Address is { } address)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(T("Odpojiť"), null, () => _ = DisconnectServerAsync(address), "\uE8CD"));
        }
        return menu;
    }

    // ---------------------------------------------------------------- schránka a ťahanie

    private static string PathForClipboard(string path) => RemotePath.IsRemote(path) ? RemotePath.Display(path) : $"\"{path}\"";

    /// <summary>Zoznam súborov ako v Prieskumníkovi, alebo cesty na serveri vo vlastnom formáte.</summary>
    private static DataObject FileData(IReadOnlyList<string> paths)
    {
        var data = new DataObject();
        if (paths.Any(p => RemotePath.IsRemote(p)))
        {
            data.SetData(RemotePathsFormat, new MemoryStream(Encoding.UTF8.GetBytes(string.Join('\n', paths))));
            return data;
        }
        var list = new System.Collections.Specialized.StringCollection();
        list.AddRange(paths.ToArray());
        data.SetFileDropList(list);
        return data;
    }

    private static IReadOnlyList<string>? RemotePathsIn(IDataObject data) =>
        data.GetDataPresent(RemotePathsFormat) && data.GetData(RemotePathsFormat) is MemoryStream stream
            ? Encoding.UTF8.GetString(stream.ToArray()).TrimEnd('\0').Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(p => RemotePath.IsRemote(p)).ToList() is { Count: > 0 } paths ? paths : null
            : null;

    /// <summary>Súbory v schránke: z disku (aj z Prieskumníka) alebo zo servera.</summary>
    private static IReadOnlyList<string> ClipboardPaths()
    {
        try
        {
            if (Clipboard.ContainsFileDropList()) return Clipboard.GetFileDropList().Cast<string>().ToList();
            return Clipboard.ContainsData(RemotePathsFormat) && Clipboard.GetDataObject() is { } data ? RemotePathsIn(data) ?? Array.Empty<string>() : Array.Empty<string>();
        }
        catch (COMException)
        {
            return Array.Empty<string>();
        }
    }

    // ---------------------------------------------------------------- operácie

    private static bool AnyRemote(IEnumerable<string> paths, string? folder = null) => RemotePath.IsRemote(folder) || paths.Any(p => RemotePath.IsRemote(p));

    private static (IFileStore Store, string Path) StoreOf(string path) =>
        RemotePath.Parse(path) is { } remote ? (RemoteServers.Connections.StoreFor(remote.Address), remote.ServerPath) : (new LocalFileStore(), path);

    /// <summary>Spustí prácu so serverom s oknom priebehu, ukáže chybu a obnoví zobrazené priečinky. False = zrušené alebo chyba.</summary>
    private async Task<bool> RunRemoteAsync(string title, Func<IProgress<TransferProgress>, CancellationToken, Task> work)
    {
        var done = false;
        try
        {
            done = await TransferWindow.RunAsync(this, title, async (progress, token) =>
            {
                await work(progress, token).ConfigureAwait(false);
                return true;
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            ShowError(ex.Message);
        }
        await RefreshRemoteAsync();
        return done;
    }

    /// <summary>Zmeny na serveri sa nedajú sledovať: po operácii obnoviť všetky karty, ktoré server ukazujú, a toto okno.</summary>
    internal async Task RefreshRemoteAsync()
    {
        var tabs = Application.Current.Windows.OfType<MainWindow>().SelectMany(w => w._tabs.Tabs)
            .Where(t => ReferenceEquals(t, _tab) || t.Panes.Any(p => RemotePath.IsRemote(p.Nav.CurrentPath))).ToList();
        await Task.WhenAll(tabs.SelectMany(t => t.Panes).Select(p => RunAsync(() => p.Nav.RefreshAsync())));
    }

    /// <summary>Kopírovanie alebo presun, keď je zdroj alebo cieľ na serveri. Vráti položky, ktoré sa preniesli celé (pôvodné cesty).</summary>
    private async Task<IReadOnlyList<string>> TransferAsync(IReadOnlyList<string> paths, string folder, bool move)
    {
        var title = move ? T("Presúva sa") : RemotePath.IsRemote(folder) ? T("Kopíruje sa na server") : T("Kopíruje sa zo servera");
        var errors = new List<string>();
        var created = new List<string>();
        var moved = new List<(string From, string To)>();
        var copied = new List<string>();
        var recycle = new List<string>();
        await RunRemoteAsync(title, async (progress, token) =>
        {
            var (to, target) = StoreOf(folder);
            foreach (var group in paths.GroupBy(p => RemotePath.Root(p) ?? "", StringComparer.Ordinal))
            {
                var from = StoreOf(group.First()).Store;
                if (to is LocalFileStore) to = new LocalFileStore(from is RemoteStore remote ? LocalFileStore.ZoneFor(remote.Address) : null);
                var sources = group.Select(p => (Finder: p, Store: StoreOf(p).Path)).ToList();
                if (move && FileTransfer.SameStore(from, to))
                {
                    var (renamed, rest) = await FileTransfer.MoveWithinAsync(to, sources.Select(s => s.Store).ToList(), target, token).ConfigureAwait(false);
                    moved.AddRange(sources.Where(s => renamed.Contains(s.Store)).Select(s => (s.Finder, RemotePath.Combine(folder, Path.GetFileName(s.Finder)))));
                    sources = sources.Where(s => rest.Contains(s.Store)).ToList();
                    if (sources.Count == 0) continue;
                }
                var result = await FileTransfer.CopyAsync(from, sources.Select(s => s.Store).ToList(), to, target, AskConflictsAsync, progress, token).ConfigureAwait(false);
                errors.AddRange(result.Errors);
                created.AddRange(result.Created);
                var completed = sources.Where(s => result.Completed.Contains(s.Store)).ToList();
                if (!move)
                {
                    copied.AddRange(completed.Select(s => s.Finder));
                    continue;
                }
                if (from is RemoteStore) await FileTransfer.DeleteAsync(from, completed.Select(s => s.Store), null, token).ConfigureAwait(false);
                else recycle.AddRange(completed.Select(s => s.Finder));
                moved.AddRange(completed.Select(s => (s.Finder, RemotePath.IsRemote(folder)
                    ? RemotePath.Combine(folder, Path.GetFileName(s.Finder)) : Path.Combine(folder, RemotePath.LocalName(Path.GetFileName(s.Finder))))));
            }
        });
        // Presun z disku na server: originály idú do Koša, takže sa dajú vrátiť.
        if (recycle.Count > 0) await RunShellAsync(() => ShellOperations.DeleteAsync(Hwnd, recycle));
        foreach (var (from, to) in moved) App.Tags.Move(from, to);
        if (!move && !RemotePath.IsRemote(folder) && created.Count > 0)
            _undo.Push(new Created(created.Select(n => Path.Combine(folder, n)).ToList(), T("Kopírovať")));
        if (errors.Count > 0)
            ShowError(T("Niektoré položky sa nepreniesli:") + "\n\n" + string.Join("\n", errors.Take(10)) + (errors.Count > 10 ? "\n…" : ""));
        return move ? moved.Select(m => m.From).ToList() : copied;
    }

    private Task<ConflictChoice> AskConflictsAsync(IReadOnlyList<string> names) => Dispatcher.InvokeAsync(() =>
    {
        if (App.Options.ScreenshotPath is not null) return ConflictChoice.Skip;
        var list = string.Join("\n", names.Take(5)) + (names.Count > 5 ? "\n…" : "");
        var text = Plural(names.Count, "V cieli už je {0} súbor s rovnakým názvom:", "V cieli už sú {0} súbory s rovnakým názvom:", "V cieli už je {0} súborov s rovnakým názvom:")
                   + "\n\n" + list + "\n\n" + T("Áno = nahradiť, Nie = preskočiť, Zrušiť = nič nepreniesť");
        return MessageBox.Show(this, text, T("Nahradiť súbory?"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.No) switch
        {
            MessageBoxResult.Yes => ConflictChoice.Replace,
            MessageBoxResult.No => ConflictChoice.Skip,
            _ => ConflictChoice.Cancel,
        };
    }).Task;

    private async Task DeleteRemoteAsync(IReadOnlyList<FileSystemItem> items)
    {
        if (items.Any(i => InArchive(i.FullPath, isFolder: false))) return;
        var question = items.Count == 1
            ? F("Natrvalo zmazať „{0}“ zo servera?", items[0].Name)
            : Plural(items.Count, "Natrvalo zmazať {0} položku zo servera?", "Natrvalo zmazať {0} položky zo servera?", "Natrvalo zmazať {0} položiek zo servera?");
        if (MessageBox.Show(this, question + "\n\n" + T("Server nemá Kôš, zmazané súbory sa nedajú vrátiť."), AppTitle,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var done = await RunRemoteAsync(T("Maže sa zo servera"), async (progress, token) =>
        {
            foreach (var group in items.GroupBy(i => RemotePath.Root(i.FullPath)))
                await FileTransfer.DeleteAsync(StoreOf(group.First().FullPath).Store, group.Select(i => StoreOf(i.FullPath).Path), progress, token).ConfigureAwait(false);
        });
        if (!done) return;
        foreach (var item in items)
        {
            App.Tags.Remove(item.FullPath);
            if (_searchActive) _searchResults.Remove(item);
        }
    }

    private async Task NewRemoteFolderAsync(string folder)
    {
        var name = T("Nový priečinok");
        var created = await RunRemoteAsync(T("Nový priečinok"), async (_, token) =>
        {
            var (store, path) = StoreOf(folder);
            var taken = (await store.ListAsync(path, token).ConfigureAwait(false)).Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            name = FileTransfer.UniqueName(name, isDirectory: true, taken.Contains);
            await store.CreateDirectoryAsync(store.Combine(path, name), token).ConfigureAwait(false);
        });
        if (created) await SelectByNameAsync(folder, name, rename: true);
    }

    /// <summary>Premenuje položky v jednom priečinku na serveri (jednu aj viac, aj výmenu názvov). Existujúcu položku nikdy neprepíše.</summary>
    private Task<bool> RenameRemoteAsync(string folder, IReadOnlyList<(string From, string To)> names) => RunRemoteAsync(T("Premenovať"), async (_, token) =>
    {
        var (store, path) = StoreOf(folder);
        await FileTransfer.RenameAsync(store, path, names, token).ConfigureAwait(false);
        await Dispatcher.InvokeAsync(() =>
        {
            foreach (var (from, to) in names) App.Tags.Move(RemotePath.Combine(folder, from), RemotePath.Combine(folder, to));
        });
    });

    private bool NotOnServer(string path)
    {
        if (!RemotePath.IsRemote(path)) return false;
        ShowError(T("Toto sa so súborom na serveri nedá. Najprv ho skopírujte do počítača."));
        return true;
    }

    /// <summary>--remote-dialog: okno sa odfotí z obrazovky aj s rámom.</summary>
    private async Task SaveRemoteDialogScreenshotAsync(string kind, string path)
    {
        try
        {
            Window dialog = kind switch
            {
                "transfer" => TransferWindow.Demo(this),
                "palette" => new CommandPalette(this, PaletteCommands()),
                "rename-regex" or "rename-date" => BatchRenameDialog.Create(this, ["IMG_0412.jpg", "IMG_0413.jpg"], [false, false], [],
                    () => Task.FromResult<IReadOnlyList<DateTime>>([new DateTime(2026, 7, 4, 9, 5, 3), new DateTime(2026, 7, 4, 9, 6, 0)]),
                    kind == "rename-date" ? new(Finder.Core.Operations.BatchRenameMode.Date)
                        : new(Finder.Core.Operations.BatchRenameMode.Replace) { Regex = true, Find = @"^IMG_0*(\d+)$", ReplaceWith = "Dovolenka $1" }, out _),
                "checksum" => new InfoWindow(this, ActiveItem!, (_, _) => { }, _ => { }),
                "login" => LoginDialog.Create(this, new RemoteAddress(RemoteProtocol.Ftp, "ftp.example.com", 21, "zaloha"), T("Server odmietol prihlásenie."), null, out _),
                "connect-webdav" => new ConnectDialog(this, address: "davs://jana@cloud.example.com/"),
                _ => new ConnectDialog(this, address: "sftp://web@www.example.com/var/www"),
            };
            dialog.WindowStartupLocation = WindowStartupLocation.Manual;
            dialog.Left = dialog.Top = 0;
            if (!dialog.IsVisible) dialog.Show();
            if (dialog is InfoWindow { ShowChecksumForTest: { } checksum }) await checksum();
            await Task.Delay(1500);
            SaveScreenRegion(dialog, path);
        }
        finally
        {
            Application.Current.Shutdown();
        }
    }
}

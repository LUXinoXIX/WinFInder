using System.IO;
using System.Windows;
using System.Windows.Threading;
using Finder.Core.Models;
using Finder.Core.Remote;

namespace FinderApp;

/// <summary>
/// Súbory zo servera otvorené v programoch. Program dostane dočasnú kópiu; keď ju používateľ uloží, Finder ponúkne
/// nahratie zmien späť na server. Kópie bez neodoslaných zmien sa pri skončení zmažú.
/// </summary>
internal static class RemoteFiles
{
    private sealed class Opened
    {
        public required RemoteAddress Address { get; init; }
        public required StoreEntry Entry { get; set; }
        public required string Local { get; init; }
        /// <summary>Stav kópie, ktorý je na serveri (alebo ho používateľ odmietol nahrať).</summary>
        public (DateTime Written, long Size) Known { get; set; }
        /// <summary>Zmena, ktorá čaká, kým program dopíše (stav musí byť rovnaký pri dvoch kontrolách).</summary>
        public (DateTime Written, long Size)? Pending { get; set; }
        public bool Unsent { get; set; }
        public bool Asking { get; set; }
    }

    private static readonly Dictionary<string, Opened> Files = new(StringComparer.Ordinal);
    private static readonly DispatcherTimer Watch = CreateTimer();
    private static bool _checking;

    private static string Folder => Path.Combine(Path.GetTempPath(), "FinderForWindows", "remote");

    private static DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += async (_, _) => await CheckAsync();
        return timer;
    }

    /// <summary>Stiahne súbor (alebo použije kópiu, ktorá je ešte rovnaká ako na serveri) a vráti cestu ku kópii.</summary>
    public static async Task<string> DownloadAsync(Window owner, FileSystemItem item)
    {
        if (RemotePath.Parse(item.FullPath) is not { } remote) throw new IOException(T("Neplatná adresa servera."));
        var store = RemoteServers.Connections.StoreFor(remote.Address);
        var known = Files.GetValueOrDefault(item.FullPath);
        var opened = await TransferWindow.RunAsync(owner, T("Sťahuje sa zo servera"), async (progress, token) =>
        {
            var entry = await store.StatAsync(remote.ServerPath, token).ConfigureAwait(false) ?? throw new FileNotFoundException(T("Položka už neexistuje."));
            // Neodoslané zmeny sa nesmú stratiť: otvorí sa znova tá istá kópia.
            if (known is not null && File.Exists(known.Local) && (known.Unsent || Stamp(known.Local) != known.Known || Same(known.Entry, entry))) return known;
            var folder = Path.Combine(Folder, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var local = Path.Combine(folder, RemotePath.LocalName(entry.Name));
            var report = new Relay(bytes => progress.Report(new TransferProgress(entry.Name, 0, 1, bytes, Math.Max(0, entry.Size))));
            await FileTransfer.CopyFileAsync(store, entry, new LocalFileStore(LocalFileStore.ZoneFor(remote.Address)), local, report, token).ConfigureAwait(false);
            return new Opened { Address = remote.Address, Entry = entry, Local = local, Known = Stamp(local) ?? default };
        });
        Files[item.FullPath] = opened;
        Watch.Start();
        return opened.Local;
    }

    private sealed class Relay(Action<long> report) : IProgress<long>
    {
        public void Report(long value) => report(value);
    }

    private static bool Same(StoreEntry a, StoreEntry b) => a.Size == b.Size && a.Modified == b.Modified;

    private static (DateTime Written, long Size)? Stamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? (info.LastWriteTimeUtc, info.Length) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task CheckAsync()
    {
        if (_checking) return;
        _checking = true;
        try
        {
            var files = Files.ToList();
            var stamps = await Task.Run(() => files.Select(f => Stamp(f.Value.Local)).ToList());
            for (var i = 0; i < files.Count; i++)
            {
                var file = files[i].Value;
                if (file.Asking || stamps[i] is not { } now) continue;   // program súbor pri ukladaní na chvíľu nahradí
                if (now == file.Known)
                {
                    file.Pending = null;
                    continue;
                }
                if (file.Pending != now)
                {
                    file.Pending = now;
                    continue;
                }
                file.Pending = null;
                file.Asking = true;
                try
                {
                    await OfferUploadAsync(file, now);
                }
                finally
                {
                    file.Asking = false;
                }
            }
        }
        finally
        {
            _checking = false;
        }
    }

    private static async Task OfferUploadAsync(Opened file, (DateTime Written, long Size) stamp)
    {
        file.Known = stamp;
        file.Unsent = true;
        if (MainWindow.LastActive is not { } owner) return;
        if (Ask(owner, F("Súbor „{0}“ zo servera {1} ste zmenili. Nahrať zmeny na server?", file.Entry.Name, Ltr(file.Address.Host)), MessageBoxResult.Yes) != MessageBoxResult.Yes) return;
        var store = (RemoteStore)RemoteServers.Connections.StoreFor(file.Address);
        try
        {
            var current = await store.StatAsync(file.Entry.Path, CancellationToken.None);
            if (current is not null && !Same(current, file.Entry)
                && Ask(owner, F("Súbor „{0}“ medzitým na serveri zmenil niekto iný. Prepísať ho vašou verziou?", file.Entry.Name), MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var entry = await TransferWindow.RunAsync(owner, T("Kopíruje sa na server"), async (progress, token) =>
            {
                await using var stream = LocalFileStore.OpenRead(file.Local);
                var report = new Relay(bytes => progress.Report(new TransferProgress(file.Entry.Name, 0, 1, bytes, stamp.Size)));
                await store.UploadAsync(stream, file.Entry.Path, new DateTimeOffset(stamp.Written, TimeSpan.Zero), report, token).ConfigureAwait(false);
                return await store.StatAsync(file.Entry.Path, token).ConfigureAwait(false);
            });
            if (entry is not null) file.Entry = entry;
            file.Unsent = false;
            await owner.RefreshRemoteAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(owner, F("Súbor sa nepodarilo nahrať na server: {0}\n\nVaša verzia ostala v počítači:\n{1}", ex.Message, file.Local),
                file.Entry.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static MessageBoxResult Ask(Window owner, string text, MessageBoxResult preferred)
    {
        owner.Activate();
        return MessageBox.Show(owner, text, T("Súbor na serveri"), MessageBoxButton.YesNo, MessageBoxImage.Question, preferred);
    }

    /// <summary>Pri skončení: zmaže kópie, ktoré nemajú neodoslané zmeny. Otvorené v programe sa zmazať nedajú, tie zmaže <see cref="DeleteOld"/>.</summary>
    public static void CleanUp()
    {
        foreach (var file in Files.Values)
        {
            if (file.Unsent || Stamp(file.Local) != file.Known) continue;
            TryDelete(Path.GetDirectoryName(file.Local)!);
        }
    }

    /// <summary>Pri štarte na pozadí: kópie staršie ako 30 dní.</summary>
    public static void DeleteOld()
    {
        try
        {
            if (!Directory.Exists(Folder)) return;
            foreach (var folder in new DirectoryInfo(Folder).EnumerateDirectories())
                if (folder.EnumerateFiles().Append<FileSystemInfo>(folder).Max(f => f.LastWriteTimeUtc) < DateTime.UtcNow.AddDays(-30)) TryDelete(folder.FullName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}

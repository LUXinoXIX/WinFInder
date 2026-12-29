using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Core.Providers;

namespace Finder.Shell;

/// <summary>
/// Virtuálne miesta vo Finderi (nie v Prieskumníkovi): Tento počítač (disky), Sieť (počítače, zdieľané priečinky),
/// počítač v sieti („\\Mac" → jeho shary), Linux (distribúcie WSL) a Kôš. Ostatné cesty idú do vnútorného providera.
/// Položky Koša majú FullPath = fyzický súbor v $Recycle.Bin (náhľad, Quick Look), Name = pôvodný názov.
/// </summary>
public sealed class VirtualFolderProvider : IFolderProvider
{
    private readonly IFolderProvider _inner;

    public VirtualFolderProvider(IFolderProvider inner) => _inner = inner;

    public async IAsyncEnumerable<FileSystemItem> EnumerateAsync(
        string path,
        bool includeHidden,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        IReadOnlyList<FileSystemItem>? items = null;
        if (VirtualPlaces.Is(path, VirtualPlaces.ThisPc)) items = await Task.Run(ThisPcItems, cancellationToken).ConfigureAwait(false);
        else if (VirtualPlaces.Is(path, VirtualPlaces.RecycleBin))
            items = await ShellThread.Default.RunAsync(() => ShellChildren(path.TrimEnd('\\'), cancellationToken), cancellationToken).ConfigureAwait(false);
        else if (VirtualPlaces.Is(path, VirtualPlaces.Network))
            items = await NetworkItemsAsync(cancellationToken).ConfigureAwait(false);
        else if (VirtualPlaces.Is(path, VirtualPlaces.Linux))
            items = await Task.Run(LinuxItems, cancellationToken).ConfigureAwait(false);
        else if (VirtualPlaces.IsUncServer(path))
            items = await ShellChildrenWithTimeoutAsync(path.TrimEnd('\\'), NetworkTimeout, cancellationToken).ConfigureAwait(false);

        if (items is null)
        {
            await foreach (var item in _inner.EnumerateAsync(path, includeHidden, cancellationToken)) yield return item;
            yield break;
        }
        foreach (var item in items) yield return item;
    }

    /// <summary>Linux: distribúcie WSL z registra. Distribúcia sa spustí, až keď ju používateľ otvorí.</summary>
    private static IReadOnlyList<FileSystemItem> LinuxItems() => WslDistros.Names()
        .Select(name => new FileSystemItem(name, VirtualPlaces.Linux + "\\" + name, true, 0, DateTimeOffset.MinValue, Device: NetworkDevice.Linux))
        .ToList();

    /// <summary>Zisťovanie počítačov v sieti môže trvať desiatky sekúnd: po tomto čase sa ukáže, čo sa našlo dovtedy.</summary>
    private static readonly TimeSpan NetworkTimeout = TimeSpan.FromSeconds(6);

    /// <summary>Ďalšie známe sieťové cesty (Obľúbené na \\server\share…), z ktorých sa doplnia počítače do Siete.</summary>
    public static Func<IEnumerable<string>>? KnownUncPaths { get; set; }

    private static string NoComputersMessage => T("V sieti sa nenašli žiadne počítače. Skontrolujte, či je v Nastaveniach Windows zapnuté Zisťovanie siete (Sieť a internet → Rozšírené nastavenia siete → Rozšírené nastavenia zdieľania), alebo zadajte do adresného riadka \\\\počítač.");

    /// <summary>Sieť: počítače zo Shellu (s časovým limitom) + počítače zo sieťových jednotiek a známych zdieľaných priečinkov.</summary>
    /// <summary>Ukážkové počítače pre screenshoty v CI (tam sieť nie je). Null = skutočná sieť.</summary>
    public static Func<IReadOnlyList<FileSystemItem>>? NetworkOverride { get; set; }

    private static async Task<IReadOnlyList<FileSystemItem>> NetworkItemsAsync(CancellationToken cancellationToken)
    {
        if (NetworkOverride is { } demo) return demo().Select(i => i with { Device = NetworkDevices.Classify(i.Name) }).ToList();
        IReadOnlyList<FileSystemItem> found;
        try
        {
            found = await ShellChildrenWithTimeoutAsync(VirtualPlaces.Network, NetworkTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            found = Array.Empty<FileSystemItem>();   // Shell Sieť nevie otvoriť (zisťovanie vypnuté) – stačia známe počítače
        }
        var known = await Task.Run(() =>
        {
            var paths = new List<string>();
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType == DriveType.Network && Drives.RemotePath(drive.Name) is { } remote) paths.Add(remote);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
            try
            {
                if (KnownUncPaths?.Invoke() is { } extra) paths.AddRange(extra);
            }
            catch (InvalidOperationException)
            {
            }
            return paths;
        }, cancellationToken).ConfigureAwait(false);
        var items = VirtualPlaces.MergeServers(found.Where(i => i.IsDirectory), known)
            .Select(i => i with { Device = NetworkDevices.Classify(i.Name) })   // ikona PC / Mac / NAS… namiesto priečinka
            .ToList();
        if (items.Count == 0) throw new IOException(NoComputersMessage);
        return items;
    }

    /// <summary>
    /// Deti virtuálneho priečinka na vlastnom STA vlákne s časovým limitom: pomalé zisťovanie siete neblokuje Kôš ani ďalšie otvorenia
    /// a po limite vráti to, čo sa dovtedy našlo.
    /// </summary>
    private static async Task<IReadOnlyList<FileSystemItem>> ShellChildrenWithTimeoutAsync(string folder, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var list = new List<FileSystemItem>();
        var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                ShellChildren(folder, stop.Token, list);
                done.TrySetResult();
            }
            catch (Exception ex)
            {
                done.TrySetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "Shell network STA",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        var finished = await Task.WhenAny(done.Task, Task.Delay(timeout, cancellationToken)).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        stop.Cancel();   // vlákno skončí pri ďalšej položke; zatiaľ sa ukáže, čo sa našlo
        if (finished == done.Task) await done.Task.ConfigureAwait(false);   // chyba Shellu → IOException
        lock (list) return list.ToList();
    }

    /// <summary>Ukážkové disky pre screenshoty v CI (tam nie je sieť ani USB). Null = skutočné disky.</summary>
    public static Func<IReadOnlyList<FileSystemItem>>? ThisPcOverride { get; set; }

    /// <summary>Koreň sieťovej jednotky → cesta k serveru (\\server\share), pre náhľad „Sieťová cesta".</summary>
    public static System.Collections.Concurrent.ConcurrentDictionary<string, string> NetworkPaths { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Disky v „Tento počítač": Pevné disky, Sieťové jednotky, Vysúvateľné médiá (skupiny ako v ľavom paneli),
    /// v skupine abecedne. Sieťová jednotka ako „nav_objednavky (T:)", cesta k serveru je v náhľade.
    /// </summary>
    private static IReadOnlyList<FileSystemItem> ThisPcItems()
    {
        if (ThisPcOverride is { } demo) return ItemGroups.SortDrives(demo());
        var list = new List<FileSystemItem>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady) continue;
                var root = drive.RootDirectory.FullName;
                var external = drive.DriveType == DriveType.Fixed && Drives.IsExternalBus(root);
                var group = DriveGroups.Classify((DriveKind)(int)drive.DriveType, external) ?? DriveGroup.ThisPc;
                var remote = group == DriveGroup.Network ? Drives.RemotePath(root) : null;
                if (remote is not null) NetworkPaths[root] = remote.TrimEnd('\\');
                var label = remote is not null
                    ? Ltr(DriveGroups.NetworkDriveTitle(root, remote, root))
                    : Ltr(Drives.DisplayName(root)
                          ?? F("{0} ({1})", (string.IsNullOrWhiteSpace(drive.VolumeLabel) ? T("Miestny disk") : drive.VolumeLabel), root.TrimEnd('\\')));
                list.Add(new FileSystemItem(label, root, true, 0, drive.RootDirectory.LastWriteTimeUtc, Drive: group, Space: SpaceOf(drive)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
        // Sieťové umiestnenia ako v Prieskumníku (bez písmena jednotky); server sa nekontaktuje, voľné miesto sa nezisťuje.
        var mapped = new HashSet<string>(NetworkPaths.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var location in NetworkLocations.Read())
            if (!mapped.Contains(location.Path))
                list.Add(new FileSystemItem(Ltr(location.Name), location.Path, true, 0, DateTimeOffset.MinValue, Drive: DriveGroup.NetworkLocation));
        return ItemGroups.SortDrives(list);
    }

    private static DriveSpace? SpaceOf(DriveInfo drive)
    {
        try
        {
            return drive.TotalSize > 0 ? new DriveSpace(drive.TotalSize, drive.AvailableFreeSpace) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // ---------------------------------------------------------------- Shell (IShellItem + IEnumShellItems)

    private static readonly Guid BhidEnumItems = new("94f60519-2850-4924-aa5a-d15e84868039");
    private static readonly Guid BhidSfUiObject = new("3981e225-f559-11d3-8e3a-00c04f6837d5");
    private const uint SigdnNormalDisplay = 0, SigdnDesktopAbsoluteParsing = 0x80028000, SigdnFileSysPath = 0x80058000;
    private const uint SfgaoFolder = 0x20000000, SfgaoStream = 0x00400000, SfgaoHidden = 0x00080000;

    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems
    {
        [PreserveSig] int Next(uint celt, out IShellItem rgelt, out uint pceltFetched);
        void Skip(uint celt);
        void Reset();
        void Clone(out IEnumShellItems ppenum);
    }

    private static IShellItem CreateItem(string path)
    {
        var hr = NativeMethods.SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItem).GUID, out var item);
        if (hr != 0 || item is not IShellItem shellItem) throw new DirectoryNotFoundException(path);
        return shellItem;
    }

    private static string? Name(IShellItem item, uint sigdn)
    {
        try
        {
            item.GetDisplayName(sigdn, out var ptr);
            try
            {
                return Marshal.PtrToStringUni(ptr);
            }
            finally
            {
                NativeMethods.CoTaskMemFree(ptr);
            }
        }
        catch (COMException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Prejde deti virtuálneho priečinka; <paramref name="visit"/> vráti true = skončiť.</summary>
    private static void ForEachChild(string folder, Func<IShellItem, bool> visit, CancellationToken token)
    {
        var parent = CreateItem(folder);
        try
        {
            parent.BindToHandler(IntPtr.Zero, BhidEnumItems, typeof(IEnumShellItems).GUID, out var ptr);
            var enumerator = (IEnumShellItems)Marshal.GetObjectForIUnknown(ptr);
            Marshal.Release(ptr);
            try
            {
                while (!token.IsCancellationRequested && enumerator.Next(1, out var child, out var fetched) == 0 && fetched == 1)
                {
                    try
                    {
                        if (visit(child)) return;
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(child);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(enumerator);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(parent);
        }
    }

    /// <summary>Posledná časť UNC cesty: <c>\\Mac\Home</c> → „Home", <c>\\Mac</c> → „Mac".</summary>
    private static string? SharedName(string path)
    {
        var parts = path.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 ? parts[^1] : null;
    }

    private static IReadOnlyList<FileSystemItem> ShellChildren(string folder, CancellationToken token, List<FileSystemItem>? into = null)
    {
        var list = into ?? new List<FileSystemItem>();
        try
        {
            ForEachChild(folder, child =>
            {
                child.GetAttributes(SfgaoFolder | SfgaoStream | SfgaoHidden, out var attributes);
                var name = Name(child, SigdnNormalDisplay);
                var path = Name(child, SigdnFileSysPath) ?? Name(child, SigdnDesktopAbsoluteParsing);
                // Položky bez cesty (zariadenia médií „::{…}") sa zatiaľ nedajú otvoriť – vynechať.
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(path) || path.StartsWith("::", StringComparison.Ordinal)) return false;
                // Kôš niekedy vráti ako názov celú pôvodnú cestu („C:\Users\…\návrh.txt") – ukázať len názov.
                // Zdieľaný priečinok („Home (\\Mac)") → názov z cesty („Home"), ako vo Finderi.
                if (path.StartsWith(@"\\", StringComparison.Ordinal)) name = SharedName(path) ?? name;
                else if (name.Contains('\\') && name.Length > 3) name = Path.GetFileName(name.TrimEnd('\\'));
                var isFolder = (attributes & SfgaoFolder) != 0 && (attributes & SfgaoStream) == 0;
                long size = 0;
                var modified = DateTimeOffset.MinValue;
                try
                {
                    if (!path.StartsWith(@"\\", StringComparison.Ordinal) || path.Count(c => c == '\\') > 3)
                    {
                        FileSystemInfo info = isFolder ? new DirectoryInfo(path) : new FileInfo(path);
                        if (info.Exists)
                        {
                            modified = info.LastWriteTimeUtc;
                            if (info is FileInfo file) size = file.Length;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                }
                lock (list) list.Add(new FileSystemItem(name, path, isFolder, size, modified, IsHidden: (attributes & SfgaoHidden) != 0));
                return false;
            }, token);
        }
        catch (COMException ex)
        {
            throw new IOException(ex.Message, ex);
        }
        return list;
    }

    // ---------------------------------------------------------------- Kôš: obnoviť, zmazať natrvalo, vyprázdniť

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? rootPath, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct ShQueryRbInfo
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? rootPath, ref ShQueryRbInfo info);

    /// <summary>Počet položiek v Koši (všetky disky).</summary>
    public static long RecycleBinCount()
    {
        var info = new ShQueryRbInfo { cbSize = Marshal.SizeOf<ShQueryRbInfo>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? info.i64NumItems : 0;
    }

    /// <summary>Vyprázdni Kôš; Windows sa sám opýta na potvrdenie (ako v Prieskumníkovi). Vráti false pri zrušení / chybe.</summary>
    public static Task<bool> EmptyRecycleBinAsync(IntPtr owner) =>
        ShellThread.Default.RunAsync(() => SHEmptyRecycleBin(owner, null, 0) == 0);

    /// <summary>
    /// Spustí sloveso („undelete" = Obnoviť, „delete" = Zmazať natrvalo) na položkách Koša podľa fyzickej cesty.
    /// </summary>
    public static Task RecycleBinVerbAsync(IntPtr owner, IReadOnlyCollection<string> physicalPaths, string verb) =>
        ShellThread.Default.RunAsync(() =>
        {
            var wanted = new HashSet<string>(physicalPaths, StringComparer.OrdinalIgnoreCase);
            ForEachChild(VirtualPlaces.RecycleBin, child =>
                {
                    var path = Name(child, SigdnFileSysPath);
                    if (path is null || !wanted.Remove(path)) return false;
                    child.BindToHandler(IntPtr.Zero, BhidSfUiObject, typeof(IContextMenu).GUID, out var ptr);
                    var menu = (IContextMenu)Marshal.GetObjectForIUnknown(ptr);
                    Marshal.Release(ptr);
                    try
                    {
                        ShellContextMenu.InvokeVerbOn(owner, menu, verb);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(menu);
                    }
                    return wanted.Count == 0;
                }, CancellationToken.None);
        });

    /// <summary>
    /// Fyzická položka Koša („…\$Recycle.Bin\SID\$R…") pre pôvodnú cestu, najnovšia zmazaná. Číta súbory „$I…"
    /// v Koši aktuálneho používateľa na disku pôvodnej cesty. Null, ak tam nie je (sieť nemá Kôš).
    /// </summary>
    public static string? FindRecycled(string originalPath)
    {
        try
        {
            var root = Path.GetPathRoot(originalPath);
            var sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value;
            if (string.IsNullOrEmpty(root) || sid is null || root.StartsWith(@"\\", StringComparison.Ordinal)) return null;
            var bin = Path.Combine(root, "$Recycle.Bin", sid);
            if (!Directory.Exists(bin)) return null;
            string? best = null;
            var bestTime = DateTimeOffset.MinValue;
            foreach (var info in Directory.EnumerateFiles(bin, "$I*"))
            {
                if (Finder.Core.Operations.RecycleInfo.Parse(File.ReadAllBytes(info)) is not { } parsed) continue;
                if (!string.Equals(parsed.OriginalPath.TrimEnd('\\'), originalPath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                var data = Path.Combine(bin, Finder.Core.Operations.RecycleInfo.DataFileName(Path.GetFileName(info)));
                if (parsed.Deleted > bestTime && Path.Exists(data))
                {
                    best = data;
                    bestTime = parsed.Deleted;
                }
            }
            return best;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>Je cesta položkou Koša (fyzický súbor v $Recycle.Bin)?</summary>
    public static bool IsInRecycleBin(string path) =>
        path.Length > 3 && path.AsSpan(2).StartsWith(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase);
}

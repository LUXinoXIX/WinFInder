using System.Runtime.InteropServices;
using System.Text;
using ComIDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace Finder.Shell;

/// <summary>
/// Operácie so súbormi výhradne cez Shell (<c>IFileOperation</c>): rovnaké potvrdenia, konflikty, Kôš,
/// priebeh a Ctrl+Z ako v Prieskumníkovi. Všetko beží na <see cref="ShellThread.Default"/>.
/// </summary>
public static class ShellOperations
{
    private const uint FofRenameOnCollision = 0x0008;
    private const uint FofAllowUndo = 0x0040;
    private const uint FofxRecycleOnDelete = 0x00080000;
    private const uint FofxAddUndoRecord = 0x20000000;
    private const uint FileAttributeDirectory = 0x10;

    private static readonly Guid IidShellItem = typeof(IShellItem).GUID;

    /// <summary>Výsledok: true = dokončené, false = používateľ operáciu zrušil.</summary>
    public static Task<bool> DeleteAsync(IntPtr owner, IReadOnlyList<string> paths) =>
        RunAsync(owner, FofAllowUndo | FofxRecycleOnDelete | FofxAddUndoRecord, op =>
        {
            foreach (var path in paths) op.DeleteItem(Item(path), IntPtr.Zero);
        });

    public static Task<bool> RenameAsync(IntPtr owner, string path, string newName) =>
        RunAsync(owner, FofAllowUndo | FofxAddUndoRecord, op => op.RenameItem(Item(path), newName, IntPtr.Zero));

    public static Task<bool> CopyAsync(IntPtr owner, IReadOnlyList<string> paths, string destinationFolder) =>
        RunAsync(owner, FofAllowUndo | FofxAddUndoRecord, op =>
        {
            var destination = Item(destinationFolder);
            foreach (var path in paths)
            {
                // Kopírovanie do toho istého priečinka = duplikát s novým názvom (ako v Prieskumníkovi).
                var sameFolder = string.Equals(Path.GetDirectoryName(path)?.TrimEnd('\\'), destinationFolder.TrimEnd('\\'),
                    StringComparison.OrdinalIgnoreCase);
                op.CopyItem(Item(path), destination, sameFolder ? CopyName(path) : null, IntPtr.Zero);
            }
        });

    public static Task<bool> MoveAsync(IntPtr owner, IReadOnlyList<string> paths, string destinationFolder) =>
        RunAsync(owner, FofAllowUndo | FofxAddUndoRecord, op =>
        {
            var destination = Item(destinationFolder);
            foreach (var path in paths) op.MoveItem(Item(path), destination, null, IntPtr.Zero);
        });

    /// <summary>Presun s novým názvom (Späť po presune: položka sa vráti presne na pôvodné miesto a pod pôvodným názvom).</summary>
    public static Task<bool> MoveAsAsync(IntPtr owner, IReadOnlyList<(string Path, string Folder, string Name)> items) =>
        RunAsync(owner, FofAllowUndo | FofxAddUndoRecord, op =>
        {
            foreach (var (path, folder, name) in items) op.MoveItem(Item(path), Item(folder), name, IntPtr.Zero);
        });

    public static Task<bool> DuplicateAsync(IntPtr owner, string path) =>
        RunAsync(owner, FofAllowUndo | FofxAddUndoRecord, op =>
            op.CopyItem(Item(path), Item(Path.GetDirectoryName(path)!), CopyName(path), IntPtr.Zero));

    public static Task<bool> NewFolderAsync(IntPtr owner, string parentFolder, string name) =>
        RunAsync(owner, FofAllowUndo | FofxAddUndoRecord | FofRenameOnCollision, op =>
            op.NewItem(Item(parentFolder), FileAttributeDirectory, name, null, IntPtr.Zero));

    /// <summary>Nový prázdny súbor (alebo podľa šablóny <paramref name="template"/> zo ShellNew / Šablóny).</summary>
    public static Task<bool> NewFileAsync(IntPtr owner, string parentFolder, string name, string? template) =>
        RunAsync(owner, FofAllowUndo | FofxAddUndoRecord, op =>
            op.NewItem(Item(parentFolder), 0x80 /* FILE_ATTRIBUTE_NORMAL */, name, template, IntPtr.Zero));

    /// <summary>Kópia súboru pod novým názvom (šablóna pre „Nový ›").</summary>
    public static Task<bool> CopyAsAsync(IntPtr owner, string source, string destinationFolder, string name) =>
        RunAsync(owner, FofAllowUndo | FofxAddUndoRecord, op => op.CopyItem(Item(source), Item(destinationFolder), name, IntPtr.Zero));

    /// <summary>Kópia viacerých položiek, každá pod daným názvom (rovnaké názvy z rôznych priečinkov).</summary>
    public static Task<bool> CopyAsAsync(IntPtr owner, IReadOnlyList<(string Path, string Folder, string Name)> items) =>
        RunAsync(owner, FofAllowUndo | FofxAddUndoRecord, op =>
        {
            foreach (var (path, folder, name) in items) op.CopyItem(Item(path), Item(folder), name, IntPtr.Zero);
        });

    /// <summary>„Názov – kópia.ext", „Názov – kópia (2).ext"…</summary>
    public static string CopyName(string path)
    {
        var folder = Path.GetDirectoryName(path)!;
        var isDir = Directory.Exists(path);
        var stem = isDir ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
        var ext = isDir ? "" : Path.GetExtension(path);
        var candidate = F("{0} – kópia{1}", stem, ext);
        for (var i = 2; Path.Exists(Path.Combine(folder, candidate)); i++) candidate = F("{0} – kópia ({1}){2}", stem, i, ext);
        return candidate;
    }

    private static Task<bool> RunAsync(IntPtr owner, uint flags, Action<IFileOperation> build) =>
        ShellThread.Default.RunAsync(() =>
        {
            var op = (IFileOperation)new FileOperationCoClass();
            try
            {
                op.SetOperationFlags(flags);
                if (owner != IntPtr.Zero) op.SetOwnerWindow(owner);
                build(op);
                try
                {
                    op.PerformOperations();
                }
                catch (COMException ex) when ((uint)ex.HResult == 0x80270000 /* COPYENGINE_E_USER_CANCELLED */
                                              || (uint)ex.HResult == 0x800704C7 /* ERROR_CANCELLED */)
                {
                    return false;
                }
                return !op.GetAnyOperationsAborted();
            }
            finally
            {
                Marshal.ReleaseComObject(op);
            }
        });

    internal static IShellItem Item(string path)
    {
        var hr = NativeMethods.SHCreateItemFromParsingName(path, IntPtr.Zero, IidShellItem, out var item);
        if (hr != 0 || item is null) Marshal.ThrowExceptionForHR(hr);
        return item!;
    }

    // ------------------------------------------------------------ odkazy, vlastnosti, otvoriť v aplikácii

    /// <summary>Vytvorí odkaz „Názov – odkaz.lnk" vedľa položky (alebo v <paramref name="folder"/>). Vráti cestu odkazu.</summary>
    public static Task<string> CreateShortcutAsync(string target, string? folder = null) =>
        ShellThread.Default.RunAsync(() =>
        {
            folder ??= Path.GetDirectoryName(target)!;
            var stem = Path.GetFileName(target.TrimEnd('\\'));
            if (stem.Length == 0) stem = target.TrimEnd('\\', ':');
            var name = F("{0} – odkaz.lnk", stem);
            for (var i = 2; File.Exists(Path.Combine(folder, name)); i++) name = F("{0} – odkaz ({1}).lnk", stem, i);

            var link = (IShellLinkW)new ShellLinkCoClass();
            try
            {
                link.SetPath(target);
                link.SetWorkingDirectory(Path.GetDirectoryName(target) ?? "");
                var path = Path.Combine(folder, name);
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(path, true);
                return path;
            }
            finally
            {
                Marshal.ReleaseComObject(link);
            }
        });

    /// <summary>Cieľ odkazu .lnk (bez spúšťania). Null, ak sa nedá zistiť.</summary>
    public static Task<string?> ResolveShortcutAsync(string lnkPath) =>
        ShellThread.Default.RunAsync<string?>(() =>
        {
            var link = (IShellLinkW)new ShellLinkCoClass();
            try
            {
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(lnkPath, 0);
                var buffer = new StringBuilder(1024);
                link.GetPath(buffer, buffer.Capacity, IntPtr.Zero, 0);
                var target = buffer.ToString();
                return target.Length == 0 ? null : target;
            }
            catch (COMException)
            {
                return null;
            }
            finally
            {
                Marshal.ReleaseComObject(link);
            }
        });

    /// <summary>Okno Vlastnosti (Alt+Enter) ako v Prieskumníkovi.</summary>
    public static void ShowProperties(IntPtr owner, string path) => NativeMethods.SHObjectProperties(owner, 0x2 /* SHOP_FILEPATH */, path, null);

    /// <summary>Systémové okno „Otvoriť pomocou".</summary>
    public static void ShowOpenWith(IntPtr owner, string path)
    {
        var info = new OPENASINFO { pcszFile = path, oaifInFlags = 0x1 | 0x4 /* ALLOW_REGISTRATION | EXEC */ };
        NativeMethods.SHOpenWithDialog(owner, ref info);
    }

    // ------------------------------------------------------------ Odoslať na

    /// <summary>Položky priečinka SendTo (Komprimovaný priečinok, Plocha, Dokumenty, Príjemca pošty, …).</summary>
    public static IReadOnlyList<SendToTarget> GetSendToTargets()
    {
        var folder = KnownFolders.GetPath(KnownFolders.SendTo);
        if (folder is null || !Directory.Exists(folder)) return Array.Empty<SendToTarget>();
        return Directory.EnumerateFiles(folder)
            .Where(f => !Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
            .Select(f => new SendToTarget(DisplayName(f), f))
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Názov zo Shellu (lokalizovaný, bez prípony), napr. „Komprimovaný priečinok (ZIP)".</summary>
    private static string DisplayName(string path)
    {
        try
        {
            var item = Item(path);
            try
            {
                item.GetDisplayName(0 /* SIGDN_NORMALDISPLAY */, out var ptr);
                try
                {
                    return Marshal.PtrToStringUni(ptr) ?? Path.GetFileNameWithoutExtension(path);
                }
                finally
                {
                    NativeMethods.CoTaskMemFree(ptr);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(item);
            }
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or FileNotFoundException)
        {
            return Path.GetFileNameWithoutExtension(path);
        }
    }

    /// <summary>Odoslať na: „pustí" položky na cieľ (IDropTarget), presne ako Prieskumník.</summary>
    public static Task SendToAsync(IntPtr owner, string targetPath, IReadOnlyList<string> paths) =>
        ShellThread.Default.RunAsync(() =>
        {
            var data = GetUiObject<ComIDataObject>(owner, paths, typeof(ComIDataObject).GUID);
            var drop = GetUiObject<IDropTarget>(owner, new[] { targetPath }, typeof(IDropTarget).GUID);
            try
            {
                uint effect = 1 | 2 | 4;   // COPY | MOVE | LINK, cieľ si vyberie
                var pt = new POINTL();
                drop.DragEnter(data, 0, pt, ref effect);
                if (effect == 0)
                {
                    drop.DragLeave();
                    return;
                }
                drop.Drop(data, 0, pt, ref effect);
            }
            finally
            {
                Marshal.ReleaseComObject(drop);
                Marshal.ReleaseComObject(data);
            }
        });

    /// <summary>UI objekt Shellu (IContextMenu, IDataObject, IDropTarget) pre položky v jednom priečinku.</summary>
    internal static T GetUiObject<T>(IntPtr owner, IReadOnlyList<string> paths, Guid iid) where T : class
    {
        var pidls = new List<IntPtr>();
        IShellFolder? parent = null;
        try
        {
            var children = new IntPtr[paths.Count];
            for (var i = 0; i < paths.Count; i++)
            {
                Marshal.ThrowExceptionForHR(NativeMethods.SHParseDisplayName(paths[i], IntPtr.Zero, out var pidl, 0, out _));
                pidls.Add(pidl);
                Marshal.ThrowExceptionForHR(NativeMethods.SHBindToParent(pidl, typeof(IShellFolder).GUID, out var folderPtr, out var child));
                children[i] = child;   // ukazuje do pidl, neuvoľňuje sa zvlášť
                if (parent is null)
                {
                    parent = (IShellFolder)Marshal.GetObjectForIUnknown(folderPtr);
                }
                Marshal.Release(folderPtr);
            }
            parent!.GetUIObjectOf(owner, (uint)children.Length, children, iid, IntPtr.Zero, out var result);
            try
            {
                return (T)Marshal.GetObjectForIUnknown(result);
            }
            finally
            {
                Marshal.Release(result);
            }
        }
        finally
        {
            if (parent is not null) Marshal.ReleaseComObject(parent);
            foreach (var pidl in pidls) NativeMethods.CoTaskMemFree(pidl);
        }
    }
}

public sealed record SendToTarget(string Name, string Path);

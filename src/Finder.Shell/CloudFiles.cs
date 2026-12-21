using System.Runtime.InteropServices;
using Finder.Core.Models;
using Microsoft.Win32.SafeHandles;

namespace Finder.Shell;

/// <summary>
/// OneDrive a iné cloudy cez Cloud Files API (cldapi.dll): stav synchronizácie a „Vždy ponechať / Uvoľniť miesto".
/// Súbor sa otvára len na čítanie atribútov (bez stiahnutia obsahu), ako to robí Prieskumník pre ikonky.
/// </summary>
public static class CloudFiles
{
    private const uint FileReadAttributes = 0x80, FileWriteAttributes = 0x100;
    private const uint ShareAll = 0x7, OpenExisting = 3;
    private const uint FlagBackupSemantics = 0x02000000, FlagOpenReparsePoint = 0x00200000;

    /// <summary>Koreňové priečinky cloudov (OneDrive osobný / pracovný). Načítané raz.</summary>
    public static IReadOnlyList<string> Roots { get; } = new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }
        .Select(Environment.GetEnvironmentVariable)
        .Where(r => !string.IsNullOrEmpty(r))
        .Select(r => r!.TrimEnd('\\'))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    public static bool IsInSyncRoot(string path) =>
        Roots.Any(root => path.Equals(root, StringComparison.OrdinalIgnoreCase)
                          || path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase));

    /// <summary>Je zástupný súbor zosynchronizovaný? Null = nedá sa zistiť (nie je zástupný súbor, chyba).</summary>
    public static bool? IsInSync(string path)
    {
        using var handle = Open(path, FileReadAttributes);
        if (handle.IsInvalid) return null;
        var buffer = new byte[64];
        var hr = CfGetPlaceholderInfo(handle, 0 /* CF_PLACEHOLDER_INFO_BASIC */, buffer, buffer.Length, out _);
        // ERROR_MORE_DATA: identita je dlhšia, pevná časť (PinState, InSyncState) je vyplnená.
        if (hr != 0 && hr != unchecked((int)0x800700EA)) return null;
        return BitConverter.ToInt32(buffer, 4) == 1;   // CF_IN_SYNC_STATE_IN_SYNC
    }

    /// <summary>„Vždy ponechať v tomto zariadení" (stiahne) alebo „Uvoľniť miesto" (nechá len online). Priečinky rekurzívne.</summary>
    public static void SetPinned(string path, bool keep, bool isDirectory)
    {
        using var handle = Open(path, FileReadAttributes | FileWriteAttributes);
        if (handle.IsInvalid) throw new IOException(F("„{0}“ sa nepodarilo otvoriť.", Path.GetFileName(path)));
        // CF_PIN_STATE_PINNED = 1, CF_PIN_STATE_UNPINNED = 2; CF_SET_PIN_FLAG_RECURSE = 1
        var hr = CfSetPinState(handle, keep ? 1 : 2, isDirectory ? 1u : 0u, IntPtr.Zero);
        if (hr != 0) Marshal.ThrowExceptionForHR(hr);
    }

    /// <summary>Doplní stav synchronizácie položkám v cloude (mimo UI vlákna). Ostatné vráti bezo zmeny.</summary>
    public static FileSystemItem Enrich(FileSystemItem item, int attributes)
    {
        if (!IsInSyncRoot(item.FullPath)) return item;
        bool? inSync = null;
        if ((attributes & Finder.Core.Cloud.CloudStateMapper.ReparsePoint) != 0)
        {
            try { inSync = IsInSync(item.FullPath); }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or IOException) { }
        }
        return item with { Cloud = Finder.Core.Cloud.CloudStateMapper.From(attributes, inSyncRoot: true, inSync) };
    }

    private static SafeFileHandle Open(string path, uint access) =>
        CreateFile(path, access, ShareAll, IntPtr.Zero, OpenExisting, FlagBackupSemantics | FlagOpenReparsePoint, IntPtr.Zero);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("cldapi.dll", PreserveSig = true)]
    private static extern int CfGetPlaceholderInfo(SafeFileHandle file, int infoClass, byte[] buffer, int length, out int returned);

    [DllImport("cldapi.dll", PreserveSig = true)]
    private static extern int CfSetPinState(SafeFileHandle file, int pinState, uint flags, IntPtr overlapped);
}

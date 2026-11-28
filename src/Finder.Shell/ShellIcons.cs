using System.Runtime.InteropServices;

namespace Finder.Shell;

/// <summary>
/// Systémové ikony súborov (rovnaké ako v Prieskumníkovi). Volať na <see cref="ShellThread.Icons"/>.
/// Pri bežných typoch stačí prípona (nečíta sa súbor); .exe, .lnk, .ico a pod. majú ikonu v sebe.
/// </summary>
public static class ShellIcons
{
    private const uint ShgfiIcon = 0x100;
    private const uint ShgfiLargeIcon = 0x0;
    private const uint ShgfiUseFileAttributes = 0x10;
    private const uint FileAttributeNormal = 0x80;

    private static readonly HashSet<string> OwnIcon = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".lnk", ".ico", ".url", ".cur", ".ani", ".msc", ".cpl", ".scr", ".appref-ms",
    };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref ShFileInfo info, uint size, uint flags);

    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(IntPtr hIcon);

    /// <summary>Kľúč do cache: prípona, alebo celá cesta pri súboroch s vlastnou ikonou.</summary>
    public static string CacheKey(string path, bool onlineOnly)
    {
        var ext = Path.GetExtension(path);
        return !onlineOnly && OwnIcon.Contains(ext) ? path : "*" + ext.ToLowerInvariant();
    }

    /// <summary>HICON 32 × 32 (volajúci ho uvoľní cez <see cref="DestroyIcon"/>), alebo IntPtr.Zero.</summary>
    public static IntPtr GetFileIcon(string path, bool onlineOnly)
    {
        var info = new ShFileInfo();
        var byExtension = onlineOnly || !OwnIcon.Contains(Path.GetExtension(path));
        var flags = ShgfiIcon | ShgfiLargeIcon | (byExtension ? ShgfiUseFileAttributes : 0);
        var target = byExtension ? "file" + Path.GetExtension(path) : path;
        var result = SHGetFileInfo(target, FileAttributeNormal, ref info, (uint)Marshal.SizeOf<ShFileInfo>(), flags);
        return result == IntPtr.Zero ? IntPtr.Zero : info.Icon;
    }
}

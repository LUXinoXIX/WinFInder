using System.Runtime.InteropServices;

namespace Finder.Shell;

/// <summary>Údaje o súbore tak, ako ich ukazuje Prieskumník (lokalizovaný typ súboru, napr. „Obrázok PNG").</summary>
public static class ShellInfo
{
    private const uint FileAttributeDirectory = 0x10;
    private const uint FileAttributeNormal = 0x80;
    private const uint ShgfiTypeName = 0x400;
    private const uint ShgfiUseFileAttributes = 0x10;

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

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryString(uint flags, int str, string assoc, string? extra, System.Text.StringBuilder? output, ref uint length);

    private const int AssocStrProgId = 20;

    private const int AssocStrFriendlyAppName = 4;

    /// <summary>Názov aplikácie, ktorá súbor s príponou otvára (napr. „Microsoft Word"). Null, ak nie je.</summary>
    public static string? GetDefaultAppName(string extension)
    {
        if (string.IsNullOrEmpty(extension)) return null;
        uint length = 260;
        var buffer = new System.Text.StringBuilder((int)length);
        return AssocQueryString(0, AssocStrFriendlyAppName, extension, null, buffer, ref length) == 0 && buffer.Length > 0 ? buffer.ToString() : null;
    }

    /// <summary>ProgID programu priradeného k prípone (napr. „CompressedFolder" pre ZIP vo Windows). Null, ak nie je.</summary>
    public static string? GetProgId(string extension)
    {
        uint length = 260;
        var buffer = new System.Text.StringBuilder((int)length);
        return AssocQueryString(0, AssocStrProgId, extension, null, buffer, ref length) == 0 && buffer.Length > 0 ? buffer.ToString() : null;
    }

    /// <summary>
    /// Archív otvára Prieskumník (vstavaný „Komprimovaný priečinok", vo Windows 11 aj pre 7z, RAR a TAR) alebo nič, nie
    /// 7-Zip, WinRAR…? Vtedy ho dvojklik rozbalí vo Findri.
    /// </summary>
    public static bool ArchiveOpensInExplorer(string extension)
    {
        var progId = GetProgId(extension);
        return progId is null || progId.Equals("CompressedFolder", StringComparison.OrdinalIgnoreCase)
               || progId.Equals("ArchiveFolder", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Typ súboru podľa prípony (bez čítania súboru). Null, ak ho systém nevie.</summary>
    public static string? GetTypeName(string path, bool isDirectory)
    {
        var info = new ShFileInfo();
        var result = SHGetFileInfo(path, isDirectory ? FileAttributeDirectory : FileAttributeNormal, ref info,
            (uint)Marshal.SizeOf<ShFileInfo>(), ShgfiTypeName | ShgfiUseFileAttributes);
        return result == IntPtr.Zero || string.IsNullOrWhiteSpace(info.TypeName) ? null : info.TypeName;
    }
}

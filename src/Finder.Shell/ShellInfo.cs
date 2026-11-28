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

    /// <summary>Typ súboru podľa prípony (bez čítania súboru). Null, ak ho systém nevie.</summary>
    public static string? GetTypeName(string path, bool isDirectory)
    {
        var info = new ShFileInfo();
        var result = SHGetFileInfo(path, isDirectory ? FileAttributeDirectory : FileAttributeNormal, ref info,
            (uint)Marshal.SizeOf<ShFileInfo>(), ShgfiTypeName | ShgfiUseFileAttributes);
        return result == IntPtr.Zero || string.IsNullOrWhiteSpace(info.TypeName) ? null : info.TypeName;
    }
}

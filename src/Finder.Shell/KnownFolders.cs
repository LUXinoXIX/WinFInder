using System.Runtime.InteropServices;

namespace Finder.Shell;

/// <summary>
/// Skutočné umiestnenie známych priečinkov (Stiahnuté, …). Používateľ ich môže presunúť (napr. na D:\ alebo do OneDrive),
/// takže %USERPROFILE%\Downloads nemusí byť ten správny priečinok.
/// </summary>
public static class KnownFolders
{
    public static readonly Guid Downloads = new("374DE290-123F-4565-9164-39C4925E467B");
    public static readonly Guid SendTo = new("8983036C-27C0-404B-8F08-102D10DCFD74");
    public static readonly Guid Recent = new("AE50C081-EBD2-438A-8655-8A092E34987A");

    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    public static string? GetPath(Guid id)
    {
        if (SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var ptr) != 0) return null;
        try
        {
            return Marshal.PtrToStringUni(ptr);
        }
        finally
        {
            Marshal.FreeCoTaskMem(ptr);
        }
    }
}

using System.IO;
using System.Runtime.InteropServices;

namespace Finder.Shell;

/// <summary>
/// Otvorenie súboru ako dvojklikom v Prieskumníkovi: ShellExecuteEx s oknom vlastníka a s povoleným UI.
/// Process.Start(UseShellExecute) posiela SEE_MASK_FLAG_NO_UI, takže Windows nemôže ukázať výzvu SmartScreen
/// ani UAC a stiahnutý inštalátor skončí chybou „Access is denied". Pracovný priečinok = priečinok súboru.
/// </summary>
public static class ShellLaunch
{
    private const uint SeeMaskNoAsync = 0x00000100;
    private const uint SeeMaskFlagLogUsage = 0x04000000;
    private const int SwShowNormal = 1;
    public const int ErrorCancelled = 1223;

    /// <summary>0 = spustené; inak kód chyby Win32 (1223 = používateľ zrušil SmartScreen alebo UAC).</summary>
    public static int Open(IntPtr owner, string path, string? verb = null, string? arguments = null, string? directory = null)
    {
        var info = new ShellExecuteInfo
        {
            cbSize = Marshal.SizeOf<ShellExecuteInfo>(),
            fMask = SeeMaskNoAsync | SeeMaskFlagLogUsage,
            hwnd = owner,
            lpVerb = verb,
            lpFile = path,
            lpParameters = arguments,
            lpDirectory = directory ?? Path.GetDirectoryName(path),
            nShow = SwShowNormal,
        };
        return ShellExecuteEx(ref info) ? 0 : Marshal.GetLastWin32Error();
    }

    /// <summary>
    /// <see cref="Open"/> na samostatnom vlákne STA: výzva SmartScreen alebo UAC (aj kontrola antivírusom) môže trvať
    /// desiatky sekúnd a okno Findra pritom nesmie zamrznúť. Výzvy ostanú pred oknom <paramref name="owner"/>.
    /// </summary>
    public static Task<int> OpenAsync(IntPtr owner, string path, string? verb = null, string? arguments = null, string? directory = null)
    {
        var result = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                result.SetResult(Open(owner, path, verb, arguments, directory));
            }
            catch (Exception ex)
            {
                result.SetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "ShellLaunch",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellExecuteInfo
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public string? lpVerb;
        public string lpFile;
        public string? lpParameters;
        public string? lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIconOrMonitor;
        public IntPtr hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ShellExecuteEx(ref ShellExecuteInfo info);
}

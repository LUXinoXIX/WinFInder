using System.Runtime.InteropServices;

namespace Finder.Shell;

/// <summary>
/// Vysunutie média a sieťové jednotky ako v Prieskumníkovi: „Vysunúť" (sloveso shellu eject, rovnaké ako v jeho
/// kontextovom menu, s jeho hlásením o bezpečnom odpojení), „Pripojiť sieťovú jednotku…" (systémový dialóg)
/// a „Odpojiť" (WNetCancelConnection2, natrvalo – jednotka sa po prihlásení znova nepripojí).
/// </summary>
public static class DriveActions
{
    private const int ResourceTypeDisk = 1;
    private const int ConnectUpdateProfile = 0x1;
    public const int ErrorOpenFiles = 2401;
    public const int ErrorDeviceInUse = 2404;

    [DllImport("mpr.dll")]
    private static extern int WNetConnectionDialog(IntPtr owner, int type);

    [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
    private static extern int WNetCancelConnection2(string name, int flags, bool force);

    /// <summary>Vysunie jednotku (USB, karta, DVD, externý disk). Volať na STA vlákne; chyby ukáže Windows sám.</summary>
    public static void Eject(IntPtr owner, string driveRoot) =>
        ShellContextMenu.InvokeVerb(owner, new[] { driveRoot }, "eject");

    /// <summary>Systémový dialóg „Pripojiť sieťovú jednotku" (písmeno, priečinok, znova pripojiť po prihlásení). True = pripojené.</summary>
    public static bool ShowConnectDialog(IntPtr owner) => WNetConnectionDialog(owner, ResourceTypeDisk) == 0;

    /// <summary>
    /// Odpojí sieťovú jednotku (napr. „T:\"). Vracia kód chyby Win32: 0 = odpojené, <see cref="ErrorOpenFiles"/> /
    /// <see cref="ErrorDeviceInUse"/> = sú na nej otvorené súbory (znova s <paramref name="force"/>).
    /// </summary>
    public static int Disconnect(string driveRoot, bool force = false) =>
        WNetCancelConnection2(driveRoot.TrimEnd('\\'), ConnectUpdateProfile, force);
}

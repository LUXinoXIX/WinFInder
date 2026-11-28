using System.Runtime.InteropServices;

namespace Finder.Shell;

/// <summary>
/// Pôvodné kontextové menu Windowsu (vrátane položiek tretích strán: 7-Zip, Git, OneDrive, antivírus…).
/// Slúži pre „Zobraziť ďalšie možnosti" (Shift+F10). Volá sa na UI vlákne (menu potrebuje okno a slučku správ).
/// Podmenu (Odoslať na, Otvoriť pomocou) potrebujú, aby okno posielalo správy do <see cref="HandleWindowMessage"/>.
/// TODO (S3): vykresliť položky vo vlastnom menu a hostiť rozšírenia v samostatnom procese.
/// </summary>
public sealed class ShellContextMenu
{
    private const uint CmfNormal = 0x0;
    private const uint CmfExplore = 0x4;
    private const uint CmfExtendedVerbs = 0x100;
    private const uint TpmReturnCmd = 0x100;
    private const uint TpmRightButton = 0x2;
    private const uint FirstCommand = 1;
    private const uint LastCommand = 0x7FFF;
    private const uint CmicMaskUnicode = 0x4000;
    private const uint CmicMaskPtInvoke = 0x20000000;

    private const int WmInitMenuPopup = 0x0117;
    private const int WmDrawItem = 0x002B;
    private const int WmMeasureItem = 0x002C;
    private const int WmMenuChar = 0x0120;

    private IContextMenu2? _menu2;
    private IContextMenu3? _menu3;

    /// <summary>Zobrazí menu pre položky (všetky v jednom priečinku) na pozícii obrazovky. Blokuje, kým sa menu nezavrie.</summary>
    public void Show(IntPtr owner, IReadOnlyList<string> paths, int screenX, int screenY, bool extended = false)
    {
        var menu = ShellOperations.GetUiObject<IContextMenu>(owner, paths, typeof(IContextMenu).GUID);
        var hmenu = NativeMethods.CreatePopupMenu();
        try
        {
            _menu2 = menu as IContextMenu2;
            _menu3 = menu as IContextMenu3;
            menu.QueryContextMenu(hmenu, 0, FirstCommand, LastCommand, CmfNormal | CmfExplore | (extended ? CmfExtendedVerbs : 0));
            var command = NativeMethods.TrackPopupMenuEx(hmenu, TpmReturnCmd | TpmRightButton, screenX, screenY, owner, IntPtr.Zero);
            if (command >= FirstCommand)
            {
                var info = new CMINVOKECOMMANDINFOEX
                {
                    cbSize = Marshal.SizeOf<CMINVOKECOMMANDINFOEX>(),
                    fMask = CmicMaskUnicode | CmicMaskPtInvoke,
                    hwnd = owner,
                    lpVerb = (IntPtr)(command - FirstCommand),
                    lpVerbW = (IntPtr)(command - FirstCommand),
                    nShow = 1,   // SW_SHOWNORMAL
                    ptInvoke = new POINTL { X = screenX, Y = screenY },
                };
                menu.InvokeCommand(ref info);
            }
        }
        finally
        {
            _menu2 = null;
            _menu3 = null;
            NativeMethods.DestroyMenu(hmenu);
            Marshal.ReleaseComObject(menu);
        }
    }

    /// <summary>
    /// Spustí príkaz menu podľa názvu slovesa (napr. „Windows.ModernShare" = Zdieľať, rovnako ako v Prieskumníkovi).
    /// Hádže výnimku, ak sloveso pre položky neexistuje.
    /// </summary>
    public static void InvokeVerb(IntPtr owner, IReadOnlyList<string> paths, string verb)
    {
        var menu = ShellOperations.GetUiObject<IContextMenu>(owner, paths, typeof(IContextMenu).GUID);
        var hmenu = NativeMethods.CreatePopupMenu();
        var ansi = Marshal.StringToHGlobalAnsi(verb);
        var unicode = Marshal.StringToHGlobalUni(verb);
        try
        {
            menu.QueryContextMenu(hmenu, 0, FirstCommand, LastCommand, CmfNormal | CmfExplore);
            var info = new CMINVOKECOMMANDINFOEX
            {
                cbSize = Marshal.SizeOf<CMINVOKECOMMANDINFOEX>(),
                fMask = CmicMaskUnicode,
                hwnd = owner,
                lpVerb = ansi,
                lpVerbW = unicode,
                nShow = 1,
            };
            menu.InvokeCommand(ref info);
        }
        finally
        {
            Marshal.FreeHGlobal(ansi);
            Marshal.FreeHGlobal(unicode);
            NativeMethods.DestroyMenu(hmenu);
            Marshal.ReleaseComObject(menu);
        }
    }

    /// <summary>Hook okna: kým je menu otvorené, posiela správy podmenu rozšíreniam (IContextMenu2/3).</summary>
    public IntPtr HandleWindowMessage(int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg is not (WmInitMenuPopup or WmDrawItem or WmMeasureItem or WmMenuChar)) return IntPtr.Zero;
        if (_menu3 is not null && _menu3.HandleMenuMsg2((uint)msg, wParam, lParam, out var result) == 0)
        {
            handled = true;
            return result;
        }
        if (_menu2 is not null && _menu2.HandleMenuMsg((uint)msg, wParam, lParam) == 0)
        {
            handled = true;
            return IntPtr.Zero;
        }
        return IntPtr.Zero;
    }
}

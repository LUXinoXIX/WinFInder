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
        try
        {
            InvokeVerbOn(owner, menu, verb);
        }
        finally
        {
            Marshal.ReleaseComObject(menu);
        }
    }

    /// <summary>Spustí sloveso na už získanom menu (napr. položka Koša: „undelete").</summary>
    internal static void InvokeVerbOn(IntPtr owner, IContextMenu menu, string verb)
    {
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
        }
    }

    /// <summary>Príkaz z pôvodného menu Windowsu (text bez „&amp;", kanonické sloveso, ak ho rozšírenie má).</summary>
    public sealed record Command(string Text, string? Verb);

    /// <summary>
    /// Príkazy z pôvodného menu (aj z podmenu o úroveň nižšie), ktoré vyhovujú filtru. Používa sa pre ponuku Zdieľať:
    /// nájde napr. „Zdieľať", „Kopírovať odkaz", „Zobraziť online" rozšírenia OneDrive bez toho, aby sme poznali ich GUID.
    /// </summary>
    public static IReadOnlyList<Command> FindCommands(IntPtr owner, IReadOnlyList<string> paths, Func<Command, bool> filter) =>
        WithMenu(owner, paths, (menu, hmenu) =>
        {
            var found = new List<Command>();
            Walk(menu, hmenu, 0, (command, _) =>
            {
                if (filter(command) && !found.Contains(command)) found.Add(command);
                return false;
            });
            return found;
        });

    /// <summary>Spustí príkaz nájdený cez <see cref="FindCommands"/> (podľa textu a slovesa). Vráti false, ak už v menu nie je.</summary>
    public static bool InvokeCommand(IntPtr owner, IReadOnlyList<string> paths, Command target) =>
        WithMenu(owner, paths, (menu, hmenu) =>
        {
            uint id = 0;
            Walk(menu, hmenu, 0, (command, commandId) =>
            {
                if (command != target) return false;
                id = commandId;
                return true;
            });
            if (id < FirstCommand) return false;
            var info = new CMINVOKECOMMANDINFOEX
            {
                cbSize = Marshal.SizeOf<CMINVOKECOMMANDINFOEX>(),
                fMask = CmicMaskUnicode,
                hwnd = owner,
                lpVerb = (IntPtr)(id - FirstCommand),
                lpVerbW = (IntPtr)(id - FirstCommand),
                nShow = 1,
            };
            menu.InvokeCommand(ref info);
            return true;
        });

    private static T WithMenu<T>(IntPtr owner, IReadOnlyList<string> paths, Func<IContextMenu, IntPtr, T> work)
    {
        var menu = ShellOperations.GetUiObject<IContextMenu>(owner, paths, typeof(IContextMenu).GUID);
        var hmenu = NativeMethods.CreatePopupMenu();
        try
        {
            menu.QueryContextMenu(hmenu, 0, FirstCommand, LastCommand, CmfNormal | CmfExplore);
            if (menu is IContextMenu3 menu3)
                foreach (var sub in SubMenus(hmenu)) menu3.HandleMenuMsg2(WmInitMenuPopup, sub, IntPtr.Zero, out _);
            return work(menu, hmenu);
        }
        finally
        {
            NativeMethods.DestroyMenu(hmenu);
            Marshal.ReleaseComObject(menu);
        }
    }

    private static IEnumerable<IntPtr> SubMenus(IntPtr hmenu)
    {
        var count = GetMenuItemCount(hmenu);
        for (var i = 0; i < count; i++)
            if (GetSubMenu(hmenu, i) is var sub && sub != IntPtr.Zero) yield return sub;
    }

    /// <summary>Prejde položky menu (a podmenu do hĺbky 1). Callback vráti true = stop.</summary>
    private static bool Walk(IContextMenu menu, IntPtr hmenu, int depth, Func<Command, uint, bool> visit)
    {
        var count = GetMenuItemCount(hmenu);
        for (var i = 0; i < count; i++)
        {
            var sub = GetSubMenu(hmenu, i);
            if (sub != IntPtr.Zero)
            {
                if (depth < 1 && Walk(menu, sub, depth + 1, visit)) return true;
                continue;
            }
            var id = GetMenuItemID(hmenu, i);
            if (id == uint.MaxValue || id < FirstCommand || id > LastCommand) continue;
            var buffer = new System.Text.StringBuilder(256);
            if (GetMenuStringW(hmenu, (uint)i, buffer, buffer.Capacity, 0x400 /* MF_BYPOSITION */) <= 0) continue;
            var text = buffer.ToString().Split('\t')[0].Replace("&", "").Trim();
            if (text.Length == 0) continue;
            if (visit(new Command(text, Verb(menu, id - FirstCommand)), id)) return true;
        }
        return false;
    }

    private static string? Verb(IContextMenu menu, uint offset)
    {
        var buffer = Marshal.AllocHGlobal(512);
        try
        {
            return menu.GetCommandString((UIntPtr)offset, 0x4 /* GCS_VERBW */, IntPtr.Zero, buffer, 256) == 0
                ? Marshal.PtrToStringUni(buffer) is { Length: > 0 } verb ? verb : null
                : null;
        }
        catch (Exception ex) when (ex is COMException or AccessViolationException or NotImplementedException)
        {
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("user32.dll")]
    private static extern int GetMenuItemCount(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern IntPtr GetSubMenu(IntPtr hMenu, int nPos);

    [DllImport("user32.dll")]
    private static extern uint GetMenuItemID(IntPtr hMenu, int nPos);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMenuStringW")]
    private static extern int GetMenuStringW(IntPtr hMenu, uint uIDItem, System.Text.StringBuilder lpString, int cchMax, uint flags);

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

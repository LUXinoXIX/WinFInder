using System.Runtime.InteropServices;
using System.Text;

namespace Finder.Shell;

/// <summary>
/// Systémové dialógy Otvoriť / Uložiť ako iných aplikácií (IFileDialog aj staré GetOpenFileName): rozpoznanie
/// a prepnutie do priečinka bez hookov a bez vkladania kódu do cudzieho procesu. Prepnutie robí to isté ako
/// používateľ: napíše cestu do poľa „Názov súboru", stlačí Otvoriť/Uložiť (dialóg pri priečinku len prejde doň)
/// a pôvodný názov súboru vráti späť.
/// </summary>
public static class FileDialogs
{
    private const int IdOk = 1;
    private const int IdFileNameCombo = 1148;   // cmb13: Názov súboru (nový aj starý dialóg)
    private const int IdFileNameEdit = 1152;    // edt1: starý dialóg bez histórie
    private const uint WmSetText = 0x000C, WmGetText = 0x000D, WmGetTextLength = 0x000E, WmCommand = 0x0111, WmClose = 0x0010;
    private const uint SmtoAbortIfHung = 0x2;

    /// <summary>Je okno dialóg súborov (Otvoriť, Uložiť ako, Vybrať priečinok)?</summary>
    public static bool IsFileDialog(IntPtr hwnd) =>
        hwnd != IntPtr.Zero && ClassName(hwnd) == "#32770" && FindFileNameEdit(hwnd) != IntPtr.Zero;

    /// <summary>Prvý viditeľný dialóg súborov na pracovnej ploche (test v CI), alebo IntPtr.Zero.</summary>
    public static IntPtr FindAny(uint exceptProcess)
    {
        var found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid != exceptProcess && IsWindowVisible(hwnd) && IsFileDialog(hwnd))
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>
    /// Prepne dialóg do priečinka. Vracia false, ak dialóg nemá pole Názov súboru alebo neodpovedá.
    /// Volať na UI vlákne (krátke SendMessage s limitom; pôvodný text sa vráti po <paramref name="restoreDelay"/>).
    /// </summary>
    public static async Task<bool> NavigateAsync(IntPtr dialog, string folder, int restoreDelay = 250)
    {
        var edit = FindFileNameEdit(dialog);
        if (edit == IntPtr.Zero || !IsWindow(dialog)) return false;
        var original = GetText(edit);
        if (!SetText(edit, folder)) return false;
        // BN_CLICKED na tlačidlo Otvoriť / Uložiť: pri ceste k priečinku dialóg len prejde doň.
        PostMessage(dialog, WmCommand, (IntPtr)IdOk, GetDlgItem(dialog, IdOk));
        await Task.Delay(restoreDelay);
        if (IsWindow(dialog)) SetText(edit, original ?? "");
        return true;
    }

    /// <summary>Zavrie dialóg ako Zrušiť (test v CI).</summary>
    public static void Close(IntPtr dialog) => PostMessage(dialog, WmClose, IntPtr.Zero, IntPtr.Zero);

    /// <summary>Pole Názov súboru: Edit vnútri ComboBoxu cmb13, alebo edt1 (starý dialóg).</summary>
    public static IntPtr FindFileNameEdit(IntPtr dialog)
    {
        var result = IntPtr.Zero;
        EnumChildWindows(dialog, (child, _) =>
        {
            var id = GetDlgCtrlID(child);
            if (id == IdFileNameCombo)
            {
                var edit = FindDescendant(child, "Edit");
                if (edit != IntPtr.Zero && IsWindowVisible(edit))
                {
                    result = edit;
                    return false;
                }
            }
            if (id == IdFileNameEdit && ClassName(child) == "Edit" && IsWindowVisible(child))
            {
                result = child;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return result;
    }

    public static string? GetText(IntPtr hwnd)
    {
        if (SendMessageTimeout(hwnd, WmGetTextLength, IntPtr.Zero, IntPtr.Zero, SmtoAbortIfHung, 500, out var length) == IntPtr.Zero) return null;
        var buffer = new StringBuilder((int)length + 2);
        return SendMessageTimeout(hwnd, WmGetText, (IntPtr)buffer.Capacity, buffer, SmtoAbortIfHung, 500, out _) == IntPtr.Zero ? null : buffer.ToString();
    }

    private static bool SetText(IntPtr hwnd, string text) =>
        SendMessageTimeout(hwnd, WmSetText, IntPtr.Zero, text, SmtoAbortIfHung, 1000, out _) != IntPtr.Zero;

    private static IntPtr FindDescendant(IntPtr parent, string className)
    {
        var result = IntPtr.Zero;
        EnumChildWindows(parent, (child, _) =>
        {
            if (ClassName(child) != className) return true;
            result = child;
            return false;
        }, IntPtr.Zero);
        return result;
    }

    public static string ClassName(IntPtr hwnd)
    {
        var buffer = new StringBuilder(64);
        return GetClassName(hwnd, buffer, buffer.Capacity) > 0 ? buffer.ToString() : "";
    }

    // ---------------------------------------------------------------- Win32

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

    [DllImport("user32.dll")]
    private static extern int GetDlgCtrlID(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDlgItem(IntPtr dialog, int id);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, StringBuilder lParam, uint flags, uint timeout, out IntPtr result);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
}

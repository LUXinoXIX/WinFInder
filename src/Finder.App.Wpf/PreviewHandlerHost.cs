using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Okno, do ktorého kreslí preview handler Windows (PDF, Word, Excel, video…). Handler beží mimo procesu,
/// toto je len natívne „plátno" v strome WPF. Pozor: natívne okno je vždy nad obsahom WPF (airspace).
/// </summary>
public sealed class PreviewHandlerHost : HwndHost
{
    private IntPtr _hwnd;
    private PreviewHandlerSession? _session;
    private int _version;

    /// <summary>Zobrazí súbor. Vráti false, ak naň nie je handler alebo zlyhal (vtedy treba ukázať iný náhľad).</summary>
    public async Task<bool> ShowAsync(string path, CancellationToken token)
    {
        Clear();
        var version = ++_version;
        if (PreviewHandlerSession.FindHandler(path) is null) return false;
        if (_hwnd == IntPtr.Zero) return false;
        var (width, height) = ClientSize();
        PreviewHandlerSession? session;
        try
        {
            session = await PreviewHandlerSession.OpenAsync(path, _hwnd, width, height, token);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Cudzí handler (Office, PDF…) môže zlyhať čímkoľvek: ukázať náhradný náhľad, nie chybové okno.
            App.LogError(ex);
            return false;
        }
        if (session is null) return false;
        if (version != _version || token.IsCancellationRequested)
        {
            session.Dispose();
            return false;
        }
        _session = session;
        var (w, h) = ClientSize();
        if (w != width || h != height) session.Resize(w, h);
        return true;
    }

    /// <summary>Zavrie aktuálny náhľad (handler sa uvoľní).</summary>
    public void Clear()
    {
        _version++;
        _session?.Dispose();
        _session = null;
    }

    private (int Width, int Height) ClientSize()
    {
        GetClientRect(_hwnd, out var rect);
        return (Math.Max(1, rect.Right - rect.Left), Math.Max(1, rect.Bottom - rect.Top));
    }

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        const int WsChild = 0x40000000, WsVisible = 0x10000000, WsClipChildren = 0x02000000;
        _hwnd = CreateWindowEx(0, "static", "", WsChild | WsVisible | WsClipChildren, 0, 0, 1, 1,
            hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return new HandleRef(this, _hwnd);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        Clear();
        DestroyWindow(hwnd.Handle);
        _hwnd = IntPtr.Zero;
    }

    protected override void OnWindowPositionChanged(Rect rcBoundingBox)
    {
        base.OnWindowPositionChanged(rcBoundingBox);
        if (_session is null) return;
        var (w, h) = ClientSize();
        _session.Resize(w, h);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style, int x, int y,
        int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);
}

using System.Runtime.InteropServices;
using Finder.Core.Search;

namespace Finder.Shell;

/// <summary>
/// Okamžité hľadanie cez program Everything (voidtools), ak ho má používateľ spustený. Finder sa ho len opýta správou
/// WM_COPYDATA; nič neinštaluje ani nespúšťa. Bez neho (alebo keď priečinok nemá v indexe) sa hľadá bežne.
/// </summary>
public static class EverythingSearch
{
    private const int MaxPaths = 100_000;
    private const int TimeoutMs = 4000;
    private const string WindowClass = "EVERYTHING_TASKBAR_NOTIFICATION";
    private const uint WmCopyData = 0x4A, WmIpc = 0x400, WmTimer = 0x113, WmQuit = 0x12;
    private const nint IsDbLoaded = 401;
    private static uint _lastId;

    /// <summary>Beží Everything a má načítaný index?</summary>
    public static bool IsRunning => FindEverything() != 0;

    /// <summary>Cesty pod priečinkom, ktorých názov vyhovuje. Null = Everything nebeží, neodpovedal alebo priečinok nepozná.</summary>
    public static Task<EverythingReply?> QueryAsync(string root, IReadOnlyList<string> terms, CancellationToken cancellationToken)
    {
        if (root.StartsWith(@"\\", StringComparison.Ordinal) || EverythingProtocol.SearchText(root, terms) is not { } text) return Task.FromResult<EverythingReply?>(null);
        // Vlastné vlákno: odpoveď príde ako správa oknu, treba slučku správ.
        var result = new TaskCompletionSource<EverythingReply?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var reply = Ask(text, MaxPaths, cancellationToken);
                // Nič sa nenašlo: naozaj, alebo priečinok nie je v indexe Everything?
                if (reply is { Total: 0 } && Ask(EverythingProtocol.SearchText(root, [])!, 1, cancellationToken) is not { Total: > 0 }) reply = null;
                result.TrySetResult(reply);
            }
            catch (Exception ex)
            {
                result.TrySetException(ex);
            }
        }) { IsBackground = true, Name = "Everything" };
        thread.Start();
        return result.Task;
    }

    private static EverythingReply? Ask(string text, int maxResults, CancellationToken cancellationToken)
    {
        var everything = FindEverything();
        if (everything == 0) return null;
        var id = Interlocked.Increment(ref _lastId);
        EverythingReply? reply = null;
        WndProc procedure = (window, message, wParam, lParam) =>
        {
            if (message != WmCopyData) return DefWindowProc(window, message, wParam, lParam);
            var data = Marshal.PtrToStructure<CopyData>(lParam);
            if ((uint)data.Id != id || data.Size <= 0) return 0;
            var bytes = new byte[data.Size];
            Marshal.Copy(data.Data, bytes, 0, bytes.Length);
            reply = EverythingProtocol.ParseReply(bytes);
            PostQuitMessage(0);
            return 1;
        };
        // Okno len na správy; odpoveď spracuje vlastná procedúra.
        var receiver = CreateWindowEx(0, "STATIC", "FinderEverything", 0, 0, 0, 0, 0, -3, 0, 0, 0);
        if (receiver == 0) return null;
        try
        {
            SetWindowLongPtr(receiver, -4, Marshal.GetFunctionPointerForDelegate(procedure));
            // Finder spustený ako správca: povoliť odpoveď od bežného procesu.
            ChangeWindowMessageFilterEx(receiver, WmCopyData, 1, 0);
            var query = EverythingProtocol.BuildQuery((uint)receiver, id, text, maxResults);
            var pinned = GCHandle.Alloc(query, GCHandleType.Pinned);
            try
            {
                var data = new CopyData { Id = EverythingProtocol.CopyDataQuery2W, Size = query.Length, Data = pinned.AddrOfPinnedObject() };
                if (SendMessageTimeout(everything, WmCopyData, receiver, ref data, 2, TimeoutMs, out var accepted) == 0 || accepted == 0) return null;
            }
            finally
            {
                pinned.Free();
            }
            var deadline = Environment.TickCount64 + TimeoutMs;
            SetTimer(receiver, 1, 50, 0);
            while (reply is null && Environment.TickCount64 < deadline && GetMessage(out var message, 0, 0, 0) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (message.Id != WmTimer) DispatchMessage(ref message);
            }
            return reply;
        }
        finally
        {
            DestroyWindow(receiver);
            while (PeekMessage(out _, 0, WmQuit, WmQuit, 1))
            {
                // zvyšok po PostQuitMessage, aby druhá otázka na tom istom vlákne neskončila hneď
            }
            GC.KeepAlive(procedure);
        }
    }

    /// <summary>Okno bežiaceho Everything: 1.4 bez mena inštancie, 1.5 „_(1.5a)" a podobne.</summary>
    private static nint FindEverything()
    {
        var found = FindWindow(WindowClass, null);
        if (found == 0)
        {
            var name = new char[128];
            EnumWindows((window, _) =>
            {
                var length = GetClassName(window, name, name.Length);
                if (!name.AsSpan(0, length).StartsWith(WindowClass + "_(")) return true;
                found = window;
                return false;
            }, 0);
        }
        return found != 0 && SendMessageTimeout(found, WmIpc, IsDbLoaded, 0, 2, 500, out var loaded) != 0 && loaded != 0 ? found : 0;
    }

    private delegate nint WndProc(nint window, uint message, nint wParam, nint lParam);
    private delegate bool EnumProc(nint window, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct CopyData
    {
        public nint Id;
        public int Size;
        public nint Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint WParam, LParam;
        public uint Time;
        public int X, Y;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string className, string? title);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumProc callback, nint lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, [Out] char[] name, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowEx(int exStyle, string className, string title, int style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static extern nint DefWindowProc(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")]
    private static extern bool ChangeWindowMessageFilterEx(nint window, uint message, uint action, nint info);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern nint SendMessageTimeout(nint window, uint message, nint wParam, nint lParam, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern nint SendMessageTimeout(nint window, uint message, nint wParam, ref CopyData lParam, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll")]
    private static extern nint SetTimer(nint window, nint id, uint interval, nint callback);
    [DllImport("user32.dll", EntryPoint = "GetMessageW")]
    private static extern int GetMessage(out Message message, nint window, uint min, uint max);
    [DllImport("user32.dll", EntryPoint = "PeekMessageW")]
    private static extern bool PeekMessage(out Message message, nint window, uint min, uint max, uint remove);
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")]
    private static extern nint DispatchMessage(ref Message message);
    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int code);
}

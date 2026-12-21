using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Finder.Shell;

/// <summary>
/// Náhľad súboru cez preview handler Windows (ten istý, ktorý používa panel ukážky Prieskumníka): PDF, Word, Excel,
/// PowerPoint, video, e-maily… Handler beží mimo procesu (CLSCTX_LOCAL_SERVER → prevhost.exe), takže pád cudzieho kódu
/// nezhodí Finder. Všetky volania idú cez <see cref="ShellThread.Preview"/>.
/// </summary>
public sealed class PreviewHandlerSession : IDisposable
{
    private const string PreviewHandlerIid = "{8895b1c6-b41f-4c1c-a562-0d564250836f}";
    private const uint ClsctxLocalServer = 0x4;
    private const uint StgmRead = 0x0, StgmShareDenyNone = 0x40;

    private IPreviewHandler? _handler;
    private IStream? _stream;

    private PreviewHandlerSession(IPreviewHandler handler, IStream? stream)
    {
        _handler = handler;
        _stream = stream;
    }

    /// <summary>CLSID preview handlera pre príponu súboru, alebo null (žiadny nie je registrovaný).</summary>
    public static Guid? FindHandler(string path)
    {
        var ext = Path.GetExtension(path);
        if (string.IsNullOrEmpty(ext)) return null;
        var length = 64u;
        var buffer = new StringBuilder((int)length);
        // ASSOCF_INIT_DEFAULTTOSTAR = 0x4, ASSOCSTR_SHELLEXTENSION = 16
        if (AssocQueryString(0x4, 16, ext, PreviewHandlerIid, buffer, ref length) != 0) return null;
        return Guid.TryParse(buffer.ToString(), out var clsid) ? clsid : null;
    }

    /// <summary>
    /// Otvorí náhľad v okne <paramref name="parent"/> (rozmer v pixeloch). Null, ak to handler nevie.
    /// Nikdy sa nevolá na súbor „len online" v OneDrive (stiahol by sa).
    /// </summary>
    public static Task<PreviewHandlerSession?> OpenAsync(string path, IntPtr parent, int width, int height, CancellationToken token) =>
        ShellThread.Preview.RunAsync(() => Open(path, parent, width, height), token);

    private static PreviewHandlerSession? Open(string path, IntPtr parent, int width, int height)
    {
        if (FindHandler(path) is not { } clsid) return null;
        object? instance = null;
        IStream? stream = null;
        try
        {
            if (CoCreateInstance(clsid, IntPtr.Zero, ClsctxLocalServer, typeof(IPreviewHandler).GUID, out instance) != 0
                || instance is not IPreviewHandler handler) return null;

            // Niektoré handlery (napr. Word) majú IInitializeWithStream, ale vrátia E_NOTIMPL
            // (.NET z toho spraví NotImplementedException): skúsiť ďalší spôsob – položka, potom súbor.
            if (!Initialize(instance, path, ref stream))
            {
                Release(instance, stream);
                return null;
            }

            var rect = new Rect { Right = width, Bottom = height };
            handler.SetWindow(parent, ref rect);
            handler.DoPreview();
            // Office niekedy po DoPreview ostane prázdny list, kým nedostane rozmer znova (ako robí Prieskumník).
            try { handler.SetRect(ref rect); } catch (Exception ex) when (ex is COMException or NotImplementedException) { }
            return new PreviewHandlerSession(handler, stream);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException or UnauthorizedAccessException or NotImplementedException)
        {
            Release(instance, stream);
            return null;
        }
    }

    private static bool Initialize(object instance, string path, ref IStream? stream)
    {
        if (instance is IInitializeWithStream withStream
            && SHCreateStreamOnFileEx(path, StgmRead | StgmShareDenyNone, 0, false, IntPtr.Zero, out var created) == 0)
        {
            try
            {
                withStream.Initialize(created, StgmRead);
                stream = created;
                return true;
            }
            catch (Exception ex) when (ex is NotImplementedException or COMException)
            {
                if (Marshal.IsComObject(created)) Marshal.FinalReleaseComObject(created);
            }
        }
        if (instance is IInitializeWithItem withItem
            && NativeMethods.SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItem).GUID, out var item) == 0 && item is not null)
        {
            try
            {
                withItem.Initialize(item, StgmRead);
                return true;
            }
            catch (Exception ex) when (ex is NotImplementedException or COMException)
            {
            }
        }
        if (instance is IInitializeWithFile withFile)
        {
            try
            {
                withFile.Initialize(path, StgmRead);
                return true;
            }
            catch (Exception ex) when (ex is NotImplementedException or COMException)
            {
            }
        }
        return false;
    }

    /// <summary>Zmena veľkosti okna (pixely).</summary>
    public void Resize(int width, int height)
    {
        if (_handler is not { } handler) return;
        _ = ShellThread.Preview.RunAsync(() =>
        {
            try
            {
                var rect = new Rect { Right = width, Bottom = height };
                handler.SetRect(ref rect);
            }
            catch (Exception ex) when (ex is COMException or NotImplementedException)
            {
            }
        });
    }

    public void Dispose()
    {
        var handler = _handler;
        var stream = _stream;
        _handler = null;
        _stream = null;
        if (handler is null) return;
        _ = ShellThread.Preview.RunAsync(() =>
        {
            try { handler.Unload(); }
            catch (Exception ex) when (ex is COMException or NotImplementedException) { }
            Release(handler, stream);
        });
    }

    private static void Release(object? instance, IStream? stream)
    {
        if (instance is not null && Marshal.IsComObject(instance)) Marshal.FinalReleaseComObject(instance);
        if (stream is not null && Marshal.IsComObject(stream)) Marshal.FinalReleaseComObject(stream);
    }

    // ---------------------------------------------------------------- COM

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam, LParam;
        public uint Time;
        public int X, Y;
    }

    [ComImport, Guid("8895b1c6-b41f-4c1c-a562-0d564250836f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPreviewHandler
    {
        void SetWindow(IntPtr hwnd, ref Rect rect);
        void SetRect(ref Rect rect);
        void DoPreview();
        void Unload();
        void SetFocus();
        void QueryFocus(out IntPtr hwnd);
        [PreserveSig] int TranslateAccelerator(ref Msg msg);
    }

    [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IInitializeWithStream
    {
        void Initialize(IStream stream, uint mode);
    }

    [ComImport, Guid("7f73be3f-fb79-493c-a6c7-7ee14e245841"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IInitializeWithItem
    {
        void Initialize(IShellItem item, uint mode);
    }

    [ComImport, Guid("b7d14566-0509-4cce-a71f-0a554233bd9b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IInitializeWithFile
    {
        void Initialize([MarshalAs(UnmanagedType.LPWStr)] string path, uint mode);
    }

    [DllImport("ole32.dll", PreserveSig = true)]
    private static extern int CoCreateInstance([MarshalAs(UnmanagedType.LPStruct)] Guid clsid, IntPtr outer, uint context,
        [MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? instance);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateStreamOnFileEx(string file, uint mode, uint attributes, bool create, IntPtr template, out IStream stream);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int AssocQueryString(uint flags, uint str, string assoc, string? extra, StringBuilder? output, ref uint length);
}

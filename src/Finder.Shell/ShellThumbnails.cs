using System.Runtime.InteropServices;

namespace Finder.Shell;

/// <summary>Bitmapa vo formáte BGRA (32 bpp, riadky zhora nadol). Premultiplied = alfa je predpronásobená.</summary>
public sealed record ShellBitmap(int Width, int Height, byte[] Pixels, bool Premultiplied)
{
    public int Stride => Width * 4;
}

/// <summary>
/// Miniatúry a ikony zo Shellu (<c>IShellItemImageFactory</c>), rovnaké ako v Prieskumníkovi:
/// PDF, Office, video, obrázky aj ikony aplikácií. Volá sa mimo UI vlákna (vlastné STA vlákno).
/// Pri súboroch „iba online" sa použije len cache (<c>cacheOnly</c>), aby sa obsah zbytočne nesťahoval z OneDrive.
/// </summary>
public static class ShellThumbnails
{
    [Flags]
    private enum Siigbf
    {
        ResizeToFit = 0x00,
        BiggerSizeOk = 0x01,
        MemoryOnly = 0x02,
        IconOnly = 0x04,
        ThumbnailOnly = 0x08,
        InCacheOnly = 0x10,
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Cx;
        public int Cy;
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, Siigbf flags, out IntPtr phbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        string path, IntPtr bindContext, [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? factory);

    [StructLayout(LayoutKind.Sequential)]
    private struct Bitmap
    {
        public int Type;
        public int Width;
        public int Height;
        public int WidthBytes;
        public ushort Planes;
        public ushort BitsPixel;
        public IntPtr Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
    }

    [DllImport("gdi32.dll")]
    private static extern int GetObject(IntPtr hObject, int size, out Bitmap bitmap);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint lines, [Out] byte[] bits,
        ref BitmapInfoHeader info, uint usage);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    /// <summary>Miniatúra súboru (alebo jeho ikona, ak miniatúra nie je). Null, ak sa nedá získať.</summary>
    public static Task<ShellBitmap?> GetThumbnailAsync(string path, int size, bool cacheOnly, CancellationToken cancellationToken = default)
    {
        var flags = cacheOnly ? Siigbf.InCacheOnly | Siigbf.BiggerSizeOk : Siigbf.BiggerSizeOk;
        return RunStaAsync(() => Get(path, size, flags) ?? Get(path, size, Siigbf.IconOnly), cancellationToken);
    }

    /// <summary>Len skutočná miniatúra (obsah súboru). Null, ak typ súboru miniatúru nemá – vtedy použiť ikonu.</summary>
    public static Task<ShellBitmap?> GetThumbnailOnlyAsync(string path, int size, bool cacheOnly, CancellationToken cancellationToken = default)
    {
        var flags = Siigbf.ThumbnailOnly | Siigbf.BiggerSizeOk | (cacheOnly ? Siigbf.InCacheOnly : 0);
        return RunStaAsync(() => Get(path, size, flags), cancellationToken);
    }

    /// <summary>
    /// Ikona ako v Prieskumníkovi (podľa priradeného programu, aj ikony rozšírení) v požadovanej veľkosti.
    /// Beží na vlákne ikon, aby ju nebrzdili miniatúry. Nikdy nečíta obsah súboru (bezpečné aj pre OneDrive).
    /// </summary>
    public static Task<ShellBitmap?> GetFileIconAsync(string path, int size, CancellationToken cancellationToken = default) =>
        ShellThread.Icons.RunAsync(() => Get(path, size, Siigbf.IconOnly | Siigbf.BiggerSizeOk), cancellationToken);

    /// <summary>Len ikona súboru alebo priečinka (nikdy nečíta obsah súboru).</summary>
    public static Task<ShellBitmap?> GetIconAsync(string path, int size, CancellationToken cancellationToken = default) =>
        RunStaAsync(() => Get(path, size, Siigbf.IconOnly), cancellationToken);

    private static ShellBitmap? Get(string path, int size, Siigbf flags)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, iid, out var factory) != 0 || factory is null) return null;
        try
        {
            if (factory.GetImage(new NativeSize { Cx = size, Cy = size }, flags, out var hbitmap) != 0 || hbitmap == IntPtr.Zero)
                return null;
            try
            {
                return ToBitmap(hbitmap);
            }
            finally
            {
                DeleteObject(hbitmap);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    private static ShellBitmap? ToBitmap(IntPtr hbitmap)
    {
        if (GetObject(hbitmap, Marshal.SizeOf<Bitmap>(), out var info) == 0 || info.Width <= 0 || info.Height <= 0) return null;

        var header = new BitmapInfoHeader
        {
            Size = Marshal.SizeOf<BitmapInfoHeader>(),
            Width = info.Width,
            Height = -info.Height,   // záporná výška = riadky zhora nadol
            Planes = 1,
            BitCount = 32,
        };
        var pixels = new byte[info.Width * info.Height * 4];
        var hdc = GetDC(IntPtr.Zero);
        try
        {
            if (GetDIBits(hdc, hbitmap, 0, (uint)info.Height, pixels, ref header, 0) == 0) return null;
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, hdc);
        }

        // Niektoré miniatúry (JPEG, video) majú alfu všade 0: sú nepriehľadné, len bez alfa kanála.
        var anyAlpha = false;
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0)
            {
                anyAlpha = true;
                break;
            }
        }
        if (!anyAlpha)
        {
            for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        }
        return new ShellBitmap(info.Width, info.Height, pixels, Premultiplied: anyAlpha);
    }

    private static Task<T> RunStaAsync<T>(Func<T> work, CancellationToken cancellationToken) =>
        ShellThread.Thumbnails.RunAsync(work, cancellationToken);
}
